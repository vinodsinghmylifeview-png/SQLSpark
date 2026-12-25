using System.Drawing;
using System.Windows.Forms;
using MySqlQueryBrowser.App;

namespace MySqlQueryBrowser.Controls;

public sealed class CompletionItem
{
    public CompletionItem(string text, string? description = null, string? insertText = null)
    {
        Text = text;
        Description = description ?? string.Empty;
        InsertText = insertText ?? text;
    }

    public string Text { get; }

    public string Description { get; }

    public string InsertText { get; }

    public override string ToString() => Description.Length > 0 ? $"{Text}    {Description}" : Text;
}

/// <summary>
/// A themed completion popup shown as a tool strip drop-down. Keyboard input stays
/// with the editor; the editor drives selection and acceptance.
/// </summary>
public sealed class AutocompletePopup : ToolStripDropDown
{
    private readonly ListBox _list;
    private readonly ToolStripControlHost _host;

    public AutocompletePopup()
    {
        AutoClose = false;
        Padding = new Padding(4);
        MinimumSize = new Size(220, 120);

        _list = new ListBox
        {
            BorderStyle = BorderStyle.None,
            IntegralHeight = false,
            DrawMode = DrawMode.OwnerDrawFixed,
            ItemHeight = 20,
            Font = Theme.UiFont(9f),
            BackColor = ThemeManager.Current.Surface,
            ForeColor = ThemeManager.Current.Text
        };

        _list.DrawItem += OnDrawItem;

        _host = new ToolStripControlHost(_list)
        {
            AutoSize = false,
            Size = new Size(300, 180),
            Margin = Padding.Empty
        };

        Items.Add(_host);
        ApplyTheme(ThemeManager.Current);
    }

    public int SelectedIndex
    {
        get => _list.SelectedIndex;
        set
        {
            if (_list.Items.Count == 0)
            {
                return;
            }

            _list.SelectedIndex = Math.Clamp(value, 0, _list.Items.Count - 1);
            _list.TopIndex = Math.Max(0, _list.SelectedIndex - 5);
        }
    }

    public int ItemCount => _list.Items.Count;

    public void SetItems(IReadOnlyList<CompletionItem> items)
    {
        _list.BeginUpdate();
        try
        {
            _list.Items.Clear();

            foreach (CompletionItem item in items)
            {
                _list.Items.Add(item);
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

        int desiredHeight = Math.Min(220, Math.Max(60, _list.Items.Count * 20 + 8));
        _host.Size = new Size(_host.Size.Width, desiredHeight);
    }

    public CompletionItem? CurrentItem => _list.SelectedItem as CompletionItem;

    public void MoveSelection(int delta)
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

        SelectedIndex = next;
    }

    public void ApplyTheme(ThemePalette palette)
    {
        _list.BackColor = palette.Surface;
        _list.ForeColor = palette.Text;
        BackColor = palette.Surface;
        Renderer = new ToolStripProfessionalRenderer(new ThemedColorTable(palette)) { RoundedEdges = false };
        RenderMode = ToolStripRenderMode.Professional;
    }

    private void OnDrawItem(object? sender, DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= _list.Items.Count)
        {
            return;
        }

        CompletionItem item = (CompletionItem)_list.Items[e.Index];
        ThemePalette palette = ThemeManager.Current;
        bool selected = (e.State & DrawItemState.Selected) == DrawItemState.Selected;

        using SolidBrush background = new(selected ? palette.AccentSoft : palette.Surface);
        e.Graphics.FillRectangle(background, e.Bounds);

        using SolidBrush textBrush = new(selected ? palette.Accent : palette.Text);
        TextRenderer.DrawText(
            e.Graphics,
            item.Text,
            _list.Font,
            new Rectangle(e.Bounds.Left + 4, e.Bounds.Top, 150, e.Bounds.Height),
            textBrush.Color,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);

        if (item.Description.Length > 0)
        {
            using SolidBrush muted = new(palette.TextMuted);
            TextRenderer.DrawText(
                e.Graphics,
                item.Description,
                _list.Font,
                new Rectangle(e.Bounds.Left + 158, e.Bounds.Top, Math.Max(10, e.Bounds.Width - 164), e.Bounds.Height),
                muted.Color,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
        }
    }
}
