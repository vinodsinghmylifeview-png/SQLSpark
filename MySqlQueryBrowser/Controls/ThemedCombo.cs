using System.Drawing;
using System.Windows.Forms;
using MySqlQueryBrowser.App;

namespace MySqlQueryBrowser.Controls;

/// <summary>
/// A themed drop-down. The native ComboBox paints its closed state with the system
/// colour, which cannot be themed for dark mode, so the value is rendered by a
/// borderless text box instead.
/// </summary>
public sealed class ThemedCombo : Panel, IThemedControl
{
    private const int EM_SETCUEBANNER = 0x1501;

    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, string lParam);

    private readonly ContextMenuStrip _menu;
    private readonly ToolStripControlHost _host;
    private readonly ListBox _list;
    private readonly TextBox _display;
    private readonly List<object> _items = new();
    private object? _selectedItem;
    private bool _focused;
    private bool _suppressEvents;

    public ThemedCombo()
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.UserPaint |
            ControlStyles.ResizeRedraw |
            ControlStyles.Selectable,
            true);

        BackColor = Color.Transparent;
        Padding = new Padding(10, 4, 26, 4);
        Height = 30;
        TabStop = true;
        Cursor = Cursors.Arrow;

        _display = new TextBox
        {
            BorderStyle = BorderStyle.None,
            Dock = DockStyle.Fill,
            ReadOnly = true,
            Font = Theme.UiFont(9f),
            BackColor = ThemeManager.Current.Surface,
            ForeColor = ThemeManager.Current.Text
        };

        _display.MouseDown += OnDisplayMouseDown;
        _display.TextChanged += OnDisplayTextChanged;
        _display.KeyDown += OnDisplayKeyDown;

        _list = new ListBox
        {
            BorderStyle = BorderStyle.None,
            IntegralHeight = false,
            DrawMode = DrawMode.OwnerDrawFixed,
            ItemHeight = 22,
            Font = Theme.UiFont(9f)
        };

        _list.DrawItem += OnDrawItem;
        _list.MouseDown += OnListMouseDown;

        _menu = new ContextMenuStrip
        {
            AutoClose = true,
            Padding = new Padding(4)
        };

        _host = new ToolStripControlHost(_list)
        {
            AutoSize = false,
            Size = new Size(200, 200),
            Margin = Padding.Empty
        };

        _menu.Items.Add(_host);

        _list.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                AcceptSelection();
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.Escape)
            {
                ClosePopup();
                e.Handled = true;
            }
        };

        Controls.Add(_display);

        ApplyTheme(ThemeManager.Current);
    }

    public event EventHandler? SelectedIndexChanged;

    public new event EventHandler? TextChanged;

    public event EventHandler? EnterPressed;

    /// <summary>When true the user can type a value as well as pick one from the list.</summary>
    public bool IsEditable
    {
        get => !_display.ReadOnly;
        set
        {
            _display.ReadOnly = !value;
            _display.TabStop = value;
        }
    }

    public List<object> Items => _items;

    public string DisplayMember { get; set; } = string.Empty;

    public int SelectedIndex
    {
        get => _selectedItem is null ? -1 : _items.IndexOf(_selectedItem);
        set
        {
            object? item = value >= 0 && value < _items.Count ? _items[value] : null;
            SetSelectedItem(item, raiseEvent: true);
        }
    }

    public object? SelectedItem
    {
        get => _selectedItem;
        set => SetSelectedItem(value, raiseEvent: true);
    }

    public new string Text
    {
        get => _display.Text;
        set
        {
            if (_display.Text == value)
            {
                return;
            }

            _display.Text = value ?? string.Empty;
        }
    }

    public string PlaceholderText
    {
        get => _placeholder;
        set
        {
            _placeholder = value ?? string.Empty;
            SendMessage(_display.Handle, EM_SETCUEBANNER, IntPtr.Zero, _placeholder);
        }
    }

    private string _placeholder = string.Empty;

    public void SetItems(IEnumerable<object> items)
    {
        _items.Clear();
        _items.AddRange(items);
    }

    public void ClearItems()
    {
        _items.Clear();
        _selectedItem = null;
        SetDisplayText(string.Empty);
    }

    public void ApplyTheme(ThemePalette palette)
    {
        _display.BackColor = palette.Surface;
        _display.ForeColor = palette.Text;
        _list.BackColor = palette.Surface;
        _list.ForeColor = palette.Text;
        _menu.BackColor = palette.Surface;
        _menu.Renderer = new ToolStripProfessionalRenderer(new ThemedColorTable(palette)) { RoundedEdges = false };
        _menu.RenderMode = ToolStripRenderMode.Professional;
        Invalidate();
    }

    private void SetSelectedItem(object? item, bool raiseEvent)
    {
        _suppressEvents = true;

        try
        {
            _selectedItem = item;
            SetDisplayText(item is null ? string.Empty : GetItemText(item));
        }
        finally
        {
            _suppressEvents = false;
        }

        if (raiseEvent)
        {
            RaiseSelectedIndexChanged();
        }
    }

    private void SetDisplayText(string text)
    {
        if (_display.Text != text)
        {
            _display.Text = text;
        }
    }

    private void OnDisplayMouseDown(object? sender, MouseEventArgs e)
    {
        if (!IsEditable)
        {
            TogglePopup();
        }
    }

    private void OnDisplayKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Enter)
        {
            EnterPressed?.Invoke(this, EventArgs.Empty);
            e.Handled = true;
            e.SuppressKeyPress = true;
        }
    }

    private void OnDisplayTextChanged(object? sender, EventArgs e)    {
        if (_suppressEvents)
        {
            return;
        }

        TextChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Opens the drop-down list programmatically.</summary>
    public void OpenPopup() => TogglePopup();

    private void TogglePopup()
    {
        if (_menu.Visible)
        {
            ClosePopup();
            return;
        }

        if (_items.Count == 0)
        {
            return;
        }

        _list.BeginUpdate();
        try
        {
            _list.Items.Clear();
            foreach (object item in _items)
            {
                _list.Items.Add(item);
            }

            int selected = _selectedItem is null ? -1 : _list.Items.IndexOf(_selectedItem);
            _list.SelectedIndex = selected >= 0 ? selected : 0;
        }
        finally
        {
            _list.EndUpdate();
        }

        int width = Math.Max(Width, 180);
        int height = Math.Min(300, Math.Max(60, (_list.Items.Count * 22) + 10));

        _host.Size = new Size(width, height);
        _menu.Show(this, new Point(0, Height));

        // The drop-down is shown without activation, so give the list the focus
        // explicitly - otherwise the keyboard cannot reach it.
        _list.Focus();
    }

    private void ClosePopup()
    {
        if (_menu.Visible)
        {
            _menu.Close();
        }
    }

    private void OnListMouseDown(object? sender, MouseEventArgs e)
    {
        int index = _list.IndexFromPoint(e.Location);

        if (index >= 0)
        {
            _list.SelectedIndex = index;
            AcceptSelection();
        }
    }

    private void AcceptSelection()
    {
        object? selected = _list.SelectedItem;

        ClosePopup();
        SetSelectedItem(selected, raiseEvent: true);
    }

    private void RaiseSelectedIndexChanged()
    {
        if (!_suppressEvents)
        {
            SelectedIndexChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private string GetItemText(object item)
    {
        if (DisplayMember.Length > 0)
        {
            object? value = item.GetType().GetProperty(DisplayMember)?.GetValue(item);

            if (value is not null)
            {
                return value.ToString() ?? string.Empty;
            }
        }

        return item.ToString() ?? string.Empty;
    }

    private void OnDrawItem(object? sender, DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= _list.Items.Count)
        {
            return;
        }

        ThemePalette palette = ThemeManager.Current;
        bool selected = (e.State & DrawItemState.Selected) == DrawItemState.Selected;

        using SolidBrush background = new(selected ? palette.AccentSoft : palette.Surface);
        e.Graphics.FillRectangle(background, e.Bounds);

        using SolidBrush textBrush = new(selected ? palette.Accent : palette.Text);
        TextRenderer.DrawText(
            e.Graphics,
            GetItemText(_list.Items[e.Index]),
            _list.Font,
            e.Bounds,
            textBrush.Color,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);

        if (e.Button == MouseButtons.Left)
        {
            Focus();
            TogglePopup();
        }
    }

    protected override void OnGotFocus(EventArgs e)
    {
        _focused = true;
        Invalidate();
        base.OnGotFocus(e);
    }

    protected override void OnLostFocus(EventArgs e)
    {
        _focused = false;
        Invalidate();
        base.OnLostFocus(e);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode is Keys.Down or Keys.Enter or Keys.Space)
        {
            TogglePopup();
            e.Handled = true;
        }

        base.OnKeyDown(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);

        ThemePalette palette = ThemeManager.Current;
        GraphicsUtil.SetQuality(e.Graphics);

        Rectangle bounds = new(0, 0, Width - 1, Height - 1);
        Color fill = Enabled ? palette.Surface : palette.SurfaceSunken;
        Color border = _focused || _menu.Visible ? palette.Accent : palette.Border;

        GraphicsUtil.FillRounded(e.Graphics, bounds, Theme.Radius, fill);
        GraphicsUtil.DrawRounded(e.Graphics, bounds, Theme.Radius, border, _focused ? 1.5f : 1f);

        using SolidBrush arrow = new(palette.TextMuted);
        e.Graphics.FillPolygon(arrow, new[]
        {
            new Point(Width - 17, Height / 2 - 2),
            new Point(Width - 11, Height / 2 - 2),
            new Point(Width - 14, Height / 2 + 3)
        });
    }
}
