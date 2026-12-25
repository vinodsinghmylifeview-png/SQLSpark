using System.Drawing;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using FastColoredTextBoxNS;
using MySqlQueryBrowser.App;

namespace MySqlQueryBrowser.Controls;

/// <summary>
/// The find bar of the SQL editor. It searches the text of the editor upwards and
/// downwards, with the options for matching the case, whole words and regular
/// expressions.
/// </summary>
public sealed class EditorFindBar : Panel, IThemedControl
{
    private readonly FastColoredTextBox _editor;
    private readonly ThemedInput _input;
    private readonly ThemedButton _matchCase;
    private readonly ThemedButton _wholeWord;
    private readonly ThemedButton _useRegex;
    private readonly ThemedButton _previous;
    private readonly ThemedButton _next;
    private readonly ThemedButton _close;
    private readonly Label _counter;

    public EditorFindBar(FastColoredTextBox editor)
    {
        _editor = editor;

        Dock = DockStyle.Top;
        Height = 38;
        Padding = new Padding(8, 4, 6, 4);
        Font = Theme.UiFont(9f);
        Visible = false;

        _input = new ThemedInput { Dock = DockStyle.Fill, Height = 28 };
        _input.PlaceholderText = "Find";
        _input.Inner.TextChanged += (_, _) => UpdateCounter();

        _matchCase = OptionButton("Aa", "Match the case", () => MatchCase = !MatchCase);
        _wholeWord = OptionButton("Word", "Match whole words", () => WholeWord = !WholeWord);
        _useRegex = OptionButton(".*", "Use a regular expression", () => UseRegex = !UseRegex);

        _previous = new ThemedButton
        {
            Dock = DockStyle.Right,
            Size = new Size(30, 28),
            Glyph = '↑',
            ShowLabel = false,
            Variant = ButtonVariant.Ghost,
            Hint = "Find previous (Shift+F3)"
        };

        _previous.Click += (_, _) => FindPrevious();

        _next = new ThemedButton
        {
            Dock = DockStyle.Right,
            Size = new Size(30, 28),
            Glyph = '↓',
            ShowLabel = false,
            Variant = ButtonVariant.Ghost,
            Hint = "Find next (F3)"
        };

        _next.Click += (_, _) => FindNext();

        _close = new ThemedButton
        {
            Dock = DockStyle.Right,
            Size = new Size(30, 28),
            Glyph = Glyphs.Close,
            ShowLabel = false,
            Variant = ButtonVariant.Ghost,
            Hint = "Close (Esc)"
        };

        _close.Click += (_, _) => Close();

        _counter = new Label
        {
            Dock = DockStyle.Right,
            Size = new Size(92, 28),
            TextAlign = ContentAlignment.MiddleCenter,
            Font = Theme.UiFont(8.5f)
        };

        // The controls are docked from the right, the last one added is the rightmost.
        Controls.Add(_input);
        Controls.Add(_matchCase);
        Controls.Add(_wholeWord);
        Controls.Add(_useRegex);
        Controls.Add(_counter);
        Controls.Add(_previous);
        Controls.Add(_next);
        Controls.Add(_close);

        ApplyTheme(ThemeManager.Current);
    }

    public event EventHandler? Closed;

    /// <summary>The text that is searched for.</summary>
    public string SearchText
    {
        get => _input.Value;
        set
        {
            _input.Value = value ?? string.Empty;
            _input.Inner.SelectAll();
        }
    }

    /// <summary>Matches the case of the search text.</summary>
    public bool MatchCase
    {
        get => _matchCase.IsChecked;
        set => _matchCase.IsChecked = value;
    }

    /// <summary>Only matches whole words.</summary>
    public bool WholeWord
    {
        get => _wholeWord.IsChecked;
        set => _wholeWord.IsChecked = value;
    }

    /// <summary>Treats the search text as a regular expression.</summary>
    public bool UseRegex
    {
        get => _useRegex.IsChecked;
        set => _useRegex.IsChecked = value;
    }

