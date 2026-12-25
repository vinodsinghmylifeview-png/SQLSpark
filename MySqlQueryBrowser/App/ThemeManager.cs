using System.Drawing;
using System.Windows.Forms;

namespace MySqlQueryBrowser.App;

public interface IThemedControl
{
    void ApplyTheme(ThemePalette palette);
}

public static class ThemeManager
{
    private static readonly List<Form> RootedForms = new();

    public static ThemePalette Current { get; private set; } = ThemePalette.Light;

    public static AppThemeMode Mode { get; private set; } = AppThemeMode.Light;

    public static event EventHandler? ThemeChanged;

    public static void Initialize(AppThemeMode mode)
    {
        Mode = mode;
        Current = Resolve(mode);
    }

    public static void SetMode(AppThemeMode mode)
    {
        Mode = mode;
        Current = Resolve(mode);
        ReapplyAll();
    }

    public static void Toggle()
    {
        AppThemeMode next = Current.IsDark ? AppThemeMode.Light : AppThemeMode.Dark;
        SetMode(next);
    }

    public static ThemePalette Resolve(AppThemeMode mode)
    {
        if (mode == AppThemeMode.System)
        {
            return SystemUsesDark() ? ThemePalette.Dark : ThemePalette.Light;
        }

        return mode == AppThemeMode.Dark ? ThemePalette.Dark : ThemePalette.Light;
    }

    private static bool SystemUsesDark()
    {
        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            if (key?.GetValue("AppsUseLightTheme") is int value)
            {
                return value == 0;
            }
        }
        catch
        {
            // Registry access can be denied in locked-down environments; fall back to light.
        }

        return false;
    }

    public static void RegisterRoot(Form form)
    {
        if (!RootedForms.Contains(form))
        {
            RootedForms.Add(form);
        }
    }

    public static void UnregisterRoot(Form form)
    {
        RootedForms.Remove(form);
    }

    private static void ReapplyAll()
    {
        for (int i = RootedForms.Count - 1; i >= 0; i--)
        {
            if (RootedForms[i].IsDisposed)
            {
                RootedForms.RemoveAt(i);
                continue;
            }

            Apply(RootedForms[i]);
        }

        ThemeChanged?.Invoke(null, EventArgs.Empty);
    }

    public static void Apply(Control? root)
    {
        if (root is null)
        {
            return;
        }

        foreach (Control control in Descendants(root))
        {
            if (control is IThemedControl themed)
            {
                themed.ApplyTheme(Current);
            }
            else
            {
                ApplyBasic(control);
            }
        }
    }

    public static IEnumerable<Control> Descendants(Control root)
    {
        foreach (Control child in root.Controls)
        {
            yield return child;

            foreach (Control grandChild in Descendants(child))
            {
                yield return grandChild;
            }
        }
    }

    private static void ApplyBasic(Control control)
    {
        switch (control)
        {
            case Label label:
                label.ForeColor = Current.Text;
                label.BackColor = Color.Transparent;
                break;

            case TextBox textBox:
                textBox.BackColor = Current.Surface;
                textBox.ForeColor = Current.Text;
                textBox.BorderStyle = BorderStyle.FixedSingle;
                break;

            case NumericUpDown numeric:
                numeric.BackColor = Current.Surface;
                numeric.ForeColor = Current.Text;
                break;

            case ComboBox combo:
                combo.BackColor = Current.Surface;
                combo.ForeColor = Current.Text;
                combo.FlatStyle = FlatStyle.Flat;
                break;

            case ListBox list:
                list.BackColor = Current.Surface;
                list.ForeColor = Current.Text;
                list.BorderStyle = BorderStyle.None;
                break;

            case Button button:
                button.ForeColor = Current.Text;
                button.BackColor = Current.Surface;
                button.FlatStyle = FlatStyle.Flat;
                button.FlatAppearance.BorderColor = Current.Border;
                break;

            case Panel panel:
                panel.BackColor = Color.Transparent;
                break;

            case Form form:
                form.BackColor = Current.Surface;
                break;

            case DataGridView grid:
                ThemedGrid.Apply(grid, Current);
                break;

            case TreeView tree:
                tree.BackColor = Current.Surface;
                tree.ForeColor = Current.Text;
                break;

            case TabControl tabs:
                tabs.BackColor = Current.Surface;
                tabs.ForeColor = Current.Text;
                break;
        }
    }
}
