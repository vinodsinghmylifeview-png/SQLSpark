using System.Data;
using System.Drawing;
using System.Windows.Forms;
using MySqlQueryBrowser.App;
using MySqlQueryBrowser.Controls;
using MySqlQueryBrowser.Services;

namespace MySqlQueryBrowser.Forms;

public sealed class TableDataEditorForm : Form
{
    private readonly ConnectionService _connection;
    private readonly SchemaService _schema = new();
    private readonly string _database;
    private readonly string _table;
    private readonly string? _defaultDatabase;

    private readonly TabControl _tabs = new() { Dock = DockStyle.Fill };
    private readonly ResultGridView _dataGrid = new() { Dock = DockStyle.Fill, AllowEditing = true };
    private readonly Label _pageLabel = new() { AutoSize = true };
    private readonly Label _dirtyLabel = new() { AutoSize = true };
    private readonly ComboBox _pageSize = new();
    private readonly Button _previous = new() { Text = "◀ Prev", Size = new Size(80, 26) };
    private readonly Button _next = new() { Text = "Next ▶", Size = new Size(80, 26) };
    private readonly Button _insert = new() { Text = "Insert row", Size = new Size(90, 26) };
    private readonly Button _delete = new() { Text = "Delete row", Size = new Size(90, 26) };
    private readonly Button _save = new() { Text = "Save changes", Size = new Size(110, 26) };

    private readonly Dictionary<DataRow, Dictionary<string, object?>> _updates = new();
    private readonly List<DataRow> _inserts = new();
    private readonly List<Dictionary<string, object?>> _deletes = new();
    private List<ColumnInfo> _columns = new();

    private int _offset;
    private long _totalRows;

    public TableDataEditorForm(ConnectionService connection, string database, string table, string? defaultDatabase = null, int initialTabIndex = 0)
    {
        _connection = connection;
        _database = database;
        _table = table;
        _defaultDatabase = defaultDatabase;

        bool isDefault = !string.IsNullOrEmpty(_defaultDatabase) &&
                          string.Equals(_defaultDatabase, _database, StringComparison.OrdinalIgnoreCase);

        Text = isDefault ? _table : $"{_database}.{_table}";
        StartPosition = FormStartPosition.CenterParent;
        MinimumSize = new Size(880, 520);
        Size = new Size(1080, 680);
        Font = Theme.UiFont(9f);

        var toolbar = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 38,
            FlowDirection = FlowDirection.LeftToRight,
            Padding = new Padding(8, 5, 8, 5),
            WrapContents = false
        };

        _pageSize.DropDownStyle = ComboBoxStyle.DropDownList;
        _pageSize.Width = 80;
        _pageSize.Items.AddRange(new object[] { "100", "500", "1000" });
        _pageSize.SelectedIndex = 1;
        _pageSize.SelectedIndexChanged += (_, _) => { _offset = 0; _ = LoadDataAsync(); };

        toolbar.Controls.Add(_previous);
        toolbar.Controls.Add(_next);
        toolbar.Controls.Add(new Label { Text = "Rows:", AutoSize = true, Padding = new Padding(6, 6, 0, 0) });
        toolbar.Controls.Add(_pageSize);
        toolbar.Controls.Add(_pageLabel);
        toolbar.Controls.Add(new Label { Text = "|", AutoSize = true, Padding = new Padding(10, 6, 0, 0) });
        toolbar.Controls.Add(_insert);
        toolbar.Controls.Add(_delete);
        toolbar.Controls.Add(_save);
        toolbar.Controls.Add(_dirtyLabel);

        var dataPage = new TabPage("Data");
        dataPage.Controls.Add(_dataGrid);
        dataPage.Controls.Add(toolbar);

        _tabs.TabPages.Add(dataPage);
        _tabs.TabPages.Add(new TabPage("Columns"));
        _tabs.TabPages.Add(new TabPage("Indexes"));
        _tabs.TabPages.Add(new TabPage("Foreign Keys"));
        _tabs.TabPages.Add(new TabPage("Triggers"));
        _tabs.SelectedIndex = Math.Clamp(initialTabIndex, 0, _tabs.TabCount - 1);

        Controls.Add(_tabs);

