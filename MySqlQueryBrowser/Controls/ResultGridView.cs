using System.Data;
using System.Text;
using System.Globalization;
using System.Windows.Forms;
using MySqlQueryBrowser.App;
using MySqlQueryBrowser.Services;

namespace MySqlQueryBrowser.Controls;

public enum NullDisplay
{
    Text,
    Blank,
    Symbol
}

public sealed class ResultGridView : DataGridView, IThemedControl
{
    private readonly BindingSource _binding = new();
    private DataTable? _source;
    private string? _sortColumn;
    private bool _sortAscending = true;
    private int _contextColumnIndex = -1;

    public ResultGridView()
    {
        AutoGenerateColumns = true;
        AllowUserToAddRows = false;
        AllowUserToDeleteRows = false;
        AllowUserToOrderColumns = true;
        AllowUserToResizeRows = false;
        ReadOnly = true;
        RowHeadersVisible = false;
        MultiSelect = false;
        SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        EditMode = DataGridViewEditMode.EditProgrammatically;
        ClipboardCopyMode = DataGridViewClipboardCopyMode.EnableWithoutHeaderText;
        ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
        ColumnHeadersHeight = 30;
        RowTemplate.Height = 24;
        ScrollBars = ScrollBars.Both;

        DataSource = _binding;

        CellPainting += OnCellPainting;
        ColumnHeaderMouseClick += OnHeaderMouseClick;
        DataBindingComplete += (_, _) => ApplyColumnAlignment();
        DataError += OnDataError;
        ContextMenuStrip = BuildContextMenu();
    }

    /// <summary>
    /// A value that the grid cannot format (a binary column for example) must not
    /// raise the default error dialog.
    /// </summary>
    private void OnDataError(object? sender, DataGridViewDataErrorEventArgs e)
    {
        e.ThrowException = false;
    }

    public NullDisplay NullDisplayMode { get; set; } = NullDisplay.Text;

    private bool _allowEditing;

    public bool AllowEditing
    {
        get => _allowEditing;
        set
        {
            _allowEditing = value;
            ReadOnly = !value;
            EditMode = value ? DataGridViewEditMode.EditOnKeystrokeOrF2 : DataGridViewEditMode.EditProgrammatically;
        }
    }

    public DataTable? Table => _source;

    public string? FilterExpression { get; private set; }

    public event EventHandler? ExportRequested;

    public void SetData(DataTable? table)
    {
        _source = table;
        _sortColumn = null;
        FilterExpression = null;

        _binding.DataSource = table?.DefaultView;
        ApplyColumnAlignment();
        Invalidate();
    }

    public void ApplyTheme(ThemePalette palette)
    {
        ThemedGrid.Apply(this, palette);
        Invalidate();
    }

    private void ApplyColumnAlignment()
    {
        DataTable? table = Table;

        if (table is null)
        {
            return;
        }

        foreach (DataGridViewColumn column in Columns)
        {
            string? property = column.DataPropertyName;

            if (string.IsNullOrEmpty(property) || !table.Columns.Contains(property))
            {
                continue;
            }

            DataColumn? dataColumn = table.Columns[property];

            if (dataColumn is null)
            {
                continue;
            }

            column.SortMode = DataGridViewColumnSortMode.Programmatic;
            column.DefaultCellStyle.Alignment = ThemedGrid.LooksNumeric(dataColumn.DataType) || ThemedGrid.LooksTemporal(dataColumn.DataType)
                ? DataGridViewContentAlignment.MiddleRight
                : DataGridViewContentAlignment.MiddleLeft;
        }
    }

