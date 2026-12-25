using System.Drawing;
using System.Windows.Forms;
using FastColoredTextBoxNS;
using MySqlQueryBrowser.App;
using MySqlQueryBrowser.Services;

namespace MySqlQueryBrowser.Controls;

public sealed class SqlEditor : UserControl, IThemedControl
{
    private readonly FastColoredTextBox _editor;
    private readonly AutocompletePopup _popup;
    private readonly EditorFindBar _findBar;
    private int _replaceStart;
    private int _replaceLength;
    private bool _suppressCompletion;
    private (int StartLine, int EndLine)? _activeFoldBlock;

    public SqlEditor()
    {
        Dock = DockStyle.Fill;
        BackColor = Color.Transparent;

        _editor = new FastColoredTextBox
        {
            Dock = DockStyle.Fill,
            Language = Language.SQL,
            Font = FontCache.Mono(10.5f),
            WordWrap = false,
            ShowLineNumbers = true,
            AutoCompleteBrackets = true,
            AutoIndentChars = false,
            CommentPrefix = "--"
        };

        // Use the MySQL aware highlighter instead of the built-in T-SQL keyword list.
        _editor.SyntaxHighlighter = new SqlHighlighter(_editor);

        // FastColoredTextBox maps Ctrl+Y to ClearCurrentLine by default; use standard Redo instead.
        _editor.HotkeysMapping[Keys.Control | Keys.Y] = FCTBAction.Redo;

        _editor.KeyDown += OnEditorKeyDown;
        _editor.TextChanged += OnEditorTextChanged;
        _editor.Leave += (_, _) => HidePopup();
        _editor.LostFocus += (_, _) => HidePopup();
        _editor.SelectionChanged += (_, _) => UpdateActiveFoldBlock();
        _editor.Paint += OnEditorPaintFoldIndicator;

        _popup = new AutocompletePopup();
        _popup.ApplyTheme(ThemeManager.Current);

        _findBar = new EditorFindBar(_editor);

        Controls.Add(_editor);
        Controls.Add(_findBar);

        ApplyTheme(ThemeManager.Current);
    }

    public event EventHandler? RunRequested;

    public event EventHandler? RunCurrentRequested;

    public event EventHandler? CancelRequested;

    public event EventHandler? FormatRequested;

    public Func<string, IReadOnlyList<CompletionItem>>? CompletionProvider { get; set; }

    public FastColoredTextBox Editor => _editor;

    /// <summary>The find bar of the editor.</summary>
    public EditorFindBar FindBar => _findBar;

    public string EditorText
    {
        get => _editor.Text;
        set
        {
            _suppressCompletion = true;
            try
            {
                _editor.Text = value;
            }
            finally
            {
                _suppressCompletion = false;
            }
        }
    }

    public string SelectedText => _editor.SelectedText;

    public int CaretPosition => _editor.SelectionStart;

    public bool HasSelection => _editor.SelectionLength > 0;

    public string CurrentStatement => SqlStatementSplitter.ExtractStatement(_editor.Text, _editor.SelectionStart);

    public void FocusEditor() => _editor.Focus();

    public void DismissCompletion() => HidePopup();

    public void SelectAll() => _editor.SelectAll();

    /// <summary>
    /// Toggles a single-line comment (<c>-- </c>) when the caret or selection is on one line,
    /// or a multi-line block comment (<c>/* ... */</c>) when multiple lines are selected.
    /// </summary>
    public void ToggleCommentSelected()
    {
        if (_editor.Selection.Start.iLine == _editor.Selection.End.iLine)
        {
            _editor.CommentSelected("-- ");
            return;
        }

        _editor.Selection.Normalize();
        int selectionStart = _editor.SelectionStart;
        string updated = ToggleBlockComment(_editor.SelectedText);

        _editor.InsertText(updated);
        _editor.SelectionStart = selectionStart;
        _editor.SelectionLength = updated.Length;
    }

