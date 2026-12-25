using System.Drawing;

namespace MySqlQueryBrowser.App;

public enum AppThemeMode
{
    Light,
    Dark,
    System
}

public sealed class ThemePalette
{
    public required Color Surface { get; init; }
    public required Color SurfaceAlt { get; init; }
    public required Color SurfaceSunken { get; init; }
    public required Color Border { get; init; }
    public required Color BorderStrong { get; init; }
    public required Color Text { get; init; }
    public required Color TextMuted { get; init; }
    public required Color TextInverse { get; init; }

    public required Color Accent { get; init; }
    public required Color AccentHover { get; init; }
    public required Color AccentPressed { get; init; }
    public required Color AccentSoft { get; init; }
    public required Color AccentSecondary { get; init; }

    public required Color Success { get; init; }
    public required Color Danger { get; init; }
    public required Color Warning { get; init; }

    public required Color GridRowAlt { get; init; }
    public required Color GridHeaderBg { get; init; }
    public required Color GridHeaderText { get; init; }
    public required Color GridBorder { get; init; }
    public required Color GridSelection { get; init; }
    public required Color GridNull { get; init; }

    public required Color EditorBg { get; init; }
    public required Color EditorFg { get; init; }
    public required Color EditorLineNumber { get; init; }
    public required Color EditorSelection { get; init; }

    public required Color EditorSelectionText { get; init; }
    public required Color EditorCurrentLine { get; init; }
    public required Color EditorBracket { get; init; }

    public required Color SyntaxKeyword { get; init; }
    public required Color SyntaxType { get; init; }
    public required Color SyntaxString { get; init; }
    public required Color SyntaxNumber { get; init; }
    public required Color SyntaxComment { get; init; }
    public required Color SyntaxFunction { get; init; }
    public required Color SyntaxStatement { get; init; }
    public required Color SyntaxVariable { get; init; }

    public bool IsDark { get; init; }

    public static ThemePalette Light { get; } = new()
    {
        Surface = Color.FromArgb(255, 255, 255),
        SurfaceAlt = Color.FromArgb(241, 245, 253),
        SurfaceSunken = Color.FromArgb(230, 236, 248),
        Border = Color.FromArgb(212, 221, 238),
        BorderStrong = Color.FromArgb(182, 195, 220),
        Text = Color.FromArgb(24, 30, 48),
        TextMuted = Color.FromArgb(100, 112, 136),
        TextInverse = Color.White,
        Accent = Color.FromArgb(91, 91, 240),
        AccentHover = Color.FromArgb(79, 70, 229),
        AccentPressed = Color.FromArgb(55, 48, 163),
        AccentSoft = Color.FromArgb(224, 231, 255),
        AccentSecondary = Color.FromArgb(6, 182, 212),
        Success = Color.FromArgb(16, 185, 129),
        Danger = Color.FromArgb(244, 63, 94),
        Warning = Color.FromArgb(245, 158, 11),
        GridRowAlt = Color.FromArgb(246, 248, 254),
        GridHeaderBg = Color.FromArgb(235, 240, 252),
        GridHeaderText = Color.FromArgb(30, 41, 66),
        GridBorder = Color.FromArgb(220, 227, 241),
        GridSelection = Color.FromArgb(224, 231, 255),
        GridNull = Color.FromArgb(148, 160, 182),
        EditorBg = Color.FromArgb(252, 253, 255),
        EditorFg = Color.FromArgb(24, 30, 48),
        EditorLineNumber = Color.FromArgb(148, 160, 182),
        EditorSelection = Color.FromArgb(65, 105, 225),
        EditorSelectionText = Color.White,
        EditorCurrentLine = Color.FromArgb(239, 244, 255),
        EditorBracket = Color.FromArgb(91, 91, 240),
        SyntaxKeyword = Color.FromArgb(79, 70, 229),
        SyntaxType = Color.FromArgb(8, 145, 178),
        SyntaxString = Color.FromArgb(225, 29, 72),
        SyntaxNumber = Color.FromArgb(5, 150, 105),
        SyntaxComment = Color.FromArgb(120, 132, 154),
        SyntaxFunction = Color.FromArgb(147, 51, 234),
        SyntaxStatement = Color.FromArgb(79, 70, 229),
        SyntaxVariable = Color.FromArgb(217, 119, 6),
        IsDark = false
    };

