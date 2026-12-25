using System.Drawing;
using System.Drawing.Drawing2D;

namespace MySqlQueryBrowser.App;

public static class GraphicsUtil
{
    public static GraphicsPath RoundedRectangle(Rectangle bounds, int radius)
    {
        GraphicsPath path = new();

        if (bounds.Width <= 0 || bounds.Height <= 0)
        {
            return path;
        }

        if (radius <= 0)
        {
            path.AddRectangle(bounds);
            return path;
        }

        int diameter = Math.Min(radius * 2, Math.Min(bounds.Width, bounds.Height));
        if (diameter <= 0)
        {
            path.AddRectangle(bounds);
            return path;
        }

        path.AddArc(bounds.Left, bounds.Top, diameter, diameter, 180, 90);
        path.AddArc(bounds.Right - diameter, bounds.Top, diameter, diameter, 270, 90);
        path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
        path.AddArc(bounds.Left, bounds.Bottom - diameter, diameter, diameter, 90, 90);
        path.CloseFigure();

        return path;
    }

    public static void FillRounded(Graphics graphics, Rectangle bounds, int radius, Color fill)
    {
        if (bounds.Width <= 0 || bounds.Height <= 0)
        {
            return;
        }

        using GraphicsPath path = RoundedRectangle(bounds, radius);
        if (path.PointCount == 0)
        {
            return;
        }

        using SolidBrush brush = new(fill);
        graphics.FillPath(brush, path);
    }

    public static void FillRoundedGradient(
        Graphics graphics,
        Rectangle bounds,
        int radius,
        Color startColor,
        Color endColor,
        LinearGradientMode mode = LinearGradientMode.Horizontal)
    {
        if (bounds.Width <= 0 || bounds.Height <= 0)
        {
            return;
        }

        using GraphicsPath path = RoundedRectangle(bounds, radius);
        if (path.PointCount == 0)
        {
            return;
        }

        using LinearGradientBrush brush = new(bounds, startColor, endColor, mode);
        graphics.FillPath(brush, path);
    }

    public static void DrawRounded(Graphics graphics, Rectangle bounds, int radius, Color border, float width = 1f)
    {
        if (bounds.Width <= 0 || bounds.Height <= 0)
        {
            return;
        }

        using GraphicsPath path = RoundedRectangle(bounds, radius);
        if (path.PointCount == 0)
        {
            return;
        }

        using Pen pen = new(border, width);
        graphics.DrawPath(pen, path);
    }

    public static void SetQuality(Graphics graphics)
    {
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        graphics.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
        graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
    }

    public static Color Alpha(Color color, int alpha) => Color.FromArgb(alpha, color.R, color.G, color.B);

    public static Color Mix(Color first, Color second, double amount) => Color.FromArgb(
        (int)Math.Round(first.R + (second.R - first.R) * amount),
        (int)Math.Round(first.G + (second.G - first.G) * amount),
        (int)Math.Round(first.B + (second.B - first.B) * amount));
}
