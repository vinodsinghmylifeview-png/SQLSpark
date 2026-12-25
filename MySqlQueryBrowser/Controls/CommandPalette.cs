using System.Drawing;
using System.Windows.Forms;
using MySqlQueryBrowser.App;

namespace MySqlQueryBrowser.Controls;

public sealed class PaletteCommand
{
    public PaletteCommand(string title, string category, Action action, string shortcut = "")
    {
        Title = title;
        Category = category;
        Action = action;
        Shortcut = shortcut;
    }

    public string Title { get; }

    public string Category { get; }

    public Action Action { get; }

    public string Shortcut { get; }

    public override string ToString() => Shortcut.Length > 0 ? $"{Title}    ({Shortcut})" : Title;
}

public sealed class CommandPalette : Form
{
    private readonly TextBox _search;
    private readonly ListBox _list;
    private readonly List<PaletteCommand> _commands;
    private PaletteCommand? _selectedCommand;
    private bool _closedBySelection;

    private CommandPalette(Form owner, IReadOnlyList<PaletteCommand> commands)
    {
        _commands = commands.ToList();

        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        BackColor = ThemeManager.Current.BorderStrong;
        ForeColor = ThemeManager.Current.Text;
        Font = Theme.UiFont(9.5f);
        Size = new Size(620, 420);
        KeyPreview = true;
        TopMost = true;
        Padding = new Padding(1);

        _search = new TextBox
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(10, 11, 10, 0),
            Font = Theme.UiFont(12f),
            BorderStyle = BorderStyle.None,
            BackColor = ThemeManager.Current.Surface,
            ForeColor = ThemeManager.Current.Text
        };
        _search.TextChanged += (_, _) => RefreshList();
        _search.KeyDown += OnSearchKeyDown;

        _list = new ListBox
        {
            Dock = DockStyle.Fill,
            Margin = Padding.Empty,
            BorderStyle = BorderStyle.None,
            IntegralHeight = false,
            Font = Theme.UiFont(9.5f),
            DrawMode = DrawMode.OwnerDrawFixed,
            ItemHeight = 26,
            BackColor = ThemeManager.Current.Surface,
            ForeColor = ThemeManager.Current.Text
        };
        _list.DrawItem += OnDrawItem;
        _list.MouseDoubleClick += (_, _) => ExecuteSelected();
        _list.KeyDown += OnSearchKeyDown;

        var closeButton = new ThemedButton
        {
            Glyph = Glyphs.Close,
            ShowLabel = false,
            ShowGlyph = true,
            Variant = ButtonVariant.Ghost,
            Width = 34,
            Height = 30,
            CornerRadius = 6,
            Margin = new Padding(0, 6, 6, 6)
        };
        new ToolTip().SetToolTip(closeButton, "Close (Esc)");
        closeButton.Click += (_, _) => Close();

