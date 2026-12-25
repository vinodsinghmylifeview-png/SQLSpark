using System.Drawing;
using System.Windows.Forms;
using MySqlQueryBrowser.App;

namespace MySqlQueryBrowser.Controls;

public sealed class TabStripEventArgs : EventArgs
{
    public TabStripEventArgs(int index)
    {
        Index = index;
    }

    public int Index { get; }
}

/// <summary>
/// A fully custom themed tab strip with horizontal scrolling. The native WinForms
/// TabControl paints its strip with the system "Control" colour, which cannot be
/// themed for dark mode, and it cannot cope with hundreds of tabs.
/// </summary>
public sealed class ModernTabStrip : Control
{
    private sealed class TabHeader
    {
        public string Title = string.Empty;

        public string? Badge;

        public bool IsDirty;
    }

    private const int TabWidth = 150;
    private const int ScrollButtonWidth = 18;

    private readonly List<TabHeader> _tabs = new();
    private int _selectedIndex = -1;
    private int _hoverIndex = -1;
    private int _hoverCloseIndex = -1;
    private int _scrollOffset;
    private float _indicatorX;
    private bool _indicatorInitialized;
    private readonly System.Windows.Forms.Timer _slideTimer;

    public ModernTabStrip()
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.UserPaint |
            ControlStyles.ResizeRedraw |
            ControlStyles.Selectable,
            true);

        Height = 34;
        Font = Theme.UiFont(9f);
        BackColor = ThemeManager.Current.SurfaceAlt;

        _slideTimer = new System.Windows.Forms.Timer { Interval = 16 };
        _slideTimer.Tick += OnSlideTick;
    }

    private void OnSlideTick(object? sender, EventArgs e)
    {
        if (_selectedIndex < 0)
        {
            _slideTimer.Stop();
            return;
        }

        float target = _selectedIndex * TabWidth;
        _indicatorX += (target - _indicatorX) * 0.30f;

        if (Math.Abs(target - _indicatorX) < 0.8f)
        {
            _indicatorX = target;
            _slideTimer.Stop();
        }

        Invalidate();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _slideTimer.Stop();
            _slideTimer.Dispose();
        }

        base.Dispose(disposing);
    }

    public event EventHandler? SelectedIndexChanged;

    public event EventHandler<TabStripEventArgs>? TabCloseRequested;

    /// <summary>Current horizontal scroll offset, in pixels.</summary>
    public int ScrollOffset => _scrollOffset;

    public void ApplyTheme(ThemePalette palette)
    {
        BackColor = palette.SurfaceAlt;
        Invalidate();
    }

    public int SelectedIndex
    {
        get => _selectedIndex;
        set
        {
            int clamped = _tabs.Count == 0 ? -1 : Math.Clamp(value, 0, _tabs.Count - 1);

            if (clamped == _selectedIndex)
            {
                return;
            }

            _selectedIndex = clamped;
            if (!_indicatorInitialized && clamped >= 0)
            {
                _indicatorX = clamped * TabWidth;
                _indicatorInitialized = true;
            }
            else if (clamped >= 0 && !_slideTimer.Enabled)
            {
                _slideTimer.Start();
            }

            EnsureVisible(clamped);
            Invalidate();
            SelectedIndexChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public int Count => _tabs.Count;

    public int TotalWidth => _tabs.Count * TabWidth;

    public bool Overflows => TotalWidth > Width;

    public int AddTab(string title)
    {
        _tabs.Add(new TabHeader { Title = title });
        Invalidate();
        return _tabs.Count - 1;
    }

    public void RemoveAt(int index)
    {
        if (index < 0 || index >= _tabs.Count)
        {
            return;
        }

        _tabs.RemoveAt(index);

        if (_selectedIndex >= _tabs.Count)
        {
            _selectedIndex = _tabs.Count - 1;
        }
        else if (_selectedIndex > index)
        {
            _selectedIndex--;
        }

        ClampScroll();
        Invalidate();
        SelectedIndexChanged?.Invoke(this, EventArgs.Empty);
    }

    public void Clear()
    {
        _tabs.Clear();
        _selectedIndex = -1;
        _scrollOffset = 0;
        Invalidate();
    }

    public string GetTitle(int index) => index >= 0 && index < _tabs.Count ? _tabs[index].Title : string.Empty;

    public void SetTitle(int index, string title)
    {
        if (index < 0 || index >= _tabs.Count)
        {
            return;
        }

        _tabs[index].Title = title;
        Invalidate();
    }

    public void SetBadge(int index, string? badge)
    {
        if (index < 0 || index >= _tabs.Count)
        {
            return;
        }

        _tabs[index].Badge = badge;
        Invalidate();
    }

    public void SetDirty(int index, bool dirty)
    {
        if (index < 0 || index >= _tabs.Count)
        {
            return;
        }

        _tabs[index].IsDirty = dirty;
        Invalidate();
    }

    public int IndexAt(Point location)
    {
        for (int i = 0; i < _tabs.Count; i++)
        {
            if (GetTabBounds(i).Contains(location))
            {
                return i;
            }
        }

        return -1;
    }

    public void ScrollTo(int offset)
    {
        _scrollOffset = Math.Clamp(offset, 0, Math.Max(0, TotalWidth - ViewportWidth));
        Invalidate();
    }

    private int ViewportLeft => Overflows ? ScrollButtonWidth : 0;

    private int ViewportRight => Overflows ? Math.Max(ViewportLeft, Width - ScrollButtonWidth) : Width;

    private int ViewportWidth => Math.Max(0, ViewportRight - ViewportLeft);

    private Rectangle GetTabBounds(int index) =>
        new(ViewportLeft + (index * TabWidth) - _scrollOffset, 0, TabWidth, Height);

    /// <summary>Bounds of a tab in strip coordinates.</summary>
    public Rectangle TabBounds(int index) => GetTabBounds(index);

    private Rectangle GetCloseBounds(int index)
    {
        Rectangle bounds = GetTabBounds(index);
        return new Rectangle(bounds.Right - 22, bounds.Top + (bounds.Height - 14) / 2, 14, 14);
    }

    private Rectangle GetScrollButtonBounds(bool right)
    {
        return right
            ? new Rectangle(Width - ScrollButtonWidth, 0, ScrollButtonWidth, Height)
            : new Rectangle(0, 0, ScrollButtonWidth, Height);
    }

    private bool IsOverScrollButton(Point location, out bool right)
    {
        right = false;

        if (!Overflows)
        {
            return false;
        }

        if (GetScrollButtonBounds(false).Contains(location))
        {
            return true;
        }

        if (GetScrollButtonBounds(true).Contains(location))
        {
            right = true;
            return true;
        }

        return false;
    }

    private void ClampScroll()
    {
        _scrollOffset = Math.Clamp(_scrollOffset, 0, Math.Max(0, TotalWidth - ViewportWidth));
    }

    private void EnsureVisible(int index)
    {
        if (index < 0)
        {
            return;
        }

        int left = index * TabWidth;
        int right = left + TabWidth;
        int maxOffset = Math.Max(0, TotalWidth - ViewportWidth);

        if (left < _scrollOffset)
        {
            _scrollOffset = Math.Clamp(left, 0, maxOffset);
        }
        else if (right > _scrollOffset + ViewportWidth)
        {
            _scrollOffset = Math.Clamp(right - ViewportWidth, 0, maxOffset);
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        ThemePalette palette = ThemeManager.Current;
        Graphics graphics = e.Graphics;
        GraphicsUtil.SetQuality(graphics);

        using SolidBrush stripBrush = new(palette.SurfaceAlt);
        graphics.FillRectangle(stripBrush, ClientRectangle);

        using Pen separator = new(palette.Border);
        graphics.DrawLine(separator, 0, Height - 1, Width, Height - 1);

        if (Overflows)
        {
            DrawScrollButton(graphics, GetScrollButtonBounds(false), _scrollOffset > 0, false);
            DrawScrollButton(graphics, GetScrollButtonBounds(true), _scrollOffset + ViewportWidth < TotalWidth, true);
        }

        for (int i = 0; i < _tabs.Count; i++)
        {
            Rectangle bounds = GetTabBounds(i);

            if (bounds.Right < ViewportLeft || bounds.Left > ViewportRight)
            {
                continue;
            }

            DrawTab(graphics, i, bounds, palette);
        }

        if (_selectedIndex >= 0 && _selectedIndex < _tabs.Count)
        {
            int indLeft = ViewportLeft + (int)Math.Round(_indicatorX - _scrollOffset);
            Rectangle indicator = new(indLeft + 4, Height - 3, TabWidth - 8, 3);
            if (indicator.Right > ViewportLeft && indicator.Left < ViewportRight)
            {
                GraphicsUtil.FillRoundedGradient(graphics, indicator, 2, palette.Accent, palette.AccentSecondary);
            }
        }
    }

    private void DrawScrollButton(Graphics graphics, Rectangle bounds, bool enabled, bool right)
    {
        ThemePalette palette = ThemeManager.Current;

        using SolidBrush background = new(enabled ? palette.SurfaceSunken : palette.SurfaceAlt);
        graphics.FillRectangle(background, bounds);

        using SolidBrush arrow = new(enabled ? palette.Text : palette.TextMuted);
        int centreX = bounds.Left + bounds.Width / 2;
        int centreY = bounds.Top + bounds.Height / 2;

        if (right)
        {
            graphics.FillPolygon(arrow, new[]
            {
                new Point(centreX - 3, centreY - 5),
                new Point(centreX + 3, centreY),
                new Point(centreX - 3, centreY + 5)
            });
        }
        else
        {
            graphics.FillPolygon(arrow, new[]
            {
                new Point(centreX + 3, centreY - 5),
                new Point(centreX - 3, centreY),
                new Point(centreX + 3, centreY + 5)
            });
        }
    }

    private void DrawTab(Graphics graphics, int index, Rectangle bounds, ThemePalette palette)
    {
        TabHeader header = _tabs[index];
        bool selected = index == _selectedIndex;
        bool hovered = index == _hoverIndex;

        Color fill = selected ? palette.Surface : hovered ? GraphicsUtil.Mix(palette.SurfaceAlt, palette.AccentSoft, 0.55) : palette.SurfaceAlt;

        using SolidBrush fillBrush = new(fill);
        graphics.FillRectangle(fillBrush, bounds);

        Font tabFont = selected ? FontCache.Ui(9f, FontStyle.Bold) : FontCache.Ui(9f);

        int closeWidth = 18;
        Rectangle textRect = new(bounds.Left + 12, bounds.Top, Math.Max(10, bounds.Width - 24 - closeWidth), bounds.Height);

        using SolidBrush textBrush = new(selected ? palette.Text : palette.TextMuted);
        TextRenderer.DrawText(
            graphics,
            header.Title,
            tabFont,
            textRect,
            textBrush.Color,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);

        if (header.IsDirty)
        {
            using SolidBrush dot = new(palette.Accent);
            graphics.FillEllipse(dot, textRect.Right - 8, bounds.Top + bounds.Height / 2 - 3, 6, 6);
        }

        Rectangle closeRect = new(bounds.Right - 22, bounds.Top + (bounds.Height - 14) / 2, 14, 14);
        bool closeHovered = index == _hoverCloseIndex;

        if (closeHovered)
        {
            using SolidBrush hoverBrush = new(palette.Danger);
            graphics.FillEllipse(hoverBrush, closeRect);
        }

        using SolidBrush closeBrush = new(closeHovered ? Color.White : palette.TextMuted);
        TextRenderer.DrawText(
            graphics,
            Glyphs.Close.ToString(),
            FontCache.Ui(7.5f, FontStyle.Bold),
            closeRect,
            closeBrush.Color,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        int previousHover = _hoverIndex;
        int previousClose = _hoverCloseIndex;

        _hoverIndex = -1;
        _hoverCloseIndex = -1;

        if (!IsOverScrollButton(e.Location, out _))
        {
            int index = IndexAt(e.Location);

            if (index >= 0)
            {
                _hoverIndex = index;

                if (GetCloseBounds(index).Contains(e.Location))
                {
                    _hoverCloseIndex = index;
                }
            }
        }

        if (previousHover != _hoverIndex || previousClose != _hoverCloseIndex)
        {
            Invalidate();
        }

        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        _hoverIndex = -1;
        _hoverCloseIndex = -1;
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (IsOverScrollButton(e.Location, out bool right))
        {
            int step = Math.Max(TabWidth, ViewportWidth - TabWidth);
            ScrollTo(_scrollOffset + (right ? step : -step));
            return;
        }

        int index = IndexAt(e.Location);

        if (index >= 0)
        {
            if (e.Button == MouseButtons.Middle)
            {
                TabCloseRequested?.Invoke(this, new TabStripEventArgs(index));
                return;
            }

            if (e.Button == MouseButtons.Left && GetCloseBounds(index).Contains(e.Location))
            {
                TabCloseRequested?.Invoke(this, new TabStripEventArgs(index));
                return;
            }

            if (e.Button == MouseButtons.Left)
            {
                if (CanFocus)
                {
                    Focus();
                }

                SelectedIndex = index;
            }
            else if (e.Button == MouseButtons.Right)
            {
                if (CanFocus)
                {
                    Focus();
                }

                SelectedIndex = index;
            }
        }

        base.OnMouseDown(e);
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        if (Overflows)
        {
            int step = Math.Max(TabWidth, TabWidth * 3);
            ScrollTo(_scrollOffset + (e.Delta > 0 ? -step : step));
            return;
        }

        base.OnMouseWheel(e);
    }

    protected override bool IsInputKey(Keys keyData) =>
        keyData is Keys.Left or Keys.Right or Keys.Up or Keys.Down or Keys.Home or Keys.End ||
        base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (_tabs.Count > 0)
        {
            switch (e.KeyCode)
            {
                case Keys.Left:
                case Keys.Up:
                    SelectedIndex = Math.Max(0, _selectedIndex - 1);
                    e.Handled = true;
                    return;

                case Keys.Right:
                case Keys.Down:
                    SelectedIndex = Math.Min(_tabs.Count - 1, _selectedIndex + 1);
                    e.Handled = true;
                    return;

                case Keys.Home:
                    SelectedIndex = 0;
                    e.Handled = true;
                    return;

                case Keys.End:
                    SelectedIndex = _tabs.Count - 1;
                    e.Handled = true;
                    return;
            }
        }

        base.OnKeyDown(e);
    }

    protected override void OnResize(EventArgs e)
    {
        ClampScroll();
        base.OnResize(e);
    }
}
