using System.Drawing;
using System.Windows.Forms;
using MySqlQueryBrowser.App;
using MySqlQueryBrowser.Services;

namespace MySqlQueryBrowser.Forms;

public sealed class ConnectionProfilesForm : Form
{
    private readonly ConnectionProfileService _service;
    private readonly ListBox _list;
    private readonly TextBox _name;
    private readonly TextBox _host;
    private readonly NumericUpDown _port;
    private readonly TextBox _user;
    private readonly TextBox _password;
    private readonly TextBox _database;
    private readonly ComboBox _sslMode;
    private readonly NumericUpDown _connectTimeout;
    private readonly NumericUpDown _commandTimeout;
    private readonly CheckBox _allowPublicKey;
    private readonly Label _status;
    private readonly Button _testButton;

    public ConnectionProfilesForm(ConnectionProfileService service)
    {
        _service = service;

        Text = "Connection profiles";
        StartPosition = FormStartPosition.CenterParent;
        MinimumSize = new Size(760, 560);
        Size = new Size(860, 640);
        Font = Theme.UiFont(9f);

        _list = new ListBox
        {
            Dock = DockStyle.Fill,
            Font = Theme.UiFont(9.5f),
            DisplayMember = nameof(ConnectionProfile.DisplayName)
        };
        _list.SelectedIndexChanged += (_, _) => LoadSelected();

        _name = new TextBox();
        _host = new TextBox();
        _port = new NumericUpDown { Minimum = 1, Maximum = 65535, Value = 3306 };
        _user = new TextBox();
        _password = new TextBox { UseSystemPasswordChar = true };
        _database = new TextBox();
        _sslMode = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
        _sslMode.Items.AddRange(new object[] { "Preferred", "Required", "VerifyCA", "VerifyFull", "None" });
        _sslMode.SelectedIndex = 0;
        _connectTimeout = new NumericUpDown { Minimum = 1, Maximum = 600, Value = 15 };
        _commandTimeout = new NumericUpDown { Minimum = 1, Maximum = 3600, Value = 60 };
        _allowPublicKey = new CheckBox { Text = "Allow public key retrieval (MySQL 8 caching_sha2_password)", AutoSize = true };

        _status = new Label { AutoSize = false, Dock = DockStyle.Bottom, Height = 26, TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(10, 0, 0, 0) };
        _testButton = new Button { Text = "Test connection", Size = new Size(120, 28) };
        _testButton.Click += async (_, _) => await TestConnectionAsync();

        var editor = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 300,
            ColumnCount = 2,
            Padding = new Padding(10)
        };
        editor.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 150));
        editor.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        void AddRow(string label, Control control, int row)
        {
            editor.Controls.Add(new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left }, 0, row);
            control.Anchor = AnchorStyles.Left | AnchorStyles.Right;
            editor.Controls.Add(control, 1, row);
        }

        AddRow("Name", _name, 0);
        AddRow("Host", _host, 1);
        AddRow("Port", _port, 2);
        AddRow("User", _user, 3);
        AddRow("Password", _password, 4);
        AddRow("Default database", _database, 5);
        AddRow("SSL mode", _sslMode, 6);
        AddRow("Connect timeout (s)", _connectTimeout, 7);
        AddRow("Command timeout (s)", _commandTimeout, 8);
        editor.Controls.Add(_allowPublicKey, 1, 9);

        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            Height = 44,
            FlowDirection = FlowDirection.RightToLeft,
            Padding = new Padding(8)
        };

        var close = new Button { Text = "Close", DialogResult = DialogResult.Cancel, Size = new Size(84, 28) };
        var save = new Button { Text = "Save", Size = new Size(84, 28) };
        save.Click += (_, _) => Save();

        var delete = new Button { Text = "Delete", Size = new Size(84, 28) };
        delete.Click += (_, _) => DeleteSelected();

        var duplicate = new Button { Text = "Duplicate", Size = new Size(90, 28) };
        duplicate.Click += (_, _) => DuplicateSelected();

        buttons.Controls.Add(close);
        buttons.Controls.Add(save);
        buttons.Controls.Add(delete);
        buttons.Controls.Add(duplicate);
        buttons.Controls.Add(_testButton);

        var left = new Panel { Dock = DockStyle.Fill, Padding = new Padding(10, 10, 5, 10) };
        left.Controls.Add(_list);

        var right = new Panel { Dock = DockStyle.Right, Width = 520, Padding = new Padding(5, 10, 10, 10) };
        right.Controls.Add(editor);
        right.Controls.Add(_status);

        Controls.Add(left);
        Controls.Add(right);
        Controls.Add(buttons);

        RefreshList();
    }

    private void RefreshList(bool selectNone = false)
    {
        int previous = _list.SelectedIndex;

        _list.BeginUpdate();
        try
        {
            _list.Items.Clear();
            foreach (ConnectionProfile profile in _service.Profiles)
            {
                _list.Items.Add(profile);
            }

            if (selectNone)
            {
                _list.SelectedIndex = -1;
            }
            else if (previous >= 0 && previous < _list.Items.Count)
            {
                _list.SelectedIndex = previous;
            }
            else if (_list.Items.Count > 0)
            {
                _list.SelectedIndex = 0;
            }
        }
        finally
        {
            _list.EndUpdate();
        }
    }

    private void ClearEditor()
    {
        _list.SelectedIndex = -1;
        _name.Clear();
        _host.Clear();
        _port.Value = 3306;
        _user.Clear();
        _password.Clear();
        _database.Clear();
        _sslMode.SelectedIndex = 0;
        _connectTimeout.Value = 15;
        _commandTimeout.Value = 60;
        _allowPublicKey.Checked = false;
        _name.Focus();
    }

    private void LoadSelected()
    {
        if (_list.SelectedItem is not ConnectionProfile profile)
        {
            return;
        }

        _name.Text = profile.Name;
        _host.Text = profile.Host;
        _port.Value = Math.Clamp(profile.Port, 1, 65535);
        _user.Text = profile.User;
        _password.Text = profile.GetPassword();
        _database.Text = profile.Database ?? string.Empty;
        _sslMode.SelectedItem = profile.SslMode;
        _sslMode.SelectedIndex = _sslMode.SelectedIndex < 0 ? 0 : _sslMode.SelectedIndex;
        _connectTimeout.Value = Math.Clamp(profile.ConnectionTimeout, 1, 600);
        _commandTimeout.Value = Math.Clamp(profile.CommandTimeout, 1, 3600);
        _allowPublicKey.Checked = profile.AllowPublicKeyRetrieval;
    }

    private ConnectionProfile ReadEditor()
    {
        ConnectionProfile profile = _list.SelectedItem as ConnectionProfile ?? new ConnectionProfile();

        profile.Name = string.IsNullOrWhiteSpace(_name.Text) ? $"{_user.Text}@{_host.Text}" : _name.Text.Trim();
        profile.Host = _host.Text.Trim();
        profile.Port = (uint)_port.Value;
        profile.User = _user.Text.Trim();
        profile.Database = string.IsNullOrWhiteSpace(_database.Text) ? null : _database.Text.Trim();
        profile.SslMode = _sslMode.SelectedItem?.ToString() ?? "Preferred";
        profile.ConnectionTimeout = (uint)_connectTimeout.Value;
        profile.CommandTimeout = (uint)_commandTimeout.Value;
        profile.AllowPublicKeyRetrieval = _allowPublicKey.Checked;
        profile.SetPassword(_password.Text);

        return profile;
    }

    private void Save()
    {
        if (_host.Text.Trim().Length == 0)
        {
            MessageBox.Show(this, "Enter a host name.", "Profiles", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        ConnectionProfile profile = ReadEditor();

        if (_list.SelectedItem is null && !_service.Profiles.Contains(profile))
        {
            _service.Add(profile);
        }
        else
        {
            _service.Save();
        }

        RefreshList(selectNone: true);
        ClearEditor();
        _status.Text = $"Saved '{profile.Name}'.";
    }

    private void DeleteSelected()
    {
        if (_list.SelectedItem is not ConnectionProfile profile)
        {
            return;
        }

        if (MessageBox.Show(this, $"Delete profile '{profile.Name}'?", "Profiles", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
        {
            return;
        }

        _service.Remove(profile);
        RefreshList();
    }

    private void DuplicateSelected()
    {
        if (_list.SelectedItem is not ConnectionProfile profile)
        {
            return;
        }

        var copy = new ConnectionProfile
        {
            Name = profile.Name + " (copy)",
            Host = profile.Host,
            Port = profile.Port,
            User = profile.User,
            Database = profile.Database,
            SslMode = profile.SslMode,
            ConnectionTimeout = profile.ConnectionTimeout,
            CommandTimeout = profile.CommandTimeout,
            AllowPublicKeyRetrieval = profile.AllowPublicKeyRetrieval
        };

        copy.SetPassword(profile.GetPassword());
        _service.Add(copy);
        RefreshList();
        _list.SelectedItem = copy;
    }

    private async Task TestConnectionAsync()
    {
        ConnectionProfile profile = ReadEditor();
        var service = new ConnectionService();

        _testButton.Enabled = false;
        _status.Text = "Testing connection...";

        try
        {
            bool ok = await service.TestAsync(profile.ToOptions());

            _status.Text = ok
                ? $"Connected to {profile.Host}:{profile.Port}."
                : "Connection failed. Check the host, port and credentials.";
        }
        catch (Exception ex)
        {
            _status.Text = $"Connection failed: {ex.Message}";
        }
        finally
        {
            _testButton.Enabled = true;
            service.Dispose();
        }
    }
}