    public static ThemePalette Dark { get; } = new()
    {
        Surface = Color.FromArgb(22, 27, 40),
        SurfaceAlt = Color.FromArgb(28, 34, 50),
        SurfaceSunken = Color.FromArgb(15, 19, 29),
        Border = Color.FromArgb(46, 56, 80),
        BorderStrong = Color.FromArgb(66, 80, 112),
        Text = Color.FromArgb(234, 240, 252),
        TextMuted = Color.FromArgb(148, 163, 192),
        TextInverse = Color.FromArgb(15, 19, 29),
        Accent = Color.FromArgb(124, 131, 255),
        AccentHover = Color.FromArgb(152, 158, 255),
        AccentPressed = Color.FromArgb(99, 102, 241),
        AccentSoft = Color.FromArgb(42, 48, 86),
        AccentSecondary = Color.FromArgb(34, 211, 238),
        Success = Color.FromArgb(52, 211, 153),
        Danger = Color.FromArgb(251, 113, 133),
        Warning = Color.FromArgb(251, 191, 36),
        GridRowAlt = Color.FromArgb(27, 33, 49),
        GridHeaderBg = Color.FromArgb(34, 42, 62),
        GridHeaderText = Color.FromArgb(234, 240, 252),
        GridBorder = Color.FromArgb(46, 56, 80),
        GridSelection = Color.FromArgb(52, 62, 112),
        GridNull = Color.FromArgb(124, 139, 168),
        EditorBg = Color.FromArgb(15, 19, 29),
        EditorFg = Color.FromArgb(234, 240, 252),
        EditorLineNumber = Color.FromArgb(100, 116, 148),
        EditorSelection = Color.FromArgb(56, 68, 122),
        EditorSelectionText = Color.FromArgb(234, 240, 252),
        EditorCurrentLine = Color.FromArgb(24, 30, 46),
        EditorBracket = Color.FromArgb(34, 211, 238),
        SyntaxKeyword = Color.FromArgb(129, 140, 248),
        SyntaxType = Color.FromArgb(45, 212, 191),
        SyntaxString = Color.FromArgb(253, 164, 175),
        SyntaxNumber = Color.FromArgb(110, 231, 183),
        SyntaxComment = Color.FromArgb(118, 132, 160),
        SyntaxFunction = Color.FromArgb(196, 181, 253),
        SyntaxStatement = Color.FromArgb(103, 232, 249),
        SyntaxVariable = Color.FromArgb(253, 186, 116),
        IsDark = true
    };
}

public static class Theme
{
    public const int Radius = 8;
    public const int SpacingTiny = 4;
    public const int SpacingSmall = 8;
    public const int SpacingMedium = 12;
    public const int SpacingLarge = 16;
    public const int ToolbarHeight = 46;
    public const int StatusBarHeight = 24;

    public static string UiFontFamily { get; } =
        OperatingSystem.IsWindowsVersionAtLeast(10, 0, 17763) ? "Segoe UI Variable Text" : "Segoe UI";

    public static string MonoFontFamily { get; } =
        OperatingSystem.IsWindowsVersionAtLeast(10, 0, 17763) ? "Cascadia Mono" : "Consolas";

    public static Font UiFont(float size = 9f, FontStyle style = FontStyle.Regular) =>
        new(UiFontFamily, size, style, GraphicsUnit.Point);

    public static Font MonoFont(float size = 10.5f, FontStyle style = FontStyle.Regular) =>
        new(MonoFontFamily, size, style, GraphicsUnit.Point);

    public static Color Mix(Color a, Color b, double amount) => Color.FromArgb(
        (int)(a.R + (b.R - a.R) * amount),
        (int)(a.G + (b.G - a.G) * amount),
        (int)(a.B + (b.B - a.B) * amount));

    public static Color WithAlpha(Color color, int alpha) => Color.FromArgb(alpha, color);
}
