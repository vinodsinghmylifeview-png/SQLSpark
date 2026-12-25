using System.Drawing;
using System.Windows.Forms;
using MySqlConnector;
using MySqlQueryBrowser.App;
using MySqlQueryBrowser.Services;

namespace MySqlQueryBrowser.Forms;

/// <summary>
/// SQLSpark Table Editor supporting columns, indices,
/// foreign keys, table options, and live <c>ALTER TABLE</c> SQL preview.
/// </summary>
public sealed class EditTableForm : Form
{
    private readonly ConnectionService _connection;
    private readonly SchemaService _schemaService = new();
    private readonly string _database;
    private readonly string _initialTable;
    private readonly string? _defaultDatabase;

    private EditableTableDefinition _original = new();
    private bool _loading;

    private readonly TextBox _tableNameBox;
    private readonly TextBox _tableCommentBox;
    private readonly TabControl _tabs;
    private readonly DataGridView _columnsGrid;
    private readonly DataGridView _indexesGrid;
    private readonly DataGridView _fkGrid;

    private readonly ComboBox _engineBox;
    private readonly ComboBox _charsetBox;
    private readonly TextBox _collationBox;
    private readonly TextBox _autoIncrementBox;
    private readonly ComboBox _rowFormatBox;

    private readonly TextBox _sqlPreview;
    private readonly Button _applyButton;
    private readonly Button _openInEditorButton;
    private readonly Button _copySqlButton;
    private readonly Button _revertButton;
    private readonly Label _statusLabel;

    private static readonly string[] CommonTypes =
    {
        "INT", "BIGINT", "SMALLINT", "TINYINT", "MEDIUMINT",
        "VARCHAR(255)", "VARCHAR(100)", "VARCHAR(50)", "CHAR(1)",
        "TEXT", "MEDIUMTEXT", "LONGTEXT",
        "DECIMAL(10,2)", "FLOAT", "DOUBLE",
        "DATE", "DATETIME", "TIMESTAMP", "TIME", "YEAR",
        "TINYINT(1)", "BOOLEAN", "BLOB", "LONGBLOB", "JSON"
    };

    private static readonly string[] FkActions = { "RESTRICT", "CASCADE", "SET NULL", "NO ACTION", "SET DEFAULT" };

    public EditTableForm(
        ConnectionService connection,
        string database,
        string table,
        string? defaultDatabase = null)
    {
        _connection = connection;
        _database = database;
        _initialTable = table;
        _defaultDatabase = defaultDatabase;

        ThemePalette palette = ThemeManager.Current;

        Text = $"Edit Table — {database}.{table}";
        StartPosition = FormStartPosition.CenterParent;
        Size = new Size(1120, 740);
        MinimumSize = new Size(900, 580);
        Font = Theme.UiFont(9f);
        BackColor = palette.Surface;
        ForeColor = palette.Text;

        // Header
        var header = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 46,
            Padding = new Padding(10, 9, 10, 6),
            BackColor = palette.SurfaceAlt,
            WrapContents = false
        };

        var dbLabel = new Label
        {
            Text = $"Schema: {database}",
            AutoSize = true,
            ForeColor = palette.TextMuted,
            Padding = new Padding(0, 5, 14, 0)
        };

        _tableNameBox = new TextBox
        {
            Width = 220,
            Text = table,
            BackColor = palette.Surface,
            ForeColor = palette.Text,
            BorderStyle = BorderStyle.FixedSingle
        };
        _tableNameBox.TextChanged += (_, _) => UpdatePreview();

        _tableCommentBox = new TextBox
        {
            Width = 340,
            BackColor = palette.Surface,
            ForeColor = palette.Text,
            BorderStyle = BorderStyle.FixedSingle
        };
        _tableCommentBox.TextChanged += (_, _) => UpdatePreview();

        header.Controls.Add(dbLabel);
        header.Controls.Add(new Label { Text = "Table Name:", AutoSize = true, Padding = new Padding(0, 5, 6, 0) });
        header.Controls.Add(_tableNameBox);
        header.Controls.Add(new Label { Text = "Comment:", AutoSize = true, Padding = new Padding(14, 5, 6, 0) });
        header.Controls.Add(_tableCommentBox);

        // Tabs
        _tabs = new TabControl { Dock = DockStyle.Fill };