    private void OnCellPainting(object? sender, DataGridViewCellPaintingEventArgs e)
    {
        if (e.ColumnIndex < 0 || e.RowIndex < 0)
        {
            return;
        }

        ThemePalette palette = ThemeManager.Current;

        bool isSelected = e.RowIndex < Rows.Count && Rows[e.RowIndex].Selected;
        bool isNull = e.Value is null or DBNull;

        e.CellStyle!.BackColor = isSelected
            ? palette.GridSelection
            : e.RowIndex % 2 == 1 ? palette.GridRowAlt : palette.Surface;

        e.CellStyle.SelectionBackColor = palette.GridSelection;
        e.CellStyle.SelectionForeColor = palette.Text;

        if (isNull)
        {
            e.CellStyle.NullValue = NullDisplayMode switch
            {
                NullDisplay.Blank => string.Empty,
                NullDisplay.Symbol => "â€",
                _ => "NULL"
            };

            e.CellStyle.Font = FontCache.Ui(9f, FontStyle.Italic);
            e.CellStyle.ForeColor = isSelected ? palette.Text : palette.GridNull;
            return;
        }

        if (e.Value is byte[] binary)
        {
            // The grid would try to load a binary value as an image, so the cell is
            // drawn by hand.
            e.Handled = true;

            string? text = TryDecodeText(binary);
            bool isText = text is not null;

            Color foreground = isSelected ? palette.Text : isText ? palette.Text : palette.TextMuted;
            Font font = isText ? Font : FontCache.Ui(9f, FontStyle.Italic);
            Color background = isSelected
                ? palette.GridSelection
                : e.RowIndex % 2 == 1 ? palette.GridRowAlt : palette.Surface;

            using SolidBrush brush = new(background);
            e.Graphics!.FillRectangle(brush, e.CellBounds);

            TextRenderer.DrawText(
                e.Graphics,
                isText ? text! : $"[binary, {binary.Length:N0} bytes]",
                font,
                e.CellBounds,
                foreground,
                TextFormatFlags.NoPadding | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }
    }

    /// <summary>
    /// A routine can return text as a binary value. Such a value is shown as text, a
    /// value that holds real binary data is shown as its size.
    /// </summary>
    public static string? TryDecodeText(byte[] bytes)
    {
        try
        {
            string text = Encoding.UTF8.GetString(bytes);

            foreach (char character in text)
            {
                if (!char.IsControl(character) || character is '\r' or '\n' or '\t')
                {
                    continue;
                }

                return null;
            }

            return text;
        }
        catch
        {
            return null;
        }
    }

    private void OnHeaderMouseClick(object? sender, DataGridViewCellMouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left || e.RowIndex != -1 || e.ColumnIndex < 0)
        {
            return;
        }

        DataGridViewColumn column = Columns[e.ColumnIndex];
        string? property = column.DataPropertyName;

        if (string.IsNullOrEmpty(property))
        {
            return;
        }

        if (_sortColumn == property)
        {
            _sortAscending = !_sortAscending;
        }
        else
        {
            _sortColumn = property;
            _sortAscending = true;
        }

        ApplySort();
    }