        _previous.Click += async (_, _) => await ChangePageAsync(-1);
        _next.Click += async (_, _) => await ChangePageAsync(1);
        _insert.Click += (_, _) => InsertRow();
        _delete.Click += (_, _) => DeleteRow();
        _save.Click += async (_, _) => await SaveChangesAsync();
        _dataGrid.CellValueChanged += OnCellValueChanged;
        _dataGrid.UserDeletingRow += OnUserDeletingRow;

        Shown += async (_, _) => await LoadAllAsync();
    }

    private async Task LoadAllAsync()
    {
        try
        {
            await using MySqlConnector.MySqlConnection connection = _connection.CreateConnection();
            await connection.OpenAsync();

            try
            {
                _columns = await _schema.GetColumnsAsync(connection, _database, _table);

                FillGrid(_tabs.TabPages[1], _columns.Select(c => new object[]
                {
                    c.Name, c.DataType, c.Nullable ? "YES" : "NO", c.DefaultValue ?? string.Empty,
                    c.Key, c.Extra, c.Collation ?? string.Empty, c.Comment ?? string.Empty
                }).ToList(), new[] { "Name", "Type", "Nullable", "Default", "Key", "Extra", "Collation", "Comment" });
            }
            catch (Exception ex)
            {
                FillGridWithError(_tabs.TabPages[1], ex.Message);
            }

            await LoadStructureAsync(connection);
            await LoadDataAsync(connection);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Could not open table:\n{ex.Message}", "Table", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private async Task LoadStructureAsync(MySqlConnector.MySqlConnection connection)
    {
        // Each metadata tab is loaded independently so that one unsupported view
        // (for example on an older server) cannot blank the whole dialog.
        await LoadStructureTabAsync(
            _tabs.TabPages[2],
            new[] { "Index", "Unique", "Columns", "Type" },
            async () => (await _schema.GetIndexesAsync(connection, _database, _table))
                .Select(i => new object[] { i.Name, i.Unique ? "YES" : "NO", i.Columns, i.IndexType }).ToList());

        await LoadStructureTabAsync(
            _tabs.TabPages[3],
            new[] { "Constraint", "Columns", "Referenced table", "Referenced columns", "On update", "On delete" },
            async () => (await _schema.GetForeignKeysAsync(connection, _database, _table))
                .Select(k => new object[] { k.Name, k.Columns, k.ReferencedTable, k.ReferencedColumns, k.UpdateRule, k.DeleteRule }).ToList());

        await LoadStructureTabAsync(
            _tabs.TabPages[4],
            new[] { "Trigger", "Timing", "Event", "Statement" },
            async () => (await _schema.GetTriggersAsync(connection, _database, _table))
                .Select(t => new object[] { t.Name, t.Timing, t.Event, t.Statement }).ToList());
    }

    private async Task LoadStructureTabAsync(TabPage page, string[] headers, Func<Task<List<object[]>>> loader)
    {
        try
        {
            FillGrid(page, await loader(), headers);
        }
        catch (Exception ex)
        {
            FillGridWithError(page, ex.Message);
        }
    }

    private static void FillGridWithError(TabPage page, string message)
    {
        FillGrid(page, new List<object[]> { new object[] { message } }, new[] { "Unavailable" });
    }

    private static void FillGrid(TabPage page, List<object[]> rows, string[] headers)
    {
        foreach (Control existing in page.Controls.Cast<Control>().Where(c => c is DataGridView).ToList())
        {
            page.Controls.Remove(existing);
            existing.Dispose();
        }

        var grid = new DataGridView
        {
            Dock = DockStyle.Fill,
            ReadOnly = true,
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            RowHeadersVisible = false,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.DisplayedCells
        };

        foreach (string header in headers)
        {
            grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = header, Name = header });
        }

        foreach (object[] row in rows)
        {
            grid.Rows.Add(row);
        }

        ThemedGrid.Apply(grid, ThemeManager.Current);
        page.Controls.Add(grid);
    }

    private async Task LoadDataAsync()
    {
        try
        {
            await using MySqlConnector.MySqlConnection connection = _connection.CreateConnection();
            await connection.OpenAsync();
            await LoadDataAsync(connection);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Could not load data:\n{ex.Message}", "Table", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private async Task LoadDataAsync(MySqlConnector.MySqlConnection connection)
    {
        int pageSize = int.TryParse(_pageSize.SelectedItem?.ToString(), out int parsed) ? parsed : 500;

        TableDataPage page = await _schema.GetTableDataAsync(connection, _database, _table, _offset, pageSize);

        _totalRows = page.TotalRows;
        _dataGrid.SetData(page.Table);
        _dataGrid.AllowEditing = true;

        UpdatePageLabel();
    }

    private void UpdatePageLabel()
    {
        int pageSize = int.TryParse(_pageSize.SelectedItem?.ToString(), out int parsed) ? parsed : 500;
        int pageNumber = pageSize == 0 ? 0 : _offset / pageSize + 1;
        int pageCount = pageSize == 0 ? 0 : (int)Math.Ceiling(_totalRows / (double)pageSize);

        _pageLabel.Text = $"  Page {pageNumber} of {Math.Max(1, pageCount)}  ({_totalRows:N0} rows)";
        _pageLabel.Padding = new Padding(10, 6, 0, 0);
        _previous.Enabled = _offset > 0;
        _next.Enabled = _offset + pageSize < _totalRows;
    }

    private async Task ChangePageAsync(int delta)
    {
        int pageSize = int.TryParse(_pageSize.SelectedItem?.ToString(), out int parsed) ? parsed : 500;

        if (HasPendingChanges() && !ConfirmDiscard())
        {
            return;
        }

        int next = Math.Max(0, _offset + (delta * pageSize));

        if (next >= _totalRows && delta > 0)
        {
            return;
        }

        _offset = next;
        ClearPendingChanges();
        await LoadDataAsync();
    }

    private void OnCellValueChanged(object? sender, DataGridViewCellEventArgs e)
    {
        if (e.RowIndex < 0 || e.ColumnIndex < 0 || _dataGrid.Table is null)
        {
            return;
        }

        if (_dataGrid.Rows[e.RowIndex].DataBoundItem is not DataRowView rowView)
        {
            return;
        }

        DataRow row = rowView.Row;

        // Values typed into newly inserted rows are read directly from _inserts on save.
        if (_inserts.Contains(row))
        {
            UpdateDirtyLabel();
            return;
        }

        string columnName = _dataGrid.Columns[e.ColumnIndex].DataPropertyName ?? string.Empty;
        if (columnName.Length == 0)
        {
            return;
        }

        object? raw = _dataGrid.Rows[e.RowIndex].Cells[e.ColumnIndex].Value;
        object? value = raw is DBNull ? null : raw;

        if (!_updates.TryGetValue(row, out Dictionary<string, object?>? changes))
        {
            changes = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
            _updates[row] = changes;
        }

        changes[columnName] = value;
        UpdateDirtyLabel();
    }

    private void OnUserDeletingRow(object? sender, DataGridViewRowCancelEventArgs e)
    {
        if (e.Row is null)
        {
            return;
        }

        if (!TrackRowDeletion(e.Row))
        {
            e.Cancel = true;
        }
    }

    private bool TrackRowDeletion(DataGridViewRow gridRow)
    {
        if (gridRow.DataBoundItem is not DataRowView rowView)
        {
            return false;
        }

        DataRow row = rowView.Row;

        if (_inserts.Remove(row))
        {
            _updates.Remove(row);
            UpdateDirtyLabel();
            return true;
        }

        Dictionary<string, object?> key = BuildPrimaryKey(row);
        if (key.Count == 0)
        {
            MessageBox.Show(this, "The table has no primary key, so rows cannot be deleted safely.", "Delete", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return false;
        }

        _updates.Remove(row);
        _deletes.Add(key);
        UpdateDirtyLabel();
        return true;
    }

    private Dictionary<string, object?> BuildPrimaryKey(DataRow row)
    {
        Dictionary<string, object?> key = new(StringComparer.OrdinalIgnoreCase);

        if (_dataGrid.Table is null)
        {
            return key;
        }

        DataRowVersion version = row.HasVersion(DataRowVersion.Original)
            ? DataRowVersion.Original
            : DataRowVersion.Current;

        foreach (ColumnInfo column in _columns.Where(c => c.Key.Equals("PRI", StringComparison.OrdinalIgnoreCase)))
        {
            if (!_dataGrid.Table.Columns.Contains(column.Name))
            {
                continue;
            }

            object value = row[column.Name, version];
            key[column.Name] = value is DBNull ? null : value;
        }

        return key;
    }

    private void InsertRow()
    {
        DataTable? table = _dataGrid.Table;
        if (table is null)
        {
            return;
        }

        DataRow row = table.NewRow();
        table.Rows.Add(row);
        _inserts.Add(row);

        if (_dataGrid.Rows.Count > 0 && _dataGrid.Columns.Count > 0)
        {
            _dataGrid.CurrentCell = _dataGrid.Rows[^1].Cells[0];
            _dataGrid.BeginEdit(true);
        }

        UpdateDirtyLabel();
    }

    private void DeleteRow()
    {
        DataGridViewRow? current = _dataGrid.CurrentRow;
        if (current is null)
        {
            return;
        }

        if (MessageBox.Show(this, "Delete the selected row?", "Delete", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
        {
            return;
        }

        if (!TrackRowDeletion(current))
        {
            return;
        }

        _dataGrid.Rows.Remove(current);
    }

    private async Task SaveChangesAsync()
    {
        _dataGrid.EndEdit();
        Validate();

        if (_dataGrid.Table is not null)
        {
            BindingContext? ctx = BindingContext;
            ctx?[_dataGrid.Table.DefaultView]?.EndCurrentEdit();
        }

        if (!HasPendingChanges())
        {
            return;
        }

        int inserted = 0;
        int updated = 0;
        int deleted = 0;

        try
        {
            await using MySqlConnector.MySqlConnection connection = _connection.CreateConnection();
            await connection.OpenAsync();

            foreach (KeyValuePair<DataRow, Dictionary<string, object?>> update in _updates)
            {
                DataRow row = update.Key;
                if (row.RowState is DataRowState.Detached or DataRowState.Deleted || update.Value.Count == 0)
                {
                    continue;
                }

                Dictionary<string, object?> key = BuildPrimaryKey(row);
                if (key.Count == 0)
                {
                    MessageBox.Show(this, "The table has no primary key, so rows cannot be updated safely.", "Save", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                updated += await _schema.UpdateRowAsync(connection, _database, _table, key, update.Value);
            }

            foreach (DataRow row in _inserts)
            {
                if (row.RowState is DataRowState.Detached or DataRowState.Deleted)
                {
                    continue;
                }

                Dictionary<string, object?> values = new(StringComparer.OrdinalIgnoreCase);

                foreach (ColumnInfo column in _columns)
                {
                    if (_dataGrid.Table is null || !_dataGrid.Table.Columns.Contains(column.Name))
                    {
                        continue;
                    }

                    object raw = row[column.Name];
                    object? value = raw is DBNull ? null : raw;

                    bool isAutoInc = column.Extra.Contains("auto_increment", StringComparison.OrdinalIgnoreCase);
                    if (isAutoInc && (value is null || string.IsNullOrWhiteSpace(value.ToString())))
                    {
                        continue;
                    }

                    values[column.Name] = value;
                }

                if (values.Count > 0)
                {
                    inserted += await _schema.InsertRowAsync(connection, _database, _table, values);
                }
            }

            foreach (Dictionary<string, object?> delete in _deletes)
            {
                deleted += await _schema.DeleteRowAsync(connection, _database, _table, delete);
            }

            ClearPendingChanges();
            await LoadDataAsync(connection);
            MessageBox.Show(this, $"Changes saved.\nInserted: {inserted}  •  Updated: {updated}  •  Deleted: {deleted}", "Save", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Could not save changes:\n{ex.Message}", "Save", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private bool HasPendingChanges() => _updates.Count > 0 || _inserts.Count > 0 || _deletes.Count > 0;

    private void ClearPendingChanges()
    {
        _updates.Clear();
        _inserts.Clear();
        _deletes.Clear();
        UpdateDirtyLabel();
    }

    private bool ConfirmDiscard()
    {
        return MessageBox.Show(this, "Unsaved changes will be discarded. Continue?", "Table", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes;
    }

    private void UpdateDirtyLabel()
    {
        int pending = _updates.Count + _inserts.Count + _deletes.Count;
        _dirtyLabel.Text = pending > 0 ? $"  {pending} pending change(s)" : string.Empty;
        _dirtyLabel.ForeColor = pending > 0 ? ThemeManager.Current.Warning : ThemeManager.Current.TextMuted;
        _dirtyLabel.Padding = new Padding(12, 6, 0, 0);
        _save.Enabled = pending > 0;
    }
}
