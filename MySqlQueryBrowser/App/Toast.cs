using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace MySqlQueryBrowser.App;

public enum ToastSeverity
{
    Info,
    Success,
    Warning,
    Error
}

public sealed class ToastService
{
    private readonly List<ToastPanel> _active = new();

    public void Show(Form owner, string message, ToastSeverity severity = ToastSeverity.Info, int durationMs = 3200)
    {
        if (owner.IsDisposed)
        {
            return;
        }

        var panel = new ToastPanel(message, severity);
        owner.Controls.Add(panel);
        panel.BringToFront();
        _active.Add(panel);

        PositionAll(owner);

        panel.Dismissed += (_, _) =>
        {
            _active.Remove(panel);
            panel.Dispose();
            PositionAll(owner);
        };

        panel.ShowFor(durationMs);
    }

    private void PositionAll(Form owner)
    {
        const int gap = 8;
        int y = owner.ClientSize.Height - 40;

        for (int i = _active.Count - 1; i >= 0; i--)
        {
            ToastPanel panel = _active[i];
            if (panel.IsDisposed)
            {
                continue;
            }

            y -= panel.Height + gap;
            panel.Location = new Point(owner.ClientSize.Width - panel.Width - 16, y);
            panel.BringToFront();
        }
    }
}

public sealed class ToastPanel : Panel
{
    private readonly Label _messageLabel;
    private readonly Label _iconLabel;
    private readonly System.Windows.Forms.Timer _timer;
    private int _remainingMs;
    private bool _dismissed;

    public event EventHandler? Dismissed;

    public ToastPanel(string message, ToastSeverity severity)
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw,
            true);

        AutoSize = false;
        Size = new Size(340, 56);
        Padding = new Padding(12, 8, 12, 8);

        _iconLabel = new Label
        {
            AutoSize = false,
            Dock = DockStyle.Left,
            Width = 26,
            TextAlign = ContentAlignment.MiddleCenter,
            Font = Theme.UiFont(12f),
            BackColor = Color.Transparent
        };

        _messageLabel = new Label
        {
            AutoSize = false,
            Dock = DockStyle.Fill,
            Text = message,
            Font = Theme.UiFont(9f),
            BackColor = Color.Transparent,
            TextAlign = ContentAlignment.MiddleLeft
        };

        Controls.Add(_messageLabel);
        Controls.Add(_iconLabel);

        _timer = new System.Windows.Forms.Timer { Interval = 100 };
        _timer.Tick += (_, _) =>
        {
            _remainingMs -= _timer.Interval;
            if (_remainingMs <= 0)
            {
                Dismiss();
            }
        };

        ApplySeverity(severity);
    }

    public void ApplySeverity(ToastSeverity severity)
    {
        ThemePalette palette = ThemeManager.Current;

        (char glyph, Color color) = severity switch
        {
            ToastSeverity.Success => (Glyphs.Success, palette.Success),
            ToastSeverity.Warning => (Glyphs.Warning, palette.Warning),
            ToastSeverity.Error => (Glyphs.Error, palette.Danger),
            _ => (Glyphs.Info, palette.Accent)
        };

        _iconLabel.Text = glyph.ToString();
        _iconLabel.ForeColor = color;
        _messageLabel.ForeColor = palette.Text;
        BackColor = palette.SurfaceAlt;
    }

    public void ShowFor(int durationMs)
    {
        _remainingMs = durationMs;
        Visible = true;
        _timer.Start();
    }

    public void Dismiss()
    {
        if (_dismissed)
        {
            return;
        }

        _dismissed = true;
        _timer.Stop();
        Dismissed?.Invoke(this, EventArgs.Empty);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);

        ThemePalette palette = ThemeManager.Current;
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;

        using var path = new GraphicsPath();
        int diameter = Theme.Radius * 2;
        path.AddArc(0, 0, diameter, diameter, 90, 90);
        path.AddArc(Width - diameter, 0, diameter, diameter, 270, 90);
        path.AddArc(Width - diameter, Height - diameter, diameter, diameter, 90, 90);
        path.AddArc(0, Height - diameter, diameter, diameter, 180, 90);
        path.CloseFigure();

        using var fill = new SolidBrush(palette.SurfaceAlt);
        e.Graphics.FillPath(fill, path);

        using var border = new Pen(palette.BorderStrong);
        e.Graphics.DrawPath(border, path);
    }
}