    internal static string ToggleBlockComment(string text)
    {
        int coreEnd = text.Length;
        while (coreEnd > 0 && (text[coreEnd - 1] == '\r' || text[coreEnd - 1] == '\n'))
        {
            coreEnd--;
        }

        string core = text[..coreEnd];
        string trailingNewlines = text[coreEnd..];
        string trimmed = core.Trim();

        if (trimmed.StartsWith("/*", StringComparison.Ordinal)
            && trimmed.EndsWith("*/", StringComparison.Ordinal)
            && trimmed.Length >= 4)
        {
            int openIndex = core.IndexOf("/*", StringComparison.Ordinal);
            int closeIndex = core.LastIndexOf("*/", StringComparison.Ordinal);
            if (openIndex >= 0 && closeIndex >= openIndex + 2)
            {
                string uncommented = core.Remove(closeIndex, 2).Remove(openIndex, 2);
                return uncommented + trailingNewlines;
            }
        }

        return $"/*{core}*/{trailingNewlines}";
    }

    public void InsertAtCaret(string text)
    {
        int position = _editor.SelectionStart;
        _editor.Text = _editor.Text.Insert(position, text);
        _editor.SelectionStart = position + text.Length;
        _editor.SelectionLength = 0;
        _editor.Focus();
    }

    public void ApplyTheme(ThemePalette palette)
    {
        _editor.BackColor = palette.EditorBg;
        _editor.ForeColor = palette.EditorFg;
        _editor.LineNumberColor = palette.EditorLineNumber;
        _editor.CurrentLineColor = palette.EditorCurrentLine;
        _editor.CaretColor = palette.Accent;

        // The selection is painted by SelectionStyle. Setting SelectionColor would
        // suppress the selection highlight entirely, so it is deliberately left alone.
        SelectionStyle? previousSelection = _editor.SelectionStyle;
        _editor.SelectionStyle = new SelectionStyle(
            new SolidBrush(palette.EditorSelection),
            new SolidBrush(palette.EditorSelectionText));
        previousSelection?.Dispose();

        _editor.PaddingBackColor = palette.EditorBg;
        _editor.IndentBackColor = palette.EditorBg;
        _editor.ServiceLinesColor = palette.Border;
        _editor.FoldingIndicatorColor = palette.EditorBg;
        _editor.TextAreaBorderColor = palette.Border;
        _editor.TextAreaBorder = TextAreaBorderType.None;
        _editor.FoldedBlockStyle = new FoldedBlockStyle(
            new SolidBrush(palette.Accent),
            new SolidBrush(palette.SurfaceAlt),
            FontStyle.Regular);

        ApplySyntaxStyles(palette);
        _popup.ApplyTheme(palette);
        _findBar.ApplyTheme(palette);
        Invalidate();
    }

    private void ApplySyntaxStyles(ThemePalette palette)
    {
        SyntaxHighlighter highlighter = _editor.SyntaxHighlighter ??= new SyntaxHighlighter(_editor);

        Style oldKeyword = highlighter.KeywordStyle;
        Style oldTypes = highlighter.TypesStyle;
        Style oldString = highlighter.StringStyle;
        Style oldNumber = highlighter.NumberStyle;
        Style oldComment = highlighter.CommentStyle;
        Style oldFunctions = highlighter.FunctionsStyle;
        Style oldStatements = highlighter.StatementsStyle;
        Style oldVariable = highlighter.VariableStyle;

        highlighter.KeywordStyle = MakeStyle(palette.SyntaxKeyword, FontStyle.Bold);
        highlighter.TypesStyle = MakeStyle(palette.SyntaxType);
        highlighter.StringStyle = MakeStyle(palette.SyntaxString);
        highlighter.NumberStyle = MakeStyle(palette.SyntaxNumber);
        highlighter.CommentStyle = MakeStyle(palette.SyntaxComment, FontStyle.Italic);
        highlighter.FunctionsStyle = MakeStyle(palette.SyntaxFunction);
        highlighter.StatementsStyle = MakeStyle(palette.SyntaxStatement, FontStyle.Bold);
        highlighter.VariableStyle = MakeStyle(palette.SyntaxVariable);

        // Clear references to the previous theme's styles and re-highlight existing text
        // so stale foreground/background colors do not remain after toggling themes.
        _editor.Range.ClearStyle(StyleIndex.All);
        _editor.ClearStylesBuffer();
        DisposeStyles(oldKeyword, oldTypes, oldString, oldNumber, oldComment, oldFunctions, oldStatements, oldVariable);

        if (_editor.LinesCount > 0)
        {
            highlighter.HighlightSyntax(Language.SQL, _editor.Range);
        }

        _editor.Invalidate();
    }

    private static Style MakeStyle(Color color, FontStyle fontStyle = FontStyle.Regular)
    {
        return new TextStyle(new SolidBrush(color), null, fontStyle);
    }

