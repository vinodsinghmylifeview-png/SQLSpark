using System.Drawing;
using System.Windows.Forms;

namespace MySqlQueryBrowser.App;

public sealed class ThemedColorTable : ProfessionalColorTable
{
    private readonly ThemePalette _palette;

    public ThemedColorTable(ThemePalette palette)
    {
        _palette = palette;
        UseSystemColors = false;
    }

    public override Color MenuItemSelected => _palette.AccentSoft;

    public override Color MenuItemSelectedGradientBegin => _palette.AccentSoft;

    public override Color MenuItemSelectedGradientEnd => _palette.AccentSoft;

    public override Color MenuItemBorder => _palette.AccentSoft;

    public override Color MenuItemPressedGradientBegin => _palette.AccentSoft;

    public override Color MenuItemPressedGradientEnd => _palette.AccentSoft;

    public override Color MenuBorder => _palette.BorderStrong;

    public override Color ToolStripDropDownBackground => _palette.Surface;

    public override Color ImageMarginGradientBegin => _palette.Surface;

    public override Color ImageMarginGradientMiddle => _palette.Surface;

    public override Color ImageMarginGradientEnd => _palette.Surface;

    public override Color SeparatorDark => _palette.Border;

    public override Color SeparatorLight => _palette.Border;

    public override Color ToolStripGradientBegin => _palette.Surface;

    public override Color ToolStripGradientMiddle => _palette.Surface;

    public override Color ToolStripGradientEnd => _palette.Surface;

    public override Color ToolStripBorder => _palette.Border;

    public override Color ButtonSelectedHighlight => _palette.AccentSoft;

    public override Color ButtonSelectedBorder => _palette.Accent;

    public override Color ButtonCheckedHighlight => _palette.AccentSoft;
}

public static class MenuTheme
{
    public static void Apply(ToolStrip strip)
    {
        ThemePalette palette = ThemeManager.Current;
        strip.Renderer = new ToolStripProfessionalRenderer(new ThemedColorTable(palette)) { RoundedEdges = false };
        strip.BackColor = palette.Surface;
        strip.ForeColor = palette.Text;
        strip.RenderMode = ToolStripRenderMode.Professional;
    }

    public static void Apply(ContextMenuStrip menu)
    {
        Apply((ToolStrip)menu);

        foreach (ToolStripItem item in menu.Items)
        {
            item.BackColor = ThemeManager.Current.Surface;
            item.ForeColor = ThemeManager.Current.Text;
        }
    }

    public static void ApplyAll(ToolStrip strip)
    {
        Apply(strip);

        foreach (ToolStripItem item in strip.Items)
        {
            if (item is ToolStripDropDownItem dropdown && dropdown.DropDown is ToolStrip dropDown)
            {
                Apply(dropDown);
            }
        }
    }
}
