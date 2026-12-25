using System.Data;
using System.Drawing;
using System.Windows.Forms;
using MySqlQueryBrowser.App;
using MySqlQueryBrowser.Services;

namespace MySqlQueryBrowser.Forms;

public sealed class ServerDashboardForm : Form
{
    private readonly ConnectionService _connection;
    private readonly ListView _summary;
    private readonly DataGridView _status;
    private readonly TextBox _variableFilter;
    private readonly DataGridView _variables;
    private readonly Label _statusText;
    private readonly TabControl _tabs;
    private readonly DataGridView _grants;

    public ServerDashboardForm(ConnectionService connection)
    {
        _connection = connection;

        Text = "Server dashboard";
        StartPosition = FormStartPosition.CenterParent;
        Size = new Size(1020, 700);
        MinimumSize = new Size(760, 520);
        Font = Theme.UiFont(9f);

        _summary = new ListView
        {
            Dock = DockStyle.Fill,
            View = View.Details,
            FullRowSelect = true,
            GridLines = false,
            HeaderStyle = ColumnHeaderStyle.Nonclickable
        };
        _summary.Columns.Add("Metric", 240);
        _summary.Columns.Add("Value", 300);

        _status = new DataGridView
        {
            Dock = DockStyle.Fill,
            ReadOnly = true,
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            RowHeadersVisible = false,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill
        };

        _variableFilter = new TextBox { Width = 200 };
        _variableFilter.TextChanged += (_, _) => ApplyVariableFilter();

        _variables = new DataGridView
        {
            Dock = DockStyle.Fill,
            ReadOnly = true,
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            RowHeadersVisible = false,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill
        };

        _statusText = new Label { Dock = DockStyle.Bottom, Height = 26, TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(10, 0, 0, 0) };

        var tabs = new TabControl { Dock = DockStyle.Fill };
        _tabs = tabs;
        var summaryPage = new TabPage("Summary");
        var statusPage = new TabPage("Status");
        var variablesPage = new TabPage("Variables");
        var enginePage = new TabPage("Engine");
        var grantsPage = new TabPage("Users & Grants");

        summaryPage.Controls.Add(_summary);
        statusPage.Controls.Add(_status);

        var variableToolbar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 38, Padding = new Padding(8, 5, 8, 5) };
        variableToolbar.Controls.Add(new Label { Text = "Filter:", AutoSize = true, Padding = new Padding(0, 5, 6, 0) });
        variableToolbar.Controls.Add(_variableFilter);
        variablesPage.Controls.Add(_variables);
        variablesPage.Controls.Add(variableToolbar);

        enginePage.Controls.Add(new TextBox
        {
            Dock = DockStyle.Fill,
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Both,
            Font = Theme.MonoFont(9f),
            BackColor = ThemeManager.Current.EditorBg,
            ForeColor = ThemeManager.Current.EditorFg,
            BorderStyle = BorderStyle.None
        });

        _grants = new DataGridView
        {
            Dock = DockStyle.Fill,
            ReadOnly = true,
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            RowHeadersVisible = false,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill
        };

        grantsPage.Controls.Add(_grants);

        tabs.TabPages.Add(summaryPage);
        tabs.TabPages.Add(statusPage);
        tabs.TabPages.Add(variablesPage);
        tabs.TabPages.Add(enginePage);
        tabs.TabPages.Add(grantsPage);

        var refresh = new Button { Text = "Refresh", Size = new Size(84, 26) };
        refresh.Click += async (_, _) => await LoadAsync();