    private static void DisposeStyles(params Style?[] styles)
    {
        foreach (Style? style in styles)
        {
            style?.Dispose();
        }
    }

    private void OnEditorTextChanged(object? sender, EventArgs e)
    {
        UpdatePlaceholder();
        UpdateActiveFoldBlock();

        if (!_suppressCompletion)
        {
            ScheduleCompletion();
        }
    }

    private void UpdateActiveFoldBlock()
    {
        if (_editor.LinesCount == 0)
        {
            _activeFoldBlock = null;
            return;
        }

        int caretLine = _editor.Selection.Start.iLine;
        (int StartLine, int EndLine)? next = SqlHighlighter.FindEnclosingFoldBlock(_editor.Lines, caretLine);
        if (next != _activeFoldBlock)
        {
            _activeFoldBlock = next;
            _editor.Invalidate();
        }
    }

    private void OnEditorPaintFoldIndicator(object? sender, PaintEventArgs e)
    {
        if (_activeFoldBlock is not { } block)
        {
            return;
        }

        if (block.StartLine < 0 || block.EndLine >= _editor.LinesCount || block.EndLine <= block.StartLine)
        {
            return;
        }

        // Skip drawing if the block itself is collapsed.
        if (_editor.GetVisibleState(block.StartLine + 1) != VisibleState.Visible)
        {
            return;
        }

        int firstVisible = Math.Max(block.StartLine, _editor.VisibleRange.Start.iLine);
        int lastVisible = Math.Min(block.EndLine, _editor.VisibleRange.End.iLine);

        if (lastVisible < firstVisible)
        {
            return;
        }

        Point startPt = _editor.PlaceToPoint(new Place(0, firstVisible));
        Point endPt = _editor.PlaceToPoint(new Place(0, lastVisible));

        int x = Math.Max(2, _editor.LeftIndent - 5);
        int yTop = Math.Max(0, startPt.Y + 4 );
        int yBottom = Math.Min(_editor.ClientSize.Height, endPt.Y + _editor.CharHeight);

        if (yBottom <= yTop)
        {
            return;
        }

        using var pen = new Pen(ThemeManager.Current.Success, 2f);
        e.Graphics.DrawLine(pen, x, yTop, x, yBottom);
    }

    private void UpdatePlaceholder()
    {
        try
        {
            _editor.ClearHints();

            if (string.IsNullOrEmpty(_editor.Text) && _editor.LinesCount > 0)
            {
                ThemePalette palette = ThemeManager.Current;
                FastColoredTextBoxNS.Range firstLine = _editor.GetLine(0);
                FastColoredTextBoxNS.Hint? hint = _editor.AddHint(firstLine, "Start typing SQL...   F5 run   Ctrl+Enter run statement   Ctrl+K commands", true, true, false);

                if (hint is not null)
                {
                    hint.BorderColor = palette.EditorBg;
                    hint.BackColor = palette.EditorBg;
                    hint.BackColor2 = palette.EditorBg;
                    hint.ForeColor = palette.TextMuted;
                }
            }
        }
        catch
        {
            // Hints are a cosmetic enhancement; never let them break editing.
        }
    }

    private void ScheduleCompletion()
    {
        if (CompletionProvider is null)
        {
            return;
        }

        int caret = _editor.SelectionStart;
        string text = _editor.Text;

        int start = caret;
        while (start > 0 && IsIdentifierChar(text[start - 1]))
        {
            start--;
        }

        string fragment = text[start..caret];

        if (fragment.Length is 0 or > 32)
        {
            HidePopup();
            return;
        }

        // For "db.table" style fragments only the part after the last dot is searched.
        string searchTerm = fragment;
        int dotIndex = fragment.LastIndexOf('.');

        if (dotIndex >= 0)
        {
            searchTerm = fragment[(dotIndex + 1)..];
        }

        if (searchTerm.Length is 0 or > 32)
        {
            HidePopup();
            return;
        }

        IReadOnlyList<CompletionItem> matches = CompletionProvider(searchTerm);

        if (matches.Count == 0)
        {
            HidePopup();
            return;
        }

        _replaceStart = start;
        _replaceLength = fragment.Length;
        _popup.SetItems(matches);

        if (_popup.Visible)
        {
            return;
        }
        try
        {
            Point caretPoint = _editor.PositionToPoint(caret);
            Point screenPoint = _editor.PointToScreen(new Point(caretPoint.X, caretPoint.Y + _editor.CharHeight + 4));

            _popup.Show(screenPoint);
        }
        catch
        {
            HidePopup();
        }
    }

