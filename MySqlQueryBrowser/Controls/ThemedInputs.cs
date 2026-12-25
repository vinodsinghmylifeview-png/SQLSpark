using System.ComponentModel;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using MySqlQueryBrowser.App;

namespace MySqlQueryBrowser.Controls;

public sealed class ThemedInput : Panel, IThemedControl
{
    private const int EM_SETCUEBANNER = 0x1501;

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, string lParam);

    private readonly TextBox _inner;
    private bool _focused;

    public ThemedInput()
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.UserPaint |
            ControlStyles.ResizeRedraw,
            true);

        BackColor = Color.Transparent;
        Padding = new Padding(10, 4, 10, 4);
        Height = 30;

        _inner = new TextBox
        {
            BorderStyle = BorderStyle.None,
            Dock = DockStyle.Fill,
            Font = Theme.UiFont(9f),
            Margin = new Padding(0)
        };

        _inner.GotFocus += (_, _) =>
        {
            _focused = true;
            Invalidate();
        };

        _inner.LostFocus += (_, _) =>
        {
            _focused = false;
            Invalidate();
        };

        _inner.TextChanged += (_, _) => TextChanged?.Invoke(this, EventArgs.Empty);

        Controls.Add(_inner);
        ApplyTheme(ThemeManager.Current);
    }

    public new event EventHandler? TextChanged;

    public TextBox Inner => _inner;

    private string _placeholder = string.Empty;

    public string PlaceholderText
    {
        get => _placeholder;
        set
        {
            _placeholder = value ?? string.Empty;
            SendMessage(_inner.Handle, EM_SETCUEBANNER, IntPtr.Zero, _placeholder);
        }
    }

    public string Value
    {
        get => _inner.Text;
        set => _inner.Text = value;
    }

    public bool UseSystemPasswordChar
    {
        get => _inner.UseSystemPasswordChar;
        set => _inner.UseSystemPasswordChar = value;
    }

    public void ApplyTheme(ThemePalette palette)
    {
        _inner.BackColor = palette.Surface;
        _inner.ForeColor = palette.Text;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);

        ThemePalette palette = ThemeManager.Current;
        GraphicsUtil.SetQuality(e.Graphics);

        Rectangle bounds = new(0, 0, Width - 1, Height - 1);
        Color fill = Enabled ? palette.Surface : palette.SurfaceSunken;
        Color border = _focused ? palette.Accent : palette.Border;

        GraphicsUtil.FillRounded(e.Graphics, bounds, Theme.Radius, fill);
        GraphicsUtil.DrawRounded(e.Graphics, bounds, Theme.Radius, border, _focused ? 1.5f : 1f);
    }
}
