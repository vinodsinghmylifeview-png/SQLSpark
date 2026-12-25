using System.Drawing;
using System.Windows.Forms;
using MySqlQueryBrowser.App;

namespace MySqlQueryBrowser.Controls;

public enum ButtonVariant
{
    Primary,
    Secondary,
    Ghost,
    Danger,
    Success,
    Ai
}

public sealed class ThemedButton : Control
{
    private bool _hovered;
    private bool _pressed;
    private float _hoverAmount;
    private float _pressAmount;
    private readonly System.Windows.Forms.Timer _animTimer;

    public ThemedButton()
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.UserPaint |
            ControlStyles.ResizeRedraw |
            ControlStyles.SupportsTransparentBackColor,
            true);

        Size = new Size(96, 30);
        Cursor = Cursors.Hand;
        TabStop = true;
        BackColor = Color.Transparent;
        Font = Theme.UiFont(9f);

        _animTimer = new System.Windows.Forms.Timer { Interval = 16 };
        _animTimer.Tick += OnAnimationTick;
    }

    private void OnAnimationTick(object? sender, EventArgs e)
    {
        float targetHover = _hovered ? 1f : 0f;
        float targetPress = _pressed ? 1f : 0f;

        _hoverAmount += (targetHover - _hoverAmount) * 0.28f;
        _pressAmount += (targetPress - _pressAmount) * 0.4f;

        bool settled = Math.Abs(targetHover - _hoverAmount) < 0.02f &&
                       Math.Abs(targetPress - _pressAmount) < 0.02f;

        if (settled)
        {
            _hoverAmount = targetHover;
            _pressAmount = targetPress;
            _animTimer.Stop();
        }

        Invalidate();
    }

    private void StartAnimation()
    {
        if (!_animTimer.Enabled)
        {
            _animTimer.Start();
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _animTimer.Stop();
            _animTimer.Dispose();
        }

        base.Dispose(disposing);
    }

    public char Glyph { get; set; }

    public ButtonVariant Variant { get; set; } = ButtonVariant.Secondary;

    /// <summary>Draws the button as switched on, which is used by the toggle buttons.</summary>
    public bool IsChecked { get; set; }

    public bool ShowLabel { get; set; } = true;

    public bool ShowGlyph { get; set; } = true;

    public int CornerRadius { get; set; } = Theme.Radius;

    public string? Hint { get; set; }

    protected override void OnMouseEnter(EventArgs e)
    {
        _hovered = true;
        StartAnimation();
        base.OnMouseEnter(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        _hovered = false;
        _pressed = false;
        StartAnimation();
        base.OnMouseLeave(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left)
        {
            _pressed = true;
            StartAnimation();
        }

        base.OnMouseDown(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        _pressed = false;
        StartAnimation();
        base.OnMouseUp(e);
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        Invalidate();
        base.OnEnabledChanged(e);
    }

    protected override bool IsInputKey(Keys keyData) => keyData == Keys.Space || keyData == Keys.Enter || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode is Keys.Space or Keys.Enter)
        {
            e.Handled = true;
            OnClick(EventArgs.Empty);
        }

        base.OnKeyDown(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);

        Graphics graphics = e.Graphics;
        GraphicsUtil.SetQuality(graphics);

        ThemePalette palette = ThemeManager.Current;
        Rectangle bounds = new(0, 0, Width - 1, Height - 1);

        Color fill = Color.Transparent;
        Color? gradientEnd = null;
        Color text;
        Color? border = null;

        bool enabled = Enabled;

        switch (Variant)
        {
            case ButtonVariant.Primary:
                if (!enabled)
                {
                    fill = palette.SurfaceSunken;
                    text = palette.TextMuted;
                }
                else
                {
                    Color start = GraphicsUtil.Mix(palette.Accent, palette.AccentHover, _hoverAmount);
                    start = GraphicsUtil.Mix(start, palette.AccentPressed, _pressAmount);
                    Color end = GraphicsUtil.Mix(palette.AccentSecondary, Color.White, _hoverAmount * 0.14);
                    end = GraphicsUtil.Mix(end, palette.AccentPressed, _pressAmount * 0.45);
                    fill = start;
                    gradientEnd = end;
                    text = palette.TextInverse;
                }
                break;

            case ButtonVariant.Success:
                if (!enabled)
                {
                    fill = palette.SurfaceSunken;
                    text = palette.TextMuted;
                }
                else
                {
                    Color baseCol = GraphicsUtil.Mix(palette.Success, Color.White, _hoverAmount * 0.16);
                    fill = GraphicsUtil.Mix(baseCol, Color.Black, _pressAmount * 0.22);
                    gradientEnd = GraphicsUtil.Mix(fill, palette.AccentSecondary, 0.25);
                    text = Color.White;
                }
                break;

            case ButtonVariant.Danger:
                if (!enabled)
                {
                    fill = palette.SurfaceSunken;
                    text = palette.TextMuted;
                }
                else
                {
                    Color baseCol = GraphicsUtil.Mix(palette.Danger, Color.White, _hoverAmount * 0.16);
                    fill = GraphicsUtil.Mix(baseCol, Color.Black, _pressAmount * 0.22);
                    gradientEnd = GraphicsUtil.Mix(fill, Color.FromArgb(249, 115, 22), 0.18);
                    text = Color.White;
                }
                break;

            case ButtonVariant.Ai:
                if (!enabled)
                {
                    fill = palette.SurfaceSunken;
                    text = palette.TextMuted;
                }
                else
                {
                    Color aiStart = Color.FromArgb(124, 58, 237);  // vivid violet
                    Color aiEnd = Color.FromArgb(236, 72, 153);    // vibrant magenta-pink
                    Color start = GraphicsUtil.Mix(aiStart, Color.FromArgb(147, 51, 234), _hoverAmount * 0.6);
                    start = GraphicsUtil.Mix(start, Color.FromArgb(76, 29, 149), _pressAmount * 0.45);
                    Color end = GraphicsUtil.Mix(aiEnd, Color.FromArgb(251, 113, 133), _hoverAmount * 0.4);
                    end = GraphicsUtil.Mix(end, Color.FromArgb(157, 23, 77), _pressAmount * 0.45);
                    fill = start;
                    gradientEnd = end;
                    text = Color.White;
                    border = GraphicsUtil.Alpha(Color.White, 75 + (int)(_hoverAmount * 115));
                }
                break;

            case ButtonVariant.Ghost:
                fill = _hoverAmount > 0.01f || _pressAmount > 0.01f
                    ? GraphicsUtil.Alpha(
                        GraphicsUtil.Mix(palette.AccentSoft, palette.SurfaceSunken, _pressAmount),
                        (int)Math.Clamp((_hoverAmount * 0.85f + _pressAmount * 0.15f) * 255, 0, 255))
                    : Color.Transparent;
                text = enabled ? GraphicsUtil.Mix(palette.Text, palette.Accent, _hoverAmount * 0.6) : palette.TextMuted;
                break;

            default:
                fill = GraphicsUtil.Mix(palette.Surface, palette.AccentSoft, _hoverAmount * 0.65);
                fill = GraphicsUtil.Mix(fill, palette.SurfaceSunken, _pressAmount * 0.6);
                text = enabled ? GraphicsUtil.Mix(palette.Text, palette.Accent, _hoverAmount * 0.45) : palette.TextMuted;
                border = GraphicsUtil.Mix(palette.BorderStrong, palette.Accent, _hoverAmount * 0.7);
                break;
        }

        if (IsChecked)
        {
            fill = GraphicsUtil.Mix(palette.AccentSoft, palette.AccentPressed, _pressAmount * 0.25);
            gradientEnd = null;
            text = enabled ? palette.Accent : palette.TextMuted;
            border = palette.Accent;
        }

        if (gradientEnd.HasValue)
        {
            GraphicsUtil.FillRoundedGradient(graphics, bounds, CornerRadius, fill, gradientEnd.Value);
        }
        else if (fill != Color.Transparent)
        {
            GraphicsUtil.FillRounded(graphics, bounds, CornerRadius, fill);
        }

        if (border.HasValue)
        {
            GraphicsUtil.DrawRounded(graphics, bounds, CornerRadius, border.Value);
        }

        bool hasGlyph = ShowGlyph && Glyph != '\0';
        bool hasText = ShowLabel && !string.IsNullOrEmpty(Text);

        Font glyphFont = Theme.UiFont(10f);
        Font textFont = Font;

        try
        {
            if (hasGlyph && hasText)
            {
                Size glyphSize = TextRenderer.MeasureText(graphics, Glyph.ToString(), glyphFont);
                Size textSize = TextRenderer.MeasureText(graphics, Text, textFont);

                int gap = 6;
                int totalWidth = glyphSize.Width + gap + textSize.Width;
                int startX = Math.Max(0, (Width - totalWidth) / 2);
                int centerY = (Height - Math.Max(glyphSize.Height, textSize.Height)) / 2;

                TextRenderer.DrawText(
                    graphics,
                    Glyph.ToString(),
                    glyphFont,
                    new Rectangle(startX, centerY, glyphSize.Width, glyphSize.Height),
                    text,
                    TextFormatFlags.NoPadding | TextFormatFlags.VerticalCenter);

                TextRenderer.DrawText(
                    graphics,
                    Text,
                    textFont,
                    new Rectangle(startX + glyphSize.Width + gap, centerY, textSize.Width, textSize.Height),
                    text,
                    TextFormatFlags.NoPadding | TextFormatFlags.VerticalCenter);
            }
            else if (hasGlyph)
            {
                TextRenderer.DrawText(
                    graphics,
                    Glyph.ToString(),
                    glyphFont,
                    new Rectangle(0, 0, Width, Height),
                    text,
                    TextFormatFlags.NoPadding | TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter);
            }
            else
            {
                TextRenderer.DrawText(
                    graphics,
                    Text,
                    textFont,
                    new Rectangle(0, 0, Width, Height),
                    text,
                    TextFormatFlags.NoPadding | TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter);
            }
        }
        finally
        {
            glyphFont.Dispose();
        }
    }
}
