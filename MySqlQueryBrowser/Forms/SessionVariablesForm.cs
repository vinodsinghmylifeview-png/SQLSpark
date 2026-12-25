using System.Data;
using System.Drawing;
using System.Windows.Forms;
using MySqlQueryBrowser.App;
using MySqlQueryBrowser.Services;

namespace MySqlQueryBrowser.Forms;

public sealed class SessionVariablesForm : Form
{
    private readonly ConnectionService _connection;
    private readonly DataGridView _grid;
    private readonly TextBox _filter;
    private readonly TextBox _name;
    private readonly TextBox _value;
    private readonly Label _status;
    private DataTable _source = new();

    public SessionVariablesForm(ConnectionService connection)
    {
        _connection = connection;

        Text = "Session variables";
        StartPosition = FormStartPosition.CenterParent;
        Size = new Size(940, 560);
        MinimumSize = new Size(700, 400);
        Font = Theme.UiFont(9f);

        _grid = new DataGridView
        {
            Dock = DockStyle.Fill,
            ReadOnly = true,
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            RowHeadersVisible = false,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill
        };

        _filter = new TextBox { Width = 200 };
        _filter.TextChanged += (_, _) => ApplyFilter();

        var toolbar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 42, Padding = new Padding(10, 7, 10, 7) };

        var refresh = new Button { Text = "Refresh", Size = new Size(84, 26) };
        refresh.Click += async (_, _) => await LoadAsync();

        toolbar.Controls.Add(new Label { Text = "Filter:", AutoSize = true, Padding = new Padding(0, 6, 6, 0) });
        toolbar.Controls.Add(_filter);
        toolbar.Controls.Add(refresh);

        _name = new TextBox { Width = 220 };
        _value = new TextBox { Width = 260 };

        var setPanel = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 92, Padding = new Padding(10, 6, 10, 6) };
        setPanel.Controls.Add(new Label { Text = "Set:", AutoSize = true, Padding = new Padding(0, 6, 6, 0) });
        setPanel.Controls.Add(_name);
        setPanel.Controls.Add(_value);
        var setButton = new Button { Text = "Apply", Size = new Size(80, 26) };
        setButton.Click += async (_, _) => await ApplyValueAsync();
        setPanel.Controls.Add(setButton);

        _status = new Label { Dock = DockStyle.Bottom, Height = 26, TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(10, 0, 0, 0) };

        Controls.Add(_grid);
        Controls.Add(setPanel);
        Controls.Add(_status);
        Controls.Add(toolbar);

        Shown += async (_, _) => await LoadAsync();
    }

    private async Task LoadAsync()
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

            await using var command = new MySqlConnector.MySqlCommand("SHOW SESSION VARIABLES;", connection);
            await using var reader = await command.ExecuteReaderAsync();

            _source = new DataTable("variables");
            _source.Load(reader);

            ApplyFilter();
            _status.Text = $"{_source.Rows.Count} variable(s).";
        }
        catch (Exception ex)
        {
            _status.Text = $"Failed to read variables: {ex.Message}";
        }
    }

    private void ApplyFilter()
    {
        string filter = _filter.Text.Trim();

        if (filter.Length == 0)
        {
            _grid.DataSource = _source;
            return;
        }

        DataView view = _source.DefaultView;
        view.RowFilter = $"Variable_name LIKE '%{filter.Replace("'", "''")}%'";
        _grid.DataSource = view;
    }

    private async Task ApplyValueAsync()
    {
        string name = _name.Text.Trim();

        if (name.Length == 0)
        {
            _status.Text = "Enter a variable name.";
            return;
        }

        if (!_connection.IsConnected)
        {
            _status.Text = "Not connected.";
            return;
        }

        try
        {
            await using MySqlConnector.MySqlConnection connection = _connection.CreateConnection();
            await connection.OpenAsync();

            await using var command = new MySqlConnector.MySqlCommand($"SET SESSION `{name.Replace("`", "``")}` = @value;", connection);
            command.Parameters.AddWithValue("@value", _value.Text);
            await command.ExecuteNonQueryAsync();

            _status.Text = $"Applied {name}.";
            await LoadAsync();
        }
        catch (Exception ex)
        {
            _status.Text = $"Could not set variable: {ex.Message}";
        }
    }
}