        var toolbar2 = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 40, Padding = new Padding(10, 6, 10, 6) };
        toolbar2.Controls.Add(refresh);

        Controls.Add(tabs);
        Controls.Add(toolbar2);
        Controls.Add(_statusText);

        Shown += async (_, _) => await LoadAsync();
    }

    private async Task LoadAsync()
    {
        if (!_connection.IsConnected)
        {
            _statusText.Text = "Not connected.";
            return;
        }

        try
        {
            await using MySqlConnector.MySqlConnection connection = _connection.CreateConnection();
            await connection.OpenAsync();

            await LoadSummaryAsync(connection);
            await LoadStatusAsync(connection);
            await LoadVariablesAsync(connection);
            await LoadEngineAsync(connection);
            await LoadGrantsAsync(connection);

            _statusText.Text = $"Updated {DateTime.Now:HH:mm:ss}.";
        }
        catch (Exception ex)
        {
            _statusText.Text = $"Failed to load dashboard: {ex.Message}";
        }
    }

    private async Task LoadSummaryAsync(MySqlConnector.MySqlConnection connection)
    {
        _summary.Items.Clear();

        async Task<string?> ScalarAsync(string sql)
        {
            await using var command = new MySqlConnector.MySqlCommand(sql, connection);
            object? value = await command.ExecuteScalarAsync();
            return value is null or DBNull ? null : Convert.ToString(value);
        }

        var metrics = new (string Name, string Sql)[]
        {
            ("Server version", "SELECT VERSION()"),
            ("Host", "SELECT @@hostname"),
            ("Port", "SELECT @@port"),
            ("Data directory", "SELECT @@datadir"),
            ("Character set", "SELECT @@character_set_server"),
            ("Collation", "SELECT @@collation_server"),
            ("Uptime", "SELECT CONCAT(FLOOR(TIME_TO_SEC(TIMEDIFF(NOW(), VARIABLE_VALUE))/3600), 'h ', LPAD(FLOOR(MOD(TIME_TO_SEC(TIMEDIFF(NOW(), VARIABLE_VALUE)),3600)/60),2,'0'), 'm') FROM information_schema.GLOBAL_STATUS WHERE VARIABLE_NAME = 'UPTIME'"),
            ("Threads connected", "SELECT VARIABLE_VALUE FROM information_schema.GLOBAL_STATUS WHERE VARIABLE_NAME = 'THREADS_CONNECTED'"),
            ("Threads running", "SELECT VARIABLE_VALUE FROM information_schema.GLOBAL_STATUS WHERE VARIABLE_NAME = 'THREADS_RUNNING'"),
            ("Max connections", "SELECT @@max_connections"),
            ("Open tables", "SELECT VARIABLE_VALUE FROM information_schema.GLOBAL_STATUS WHERE VARIABLE_NAME = 'OPEN_TABLES'"),
            ("Queries executed", "SELECT VARIABLE_VALUE FROM information_schema.GLOBAL_STATUS WHERE VARIABLE_NAME = 'QUESTIONS'"),
            ("Slow queries", "SELECT VARIABLE_VALUE FROM information_schema.GLOBAL_STATUS WHERE VARIABLE_NAME = 'SLOW_QUERIES'"),
            ("Aborted connections", "SELECT VARIABLE_VALUE FROM information_schema.GLOBAL_STATUS WHERE VARIABLE_NAME = 'ABORTED_CONNECTS'"),
            ("Default engine", "SELECT @@default_storage_engine"),
            ("Default character set", "SELECT @@character_set_server")
        };

        foreach ((string name, string sql) in metrics)
        {
            string? value;

            try
            {
                value = await ScalarAsync(sql);
            }
            catch (Exception)
            {
                // Some server variables do not exist on older MySQL versions.
                continue;
            }

            if (value is null)
            {
                continue;
            }

            ListViewItem item = new(name);
            item.SubItems.Add(value);
            _summary.Items.Add(item);
        }
    }

    private async Task LoadStatusAsync(MySqlConnector.MySqlConnection connection)
    {
        await using var command = new MySqlConnector.MySqlCommand("SHOW GLOBAL STATUS;", connection);
        await using var reader = await command.ExecuteReaderAsync();

        var table = new DataTable("status");
        table.Load(reader);

        _status.DataSource = table;
        ThemedGrid.Apply(_status, ThemeManager.Current);
    }

    private DataTable _variableSource = new();

    private async Task LoadVariablesAsync(MySqlConnector.MySqlConnection connection)
    {
        await using var command = new MySqlConnector.MySqlCommand("SHOW GLOBAL VARIABLES;", connection);
        await using var reader = await command.ExecuteReaderAsync();

        _variableSource = new DataTable("variables");
        _variableSource.Load(reader);

        ApplyVariableFilter();
    }

    private void ApplyVariableFilter()
    {
        string filter = _variableFilter.Text.Trim();

        if (filter.Length == 0)
        {
            _variables.DataSource = _variableSource;
            return;
        }

        DataView view = _variableSource.DefaultView;
        view.RowFilter = $"Variable_name LIKE '%{filter.Replace("'", "''")}%'";
        _variables.DataSource = view;
    }

    private async Task LoadGrantsAsync(MySqlConnector.MySqlConnection connection)
    {
        DataTable table = new("grants");

        try
        {
            await using var command = new MySqlConnector.MySqlCommand("SHOW GRANTS FOR CURRENT_USER();", connection);
            await using var reader = await command.ExecuteReaderAsync();
            table.Load(reader);
        }
        catch (Exception ex)
        {
            table.Columns.Add("Info", typeof(string));
            table.Rows.Add(ex.Message);
        }

        _grants.DataSource = table;
        ThemedGrid.Apply(_grants, ThemeManager.Current);
    }

    private async Task LoadEngineAsync(MySqlConnector.MySqlConnection connection)
    {
        var engine = new TextBox
        {
            Dock = DockStyle.Fill,
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Both,
            Font = Theme.MonoFont(9f),
            BackColor = ThemeManager.Current.EditorBg,
            ForeColor = ThemeManager.Current.EditorFg,
            BorderStyle = BorderStyle.None
        };

        try
        {
            await using var command = new MySqlConnector.MySqlCommand("SHOW ENGINE INNODB STATUS;", connection);
            object? value = await command.ExecuteScalarAsync();
            engine.Text = value?.ToString() ?? string.Empty;
        }
        catch (Exception ex)
        {
            engine.Text = ex.Message;
        }

        if (_tabs.TabPages["Engine"] is TabPage enginePage)
        {
            enginePage.Controls.Clear();
            enginePage.Controls.Add(engine);
        }
    }
}