    private static bool IsIdentifierChar(char c) => char.IsLetterOrDigit(c) || c == '_' || c == '$' || c == '@' || c == '.';

    protected override void OnLeave(EventArgs e)
    {
        HidePopup();
        base.OnLeave(e);
    }

    private void HidePopup()
    {
        if (_popup.Visible)
        {
            _popup.Close();
        }
    }

    private void AcceptCompletion()
    {
        CompletionItem? item = _popup.CurrentItem;
        if (item is null)
        {
            HidePopup();
            return;
        }

        string replacement = item.InsertText;

        _suppressCompletion = true;
        try
        {
            int textLength = _editor.Text.Length;
            int replaceEnd = Math.Min(textLength, _replaceStart + _replaceLength);
            int replaceStart = Math.Clamp(_replaceStart, 0, replaceEnd);

            Place startPlace = _editor.PositionToPlace(replaceStart);
            Place endPlace = _editor.PositionToPlace(replaceEnd);

            _editor.Selection = new FastColoredTextBoxNS.Range(_editor, startPlace, endPlace);
            _editor.InsertText(replacement);
            _editor.DoCaretVisible();
        }
        finally
        {
            _suppressCompletion = false;
        }

        HidePopup();
    }

    private void OnEditorKeyDown(object? sender, KeyEventArgs e)
    {
        if (_popup.Visible)
        {
            switch (e.KeyCode)
            {
                case Keys.Down:
                    _popup.MoveSelection(1);
                    e.Handled = true;
                    e.SuppressKeyPress = true;
                    return;
                case Keys.Up:
                    _popup.MoveSelection(-1);
                    e.Handled = true;
                    e.SuppressKeyPress = true;
                    return;
                case Keys.Enter:
                case Keys.Tab:
                    AcceptCompletion();
                    e.Handled = true;
                    e.SuppressKeyPress = true;
                    return;
                case Keys.Escape:
                    HidePopup();
                    e.Handled = true;
                    e.SuppressKeyPress = true;
                    return;
            }
        }

        if (e.KeyCode == Keys.F5)
        {
            e.Handled = true;
            HidePopup();
            RunRequested?.Invoke(this, EventArgs.Empty);
            return;
        }

        if (e.KeyCode == Keys.F3)
        {
            e.Handled = true;
            HidePopup();

            if (!_findBar.Visible)
            {
                OpenFindBar();
            }
            else if (e.Shift)
            {
                _findBar.FindPrevious();
            }
            else
            {
                _findBar.FindNext();
            }

            return;
        }

        if (e.KeyCode == Keys.Enter && e.Control)
        {
            e.Handled = true;
            HidePopup();
            RunCurrentRequested?.Invoke(this, EventArgs.Empty);
            return;
        }

        if (e.KeyCode == Keys.K && e.Control && e.Shift)
        {
            e.Handled = true;
            CancelRequested?.Invoke(this, EventArgs.Empty);
            return;
        }

        if (e.KeyCode == Keys.F && e.Control && e.Shift)
        {
            e.Handled = true;
            FormatRequested?.Invoke(this, EventArgs.Empty);
        }
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == (Keys.Control | Keys.F))
        {
            OpenFindBar();
            return true;
        }

        if (keyData == (Keys.Control | Keys.H))
        {
            _editor.ShowReplaceDialog(_findBar.SearchText);
            return true;
        }

        if ((keyData & Keys.KeyCode) == Keys.F3)
        {
            if (!_findBar.Visible)
            {
                OpenFindBar();
            }
            else if ((keyData & Keys.Shift) == Keys.Shift)
            {
                _findBar.FindPrevious();
            }
            else
            {
                _findBar.FindNext();
            }

            return true;
        }

        if (keyData == (Keys.Control | Keys.Oem2))
        {
            ToggleCommentSelected();
            return true;
        }

        return base.ProcessCmdKey(ref msg, keyData);
    }

    /// <summary>
    /// Opens the find bar. A selection in the editor is used as the search text.
    /// </summary>
    public void OpenFindBar()
    {
        string selection = _editor.SelectedText;

        if (selection.Contains('\n') || selection.Contains('\r'))
        {
            selection = string.Empty;
        }

        _findBar.Open(selection);
    }
}