    public void ApplySort()
    {
        if (Table is null || string.IsNullOrEmpty(_sortColumn))
        {
            return;
        }

        string escaped = $"[{_sortColumn.Replace("]", "]]")}]";
        string expression = $"{escaped} {( _sortAscending ? "ASC" : "DESC")}";

        try
        {
            _binding.Sort = expression;
        }
        catch
        {
            _binding.Sort = null;
        }

        foreach (DataGridViewColumn column in Columns)
        {
            try
            {
                // A column of a sorted data view cannot show a sort glyph, so it is
                // switched to a mode that allows one.
                if (column.SortMode == DataGridViewColumnSortMode.NotSortable)
                {
                    column.SortMode = DataGridViewColumnSortMode.Programmatic;
                }

                column.HeaderCell.SortGlyphDirection = column.DataPropertyName == _sortColumn
                    ? _sortAscending ? SortOrder.Ascending : SortOrder.Descending
                    : SortOrder.None;
            }
            catch (InvalidOperationException)
            {
                // The glyph is only a hint, the grid must not fail over it.
            }
        }
    }

    /// <summary>
    /// Applies a row filter expressed with DataView filter syntax.
    /// </summary>
    public void SetFilter(string? expression)
    {
        FilterExpression = expression;

        if (Table?.DefaultView is not DataView view)
        {
            return;
        }

        try
        {
            view.RowFilter = expression ?? string.Empty;
        }
        catch (ArgumentException)
        {
            view.RowFilter = string.Empty;
            FilterExpression = null;
        }
    }

    public void ClearFilter() => SetFilter(null);

    public void FreezeFirstColumns(int count)
    {
        for (int i = 0; i < Columns.Count; i++)
        {
            Columns[i].Frozen = i < count;
        }
    }

    public void UnfreezeColumns() => FreezeFirstColumns(0);

    private ContextMenuStrip BuildContextMenu()
    {
        ContextMenuStrip menu = new();

        ToolStripMenuItem copyHeaderItem = new("Copy column name");
        copyHeaderItem.Click += (_, _) => CopyColumnHeaderName(_contextColumnIndex);
        menu.Items.Add(copyHeaderItem);

        ToolStripMenuItem copyAllHeadersItem = new("Copy all column names");
        copyAllHeadersItem.Click += (_, _) => CopyAllColumnHeaderNames();
        menu.Items.Add(copyAllHeadersItem);

        ToolStripSeparator headerSeparator = new();
        menu.Items.Add(headerSeparator);

        menu.Items.Add("Copy cell", null, (_, _) => CopyCell());
        menu.Items.Add("Copy row (TSV)", null, (_, _) => CopyRowAsTsv());
        menu.Items.Add("Copy row as JSON", null, (_, _) => CopyRowAsJson());
        menu.Items.Add("Copy row as SQL INSERT", null, (_, _) => CopyRowAsSql());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Copy all as TSV", null, (_, _) => CopyAllAsTsv());
        menu.Items.Add(new ToolStripSeparator());

        ToolStripMenuItem filterItem = new("Filter column");
        filterItem.Click += (_, _) => PromptColumnFilter();
        menu.Items.Add(filterItem);

        menu.Items.Add("Clear filter", null, (_, _) => ClearFilter());
        menu.Items.Add(new ToolStripSeparator());

        ToolStripMenuItem nullItem = new("NULL display");
        nullItem.DropDownItems.Add("NULL", null, (_, _) => SetNullDisplay(NullDisplay.Text));
        nullItem.DropDownItems.Add("Blank", null, (_, _) => SetNullDisplay(NullDisplay.Blank));
        nullItem.DropDownItems.Add("Symbol", null, (_, _) => SetNullDisplay(NullDisplay.Symbol));
        menu.Items.Add(nullItem);

        menu.Items.Add("Freeze first column", null, (_, _) => FreezeFirstColumns(1));
        menu.Items.Add("Unfreeze columns", null, (_, _) => UnfreezeColumns());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Export", null, (_, _) => ExportRequested?.Invoke(this, EventArgs.Empty));

        menu.Opening += (_, _) =>
        {
            Point pos = PointToClient(Cursor.Position);
            HitTestInfo hit = HitTest(pos.X, pos.Y);
            bool isHeader = hit.Type == DataGridViewHitTestType.ColumnHeader && hit.ColumnIndex >= 0;
            _contextColumnIndex = isHeader ? hit.ColumnIndex : -1;

            copyHeaderItem.Visible = isHeader;
            copyAllHeadersItem.Visible = isHeader && Columns.Count > 0;
            headerSeparator.Visible = isHeader;

            if (isHeader)
            {
                string headerName = GetColumnHeaderName(hit.ColumnIndex);
                copyHeaderItem.Text = string.IsNullOrEmpty(headerName)
                    ? "Copy column name"
                    : $"Copy column name \"{headerName}\"";
            }
        };

        return menu;
    }

    public string GetColumnHeaderName(int columnIndex)
    {
        if (columnIndex < 0 || columnIndex >= Columns.Count)
        {
            return string.Empty;
        }

        DataGridViewColumn column = Columns[columnIndex];
        return !string.IsNullOrEmpty(column.HeaderText)
            ? column.HeaderText
            : column.DataPropertyName ?? string.Empty;
    }

    public string GetAllColumnHeaderNames() =>
        string.Join(", ", Columns.Cast<DataGridViewColumn>()
            .OrderBy(c => c.DisplayIndex)
            .Select(c => !string.IsNullOrEmpty(c.HeaderText) ? c.HeaderText : c.DataPropertyName ?? string.Empty)
            .Where(n => n.Length > 0));

    private void CopyColumnHeaderName(int columnIndex)
    {
        string name = GetColumnHeaderName(columnIndex);
        if (!string.IsNullOrEmpty(name))
        {
            SafeClipboard.SetText(name);
        }
    }

    private void CopyAllColumnHeaderNames()
    {
        string names = GetAllColumnHeaderNames();
        if (!string.IsNullOrEmpty(names))
        {
            SafeClipboard.SetText(names);
        }
    }

    private void SetNullDisplay(NullDisplay display)
    {
        NullDisplayMode = display;
        Invalidate();
    }

    private void PromptColumnFilter()
    {
        if (CurrentCell is null || string.IsNullOrEmpty(CurrentCell.OwningColumn?.DataPropertyName))
        {
            return;
        }

        string columnName = CurrentCell.OwningColumn!.DataPropertyName!;

        using var dialog = new GridFilterDialog(columnName, FilterExpression);
        if (dialog.ShowDialog(FindForm()) == DialogResult.OK)
        {
            SetFilter(dialog.BuildExpression());
        }
    }

    public void ApplyMenuTheme()
    {
        if (ContextMenuStrip is not null)
        {
            MenuTheme.Apply(ContextMenuStrip);
        }
    }

    public string? GetSelectedCellText()
    {
        if (CurrentCell is null)
        {
            return null;
        }

        object value = CurrentCell.Value;

        if (value is byte[] bytes)
        {
            return System.Text.Encoding.UTF8.GetString(bytes);
        }

        if (value is byte b)
        {
            return b.ToString(CultureInfo.InvariantCulture);
        }

        return value is null or DBNull ? null : Convert.ToString(value, CultureInfo.InvariantCulture);
    }

    private void CopyCell()
    {
        string? value = GetSelectedCellText();

        if (value is not null)
        {
            App.SafeClipboard.SetText(value);
        }
    }

    private void CopyRowAsTsv()
    {
        DataTable? table = Table;

        if (table is null || CurrentRow is null)
        {
            return;
        }

        DataRow row = table.Rows[CurrentRow.Index];
        List<string> values = row.ItemArray
            .Select(v => v is null or DBNull ? string.Empty : Convert.ToString(v, CultureInfo.InvariantCulture) ?? string.Empty)
            .ToList();

        App.SafeClipboard.SetText(string.Join("\t", values));
    }

    private void CopyRowAsJson()
    {
        DataTable? table = Table;

        if (table is null || CurrentRow is null)
        {
            return;
        }

        DataTable single = table.Clone();
        single.ImportRow(table.Rows[CurrentRow.Index]);
        App.SafeClipboard.SetText(ExportService.ToJson(single));
    }

    private void CopyRowAsSql()
    {
        DataTable? table = Table;

        if (table is null || CurrentRow is null)
        {
            return;
        }

        DataTable single = table.Clone();
        single.ImportRow(table.Rows[CurrentRow.Index]);
        App.SafeClipboard.SetText(ExportService.ToSqlInserts(single, "target_table"));
    }

    private void CopyAllAsTsv()
    {
        DataTable? table = Table;

        if (table is null)
        {
            return;
        }

        App.SafeClipboard.SetText(ExportService.ToTsv(table));
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _binding.Dispose();
        }

        base.Dispose(disposing);
    }
}
