using System.Data;
using System.Drawing;
using System.Text;
using System.Windows.Forms;
using MySqlQueryBrowser.App;
using MySqlQueryBrowser.Services;

namespace MySqlQueryBrowser.Forms;

public sealed class NewTableForm : Form
{
    private readonly ConnectionService _connection;
    private readonly string? _defaultDatabase;
    private readonly ComboBox _charset;
    private readonly DataGridView _grid;
    private readonly TextBox _tableName;
    private readonly ComboBox _database;
    private readonly TextBox _preview;
    private readonly Button _createButton;
    private readonly Label _status;

    private static readonly string[] CommonTypes =
    {
        "INT", "BIGINT", "SMALLINT", "TINYINT", "VARCHAR", "CHAR", "TEXT", "MEDIUMTEXT", "LONGTEXT",
        "DECIMAL", "FLOAT", "DOUBLE", "DATE", "DATETIME", "TIMESTAMP", "TIME", "YEAR", "BLOB",
        "JSON", "BOOLEAN", "UUID"
    };

    public NewTableForm(ConnectionService connection, string? database = null, string? defaultDatabase = null)
    {
        _connection = connection;
        _defaultDatabase = defaultDatabase;

        Text = "Create table";
        StartPosition = FormStartPosition.CenterParent;
        Size = new Size(1000, 640);
        MinimumSize = new Size(820, 520);
        Font = Theme.UiFont(9f);

        _database = new ComboBox { DropDownStyle = ComboBoxStyle.DropDown, Width = 220 };
        _database.Text = database ?? string.Empty;

        _tableName = new TextBox { Width = 220 };

        _grid = new DataGridView
        {
            Dock = DockStyle.Fill,
            AllowUserToAddRows = true,
            AllowUserToDeleteRows = true,
            RowHeadersVisible = false,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
            EditMode = DataGridViewEditMode.EditOnKeystrokeOrF2
        };

        _grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "Name",
            HeaderText = "Column",
            FillWeight = 140,
            SortMode = DataGridViewColumnSortMode.NotSortable
        });

        var typeColumn = new DataGridViewComboBoxColumn
        {
            Name = "Type",
            HeaderText = "Type",
            FillWeight = 80,
            SortMode = DataGridViewColumnSortMode.NotSortable
        };

        typeColumn.Items.Add(string.Empty);
        typeColumn.Items.AddRange(CommonTypes);
        _grid.Columns.Add(typeColumn);

        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Length", HeaderText = "Length", FillWeight = 50, SortMode = DataGridViewColumnSortMode.NotSortable });
        _grid.Columns.Add(new DataGridViewCheckBoxColumn { Name = "Nullable", HeaderText = "Nullable", FillWeight = 50, SortMode = DataGridViewColumnSortMode.NotSortable });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Default", HeaderText = "Default", FillWeight = 70, SortMode = DataGridViewColumnSortMode.NotSortable });
        _grid.Columns.Add(new DataGridViewCheckBoxColumn { Name = "PrimaryKey", HeaderText = "PK", FillWeight = 35, SortMode = DataGridViewColumnSortMode.NotSortable });
        _grid.Columns.Add(new DataGridViewCheckBoxColumn { Name = "AutoIncrement", HeaderText = "AI", FillWeight = 35, SortMode = DataGridViewColumnSortMode.NotSortable });

        // A custom type that is not in the suggestion list must not raise a validation error.
        _grid.DataError += (_, e) =>
        {
            if (e.Exception is ArgumentException)
            {
                e.ThrowException = false;
            }
        };

        _grid.CellValueChanged += OnCellValueChanged;

        _grid.Rows.Add("id", "INT", "", false, "", true, true);
        _grid.Rows.Add("name", "VARCHAR", "255", false, "", false, false);

        _preview = new TextBox
        {
            Dock = DockStyle.Fill,
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Both,
            Font = Theme.MonoFont(9.5f),
            BackColor = ThemeManager.Current.EditorBg,
            ForeColor = ThemeManager.Current.EditorFg,
            BorderStyle = BorderStyle.None
        };

        _status = new Label { Dock = DockStyle.Bottom, Height = 26, TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(10, 0, 0, 0) };

        _charset = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 130 };
        _charset.Items.AddRange(new object[] { "utf8", "utf8mb4", "latin1", "ascii", "ucs2" });
        _charset.SelectedIndex = 0;

        var header = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 44, Padding = new Padding(10, 8, 10, 8) };
        header.Controls.Add(new Label { Text = "Database:", AutoSize = true, Padding = new Padding(0, 5, 6, 0) });
        header.Controls.Add(_database);
        header.Controls.Add(new Label { Text = "Table:", AutoSize = true, Padding = new Padding(14, 5, 6, 0) });
        header.Controls.Add(_tableName);
        header.Controls.Add(new Label { Text = "Charset:", AutoSize = true, Padding = new Padding(14, 5, 6, 0) });
        header.Controls.Add(_charset);

        var toolbar = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 46, Padding = new Padding(10, 8, 10, 8) };

        _createButton = new Button { Text = "Create table", Size = new Size(110, 28) };
        _createButton.Click += async (_, _) => await CreateTableAsync();

        var copyButton = new Button { Text = "Copy SQL", Size = new Size(90, 28) };
        copyButton.Click += (_, _) => App.SafeClipboard.SetText(BuildSql());

        var close = new Button { Text = "Close", DialogResult = DialogResult.Cancel, Size = new Size(84, 28) };

        toolbar.Controls.Add(_createButton);
        toolbar.Controls.Add(copyButton);
        toolbar.Controls.Add(close);

        var previewPanel = new Panel { Dock = DockStyle.Bottom, Height = 190 };
        previewPanel.Controls.Add(_preview);

        _tableName.TextChanged += (_, _) => UpdatePreview();
        _database.TextChanged += (_, _) => UpdatePreview();
        _charset.SelectedIndexChanged += (_, _) => UpdatePreview();

        Shown += async (_, _) => await DetectServerCharsetAsync();

        Controls.Add(_grid);
        Controls.Add(previewPanel);
        Controls.Add(header);
        Controls.Add(toolbar);
        Controls.Add(_status);

        UpdatePreview();
    }

    /// <summary>
    /// Uses the server's own character set so the generated DDL is valid on the
    /// connected server (utf8mb4 does not exist before MySQL 5.5.3).
    /// </summary>
    private async Task DetectServerCharsetAsync()
    {
        if (!_connection.IsConnected)
        {
            return;
        }

        try
        {
            await using MySqlConnector.MySqlConnection connection = _connection.CreateConnection();
            await connection.OpenAsync();

            await using var command = new MySqlConnector.MySqlCommand("SELECT @@character_set_server;", connection);
            object? value = await command.ExecuteScalarAsync();

            if (value is null)
            {
                return;
            }

            string charset = value.ToString() ?? "utf8";

            if (!_charset.Items.Contains(charset))
            {
                _charset.Items.Add(charset);
            }

            _charset.SelectedItem = charset;
        }
        catch (Exception ex)
        {
            _status.Text = $"Could not read the server character set: {ex.Message}";
        }
    }

    private void OnCellValueChanged(object? sender, DataGridViewCellEventArgs e)
    {
        if (e.RowIndex < 0 || e.ColumnIndex < 0)
        {
            return;
        }

        if (_grid.Columns[e.ColumnIndex].Name == "Type")
        {
            string? value = _grid.Rows[e.RowIndex].Cells[e.ColumnIndex].Value?.ToString();

            if (!string.IsNullOrWhiteSpace(value) && _grid.Columns[e.ColumnIndex] is DataGridViewComboBoxColumn typeColumn)
            {
                if (!typeColumn.Items.Contains(value))
                {
                    typeColumn.Items.Add(value);
                }
            }
        }

        UpdatePreview();
    }

    private void UpdatePreview()
    {
        _preview.Text = BuildSql();
        _createButton.Enabled = _connection.IsConnected && _database.Text.Trim().Length > 0 && _tableName.Text.Trim().Length > 0;
    }

    private string BuildSql()
    {
        string database = _database.Text.Trim();
        string table = _tableName.Text.Trim();

        bool isDefault = !string.IsNullOrEmpty(database) &&
                          string.Equals(database, _defaultDatabase, StringComparison.OrdinalIgnoreCase);

        string qualifiedTable = isDefault
            ? $"`{table.Replace("`", "``")}`"
            : $"`{database.Replace("`", "``")}`.`{table.Replace("`", "``")}`";

        StringBuilder builder = new();

        builder.AppendLine($"CREATE TABLE {qualifiedTable} (");

        List<string> definitions = new();
        List<string> primaryKeys = new();

        foreach (DataGridViewRow row in _grid.Rows)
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

            string type = row.Cells["Type"].Value?.ToString()?.Trim() ?? string.Empty;
            string length = row.Cells["Length"].Value?.ToString()?.Trim() ?? string.Empty;
            bool nullable = Convert.ToBoolean(row.Cells["Nullable"].Value ?? false);
            bool primaryKey = Convert.ToBoolean(row.Cells["PrimaryKey"].Value ?? false);
            bool autoIncrement = Convert.ToBoolean(row.Cells["AutoIncrement"].Value ?? false);
            string defaultValue = row.Cells["Default"].Value?.ToString()?.Trim() ?? string.Empty;

            StringBuilder definition = new();
            definition.Append($"  `{name.Replace("`", "``")}` {type}");

            if (length.Length > 0 && (type.Equals("VARCHAR", StringComparison.OrdinalIgnoreCase) || type.Equals("CHAR", StringComparison.OrdinalIgnoreCase) || type.Equals("DECIMAL", StringComparison.OrdinalIgnoreCase)))
            {
                definition.Append($"({length})");
            }

            definition.Append(nullable ? " NULL" : " NOT NULL");

            if (autoIncrement)
            {
                definition.Append(" AUTO_INCREMENT");
            }

            if (defaultValue.Length > 0)
            {
                definition.Append($" DEFAULT {defaultValue}");
            }

            definitions.Add(definition.ToString());

            if (primaryKey)
            {
                primaryKeys.Add(name);
            }
        }

        if (primaryKeys.Count > 0)
        {
            definitions.Add($"  PRIMARY KEY ({string.Join(", ", primaryKeys.Select(k => $"`{k.Replace("`", "``")}`"))})");
        }

        builder.AppendLine(string.Join(",\r\n", definitions));
        builder.Append(") ENGINE=InnoDB");

        string charset = _charset.SelectedItem?.ToString() ?? "utf8";

        if (charset.Length > 0)
        {
            builder.Append($" DEFAULT CHARSET={charset}");
        }

        builder.Append(';');

        return builder.ToString();
    }

    private async Task CreateTableAsync()
    {
        string sql = BuildSql();

        if (!_connection.IsConnected)
        {
            _status.Text = "Not connected.";
            return;
        }

        try
        {
            await using MySqlConnector.MySqlConnection connection = _connection.CreateConnection();
            await connection.OpenAsync();

            await using var command = new MySqlConnector.MySqlCommand(sql, connection);
            await command.ExecuteNonQueryAsync();

            _status.Text = $"Created '{_database.Text.Trim()}.{_tableName.Text.Trim()}'.";
            MessageBox.Show(this, _status.Text, "Create table", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            _status.Text = $"Failed to create table: {ex.Message}";
            MessageBox.Show(this, ex.Message, "Create table", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }
}
