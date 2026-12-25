using System.Data;
using System.Drawing;
using System.Windows.Forms;
using MySqlQueryBrowser.App;
using MySqlQueryBrowser.Services;

namespace MySqlQueryBrowser.Forms;

public sealed class ProcessListForm : Form
{
    private readonly ConnectionService _connection;
    private readonly DataGridView _grid;
    private readonly Label _status;
    private readonly Button _refresh;
    private readonly Button _kill;
    private readonly CheckBox _autoRefresh;
    private readonly System.Windows.Forms.Timer _timer;

    public ProcessListForm(ConnectionService connection)
    {
        _connection = connection;

        Text = "Server processes";
        StartPosition = FormStartPosition.CenterParent;
        Size = new Size(980, 520);
        MinimumSize = new Size(700, 380);
        Font = Theme.UiFont(9f);

        _grid = new DataGridView
        {
            Dock = DockStyle.Fill,
            ReadOnly = true,
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            RowHeadersVisible = false,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect
        };

        _status = new Label { Dock = DockStyle.Bottom, Height = 26, TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(10, 0, 0, 0) };

        var toolbar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 42, Padding = new Padding(10, 7, 10, 7) };

        _refresh = new Button { Text = "Refresh", Size = new Size(84, 26) };
        _refresh.Click += async (_, _) => await RefreshAsync();

        _kill = new Button { Text = "Kill selected", Size = new Size(100, 26) };
        _kill.Click += async (_, _) => await KillSelectedAsync();

        _autoRefresh = new CheckBox { Text = "Auto refresh (2s)", AutoSize = true };
        _timer = new System.Windows.Forms.Timer { Interval = 2000 };
        _autoRefresh.CheckedChanged += (_, _) => _timer.Enabled = _autoRefresh.Checked;

        toolbar.Controls.Add(_refresh);
        toolbar.Controls.Add(_kill);
        toolbar.Controls.Add(_autoRefresh);

        _timer.Tick += async (_, _) => await RefreshAsync(silent: true);

        Controls.Add(_grid);
        Controls.Add(_status);
        Controls.Add(toolbar);

        Shown += async (_, _) => await RefreshAsync();
        FormClosed += (_, _) => _timer.Dispose();
    }

    private async Task RefreshAsync(bool silent = false)
    {
        if (!_connection.IsConnected)
        {
            _status.Text = "Not connected.";
            return;
        }

        try
        {
            await using MySqlConnector.MySqlConnection connection = _connection.CreateConnection();
            await connection.OpenAsync();

            await using var command = new MySqlConnector.MySqlCommand("SHOW FULL PROCESSLIST;", connection);
            await using var reader = await command.ExecuteReaderAsync();

            var table = new DataTable("processlist");
            table.Load(reader);

            _grid.DataSource = table;
            ThemedGrid.Apply(_grid, ThemeManager.Current);

            _status.Text = $"{table.Rows.Count} process(es).";
        }
        catch (Exception ex)
        {
            if (!silent)
            {
                _status.Text = $"Failed to read process list: {ex.Message}";
            }
        }
    }

    private async Task KillSelectedAsync()
    {
        if (_grid.CurrentRow?.Cells["Id"].Value is null)
        {
            return;
        }

        if (!int.TryParse(_grid.CurrentRow.Cells["Id"].Value.ToString(), out int processId))
        {
            return;
        }

        if (MessageBox.Show(this, $"Kill process {processId}?", "Kill", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
        {
            return;
        }

        try
        {
            await using MySqlConnector.MySqlConnection connection = _connection.CreateConnection();
            await connection.OpenAsync();
            await using var command = new MySqlConnector.MySqlCommand($"KILL {processId};", connection);
            await command.ExecuteNonQueryAsync();

            _status.Text = $"Killed process {processId}.";
            await RefreshAsync();
        }
        catch (Exception ex)
        {
            _status.Text = $"Could not kill process: {ex.Message}";
        }
    }
}
