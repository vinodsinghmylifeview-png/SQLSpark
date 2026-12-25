using System.Drawing;
using System.Windows.Forms;

namespace MySqlQueryBrowser.App;

public static class ThemedGrid
{
    public static void Apply(DataGridView grid, ThemePalette palette)
    {
        grid.EnableHeadersVisualStyles = false;
        grid.BackgroundColor = palette.Surface;
        grid.ForeColor = palette.Text;
        grid.BorderStyle = BorderStyle.None;
        grid.GridColor = palette.GridBorder;
        grid.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
        grid.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.Single;
        grid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
        grid.ColumnHeadersHeight = 30;
        grid.RowHeadersVisible = false;
        grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        grid.MultiSelect = false;
        grid.AllowUserToAddRows = false;
        grid.AllowUserToDeleteRows = false;
        grid.AllowUserToResizeRows = false;
        grid.RowTemplate.Height = 24;
        grid.ScrollBars = ScrollBars.Both;

        grid.ColumnHeadersDefaultCellStyle.BackColor = palette.GridHeaderBg;
        grid.ColumnHeadersDefaultCellStyle.ForeColor = palette.GridHeaderText;
        grid.ColumnHeadersDefaultCellStyle.SelectionBackColor = palette.GridHeaderBg;
        grid.ColumnHeadersDefaultCellStyle.SelectionForeColor = palette.GridHeaderText;
        grid.ColumnHeadersDefaultCellStyle.Font = new Font(Theme.UiFontFamily, 9f, FontStyle.Bold);
        grid.ColumnHeadersDefaultCellStyle.Padding = new Padding(6, 0, 6, 0);
        grid.ColumnHeadersDefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleLeft;
        grid.ColumnHeadersDefaultCellStyle.WrapMode = DataGridViewTriState.False;

        grid.DefaultCellStyle.BackColor = palette.Surface;
        grid.DefaultCellStyle.ForeColor = palette.Text;
        grid.DefaultCellStyle.SelectionBackColor = palette.GridSelection;
        grid.DefaultCellStyle.SelectionForeColor = palette.Text;
        grid.DefaultCellStyle.Padding = new Padding(6, 0, 6, 0);
        grid.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleLeft;
        grid.DefaultCellStyle.WrapMode = DataGridViewTriState.False;

        grid.RowHeadersDefaultCellStyle.BackColor = palette.Surface;
        grid.RowHeadersDefaultCellStyle.SelectionBackColor = palette.GridSelection;
    }

    public static bool LooksNumeric(Type type)
    {
        if (type is null)
        {
            return false;
        }

        Type t = Nullable.GetUnderlyingType(type) ?? type;

        return t == typeof(byte) || t == typeof(sbyte) || t == typeof(short) || t == typeof(ushort)
            || t == typeof(int) || t == typeof(uint) || t == typeof(long) || t == typeof(ulong)
            || t == typeof(float) || t == typeof(double) || t == typeof(decimal);
    }

    public static bool LooksTemporal(Type type)
    {
        if (type is null)
        {
            return false;
        }

        Type t = Nullable.GetUnderlyingType(type) ?? type;

        return t == typeof(DateTime) || t == typeof(TimeSpan) || t == typeof(DateTimeOffset);
    }
}