        // 1. Columns tab
        _columnsGrid = CreateColumnsGrid(palette);
        var columnsTab = new TabPage("Columns") { BackColor = palette.Surface, ForeColor = palette.Text };
        var colToolbar = CreateSubToolbar(palette,
            ("Add Column", (_, _) => AddColumnRow()),
            ("Delete Column", (_, _) => DeleteSelectedRow(_columnsGrid)),
            ("Move Up", (_, _) => MoveSelectedColumn(-1)),
            ("Move Down", (_, _) => MoveSelectedColumn(1)));
        columnsTab.Controls.Add(_columnsGrid);
        columnsTab.Controls.Add(colToolbar);

        // 2. Indices tab
        _indexesGrid = CreateIndexesGrid(palette);
        var indexesTab = new TabPage("Indices") { BackColor = palette.Surface, ForeColor = palette.Text };
        var idxToolbar = CreateSubToolbar(palette,
            ("Add Index", (_, _) => AddIndexRow()),
            ("Delete Index", (_, _) => DeleteSelectedRow(_indexesGrid)));
        indexesTab.Controls.Add(_indexesGrid);
        indexesTab.Controls.Add(idxToolbar);

        // 3. Foreign Keys tab
        _fkGrid = CreateForeignKeysGrid(palette);
        var fkTab = new TabPage("Foreign Keys") { BackColor = palette.Surface, ForeColor = palette.Text };
        var fkToolbar = CreateSubToolbar(palette,
            ("Add Foreign Key", (_, _) => AddForeignKeyRow()),
            ("Delete Foreign Key", (_, _) => DeleteSelectedRow(_fkGrid)));
        fkTab.Controls.Add(_fkGrid);
        fkTab.Controls.Add(fkToolbar);

        // 4. Table Options tab
        _engineBox = new ComboBox { DropDownStyle = ComboBoxStyle.DropDown, Width = 180 };
        _engineBox.Items.AddRange(new object[] { "InnoDB", "MyISAM", "MEMORY", "CSV", "ARCHIVE" });
        _engineBox.TextChanged += (_, _) => UpdatePreview();

        _charsetBox = new ComboBox { DropDownStyle = ComboBoxStyle.DropDown, Width = 180 };
        _charsetBox.Items.AddRange(new object[] { "utf8mb4", "utf8", "latin1", "ascii", "ucs2" });
        _charsetBox.TextChanged += (_, _) => UpdatePreview();

        _collationBox = new TextBox { Width = 220, BackColor = palette.Surface, ForeColor = palette.Text };
        _collationBox.TextChanged += (_, _) => UpdatePreview();

        _autoIncrementBox = new TextBox { Width = 140, BackColor = palette.Surface, ForeColor = palette.Text };
        _autoIncrementBox.TextChanged += (_, _) => UpdatePreview();

