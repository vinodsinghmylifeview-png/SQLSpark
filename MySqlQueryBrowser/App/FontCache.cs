using System.Drawing;

namespace MySqlQueryBrowser.App;

/// <summary>
/// Caches fonts so repeated painting does not allocate a GDI font handle each time.
/// </summary>
public static class FontCache
{
    private static readonly Dictionary<(string Family, float Size, FontStyle Style), Font> Cache = new();
    private static readonly object Gate = new();

    public static Font Get(string family, float size, FontStyle style)
    {
        lock (Gate)
        {
            (string Family, float Size, FontStyle Style) key = (family, size, style);

            if (!Cache.TryGetValue(key, out Font? font))
            {
                font = new Font(family, size, style, GraphicsUnit.Point);
                Cache[key] = font;
            }

            return font;
        }
    }

    public static Font Ui(float size = 9f, FontStyle style = FontStyle.Regular) =>
        Get(Theme.UiFontFamily, size, style);

    public static Font Mono(float size = 10.5f, FontStyle style = FontStyle.Regular) =>
        Get(Theme.MonoFontFamily, size, style);

    public static void Clear()
    {
        lock (Gate)
        {
            foreach (Font font in Cache.Values)
            {
                font.Dispose();
            }

            Cache.Clear();
        }
    }
}