    /// <summary>Shows the bar and puts the cursor into the search field.</summary>
    public void Open(string? initialText)
    {
        if (!string.IsNullOrEmpty(initialText))
        {
            SearchText = initialText!;
        }

        Visible = true;
        _input.Inner.Focus();
        _input.Inner.SelectAll();
        UpdateCounter();
    }

    public void Close()
    {
        Visible = false;
        _editor.Focus();
        Closed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Searches for the next occurrence and selects it.</summary>
    public bool FindNext() => Find(false);

    /// <summary>Searches for the previous occurrence and selects it.</summary>
    public bool FindPrevious() => Find(true);

    /// <summary>
    /// Builds the pattern of the search. The text is escaped unless the regular
    /// expression option is switched on.
    /// </summary>
    public string BuildPattern()
    {
        string text = SearchText;

        if (text.Length == 0)
        {
            return string.Empty;
        }

        if (!UseRegex)
        {
            text = Regex.Escape(text);
        }

        if (WholeWord)
        {
            text = @"\b" + text + @"\b";
        }

        return text;
    }

    private bool Find(bool backward)
    {
        string pattern = BuildPattern();

        if (pattern.Length == 0)
        {
            UpdateCounter();
            return false;
        }

        RegexOptions options = MatchCase ? RegexOptions.None : RegexOptions.IgnoreCase;
        bool found = _editor.SelectNext(pattern, backward, options);

        if (!found)
        {
            // The search continues at the other end of the text.
            _editor.SelectionStart = backward ? _editor.Text.Length : 0;
            _editor.SelectionLength = 0;
            found = _editor.SelectNext(pattern, backward, options);
        }

        if (found)
        {
            _editor.DoSelectionVisible();
        }

        UpdateCounter();

        return found;
    }

    private void UpdateCounter()
    {
        string pattern = BuildPattern();

        if (pattern.Length == 0)
        {
            _counter.Text = string.Empty;
            return;
        }

        try
        {
            RegexOptions options = MatchCase ? RegexOptions.None : RegexOptions.IgnoreCase;
            MatchCollection matches = Regex.Matches(_editor.Text, pattern, options);

            if (matches.Count == 0)
            {
                _counter.Text = "No results";
                return;
            }

            int index = 0;

            for (int i = 0; i < matches.Count; i++)
            {
                if (matches[i].Index >= _editor.SelectionStart)
                {
                    index = i + 1;
                    break;
                }
            }

            _counter.Text = $"{index} of {matches.Count}";
        }
        catch (ArgumentException)
        {
            // The pattern of a regular expression is not valid.
            _counter.Text = "Invalid pattern";
        }
    }

    private ThemedButton OptionButton(string label, string hint, Action toggle)
    {
        var button = new ThemedButton
        {
            Dock = DockStyle.Right,
            Size = new Size(46, 28),
            Text = label,
            ShowGlyph = false,
            Variant = ButtonVariant.Ghost,
            Hint = hint
        };

        button.Click += (_, _) =>
        {
            toggle();
            UpdateCounter();
        };

        return button;
    }

    public void ApplyTheme(ThemePalette palette)
    {
        BackColor = palette.SurfaceAlt;
        ForeColor = palette.Text;

        _input.ApplyTheme(palette);
        _counter.ForeColor = palette.TextMuted;

        foreach (Control control in Controls)
        {
            if (control is ThemedButton button)
            {
                button.Invalidate();
            }
        }

        Invalidate();
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Escape)
        {
            Close();
            return true;
        }

        if ((keyData & Keys.KeyCode) == Keys.Enter)
        {
            if ((keyData & Keys.Shift) == Keys.Shift)
            {
                FindPrevious();
            }
            else
            {
                FindNext();
            }

            return true;
        }

        return base.ProcessCmdKey(ref msg, keyData);
    }
}