        _rowFormatBox = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 180 };
        _rowFormatBox.Items.AddRange(new object[] { "DEFAULT", "DYNAMIC", "FIXED", "COMPRESSED", "REDUNDANT", "COMPACT" });
        _rowFormatBox.SelectedIndexChanged += (_, _) => UpdatePreview();

        TabPage optionsTab = CreateOptionsTab(palette);

        _tabs.TabPages.Add(columnsTab);
        _tabs.TabPages.Add(indexesTab);
        _tabs.TabPages.Add(fkTab);
        _tabs.TabPages.Add(optionsTab);

        // SQL Preview
        var previewHeader = new Label
        {
            Text = "ALTER TABLE SQL Preview",
            Dock = DockStyle.Top,
            Height = 22,
            Padding = new Padding(8, 3, 0, 0),
            BackColor = palette.SurfaceAlt,
            ForeColor = palette.TextMuted
        };

        _sqlPreview = new TextBox
        {
            Dock = DockStyle.Fill,
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Both,
            WordWrap = false,
            Font = Theme.MonoFont(9.5f),
            BackColor = palette.EditorBg,
            ForeColor = palette.EditorFg,
            BorderStyle = BorderStyle.None
        };

        var previewPanel = new Panel { Dock = DockStyle.Bottom, Height = 175 };
        previewPanel.Controls.Add(_sqlPreview);
        previewPanel.Controls.Add(previewHeader);

        _statusLabel = new Label
        {
            Dock = DockStyle.Bottom,
            Height = 24,
            TextAlign = ContentAlignment.MiddleLeft,
            Padding = new Padding(10, 0, 0, 0),
            BackColor = palette.SurfaceAlt,
            ForeColor = palette.TextMuted
        };

        // Bottom toolbar
        var toolbar = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            Height = 46,
            Padding = new Padding(10, 8, 10, 8),
            BackColor = palette.SurfaceAlt
        };

        _applyButton = new Button { Text = "Apply Changes", Size = new Size(120, 28) };
        _applyButton.Click += async (_, _) => await ApplyChangesAsync();

        _copySqlButton = new Button { Text = "Copy SQL", Size = new Size(90, 28) };
        _copySqlButton.Click += (_, _) =>
        {
            string sql = BuildSql();
            if (!string.IsNullOrEmpty(sql))
            {
                SafeClipboard.SetText(sql);
                _statusLabel.Text = "Copied ALTER TABLE SQL to clipboard.";
            }
        };

        _openInEditorButton = new Button { Text = "Open in Editor", Size = new Size(110, 28) };
        _openInEditorButton.Click += (_, _) =>
        {
            string sql = BuildSql();
            if (!string.IsNullOrEmpty(sql))
            {
                OpenInEditorSql = sql;
                DialogResult = DialogResult.OK;
                Close();
            }
        };

        _revertButton = new Button { Text = "Revert", Size = new Size(84, 28) };
        _revertButton.Click += async (_, _) =>
        {
            if (_connection.IsConnected)
            {
                await LoadFromServerAsync();
            }
            else
            {
                LoadDefinition(_original);
            }
        };

        var closeButton = new Button { Text = "Close", DialogResult = DialogResult.Cancel, Size = new Size(84, 28) };

        toolbar.Controls.Add(_applyButton);
        toolbar.Controls.Add(_copySqlButton);
        toolbar.Controls.Add(_openInEditorButton);
        toolbar.Controls.Add(_revertButton);
        toolbar.Controls.Add(closeButton);

        Controls.Add(_tabs);
        Controls.Add(previewPanel);
        Controls.Add(header);
        Controls.Add(toolbar);
        Controls.Add(_statusLabel);

        Shown += async (_, _) =>
        {
            if (_connection.IsConnected)
            {
                await LoadFromServerAsync();
            }
        };
    }

    public bool ChangesApplied { get; private set; }

    public string? OpenInEditorSql { get; private set; }

    public string CurrentAlterSql => BuildSql();

    public void LoadDefinition(EditableTableDefinition definition)
    {
        _loading = true;
        try
        {
            _original = definition.Clone();
            _tableNameBox.Text = definition.TableName;
            _tableCommentBox.Text = definition.Options.Comment;

            _columnsGrid.Rows.Clear();
            foreach (EditableColumn col in definition.Columns)
            {
                EnsureComboItem(_columnsGrid, "DataType", col.DataType);
                int idx = _columnsGrid.Rows.Add(
                    col.Name,
                    col.DataType,
                    col.PrimaryKey,
                    col.NotNull,
                    col.Unsigned,
                    col.Zerofill,
                    col.AutoIncrement,
                    col.DefaultValue,
                    col.Collation,
                    col.Comment);
                _columnsGrid.Rows[idx].Tag = col.OriginalName ?? col.Name;
            }

            _indexesGrid.Rows.Clear();
            foreach (EditableIndex index in definition.Indexes)
            {
                int idx = _indexesGrid.Rows.Add(
                    index.Name,
                    index.Kind,
                    index.Columns,
                    index.IndexType);
                _indexesGrid.Rows[idx].Tag = index.OriginalName ?? index.Name;
            }

            _fkGrid.Rows.Clear();
            foreach (EditableForeignKey fk in definition.ForeignKeys)
            {
                int idx = _fkGrid.Rows.Add(
                    fk.Name,
                    fk.Columns,
                    fk.ReferencedTable,
                    fk.ReferencedColumns,
                    fk.OnUpdate,
                    fk.OnDelete);
                _fkGrid.Rows[idx].Tag = fk.OriginalName ?? fk.Name;
            }

            _engineBox.Text = definition.Options.Engine;
            _charsetBox.Text = definition.Options.Charset;
            _collationBox.Text = definition.Options.Collation;
            _autoIncrementBox.Text = definition.Options.AutoIncrement;

            int rowFmtIdx = _rowFormatBox.Items.IndexOf(definition.Options.RowFormat.ToUpperInvariant());
            _rowFormatBox.SelectedIndex = rowFmtIdx >= 0 ? rowFmtIdx : 0;
        }
        finally
        {
            _loading = false;
        }

        UpdatePreview();
    }

    private async Task LoadFromServerAsync()
    {
        try
        {
            _statusLabel.Text = $"Loading `{_database}`.`{_initialTable}`...";
            await using MySqlConnection connection = _connection.CreateConnection();
            await connection.OpenAsync();

            EditableTableDefinition definition = await _schemaService.GetTableDefinitionAsync(connection, _database, _initialTable);
            LoadDefinition(definition);
            _statusLabel.Text = $"Loaded {definition.Columns.Count} column(s), {definition.Indexes.Count} index(es), {definition.ForeignKeys.Count} foreign key(s).";
        }
        catch (Exception ex)
        {
            _statusLabel.Text = $"Failed to load table: {ex.Message}";
            MessageBox.Show(this, $"Could not load table metadata:\n{ex.Message}", "Edit Table", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private EditableTableDefinition ReadCurrentDefinition()
    {
        var current = new EditableTableDefinition
        {
            Database = _database,
            TableName = _tableNameBox.Text.Trim(),
            Options = new EditableTableOptions
            {
                Engine = _engineBox.Text.Trim(),
                Charset = _charsetBox.Text.Trim(),
                Collation = _collationBox.Text.Trim(),
                AutoIncrement = _autoIncrementBox.Text.Trim(),
                RowFormat = _rowFormatBox.SelectedItem?.ToString() ?? "DEFAULT",
                Comment = _tableCommentBox.Text
            }
        };

        foreach (DataGridViewRow row in _columnsGrid.Rows)
        {
            if (row.IsNewRow)
            {
                continue;
            }

            string name = row.Cells["Name"].Value?.ToString()?.Trim() ?? string.Empty;
            if (name.Length == 0)
            {
                continue;
            }

            current.Columns.Add(new EditableColumn
            {
                OriginalName = row.Tag as string,
                Name = name,
                DataType = row.Cells["DataType"].Value?.ToString()?.Trim() ?? "VARCHAR(255)",
                PrimaryKey = Convert.ToBoolean(row.Cells["PrimaryKey"].Value ?? false),
                NotNull = Convert.ToBoolean(row.Cells["NotNull"].Value ?? false),
                Unsigned = Convert.ToBoolean(row.Cells["Unsigned"].Value ?? false),
                Zerofill = Convert.ToBoolean(row.Cells["Zerofill"].Value ?? false),
                AutoIncrement = Convert.ToBoolean(row.Cells["AutoIncrement"].Value ?? false),
                DefaultValue = row.Cells["DefaultValue"].Value?.ToString() ?? string.Empty,
                Collation = row.Cells["Collation"].Value?.ToString()?.Trim() ?? string.Empty,
                Comment = row.Cells["Comment"].Value?.ToString() ?? string.Empty
            });
        }

        foreach (DataGridViewRow row in _indexesGrid.Rows)
        {
            if (row.IsNewRow)
            {
                continue;
            }

            string name = row.Cells["Name"].Value?.ToString()?.Trim() ?? string.Empty;
            if (name.Length == 0)
            {
                continue;
            }

            current.Indexes.Add(new EditableIndex
            {
                OriginalName = row.Tag as string,
                Name = name,
                Kind = row.Cells["Kind"].Value?.ToString()?.Trim() ?? "INDEX",
                Columns = row.Cells["Columns"].Value?.ToString()?.Trim() ?? string.Empty,
                IndexType = row.Cells["IndexType"].Value?.ToString()?.Trim() ?? "BTREE"
            });
        }

        foreach (DataGridViewRow row in _fkGrid.Rows)
        {
            if (row.IsNewRow)
            {
                continue;
            }

            string name = row.Cells["Name"].Value?.ToString()?.Trim() ?? string.Empty;
            if (name.Length == 0)
            {
                continue;
            }

            current.ForeignKeys.Add(new EditableForeignKey
            {
                OriginalName = row.Tag as string,
                Name = name,
                Columns = row.Cells["Columns"].Value?.ToString()?.Trim() ?? string.Empty,
                ReferencedTable = row.Cells["ReferencedTable"].Value?.ToString()?.Trim() ?? string.Empty,
                ReferencedColumns = row.Cells["ReferencedColumns"].Value?.ToString()?.Trim() ?? string.Empty,
                OnUpdate = row.Cells["OnUpdate"].Value?.ToString()?.Trim() ?? "RESTRICT",
                OnDelete = row.Cells["OnDelete"].Value?.ToString()?.Trim() ?? "RESTRICT"
            });
        }

        return current;
    }

    private string BuildSql() => TableAlterSqlBuilder.Build(_original, ReadCurrentDefinition(), _defaultDatabase);

    private void UpdatePreview()
    {
        if (_loading)
        {
            return;
        }

        string sql = BuildSql();
        _sqlPreview.Text = string.IsNullOrEmpty(sql) ? "-- No changes." : sql;
        bool hasChanges = !string.IsNullOrEmpty(sql);
        _applyButton.Enabled = _connection.IsConnected && hasChanges;
        _copySqlButton.Enabled = hasChanges;
        _openInEditorButton.Enabled = hasChanges;
    }

    private async Task ApplyChangesAsync()
    {
        string sql = BuildSql();
        if (string.IsNullOrWhiteSpace(sql))
        {
            return;
        }

        if (!_connection.IsConnected)
        {
            _statusLabel.Text = "Not connected.";
            return;
        }

        try
        {
            _applyButton.Enabled = false;
            _statusLabel.Text = "Applying changes...";

            await using MySqlConnection connection = _connection.CreateConnection();
            await connection.OpenAsync();

            await using var command = new MySqlCommand(sql, connection);
            await command.ExecuteNonQueryAsync();

            ChangesApplied = true;
            string newTableName = _tableNameBox.Text.Trim();
            if (!string.IsNullOrWhiteSpace(newTableName))
            {
                Text = $"Edit Table — {_database}.{newTableName}";
            }

            EditableTableDefinition refreshed = await _schemaService.GetTableDefinitionAsync(
                connection,
                _database,
                string.IsNullOrWhiteSpace(newTableName) ? _initialTable : newTableName);
            LoadDefinition(refreshed);

            _statusLabel.Text = "Table changes applied.";
            MessageBox.Show(this, "Table changes applied successfully.", "Edit Table", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            _statusLabel.Text = $"Apply failed: {ex.Message}";
            MessageBox.Show(this, $"Failed to apply changes:\n{ex.Message}", "Edit Table", MessageBoxButtons.OK, MessageBoxIcon.Error);
            UpdatePreview();
        }
    }

    private DataGridView CreateColumnsGrid(ThemePalette palette)
    {
        var grid = CreateBaseGrid(palette);

        grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Name", HeaderText = "Column Name", FillWeight = 130, SortMode = DataGridViewColumnSortMode.NotSortable });

        var typeCol = new DataGridViewComboBoxColumn { Name = "DataType", HeaderText = "Data Type", FillWeight = 120, SortMode = DataGridViewColumnSortMode.NotSortable };
        typeCol.Items.AddRange(CommonTypes);
        grid.Columns.Add(typeCol);

        grid.Columns.Add(new DataGridViewCheckBoxColumn { Name = "PrimaryKey", HeaderText = "PK", FillWeight = 32, SortMode = DataGridViewColumnSortMode.NotSortable });
        grid.Columns.Add(new DataGridViewCheckBoxColumn { Name = "NotNull", HeaderText = "NN", FillWeight = 32, SortMode = DataGridViewColumnSortMode.NotSortable });
        grid.Columns.Add(new DataGridViewCheckBoxColumn { Name = "Unsigned", HeaderText = "UN", FillWeight = 32, SortMode = DataGridViewColumnSortMode.NotSortable });
        grid.Columns.Add(new DataGridViewCheckBoxColumn { Name = "Zerofill", HeaderText = "ZF", FillWeight = 32, SortMode = DataGridViewColumnSortMode.NotSortable });
        grid.Columns.Add(new DataGridViewCheckBoxColumn { Name = "AutoIncrement", HeaderText = "AI", FillWeight = 32, SortMode = DataGridViewColumnSortMode.NotSortable });
        grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "DefaultValue", HeaderText = "Default", FillWeight = 85, SortMode = DataGridViewColumnSortMode.NotSortable });
        grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Collation", HeaderText = "Collation", FillWeight = 95, SortMode = DataGridViewColumnSortMode.NotSortable });
        grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Comment", HeaderText = "Comment", FillWeight = 110, SortMode = DataGridViewColumnSortMode.NotSortable });

        grid.CellValueChanged += (_, e) =>
        {
            if (e.RowIndex >= 0 && e.ColumnIndex >= 0 && grid.Columns[e.ColumnIndex].Name == "DataType")
            {
                string? val = grid.Rows[e.RowIndex].Cells[e.ColumnIndex].Value?.ToString();
                if (!string.IsNullOrWhiteSpace(val))
                {
                    EnsureComboItem(grid, "DataType", val);
                }
            }
            UpdatePreview();
        };

        return grid;
    }

    private DataGridView CreateIndexesGrid(ThemePalette palette)
    {
        var grid = CreateBaseGrid(palette);

        grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Name", HeaderText = "Index Name", FillWeight = 140, SortMode = DataGridViewColumnSortMode.NotSortable });

        var kindCol = new DataGridViewComboBoxColumn { Name = "Kind", HeaderText = "Kind", FillWeight = 90, SortMode = DataGridViewColumnSortMode.NotSortable };
        kindCol.Items.AddRange(new object[] { "INDEX", "UNIQUE", "FULLTEXT", "SPATIAL" });
        grid.Columns.Add(kindCol);

        grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Columns", HeaderText = "Columns (comma-separated)", FillWeight = 200, SortMode = DataGridViewColumnSortMode.NotSortable });

        var typeCol = new DataGridViewComboBoxColumn { Name = "IndexType", HeaderText = "Index Type", FillWeight = 80, SortMode = DataGridViewColumnSortMode.NotSortable };
        typeCol.Items.AddRange(new object[] { "BTREE", "HASH", "RTREE" });
        grid.Columns.Add(typeCol);

        grid.CellValueChanged += (_, _) => UpdatePreview();
        return grid;
    }

    private DataGridView CreateForeignKeysGrid(ThemePalette palette)
    {
        var grid = CreateBaseGrid(palette);

        grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Name", HeaderText = "FK Name", FillWeight = 130, SortMode = DataGridViewColumnSortMode.NotSortable });
        grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Columns", HeaderText = "Columns", FillWeight = 120, SortMode = DataGridViewColumnSortMode.NotSortable });
        grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "ReferencedTable", HeaderText = "Referenced Table", FillWeight = 130, SortMode = DataGridViewColumnSortMode.NotSortable });
        grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "ReferencedColumns", HeaderText = "Referenced Columns", FillWeight = 120, SortMode = DataGridViewColumnSortMode.NotSortable });

        var onUpdateCol = new DataGridViewComboBoxColumn { Name = "OnUpdate", HeaderText = "On Update", FillWeight = 95, SortMode = DataGridViewColumnSortMode.NotSortable };
        onUpdateCol.Items.AddRange(FkActions);
        grid.Columns.Add(onUpdateCol);

        var onDeleteCol = new DataGridViewComboBoxColumn { Name = "OnDelete", HeaderText = "On Delete", FillWeight = 95, SortMode = DataGridViewColumnSortMode.NotSortable };
        onDeleteCol.Items.AddRange(FkActions);
        grid.Columns.Add(onDeleteCol);

        grid.CellValueChanged += (_, _) => UpdatePreview();
        return grid;
    }

    private DataGridView CreateBaseGrid(ThemePalette palette)
    {
        var grid = new DataGridView
        {
            Dock = DockStyle.Fill,
            AllowUserToAddRows = true,
            AllowUserToDeleteRows = true,
            RowHeadersVisible = false,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            MultiSelect = false,
            EditMode = DataGridViewEditMode.EditOnKeystrokeOrF2
        };

        ThemedGrid.Apply(grid, palette);

        grid.DataError += (_, e) =>
        {
            if (e.Exception is ArgumentException)
            {
                e.ThrowException = false;
            }
        };

        grid.CurrentCellDirtyStateChanged += (_, _) =>
        {
            if (grid.IsCurrentCellDirty)
            {
                grid.CommitEdit(DataGridViewDataErrorContexts.Commit);
            }
        };

        grid.UserDeletedRow += (_, _) => UpdatePreview();
        return grid;
    }

    private TabPage CreateOptionsTab(ThemePalette palette)
    {
        var tab = new TabPage("Table Options") { BackColor = palette.Surface, ForeColor = palette.Text, Padding = new Padding(16) };
        var table = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 2,
            RowCount = 5,
            Padding = new Padding(4)
        };
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 140));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        void AddRow(int row, string label, Control control)
        {
            table.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
            table.Controls.Add(new Label { Text = label, AutoSize = true, Padding = new Padding(0, 6, 8, 0) }, 0, row);
            table.Controls.Add(control, 1, row);
        }

        AddRow(0, "Storage Engine:", _engineBox);
        AddRow(1, "Character Set:", _charsetBox);
        AddRow(2, "Collation:", _collationBox);
        AddRow(3, "Auto Increment:", _autoIncrementBox);
        AddRow(4, "Row Format:", _rowFormatBox);

        tab.Controls.Add(table);
        return tab;
    }

    private static FlowLayoutPanel CreateSubToolbar(ThemePalette palette, params (string Text, EventHandler OnClick)[] buttons)
    {
        var panel = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 38,
            Padding = new Padding(6, 5, 6, 4),
            BackColor = palette.SurfaceAlt
        };

        foreach ((string text, EventHandler onClick) in buttons)
        {
            var btn = new Button { Text = text, AutoSize = true, Height = 26, Margin = new Padding(0, 0, 6, 0) };
            btn.Click += onClick;
            panel.Controls.Add(btn);
        }

        return panel;
    }

    private void AddColumnRow()
    {
        _columnsGrid.Rows.Add($"col_{_columnsGrid.Rows.Count}", "VARCHAR(255)", false, false, false, false, false, string.Empty, string.Empty, string.Empty);
        UpdatePreview();
    }

    private void AddIndexRow()
    {
        _indexesGrid.Rows.Add($"idx_{_tableNameBox.Text.Trim()}_{_indexesGrid.Rows.Count}", "INDEX", string.Empty, "BTREE");
        UpdatePreview();
    }

    private void AddForeignKeyRow()
    {
        _fkGrid.Rows.Add($"fk_{_tableNameBox.Text.Trim()}_{_fkGrid.Rows.Count}", string.Empty, string.Empty, string.Empty, "RESTRICT", "RESTRICT");
        UpdatePreview();
    }

    private void DeleteSelectedRow(DataGridView grid)
    {
        if (grid.CurrentRow is null || grid.CurrentRow.IsNewRow)
        {
            return;
        }

        grid.Rows.Remove(grid.CurrentRow);
        UpdatePreview();
    }

    private void MoveSelectedColumn(int delta)
    {
        if (_columnsGrid.CurrentRow is null || _columnsGrid.CurrentRow.IsNewRow)
        {
            return;
        }

        int index = _columnsGrid.CurrentRow.Index;
        int target = index + delta;
        int maxIndex = _columnsGrid.AllowUserToAddRows ? _columnsGrid.Rows.Count - 2 : _columnsGrid.Rows.Count - 1;

        if (target < 0 || target > maxIndex)
        {
            return;
        }

        DataGridViewRow row = _columnsGrid.Rows[index];
        _loading = true;
        try
        {
            _columnsGrid.Rows.RemoveAt(index);
            _columnsGrid.Rows.Insert(target, row);
            _columnsGrid.CurrentCell = _columnsGrid.Rows[target].Cells[0];
        }
        finally
        {
            _loading = false;
        }

        UpdatePreview();
    }

    private static void EnsureComboItem(DataGridView grid, string columnName, string value)
    {
        if (string.IsNullOrWhiteSpace(value) || grid.Columns[columnName] is not DataGridViewComboBoxColumn col)
        {
            return;
        }

        if (!col.Items.Contains(value))
        {
            col.Items.Add(value);
        }
    }
}
