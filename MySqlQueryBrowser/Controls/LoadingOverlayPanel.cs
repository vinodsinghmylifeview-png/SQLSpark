using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using MySqlQueryBrowser.App;

namespace MySqlQueryBrowser.Controls;

public sealed class LoadingOverlayPanel : Panel
{
    private readonly System.Windows.Forms.Timer _animationTimer;
    private readonly Label _statusLabel;
    private int _angle;
    private string _statusText = "Working...";

    public LoadingOverlayPanel()
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.UserPaint |
            ControlStyles.ResizeRedraw,
            true);

        Visible = false;
        BackColor = Color.Transparent;
        Size = new Size(240, 128);

        _statusLabel = new Label
        {
            Dock = DockStyle.Bottom,
            Height = 40,
            TextAlign = ContentAlignment.TopCenter,
            Font = FontCache.Ui(9.5f),
            BackColor = Color.Transparent
        };
        Controls.Add(_statusLabel);

        _animationTimer = new System.Windows.Forms.Timer { Interval = 25 };
        _animationTimer.Tick += (_, _) =>
        {
            _angle = (_angle + 12) % 360;
            Invalidate();
        };

        ApplyTheme(ThemeManager.Current);
    }

    public string StatusText
    {
        get => _statusText;
        set
        {
            _statusText = value;
            _statusLabel.Text = value;
            Invalidate();
        }
    }

    public void ApplyTheme(ThemePalette palette)
    {
        _statusLabel.ForeColor = palette.Text;
        _statusLabel.BackColor = Color.Transparent;
        Invalidate();
    }

    public void ShowLoader(string message = "Loading...")
    {
        _statusText = message;
        _statusLabel.Text = message;
        Size = new Size(240, 128);

        if (Parent is not null)
        {
            Location = new Point(
                Math.Max(0, (Parent.ClientSize.Width - Width) / 2),
                Math.Max(0, (Parent.ClientSize.Height - Height) / 2));
        }

        BringToFront();
        Visible = true;
        _animationTimer.Start();
    }

    public void HideLoader()
    {
        _animationTimer.Stop();
        Visible = false;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);

        ThemePalette palette = ThemeManager.Current;
        Graphics graphics = e.Graphics;
        GraphicsUtil.SetQuality(graphics);

        using GraphicsPath path = GraphicsUtil.RoundedRectangle(new Rectangle(0, 0, Width - 1, Height - 1), 10);
        using SolidBrush fill = new(palette.Surface);
        graphics.FillPath(fill, path);
        using Pen border = new(palette.BorderStrong, 1.2f);
        graphics.DrawPath(border, path);

        int spinnerSize = 40;
        int centerX = (Width - spinnerSize) / 2;
        int centerY = 22;
        Rectangle rect = new(centerX, centerY, spinnerSize, spinnerSize);

        using Pen track = new(palette.Border, 4f);
        graphics.DrawEllipse(track, rect);

        using Pen arc = new(palette.Accent, 4f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        graphics.DrawArc(arc, rect, _angle, 250);
    }
}