        var headerRow = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = ThemeManager.Current.Surface,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };
        headerRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        headerRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 42));
        headerRow.Controls.Add(_search, 0, 0);
        headerRow.Controls.Add(closeButton, 1, 0);
        headerRow.Paint += (_, e) =>
        {
            using var pen = new Pen(ThemeManager.Current.Border);
            e.Graphics.DrawLine(pen, 0, headerRow.Height - 1, headerRow.Width, headerRow.Height - 1);
        };

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = ThemeManager.Current.Surface,
            Padding = new Padding(1, 0, 1, 1)
        };

        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        layout.Controls.Add(headerRow, 0, 0);
        layout.Controls.Add(_list, 0, 1);

        Controls.Add(layout);

        Location = new Point(
            owner.Left + Math.Max(0, (owner.Width - Width) / 2),
            owner.Top + 90);

        RefreshList();
        Shown += (_, _) => _search.Focus();
    }

    public static void Show(Form owner, IReadOnlyList<PaletteCommand> commands)
    {
        PaletteCommand? selected;
        using (var palette = new CommandPalette(owner, commands))
        {
            palette.ShowDialog(owner);
            selected = palette._selectedCommand;
        }

        selected?.Action();
    }

    private void RefreshList()
    {
        string query = _search.Text.Trim();
        List<PaletteCommand> matches = query.Length == 0
            ? _commands
            : _commands
                .Select(command => (command, score: Score(command.Title, query)))
                .Where(entry => entry.score > 0)
                .OrderByDescending(entry => entry.score)
                .Select(entry => entry.command)
                .ToList();

        _list.BeginUpdate();
        try
        {
            _list.Items.Clear();
            foreach (PaletteCommand command in matches)
            {
                _list.Items.Add(command);
            }

            if (_list.Items.Count > 0)
            {
                _list.SelectedIndex = 0;
            }
        }
        finally
        {
            _list.EndUpdate();
        }
    }

    private static int Score(string text, string query)
    {
        int textIndex = 0;
        int score = 0;
        int streak = 0;

        foreach (char c in query)
        {
            int found = textIndex;
            while (found < text.Length && char.ToLowerInvariant(text[found]) != char.ToLowerInvariant(c))
            {
                found++;
            }

            if (found >= text.Length)
            {
                return 0;
            }

            streak = found == textIndex ? streak + 1 : 0;
            score += 10 + (streak * 5) - Math.Min(5, found - textIndex);
            textIndex = found + 1;
        }

        return score;
    }

    private void OnSearchKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Escape)
        {
            e.Handled = true;
            Close();
        }
        else if (e.KeyCode == Keys.Enter)
        {
            e.Handled = true;
            ExecuteSelected();
        }
        else if (e.KeyCode == Keys.Down)
        {
            e.Handled = true;
            MoveSelection(1);
        }
        else if (e.KeyCode == Keys.Up)
        {
            e.Handled = true;
            MoveSelection(-1);
        }
    }

    private void MoveSelection(int delta)
    {
        if (_list.Items.Count == 0)
        {
            return;
        }

        int next = _list.SelectedIndex + delta;

        if (next < 0)
        {
            next = _list.Items.Count - 1;
        }
        else if (next >= _list.Items.Count)
        {
            next = 0;
        }

        _list.SelectedIndex = next;
    }

    private void ExecuteSelected()
    {
        if (_list.SelectedItem is not PaletteCommand command)
        {
            return;
        }

        _closedBySelection = true;
        _selectedCommand = command;
        DialogResult = DialogResult.OK;
        Close();
    }

    private void OnDrawItem(object? sender, DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= _list.Items.Count)
        {
            return;
        }

        PaletteCommand command = (PaletteCommand)_list.Items[e.Index];
        ThemePalette palette = ThemeManager.Current;
        bool selected = (e.State & DrawItemState.Selected) == DrawItemState.Selected;

        using SolidBrush background = new(selected ? palette.AccentSoft : palette.Surface);
        e.Graphics.FillRectangle(background, e.Bounds);

        using SolidBrush text = new(selected ? palette.Accent : palette.Text);
        TextRenderer.DrawText(
            e.Graphics,
            command.Title,
            _list.Font,
            new Rectangle(e.Bounds.Left + 10, e.Bounds.Top, Math.Max(20, e.Bounds.Width - 200), e.Bounds.Height),
            text.Color,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);

        using SolidBrush muted = new(palette.TextMuted);
        TextRenderer.DrawText(
            e.Graphics,
            command.Category,
            _list.Font,
            new Rectangle(e.Bounds.Left + 250, e.Bounds.Top, 180, e.Bounds.Height),
            muted.Color,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);

        if (command.Shortcut.Length > 0)
        {
            TextRenderer.DrawText(
                e.Graphics,
                command.Shortcut,
                _list.Font,
                new Rectangle(e.Bounds.Right - 120, e.Bounds.Top, 110, e.Bounds.Height),
                muted.Color,
                TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);

        ThemePalette palette = ThemeManager.Current;
        GraphicsUtil.SetQuality(e.Graphics);
        GraphicsUtil.DrawRounded(e.Graphics, new Rectangle(0, 0, Width - 1, Height - 1), 8, palette.BorderStrong, 1.2f);
    }
    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!_closedBySelection)
        {
            _closedBySelection = true;
        }

        base.OnFormClosing(e);
    }
}
