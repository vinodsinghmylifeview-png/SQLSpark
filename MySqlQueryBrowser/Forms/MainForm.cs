using System.Data;
using System.Drawing;
using System.Reflection;
using System.Windows.Forms;
using MySqlQueryBrowser.App;
using MySqlQueryBrowser.Controls;
using MySqlQueryBrowser.Services;

namespace MySqlQueryBrowser.Forms;

public partial class MainForm : Form
{
    private readonly ConnectionService _connection = new();
    private readonly SchemaService _schemaService = new();
    private readonly QueryService _queryService;
    private readonly HistoryService _history = new();
    private readonly SnippetService _snippetService = new();
    private readonly ConnectionProfileService _profileService = new();
    private readonly SchemaCache _schemaCache = new();
    private readonly UpdateService _updateService = new();
    private readonly ToastService _toast = new();
    private readonly Dictionary<Panel, SqlEditor> _editors = new();
    private readonly HashSet<TreeNode> _loadedDatabases = new();
    private readonly List<RoutineDebuggerForm> _debuggers = new();
    private AiChatForm? _aiChatForm;
    private readonly System.Windows.Forms.Timer _schemaFilterTimer = new() { Interval = 150 };

    private ConnectionBar _connectionBar = null!;
    private SchemaTreeView _schemaTree = null!;
    private Panel _schemaHeader = null!;
    private Label _schemaTitle = null!;
    private ThemedInput _schemaFilter = null!;
    private QueryTabHost _queryTabs = null!;
    private ResultTabs _results = null!;
    private LoadingOverlayPanel _overlay = null!;
    private ToolStripProgressBar _progress = null!;
    private ToolStripStatusLabel _contactLink = null!;
    private int _tabCounter = 1;
    private bool _suspendTreeEvents;
    private string? _lastExecutedSql;
    private Int64 _currentRowCap = 1000000;

    public MainForm()
    {
        InitializeComponent();
        Text = GetAppTitle();

        try
        {
            Icon? appIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            if (appIcon is not null)
            {
                Icon = appIcon;
            }
        }
        catch
        {
            // Keep default icon if extraction fails.
        }

        _queryService = new QueryService(_connection);

        _connectionBar = new ConnectionBar();
        Controls.Add(_connectionBar);

        BuildSchemaPanel();
        BuildQueryArea();
        BuildStatusExtras();

        _connectionBar.ConnectClicked += (_, _) => ToggleConnection();
        _connectionBar.NewTabClicked += (_, _) => CreateQueryTab();
        _connectionBar.RunClicked += (_, _) => _ = RunQueryAsync(GetExecutionSql());
        _connectionBar.CancelClicked += (_, _) => _ = CancelQueryAsync();
        _connectionBar.FormatClicked += (_, _) => FormatActiveQuery();
        _connectionBar.CommentClicked += (_, _) => ToggleCommentActiveQuery();
        _connectionBar.ExplainClicked += (_, _) => _ = ExplainActiveQuery();
        _connectionBar.ExportClicked += (_, _) => ExportActiveResult();
        _connectionBar.HistoryClicked += (_, _) => ShowHistory();
        _connectionBar.SnippetsClicked += (_, _) => ShowSnippets();
        _connectionBar.AiChatClicked += (_, _) => OpenAiChat();
        _connectionBar.PaletteClicked += (_, _) => ShowCommandPalette();
        _connectionBar.ThemeClicked += (_, _) => ToggleTheme();
        _connectionBar.HelpClicked += (_, _) => ShowAboutContact();
        _connectionBar.ProfilesClicked += (_, _) => ManageProfiles();
        _connectionBar.Profiles.SelectedIndexChanged += (_, _) => OnProfileSelected();
        _connectionBar.DatabaseChanged += (_, _) => OnDatabaseChanged();

        _connection.StateChanged += (_, _) => UpdateConnectionStatus();
        ThemeManager.ThemeChanged += (_, _) => ApplyTheme();

        _schemaFilterTimer.Tick += OnSchemaFilterTimerTick;

        _history.Load();
        _snippetService.Load();
        _profileService.Load();
        PopulateProfileCombo();

        ThemeManager.RegisterRoot(this);

        ApplyTheme();

        if (!RestoreSession())
        {
            CreateQueryTab();
        }

        UpdateConnectionStatus();

        Shown += async (_, _) => await CheckForUpdatesAsync(silent: true);
    }

    private void BuildSchemaPanel()
    {
        _schemaHeader = new Panel { Dock = DockStyle.Top, Height = 42, Padding = new Padding(8, 6, 8, 6) };

        _schemaTitle = new Label
        {
            Dock = DockStyle.Left,
            Width = 62,
            Text = "SCHEMA",
            TextAlign = ContentAlignment.MiddleLeft,
            Font = FontCache.Ui(8f, FontStyle.Bold)
        };
        _schemaTitle.TextChanged += (_, _) => _schemaTitle.Width = Math.Max(62, _schemaTitle.Text.Length * 7 + 10);

        _schemaFilter = new ThemedInput { Dock = DockStyle.Fill };
        _schemaFilter.PlaceholderText = "Search tables, procedures…";
        _schemaFilter.Inner.TextChanged += (_, _) => ScheduleSchemaFilter();

        var refreshButton = new ThemedButton
        {
            Dock = DockStyle.Right,
            Width = 32,
            Height = 30,
            Glyph = Glyphs.Refresh,
            ShowLabel = false,
            Variant = ButtonVariant.Ghost
        };
        refreshButton.Click += async (_, _) => await ReloadSchemaAsync();

        var collapseButton = new ThemedButton
        {
            Dock = DockStyle.Right,
            Width = 32,
            Height = 30,
            Glyph = Glyphs.Chevron,
            ShowLabel = false,
            Variant = ButtonVariant.Ghost
        };
        collapseButton.Click += (_, _) => _schemaTree.CollapseAll();

        _schemaHeader.Controls.Add(_schemaFilter);
        _schemaHeader.Controls.Add(collapseButton);
        _schemaHeader.Controls.Add(refreshButton);
        _schemaHeader.Controls.Add(_schemaTitle);

        _schemaTree = new SchemaTreeView { Dock = DockStyle.Fill };
        _schemaTree.ShowLines = false;
        _schemaTree.AfterExpand += OnSchemaNodeExpanded;
        _schemaTree.NodeMouseDoubleClick += OnSchemaNodeDoubleClick;
        _schemaTree.NodeMouseClick += OnSchemaNodeMouseClick;
        _schemaTree.MouseUp += (_, e) =>
        {
            if (e.Button == MouseButtons.Right)
            {
                TreeViewHitTestInfo hit = _schemaTree.HitTest(e.Location);
                if (hit.Node is not null)
                {
                    _schemaTree.SelectedNode = hit.Node;
                }
            }
        };

        mainSplit.Panel1.BackColor = ThemeManager.Current.SurfaceAlt;
        mainSplit.Panel1.Controls.Add(_schemaTree);
        mainSplit.Panel1.Controls.Add(_schemaHeader);
        
    }

    private void BuildQueryArea()
    {
        _queryTabs = new QueryTabHost { Dock = DockStyle.Fill };
        _queryTabs.TabCloseRequested += (_, e) => CloseTabAtIndex(e.Index);
        _queryTabs.Strip.ContextMenuStrip = BuildTabContextMenu();

        rightSplit.Panel1.Controls.Add(_queryTabs);
        _results = new ResultTabs { Dock = DockStyle.Fill };
        _results.ExportRequested += (_, _) => ExportActiveResult();
        _results.LoadMoreRequested += (_, _) => _ = LoadMoreRowsAsync();
        rightSplit.Panel2.Controls.Add(_results);

        mainSplit.Paint += (_, e) => PaintSplitterGradient(e.Graphics, mainSplit);
        rightSplit.Paint += (_, e) => PaintSplitterGradient(e.Graphics, rightSplit);
        mainSplit.SplitterMoved += (_, _) => mainSplit.Invalidate();
        rightSplit.SplitterMoved += (_, _) => rightSplit.Invalidate();
        mainSplit.Resize += (_, _) => mainSplit.Invalidate();
        rightSplit.Resize += (_, _) => rightSplit.Invalidate();
    }

    private static void PaintSplitterGradient(Graphics graphics, SplitContainer split)
    {
        ThemePalette palette = ThemeManager.Current;
        Rectangle rect = split.SplitterRectangle;
        if (rect.Width <= 0 || rect.Height <= 0)
        {
            return;
        }

        using SolidBrush bg = new(palette.SurfaceAlt);
        graphics.FillRectangle(bg, rect);

        if (split.Orientation == Orientation.Vertical)
        {
            var line = new Rectangle(rect.Left + (rect.Width - 3) / 2, rect.Top, 3, rect.Height);
            GraphicsUtil.FillRoundedGradient(graphics, line, 0, palette.Accent, palette.AccentSecondary, System.Drawing.Drawing2D.LinearGradientMode.Vertical);
        }
        else
        {
            var line = new Rectangle(rect.Left, rect.Top + (rect.Height - 3) / 2, rect.Width, 3);
            GraphicsUtil.FillRoundedGradient(graphics, line, 0, palette.Accent, palette.AccentSecondary, System.Drawing.Drawing2D.LinearGradientMode.Horizontal);
        }
    }

    private void BuildStatusExtras()
    {
        _progress = new ToolStripProgressBar
        {
            Style = ProgressBarStyle.Marquee,
            MarqueeAnimationSpeed = 25,
            Size = new Size(120, 14),
            Visible = false
        };
        statusStrip.Items.Insert(0, _progress);

        _contactLink = new ToolStripStatusLabel("Contact Us")
        {
            IsLink = true,
            LinkBehavior = LinkBehavior.HoverUnderline,
            Padding = new Padding(8, 0, 6, 0),
            ToolTipText = "About SQLSpark & Contact Support"
        };
        _contactLink.Click += (_, _) => ShowAboutContact();
        statusStrip.Items.Add(_contactLink);

        _overlay = new LoadingOverlayPanel();
        Controls.Add(_overlay);
        _overlay.BringToFront();
    }

    private ContextMenuStrip BuildTabContextMenu()
    {
        ContextMenuStrip menu = new();

        menu.Items.Add("Close Tab", null, (_, _) => CloseTabAtIndex(_queryTabs.SelectedIndex));
        menu.Items.Add("Close Others", null, (_, _) => CloseOtherTabs(_queryTabs.SelectedIndex));
        menu.Items.Add("Close All", null, (_, _) => CloseAllTabs());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Duplicate Tab", null, (_, _) => DuplicateActiveTab());
        menu.Items.Add("Rename Tab…", null, (_, _) => RenameActiveTab());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Save As…", null, (_, _) => SaveActiveTabAs());

        return menu;
    }

    private ContextMenuStrip? _tableMenu;
    private ToolStripMenuItem? _editTableMenuItem;
    private ContextMenuStrip? _routineMenu;

    private void EnsureContextMenus()
    {
        if (_tableMenu is not null)
        {
            return;
        }

        _tableMenu = new ContextMenuStrip();
        _tableMenu.Items.Add("Select Top 1000 Rows", null, (_, _) => ExecuteTableAction("SELECT1000")); 
        _tableMenu.Items.Add("Select All Rows", null, (_, _) => ExecuteTableAction("SELECTAll"));
        _tableMenu.Items.Add("Describe Table", null, (_, _) => ExecuteTableAction("DESCRIBE"));
        _tableMenu.Items.Add("Show Create Table", null, (_, _) => ExecuteTableAction("SHOW_CREATE"));
        _tableMenu.Items.Add("Count Rows", null, (_, _) => ExecuteTableAction("COUNT"));
        _tableMenu.Items.Add(new ToolStripSeparator());
        _tableMenu.Items.Add("Copy Table Name", null, (_, _) => ExecuteTableAction("COPY_NAME"));
        _tableMenu.Items.Add(new ToolStripSeparator());
        _tableMenu.Items.Add("Generate INSERT Script", null, (_, _) => ExecuteTableAction("SCRIPT_INSERT"));
        _tableMenu.Items.Add("Generate UPDATE Script", null, (_, _) => ExecuteTableAction("SCRIPT_UPDATE"));
        _tableMenu.Items.Add("Generate DELETE Script", null, (_, _) => ExecuteTableAction("SCRIPT_DELETE"));
        _tableMenu.Items.Add(new ToolStripSeparator());
        _tableMenu.Items.Add("Browse Data…", null, (_, _) => ExecuteTableAction("BROWSE"));
        _tableMenu.Items.Add("Show Structure…", null, (_, _) => ExecuteTableAction("STRUCTURE"));
        _editTableMenuItem = new ToolStripMenuItem("Edit Table…", null, (_, _) => ExecuteTableAction("EDIT_TABLE"));
        _tableMenu.Items.Add(_editTableMenuItem);
        _tableMenu.Items.Add(new ToolStripSeparator());
        _tableMenu.Items.Add("Create Table…", null, (_, _) => CreateNewTable());

        var truncate = new ToolStripMenuItem("Truncate Table…");
        truncate.Click += (_, _) => ExecuteTableAction("TRUNCATE");
        _tableMenu.Items.Add(truncate);

        var drop = new ToolStripMenuItem("Drop Table…");
        drop.Click += (_, _) => ExecuteTableAction("DROP");
        _tableMenu.Items.Add(drop);

        _routineMenu = new ContextMenuStrip();
        _routineMenu.Items.Add("Show Create Script", null, (_, _) => ExecuteRoutineAction("SHOW_CREATE"));
        _routineMenu.Items.Add("Generate Call Template", null, (_, _) => ExecuteRoutineAction("EXEC_TEMPLATE"));
        _routineMenu.Items.Add("Debug…", null, (_, _) => ExecuteRoutineAction("DEBUG"));
        _routineMenu.Items.Add(new ToolStripSeparator());
        _routineMenu.Items.Add("Copy Routine Name", null, (_, _) => ExecuteRoutineAction("COPY_NAME"));

        var dropRoutine = new ToolStripMenuItem("Drop Routine…");
        dropRoutine.Click += (_, _) => ExecuteRoutineAction("DROP");
        _routineMenu.Items.Add(dropRoutine);
    }

    private void ApplyTheme()
    {
        ThemePalette palette = ThemeManager.Current;

        BackColor = palette.Surface;
        statusStrip.BackColor = palette.SurfaceAlt;
        statusStrip.ForeColor = palette.Text;
        MenuTheme.Apply(statusStrip);

        lblStatus.ForeColor = palette.Text;
        lblConnection.ForeColor = _connection.IsConnected ? palette.Success : palette.TextMuted;
        if (_contactLink is not null)
        {
            _contactLink.LinkColor = palette.Accent;
            _contactLink.ActiveLinkColor = palette.AccentHover;
            _contactLink.VisitedLinkColor = palette.Accent;
        }

        _schemaHeader.BackColor = palette.SurfaceAlt;
        _schemaTitle.ForeColor = palette.TextMuted;
        mainSplit.BackColor = palette.SurfaceAlt;
        mainSplit.Panel1.BackColor = palette.SurfaceAlt;
        rightSplit.BackColor = palette.SurfaceAlt;
        mainSplit.Invalidate();
        rightSplit.Invalidate();
        _schemaTree.ApplyTheme(palette);
        _schemaFilter.ApplyTheme(palette);
        _queryTabs.ApplyTheme(palette);
        _results.ApplyTheme(palette);
        _overlay.ApplyTheme(palette);
        _connectionBar.ApplyTheme(palette);

        foreach (SqlEditor editor in _editors.Values)
        {
            editor.ApplyTheme(palette);
        }

        foreach (RoutineDebuggerForm debugger in _debuggers.ToList())
        {
            if (debugger.IsDisposed)
            {
                _debuggers.Remove(debugger);
                continue;
            }

            debugger.ApplyTheme(palette);
        }

        if (_aiChatForm is not null && !_aiChatForm.IsDisposed)
        {
            _aiChatForm.ApplyTheme(palette);
        }

        if (_tableMenu is not null)
        {
            MenuTheme.Apply(_tableMenu);
        }

        if (_routineMenu is not null)
        {
            MenuTheme.Apply(_routineMenu);
        }

        if (_queryTabs.ContextMenuStrip is not null)
        {
            MenuTheme.Apply(_queryTabs.ContextMenuStrip);
        }

        UpdateConnectionStatus();

        Shown += async (_, _) => await CheckForUpdatesAsync(silent: true);
    }

    private void ToggleTheme()
    {
        ThemeManager.Toggle();
        SettingsStore.Current.ThemeMode = ThemeManager.Mode.ToString();
        SettingsStore.Save();
    }

    private void UpdateConnectionStatus()
    {
        ThemePalette palette = ThemeManager.Current;

        if (_connection.IsConnected)
        {
            string server = $"{_connection.Current?.User}@{_connection.Current?.Host}:{_connection.Current?.Port}";
            string database = _connection.DefaultDatabase ?? "no default";

            lblConnection.Text = $"●  {server}  ·  {database}";
            lblConnection.ForeColor = palette.Success;
            _connectionBar.SetConnectedState(true);
        }
        else
        {
            lblConnection.Text = "●  Disconnected";
            lblConnection.ForeColor = palette.TextMuted;
            _connectionBar.SetConnectedState(false);
        }
    }

    private async void ToggleConnection()
    {
        if (_connection.IsConnected)
        {
            _connection.Disconnect();
            _schemaTree.Nodes.Clear();
            _schemaCache.Clear();
            _loadedDatabases.Clear();
            _results.Clear();
            lblStatus.Text = "Disconnected.";
            _toast.Show(this, "Disconnected from server.", ToastSeverity.Info);
            return;
        }

        await ConnectAsync();
    }

    private async Task ConnectAsync()
    {
        if (!TryReadConnectionOptions(out ConnectionOptions? options))
        {
            return;
        }

        _connectionBar.ConnectButton.Enabled = false;
        _progress.Visible = true;
        _overlay.ShowLoader("Connecting to server...");

        var progress = new Progress<string>(message =>
        {
            lblStatus.Text = message;
            _overlay.StatusText = message;
        });

        try
        {
            await _connection.ConnectAsync(options!, progress);

            lblStatus.Text = $"Connected to {options!.Host}:{options.Port}";
            _toast.Show(this, $"Connected to {options.Host}:{options.Port}.", ToastSeverity.Success);

            await LoadDatabaseListAsync();
            await PopulateDatabasePickerAsync();
        }
        catch (Exception ex)
        {
            lblStatus.Text = "Connection failed.";
            MessageBox.Show(this, $"Connection failed:\n{ex.Message}", "Connection Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            _overlay.HideLoader();
            _progress.Visible = false;
            _connectionBar.ConnectButton.Enabled = true;
            UpdateConnectionStatus();
        }
    }

    private bool TryReadConnectionOptions(out ConnectionOptions? options)
    {
        options = null;

        string host = _connectionBar.Host.Value.Trim();
        string user = _connectionBar.User.Value.Trim();

        if (host.Length == 0)
        {
            MessageBox.Show(this, "Enter a host name.", "Connection", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return false;
        }

        if (user.Length == 0)
        {
            MessageBox.Show(this, "Enter a user name.", "Connection", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return false;
        }

        if (!uint.TryParse(_connectionBar.Port.Value.Trim(), out uint port) || port == 0)
        {
            MessageBox.Show(this, "Enter a valid port number.", "Connection", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return false;
        }
        string? database = _connectionBar.Database.Text.Trim();

        if (string.IsNullOrEmpty(database))
        {
            database = null;
        }

        AppSettings settings = SettingsStore.Current;

        options = new ConnectionOptions
        {
            Host = host,
            Port = port,
            User = user,
            Password = _connectionBar.Password.Value,
            Database = database,
            SslMode = Enum.TryParse(settings.SslMode, out MySqlConnector.MySqlSslMode ssl) ? ssl : MySqlConnector.MySqlSslMode.Preferred,
            ConnectionTimeout = (uint)Math.Max(1, settings.ConnectionTimeoutSeconds),
            CommandTimeout = (uint)Math.Max(1, settings.CommandTimeoutSeconds),
            CharacterSet = settings.CharacterSet,
            AllowPublicKeyRetrieval = settings.AllowPublicKeyRetrieval
        };

        return true;
    }

    private async Task LoadDatabaseListAsync()
    {
        _schemaTree.BeginUpdate();
        try
        {
            _schemaTree.Nodes.Clear();
            _loadedDatabases.Clear();
            _schemaCache.Clear();

            await using MySqlConnector.MySqlConnection connection = _connection.CreateConnection();
            await connection.OpenAsync();

            List<string> databases = await _schemaService.GetDatabasesAsync(connection);

            foreach (string database in databases)
            {
                var node = new TreeNode(database)
                {
                    Tag = SchemaNodeTags.Database,
                    Name = database,
                    BackColor = ThemeManager.Current.SurfaceAlt
                };

                // A placeholder child gives the node an expander so it can be expanded lazily.
                node.Nodes.Add(new TreeNode("Loading…")
                {
                    Tag = SchemaNodeTags.Folder,
                    BackColor = ThemeManager.Current.SurfaceAlt
                });

                _schemaTree.Nodes.Add(node);
            }

            MarkDefaultDatabase();
        }
        finally
        {
            _schemaTree.EndUpdate();
        }

        lblStatus.Text = $"{_schemaTree.Nodes.Count} database(s) loaded.";

        if (!string.IsNullOrWhiteSpace(_connection.DefaultDatabase))
        {
            _ = PreloadTablesForAutocompleteAsync(_connection.DefaultDatabase);
        }
    }

    private async Task PreloadTablesForAutocompleteAsync(string database)
    {
        if (!_connection.IsConnected || string.IsNullOrWhiteSpace(database))
        {
            return;
        }

        try
        {
            await using MySqlConnector.MySqlConnection connection = _connection.CreateConnection();
            await connection.OpenAsync();
            List<SchemaObject> tables = await _schemaService.GetTablesAsync(connection, database);
            foreach (SchemaObject table in tables)
            {
                _schemaCache.AddTable(database, table.Name);
            }

            List<SchemaObject> routines = await _schemaService.GetRoutinesAsync(connection, database);
            foreach (SchemaObject routine in routines)
            {
                _schemaCache.AddRoutine(database, routine.Name, routine.Kind);
            }
        }
        catch
        {
            // Autocomplete preloading is best-effort; never interrupt connecting or switching DBs.
        }
    }

    /// <summary>
    /// Fills the database picker with the databases the server exposes and selects
    /// the one that is currently the default.
    /// </summary>
    private async Task PopulateDatabasePickerAsync()
    {
        try
        {
            await using MySqlConnector.MySqlConnection connection = _connection.CreateConnection();
            await connection.OpenAsync();

            List<string> databases = await _schemaService.GetDatabasesAsync(connection);

            _connectionBar.Database.SetItems(databases.Cast<object>().ToList());

            string? current = _connection.DefaultDatabase;

            if (!string.IsNullOrEmpty(current) && databases.Contains(current, StringComparer.OrdinalIgnoreCase))
            {
                _connectionBar.Database.SelectedItem = databases.First(d => d.Equals(current, StringComparison.OrdinalIgnoreCase));
            }
            else if (!string.IsNullOrEmpty(current))
            {
                _connectionBar.Database.Text = current;
            }
        }
        catch (Exception ex)
        {
            lblStatus.Text = $"Could not list databases: {ex.Message}";
        }
    }


    /// <summary>
    /// Marks the default database in the tree so it is obvious which schema
    /// unqualified names resolve against.
    /// </summary>
    private void MarkDefaultDatabase()
    {
        foreach (TreeNode node in _schemaTree.Nodes)
        {
            string database = DatabaseNameOf(node);
            bool isDefault = IsDefaultDatabase(database);

            node.Text = isDefault ? database + " (default)" : database;
        }
    }

    private void OnDatabaseChanged()
    {
        if (!_connection.IsConnected)
        {
            return;
        }

        string database = _connectionBar.Database.Text.Trim();

        if (!_connection.SetDefaultDatabase(database))
        {
            return;
        }

        MarkDefaultDatabase();
        UpdateConnectionStatus();

        lblStatus.Text = string.IsNullOrEmpty(database)
            ? "Default database cleared — names must be qualified."
            : $"Default database: {database}";

        if (!string.IsNullOrEmpty(database))
        {
            _ = PreloadTablesForAutocompleteAsync(database);
        }
    }

    private async Task ReloadSchemaAsync()
    {
        if (!_connection.IsConnected)
        {
            return;
        }

        _overlay.ShowLoader("Refreshing schema...");

        try
        {
            await LoadDatabaseListAsync();
            _toast.Show(this, "Schema refreshed.", ToastSeverity.Success);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Failed to refresh schema:\n{ex.Message}", "Schema", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            _overlay.HideLoader();
        }
    }

    private async void OnSchemaNodeExpanded(object? sender, TreeViewEventArgs e)
    {
        if (_suspendTreeEvents || e.Node?.Tag?.ToString() != SchemaNodeTags.Database)
        {
            return;
        }

        if (_loadedDatabases.Contains(e.Node))
        {
            return;
        }

        await LoadDatabaseSchemaAsync(e.Node);
    }

    /// <summary>
    /// Waits for the filter to settle, so that the tree is not rebuilt for every
    /// keystroke while the user types.
    /// </summary>
    private void ScheduleSchemaFilter()
    {
        _schemaFilterTimer.Stop();
        _schemaFilterTimer.Start();
    }

    private async void OnSchemaFilterTimerTick(object? sender, EventArgs e)
    {
        _schemaFilterTimer.Stop();

        string filter = _schemaFilter.Inner.Text.Trim();

        if (filter.Length == 0)
        {
            ApplySchemaFilter(string.Empty);
            _schemaTitle.Text = "SCHEMA";
            return;
        }

        // The label is set before the schema is loaded, so the user can see that the
        // search is still running.
        _schemaTitle.Text = "SEARCH…";
        Application.DoEvents();

        // Procedures and functions only become part of the tree when their database has
        // been loaded, so every database is loaded before the search runs.
        await LoadAllDatabasesAsync();

        ApplySchemaFilter(filter);
        _schemaTitle.Text = "SCHEMA";
    }

    private void ApplySchemaFilter(string filter)
    {
        // The filter expands the branches that lead to a match, which must not start
        // another load.
        _suspendTreeEvents = true;
        try
        {
            _schemaTree.Filter = filter;
        }
        finally
        {
            _suspendTreeEvents = false;
        }
    }

    /// <summary>
    /// Loads the schema of every database that has not been loaded yet, so that the
    /// search also finds the procedures and functions.
    /// </summary>
    private async Task LoadAllDatabasesAsync()
    {
        if (!_connection.IsConnected)
        {
            return;
        }

        List<TreeNode> pending = _schemaTree.Nodes
            .Cast<TreeNode>()
            .Where(node => !_loadedDatabases.Contains(node))
            .ToList();

        foreach (TreeNode node in pending)
        {
            await LoadDatabaseSchemaAsync(node);
        }
    }

    private async Task LoadDatabaseSchemaAsync(TreeNode databaseNode)
    {
        if (_loadedDatabases.Contains(databaseNode))
        {
            return;
        }

        _loadedDatabases.Add(databaseNode);
        string database = DatabaseNameOf(databaseNode);

        try
        {
            // A MySqlConnection cannot run two commands concurrently, so use one per query.
            await using MySqlConnector.MySqlConnection tablesConnection = _connection.CreateConnection();
            await using MySqlConnector.MySqlConnection routinesConnection = _connection.CreateConnection();

            await tablesConnection.OpenAsync();
            await routinesConnection.OpenAsync();

            Task<List<SchemaObject>> tablesTask = _schemaService.GetTablesAsync(tablesConnection, database);
            Task<List<SchemaObject>> routinesTask = _schemaService.GetRoutinesAsync(routinesConnection, database);

            await Task.WhenAll(tablesTask, routinesTask);

            List<SchemaObject> tables = tablesTask.Result;
            List<SchemaObject> routines = routinesTask.Result;

            _suspendTreeEvents = true;
            try
            {
                databaseNode.Nodes.Clear();

                var tablesFolder = new TreeNode("Tables") { Tag = SchemaNodeTags.Folder, BackColor = ThemeManager.Current.SurfaceAlt };
                var viewsFolder = new TreeNode("Views") { Tag = SchemaNodeTags.Folder, BackColor = ThemeManager.Current.SurfaceAlt };
                var proceduresFolder = new TreeNode("Stored Procedures") { Tag = SchemaNodeTags.Folder, BackColor = ThemeManager.Current.SurfaceAlt };
                var functionsFolder = new TreeNode("Functions") { Tag = SchemaNodeTags.Folder, BackColor = ThemeManager.Current.SurfaceAlt };

                foreach (SchemaObject table in tables.Where(t => t.Kind == SchemaObjectKind.Table))
                {
                    tablesFolder.Nodes.Add(new TreeNode(table.Name) { Tag = SchemaNodeTags.Table, BackColor = ThemeManager.Current.SurfaceAlt });
                    _schemaCache.AddTable(database, table.Name);
                }

                foreach (SchemaObject view in tables.Where(t => t.Kind == SchemaObjectKind.View))
                {
                    viewsFolder.Nodes.Add(new TreeNode(view.Name) { Tag = SchemaNodeTags.View, BackColor = ThemeManager.Current.SurfaceAlt });
                }

                foreach (SchemaObject routine in routines.Where(r => r.Kind == SchemaObjectKind.Procedure))
                {
                    proceduresFolder.Nodes.Add(new TreeNode(routine.Name) { Tag = SchemaNodeTags.Procedure, BackColor = ThemeManager.Current.SurfaceAlt });
                    _schemaCache.AddRoutine(database, routine.Name, routine.Kind);
                }

                foreach (SchemaObject routine in routines.Where(r => r.Kind == SchemaObjectKind.Function))
                {
                    functionsFolder.Nodes.Add(new TreeNode(routine.Name) { Tag = SchemaNodeTags.Function, BackColor = ThemeManager.Current.SurfaceAlt });
                    _schemaCache.AddRoutine(database, routine.Name, routine.Kind);
                }

                if (tablesFolder.Nodes.Count > 0)
                {
                    databaseNode.Nodes.Add(tablesFolder);
                }

                if (viewsFolder.Nodes.Count > 0)
                {
                    databaseNode.Nodes.Add(viewsFolder);
                }

                if (proceduresFolder.Nodes.Count > 0)
                {
                    databaseNode.Nodes.Add(proceduresFolder);
                }

                if (functionsFolder.Nodes.Count > 0)
                {
                    databaseNode.Nodes.Add(functionsFolder);
                }
            }
            finally
            {
                _suspendTreeEvents = false;
            }
        }
        catch (Exception ex)
        {
            _loadedDatabases.Remove(databaseNode);

            databaseNode.Nodes.Clear();
            databaseNode.Nodes.Add(new TreeNode("Load failed — click Refresh") { Tag = SchemaNodeTags.Folder });

            lblStatus.Text = $"Failed to load schema for {database}.";
            _toast.Show(this, $"Could not load '{database}': {ex.Message}", ToastSeverity.Error);
        }
    }
    private void OnSchemaNodeDoubleClick(object? sender, TreeNodeMouseClickEventArgs e)
    {
        string? kind = e.Node?.Tag?.ToString();

        if (kind is not (SchemaNodeTags.Table or SchemaNodeTags.View or SchemaNodeTags.Procedure or SchemaNodeTags.Function))
        {
            return;
        }

        if (e.Node?.Parent?.Parent is null)
        {
            return;
        }

        string database = DatabaseNameOf(e.Node.Parent.Parent);

        if (kind is SchemaNodeTags.Procedure or SchemaNodeTags.Function)
        {
            //OpenRoutineDebugger(database, e.Node.Text, kind == SchemaNodeTags.Procedure);
            return;
        }

        //OpenTableQuery(database, e.Node!.Text);
    }

    /// <summary>
    /// Opens the debugger of the routine that is selected in the schema tree.
    /// </summary>
    private void DebugSelectedRoutine()
    {
        TreeNode? node = _schemaTree.SelectedNode;
        string? kind = node?.Tag?.ToString();

        if (kind is not (SchemaNodeTags.Procedure or SchemaNodeTags.Function) || node?.Parent?.Parent is null)
        {
            _toast.Show(this, "Select a procedure or a function in the schema tree first.", ToastSeverity.Warning);
            return;
        }

        OpenRoutineDebugger(DatabaseNameOf(node.Parent.Parent), node.Text, kind == SchemaNodeTags.Procedure);
    }

    /// <summary>
    /// Opens the debugger of a routine. The window stays open, so that a routine can be
    /// run again with other values.
    /// </summary>
    private void OpenRoutineDebugger(string database, string routine, bool isProcedure)
    {
        if (!_connection.IsConnected)
        {
            _toast.Show(this, "Connect to a server first.", ToastSeverity.Warning);
            return;
        }

        var form = new RoutineDebuggerForm(_connection, _schemaService, database, routine, isProcedure);
        _debuggers.Add(form);
        form.FormClosed += (_, _) => _debuggers.Remove(form);
        form.Show(this);
    }

    private void OpenTableQuery(string database, string table, bool All)
    {
        if (All)
        {
            string sql = $"SELECT * FROM {QualifyName(database, table)};";
            SqlEditor editor = CreateQueryTab(sql);
            _ = RunQueryAsync(editor.EditorText);
        }
        else
        {
            string sql = $"SELECT * FROM {QualifyName(database, table)} LIMIT 1000;";
            SqlEditor editor = CreateQueryTab(sql);
            _ = RunQueryAsync(editor.EditorText);
        }
    }

    private void OnSchemaNodeMouseClick(object? sender, TreeNodeMouseClickEventArgs e)
    {
        if (e.Button != MouseButtons.Right)
        {
            return;
        }

        EnsureContextMenus();
        _schemaTree.SelectedNode = e.Node;

        string? kind = e.Node?.Tag?.ToString();

        if (kind is SchemaNodeTags.Table or SchemaNodeTags.View)
        {
            if (_editTableMenuItem is not null)
            {
                _editTableMenuItem.Visible = kind == SchemaNodeTags.Table;
            }

            _tableMenu!.Show(_schemaTree, e.Location);
        }
        else if (kind is SchemaNodeTags.Procedure or SchemaNodeTags.Function)
        {
            _routineMenu!.Show(_schemaTree, e.Location);
        }
    }

    private async void ExecuteTableAction(string action)
    {
        TreeNode? node = _schemaTree.SelectedNode;
        string? kind = node?.Tag?.ToString();

        if (kind is not (SchemaNodeTags.Table or SchemaNodeTags.View) || node?.Parent?.Parent is null)
        {
            return;
        }

        string database = DatabaseNameOf(node.Parent.Parent);
        string table = node.Text;
        string fullName = QualifyName(database, table);

        switch (action)
        {
            case "SELECTAll":
                OpenTableQuery(database, table, true);
                break;
            case "SELECT1000":
                OpenTableQuery(database, table, false);
                break;

            case "DESCRIBE":
                await RunQueryAsync($"DESCRIBE {fullName};");
                break;

            case "SHOW_CREATE":
                await RunQueryAsync($"SHOW CREATE TABLE {fullName};");
                break;

            case "COUNT":
                await RunQueryAsync($"SELECT COUNT(*) AS TotalRows FROM {fullName};");
                break;

            case "COPY_NAME":
                if (SafeClipboard.SetText(fullName))
                {
                    lblStatus.Text = $"Copied {fullName} to clipboard.";
                    _toast.Show(this, $"Copied {fullName}", ToastSeverity.Success);
                }

                break;

            case "TRUNCATE":
                if (ConfirmDestructive($"TRUNCATE {fullName}?", "All rows will be permanently deleted."))
                {
                    await RunQueryAsync($"TRUNCATE TABLE {fullName};");
                }

                break;

            case "DROP":
                if (ConfirmDestructive($"DROP TABLE {fullName}?", "This action cannot be undone."))
                {
                    await RunQueryAsync($"DROP TABLE {fullName};");
                }

                break;

            case "BROWSE":
                using (var browser = new TableDataEditorForm(_connection, database, table, _connection.DefaultDatabase))
                {
                    browser.ShowDialog(this);
                }

                break;

            case "STRUCTURE":
                using (var browser = new TableDataEditorForm(_connection, database, table, _connection.DefaultDatabase, initialTabIndex: 1))
                {
                    browser.ShowDialog(this);
                }

                break;

            case "EDIT_TABLE":
                using (var tableEditor = new EditTableForm(_connection, database, table, _connection.DefaultDatabase))
                {
                    tableEditor.ShowDialog(this);

                    if (tableEditor.ChangesApplied)
                    {
                        await ReloadSchemaAsync();
                    }

                    if (!string.IsNullOrEmpty(tableEditor.OpenInEditorSql))
                    {
                        CreateQueryTab(tableEditor.OpenInEditorSql);
                    }
                }

                break;

            case "SCRIPT_INSERT":
            case "SCRIPT_UPDATE":
            case "SCRIPT_DELETE":
                await GenerateDmlScriptAsync(database, table, action);
                break;
        }
    }

    private async void ExecuteRoutineAction(string action)
    {
        TreeNode? node = _schemaTree.SelectedNode;
        string? kind = node?.Tag?.ToString();

        if (kind is not (SchemaNodeTags.Procedure or SchemaNodeTags.Function) || node?.Parent?.Parent is null)
        {
            return;
        }

        string database = DatabaseNameOf(node.Parent.Parent);
        string routine = node.Text;
        string fullName = QualifyName(database, routine);
        bool isProcedure = kind == SchemaNodeTags.Procedure;
        string routineType = isProcedure ? "PROCEDURE" : "FUNCTION";

        switch (action)
        {
            case "SHOW_CREATE":
                await ShowRoutineCreateScriptAsync(database, routine, isProcedure);
                break;

            case "EXEC_TEMPLATE":
                await GenerateRoutineTemplateAsync(database, routine, isProcedure);
                break;

            case "DEBUG":
                OpenRoutineDebugger(database, routine, isProcedure);
                break;

            case "COPY_NAME":
                if (SafeClipboard.SetText(fullName))
                {
                    lblStatus.Text = $"Copied {fullName} to clipboard.";
                }

                break;

            case "DROP":
                if (ConfirmDestructive($"DROP {routineType} {fullName}?", "This action cannot be undone."))
                {
                    await RunQueryAsync($"DROP {routineType} {fullName};");
                }

                break;
        }
    }

    private bool ConfirmDestructive(string title, string detail)
    {
        return MessageBox.Show(
            this,
            $"Are you sure you want to {title}\n{detail}",
            "Confirm",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Warning) == DialogResult.Yes;
    }

    private void CreateNewTable()
    {
        if (!_connection.IsConnected)
        {
            _toast.Show(this, "Connect to a server first.", ToastSeverity.Warning);
            return;
        }

        string? database = DatabaseNameOf(_schemaTree.SelectedNode?.Parent?.Parent);

        if (string.IsNullOrEmpty(database))
        {
            database = _connection.DefaultDatabase;
        }

        using var form = new NewTableForm(_connection, database, _connection.DefaultDatabase);
        form.ShowDialog(this);
    }

    private async Task GenerateDmlScriptAsync(string database, string table, string scriptType)
    {
        try
        {
            _overlay.ShowLoader("Generating script...");

            await using MySqlConnector.MySqlConnection connection = _connection.CreateConnection();
            await connection.OpenAsync();

            List<ColumnInfo> columns = await _schemaService.GetColumnsAsync(connection, database, table);
            if (columns.Count == 0)
            {
                return;
            }

            string fullName = QualifyName(database, table);
            string sql;

            if (scriptType == "SCRIPT_INSERT")
            {
                List<ColumnInfo> insertColumns = columns.Where(c => !c.Extra.Contains("auto_increment", StringComparison.OrdinalIgnoreCase)).ToList();
                if (insertColumns.Count == 0)
                {
                    insertColumns = columns;
                }

                string columnList = string.Join(",\r\n    ", insertColumns.Select(c => $"`{c.Name}`"));
                string valueList = string.Join(",\r\n    ", insertColumns.Select(c => $"{SchemaService.PlaceholderFor(c.DataType)} /* {c.Name} ({c.DataType}) */"));

                sql = $"INSERT INTO {fullName}\r\n(\r\n    {columnList}\r\n)\r\nVALUES\r\n(\r\n    {valueList}\r\n);";
            }
            else
            {
                List<ColumnInfo> keyColumns = columns.Where(c => c.Key.Equals("PRI", StringComparison.OrdinalIgnoreCase)).ToList();
                List<ColumnInfo> updateColumns = columns.Where(c => !c.Key.Equals("PRI", StringComparison.OrdinalIgnoreCase)).ToList();

                if (updateColumns.Count == 0)
                {
                    updateColumns = columns;
                }

                string setClause = string.Join(",\r\n    ", updateColumns.Select(c => $"`{c.Name}` = {SchemaService.PlaceholderFor(c.DataType)}"));
                string whereClause = keyColumns.Count > 0
                    ? string.Join(" AND ", keyColumns.Select(c => $"`{c.Name}` = {SchemaService.PlaceholderFor(c.DataType)}"))
                    : $"`{columns[0].Name}` = {SchemaService.PlaceholderFor(columns[0].DataType)}";

                sql = scriptType == "SCRIPT_UPDATE"
                    ? $"UPDATE {fullName}\r\nSET\r\n    {setClause}\r\nWHERE {whereClause};"
                    : $"DELETE FROM {fullName}\r\nWHERE {whereClause};";
            }

            CreateQueryTab(sql);
            lblStatus.Text = $"Generated {scriptType.Replace("SCRIPT_", "").ToLowerInvariant()} template for {fullName}.";
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Failed to generate script:\n{ex.Message}", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            _overlay.HideLoader();
        }
    }

    private async Task ShowRoutineCreateScriptAsync(string database, string routine, bool isProcedure)
    {
        try
        {
            await using MySqlConnector.MySqlConnection connection = _connection.CreateConnection();
            await connection.OpenAsync();

            string rawBody = await _schemaService.GetRoutineCreateSqlAsync(connection, database, routine, isProcedure);

            if (rawBody.Length == 0)
            {
                lblStatus.Text = "The routine has no create script.";
                return;
            }

            string routineType = isProcedure ? "PROCEDURE" : "FUNCTION";
            string fullName = QualifyName(database, routine);

            // Older servers do not qualify the body with the schema.
            if (rawBody.Contains($"`{database}`.", StringComparison.Ordinal) == false)
            {
                rawBody = rawBody.Replace($" {routineType} `", $" {routineType} `{database}`.`");
            }

            string formattedScript =
                $"{UseStatement(database)}" +
                $"DELIMITER $$\r\n\r\n" +
                $"DROP {routineType} IF EXISTS {fullName}$$\r\n\r\n" +
                //$"-- DDL for {fullName}\r\n" +
                $"{rawBody.TrimEnd().TrimEnd(';')}$$\r\n\r\n" +
                $"DELIMITER ;\r\n";

            CreateQueryTab(formattedScript);
            lblStatus.Text = $"Loaded create script for {routine} in a new tab.";
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Failed to fetch routine DDL:\n{ex.Message}", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private async Task GenerateRoutineTemplateAsync(string database, string routine, bool isProcedure)
    {
        try
        {
            _overlay.ShowLoader("Fetching parameters...");

            await using MySqlConnector.MySqlConnection connection = _connection.CreateConnection();
            await connection.OpenAsync();

            List<RoutineParameter> parameters = await _schemaService.GetRoutineParametersAsync(
                connection, database, routine, isProcedure);

            string fullName = QualifyName(database, routine);

            if (isProcedure)
            {
                string paramList = parameters.Count > 0
                    ? string.Join(",\r\n    ", parameters.Select(p => $"/* {p.Mode} {p.Name} ({p.DataType}) */ @_{p.Name}"))
                    : "/* No parameters */";

                CreateQueryTab($"{UseStatement(database)}CALL {fullName}\r\n(\r\n    {paramList}\r\n);");
            }
            else
            {
                string paramList = parameters.Count > 0
                    ? string.Join(",\r\n    ", parameters.Select(p => $"/* {p.Name} ({p.DataType}) */ {SchemaService.PlaceholderFor(p.DataType)}"))
                    : string.Empty;

                CreateQueryTab($"{UseStatement(database)}SELECT {fullName}\r\n(\r\n    {paramList}\r\n) AS Result;");
            }

            lblStatus.Text = $"Generated parameter template for {routine}.";
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Failed to fetch routine parameters:\n{ex.Message}", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            _overlay.HideLoader();
        }
    }

    private SqlEditor CreateQueryTab(string initialSql = "")
    {
        Panel page = _queryTabs.AddTab($"Query {_tabCounter++}");
        var editor = new SqlEditor { Dock = DockStyle.Fill };

        editor.CompletionProvider = ProvideCompletions;
        editor.RunRequested += (_, _) => _ = RunQueryAsync(GetExecutionSql());
        editor.RunCurrentRequested += (_, _) => _ = RunQueryAsync(GetCurrentStatementSql());
        editor.CancelRequested += (_, _) => _ = CancelQueryAsync();
        editor.FormatRequested += (_, _) => FormatActiveQuery();
        editor.EditorText = initialSql;

        page.Controls.Add(editor);
        _editors[page] = editor;

        editor.FocusEditor();
        return editor;
    }

    private string GetExecutionSql()
    {
        SqlEditor? editor = GetActiveEditor();
        if (editor is null)
        {
            return string.Empty;
        }

        if (editor.HasSelection)
        {
            return editor.SelectedText.Trim();
        }

        return editor.EditorText.Trim();
    }

    private string GetCurrentStatementSql()
    {
        SqlEditor? editor = GetActiveEditor();
        if (editor is null)
        {
            return string.Empty;
        }

        if (editor.HasSelection)
        {
            return editor.SelectedText.Trim();
        }

        return editor.CurrentStatement;
    }

    private SqlEditor? GetActiveEditor()
    {
        Panel? page = _queryTabs.SelectedPage;

        if (page is null)
        {
            return null;
        }

        return _editors.TryGetValue(page, out SqlEditor? editor) ? editor : null;
    }

    private async Task RunQueryAsync(string sql)
    {
        GetActiveEditor()?.DismissCompletion();

        if (string.IsNullOrWhiteSpace(sql))
        {
            return;
        }

        if (!_connection.IsConnected)
        {
            _toast.Show(this, "Connect to a MySQL server first.", ToastSeverity.Warning);
            return;
        }

        if (_queryService.IsRunning)
        {
            _toast.Show(this, "A query is already running.", ToastSeverity.Warning);
            return;
        }

        AppSettings settings = SettingsStore.Current;

        _lastExecutedSql = sql;
        _currentRowCap = settings.MaxRows;

        Dictionary<string, object?>? parameters = null;
        List<string> parameterNames = SqlStatementSplitter.ExtractParameters(sql);

        if (parameterNames.Count > 0)
        {
            using var prompt = new ParameterPromptForm(parameterNames);

            if (prompt.ShowDialog(this) != DialogResult.OK)
            {
                return;
            }

            parameters = prompt.Values.ToDictionary(pair => pair.Key, pair => (object?)pair.Value, StringComparer.OrdinalIgnoreCase);
        }

        _connectionBar.RunButton.Enabled = false;
        _connectionBar.CancelButton.Enabled = true;
        _progress.Visible = true;
        _overlay.ShowLoader("Executing query...");
        lblStatus.Text = "Executing query...";

        var progress = new Progress<string>(message =>
        {
            lblStatus.Text = message;
            _overlay.StatusText = message;
        });

        try
        {
            QueryResult result = await _queryService.ExecuteAsync(
                sql,
                _currentRowCap,
                settings.CommandTimeoutSeconds,
                progress,
                CancellationToken.None,
                parameters);

            int rows = result.RowsLoaded;
            long elapsed = (long)result.Elapsed.TotalMilliseconds;

            _results.ShowResults(result.Data, BuildResultCaption(result), result.Truncated);

            lblStatus.Text = rows > 0
                ? $"{rows} row(s) in {elapsed} ms."
                : $"Query OK, {result.RowsAffected} row(s) affected ({elapsed} ms).";

            _history.Add(new HistoryEntry
            {
                Sql = sql,
                ElapsedMs = elapsed,
                RowCount = rows,
                Failed = false
            });

            _history.Save();
        }
        catch (OperationCanceledException)
        {
            lblStatus.Text = "Query cancelled.";
            _toast.Show(this, "Query cancelled.", ToastSeverity.Warning);
        }
        catch (QueryExecutionException ex)
        {
            lblStatus.Text = $"MySQL error {ex.ErrorNumber}: {ex.Message}";
            _history.Add(new HistoryEntry
            {
                Sql = sql,
                Failed = true,
                Error = ex.Message
            });

            _history.Save();

            MessageBox.Show(this, ex.Message, $"SQL Error ({ex.ErrorNumber})", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        catch (Exception ex)
        {
            lblStatus.Text = "Execution failed.";
            MessageBox.Show(this, ex.Message, "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            _overlay.HideLoader();
            _progress.Visible = false;
            _connectionBar.RunButton.Enabled = true;
            _connectionBar.CancelButton.Enabled = false;
        }
    }

    private string BuildResultCaption(QueryResult result)
    {
        List<string> parts = new();

        parts.Add($"{result.ResultSetCount} result set(s)");
        parts.Add($"{result.RowsLoaded} row(s)");
        parts.Add($"{result.Elapsed.TotalMilliseconds:F0} ms");

        if (result.Truncated)
        {
            parts.Add($"row limit {_currentRowCap:N0} reached — use Load more");
        }

        return string.Join("   ·   ", parts);
    }

    private async Task LoadMoreRowsAsync()
    {
        if (string.IsNullOrWhiteSpace(_lastExecutedSql))
        {
            return;
        }

        _currentRowCap += Math.Max(10_000, _currentRowCap);
        await RunQueryAsync(_lastExecutedSql);
    }

    private async Task CancelQueryAsync()
    {
        if (!_queryService.IsRunning)
        {
            return;
        }

        lblStatus.Text = "Cancelling query...";
        await _queryService.CancelAsync();
    }

    private void FormatActiveQuery()
    {
        SqlEditor? editor = GetActiveEditor();
        if (editor is null)
        {
            return;
        }

        try
        {
            editor.EditorText = SqlFormatter.Format(editor.EditorText);
            lblStatus.Text = "SQL formatted.";
        }
        catch (Exception ex)
        {
            _toast.Show(this, $"Could not format SQL: {ex.Message}", ToastSeverity.Error);
        }
    }

    private void ToggleCommentActiveQuery()
    {
        SqlEditor? editor = GetActiveEditor();
        if (editor is null)
        {
            return;
        }

        editor.ToggleCommentSelected();
        editor.FocusEditor();
    }

    private async Task ExplainActiveQuery()
    {
        string sql = GetExecutionSql();

        if (string.IsNullOrWhiteSpace(sql))
        {
            return;
        }

        await RunQueryAsync($"EXPLAIN {sql}");
    }

    private void ExportActiveResult()
    {
        ResultGridView? grid = _results.ActiveGrid;

        if (grid?.Table is null || grid.Table.Rows.Count == 0)
        {
            _toast.Show(this, "No data available to export.", ToastSeverity.Info);
            return;
        }

        using var dialog = new SaveFileDialog
        {
            Filter = "CSV files (*.csv)|*.csv|JSON files (*.json)|*.json|Markdown (*.md)|*.md|SQL script (*.sql)|*.sql|Excel (*.xlsx)|*.xlsx",
            FileName = "query_results.csv"
        };

        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        ExportFormat format = Path.GetExtension(dialog.FileName).ToLowerInvariant() switch
        {
            ".json" => ExportFormat.Json,
            ".md" => ExportFormat.Markdown,
            ".sql" => ExportFormat.SqlInserts,
            ".xlsx" => ExportFormat.Excel,
            _ => ExportFormat.Csv
        };

        try
        {
            ExportService.Save(grid.Table, format, dialog.FileName);
            lblStatus.Text = $"Exported {grid.Table.Rows.Count} rows to {Path.GetFileName(dialog.FileName)}.";
            _toast.Show(this, $"Exported {grid.Table.Rows.Count:N0} rows.", ToastSeverity.Success);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Export failed:\n{ex.Message}", "Export", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private IReadOnlyList<CompletionItem> ProvideCompletions(string fragment)
    {
        List<CompletionItem> items = new();

        foreach (KeyValuePair<string, List<string>> table in _schemaCache.Tables)
        {
            int dot = table.Key.IndexOf('.', StringComparison.Ordinal);
            string dbName = dot > 0 ? table.Key[..dot] : string.Empty;
            string tableName = dot >= 0 && dot + 1 < table.Key.Length ? table.Key[(dot + 1)..] : table.Key;

            if (tableName.Contains(fragment, StringComparison.OrdinalIgnoreCase))
            {
                bool isDefault = !string.IsNullOrEmpty(dbName) &&
                                 SqlNaming.IsDefaultDatabase(dbName, _connection.DefaultDatabase);
                string display = isDefault ? tableName : table.Key;
                string hint = string.IsNullOrEmpty(dbName) ? "table" : $"table • {dbName}";
                items.Add(new CompletionItem(display, hint));
            }
        }

        foreach (KeyValuePair<string, string> routine in _schemaCache.Routines)
        {
            int dot = routine.Key.IndexOf('.', StringComparison.Ordinal);
            string dbName = dot > 0 ? routine.Key[..dot] : string.Empty;
            string routineName = dot >= 0 && dot + 1 < routine.Key.Length ? routine.Key[(dot + 1)..] : routine.Key;

            if (routineName.Contains(fragment, StringComparison.OrdinalIgnoreCase))
            {
                bool isDefault = !string.IsNullOrEmpty(dbName) &&
                                 SqlNaming.IsDefaultDatabase(dbName, _connection.DefaultDatabase);
                string display = isDefault ? routineName : routine.Key;
                string kindLabel = routine.Value.ToLowerInvariant();
                string hint = string.IsNullOrEmpty(dbName) ? kindLabel : $"{kindLabel} • {dbName}";
                items.Add(new CompletionItem(display, hint));
            }
        }

        foreach (KeyValuePair<string, List<string>> table in _schemaCache.Columns)
        {
            foreach (string column in table.Value)
            {
                if (column.Contains(fragment, StringComparison.OrdinalIgnoreCase))
                {
                    items.Add(new CompletionItem(column, table.Key));
                }
            }
        }

        foreach (string keyword in SqlKeywords.Functions)
        {
            if (keyword.Contains(fragment, StringComparison.OrdinalIgnoreCase))
            {
                items.Add(new CompletionItem(keyword, "function"));
            }
        }

        foreach (string keyword in SqlKeywords.All)
        {
            if (keyword.StartsWith(fragment, StringComparison.OrdinalIgnoreCase))
            {
                items.Add(new CompletionItem(keyword, "keyword"));
            }
        }

        return items
            .GroupBy(item => item.Text, StringComparer.OrdinalIgnoreCase)
            .Select(group => group.First())
            .OrderBy(item => item.Text, StringComparer.OrdinalIgnoreCase)
            .Take(40)
            .ToList();
    }

    private void OpenAiChat()
    {
        if (_aiChatForm is not null && !_aiChatForm.IsDisposed)
        {
            _aiChatForm.BringToFront();
            _aiChatForm.Focus();
            return;
        }

        _aiChatForm = new AiChatForm(
            _schemaCache,
            () => _connection.DefaultDatabase,
            sql =>
            {
                SqlEditor? editor = GetActiveEditor();
                if (editor is null)
                {
                    CreateQueryTab(sql);
                }
                else
                {
                    editor.InsertAtCaret(sql);
                }
            },
            sql => CreateQueryTab(sql));

        _aiChatForm.FormClosed += (_, _) => _aiChatForm = null;
        _aiChatForm.Show(this);
    }

    private void ShowCommandPalette()
    {
        List<PaletteCommand> commands = new()
        {
            new("Run query (all statements)", "Query", () => _ = RunQueryAsync(GetExecutionSql()), "F5"),
            new("Run statement under cursor", "Query", () => _ = RunQueryAsync(GetCurrentStatementSql()), "Ctrl+Enter"),
            new("Cancel running query", "Query", () => _ = CancelQueryAsync(), "Ctrl+Shift+K"),
            new("New query tab", "Query", () => CreateQueryTab(), "Ctrl+Q"),
            new("Close current tab", "Query", () => CloseTabAtIndex(_queryTabs.SelectedIndex), "Ctrl+W"),
            new("Format SQL", "Query", () => FormatActiveQuery(), "Ctrl+Shift+F"),
            new("Comment / uncomment selection", "Query", () => ToggleCommentActiveQuery(), "Ctrl+/"),
            new("AI SQL Chat", "Query", () => OpenAiChat(), "Ctrl+Shift+A"),
            new("Find in the editor", "Query", () => GetActiveEditor()?.OpenFindBar(), "Ctrl+F"),
            new("Find the next occurrence", "Query", () => GetActiveEditor()?.FindBar.FindNext(), "F3"),
            new("Debug the selected routine", "Schema", () => DebugSelectedRoutine(), ""),
            new("Explain query", "Query", () => _ = ExplainActiveQuery(), ""),
            new("Export results", "Results", () => ExportActiveResult(), ""),
            new("Toggle light/dark theme", "Appearance", () => ToggleTheme(), ""),
            new("Show query history", "Tools", () => ShowHistory(), "Ctrl+Alt+H"),
            new("Manage snippets", "Tools", () => ShowSnippets(), "Ctrl+Alt+S"),
            new("Keyboard shortcuts", "Help", () => ShowShortcutHelp(), "F1"),
            new("Check for updates", "Help", () => _ = CheckForUpdatesAsync(silent: false), ""),
            new("About & Contact Us", "Help", () => ShowAboutContact(), ""),
            new("Manage connection profiles", "Server", () => ManageProfiles(), ""),
            new("Server dashboard", "Server", () => ShowServerDashboard(), ""),
            new("Show server processes", "Server", () => ShowProcessList(), ""),
            new("Session variables", "Server", () => ShowSessionVariables(), ""),
            new("Create table…", "Schema", () => CreateNewTable(), ""),
            new("Connect / disconnect", "Server", () => ToggleConnection(), ""),
            new("Refresh schema", "Server", () => _ = ReloadSchemaAsync(), ""),
            new("Open SQL file", "File", () => OpenSqlFile(), "Ctrl+O"),
            new("Save SQL file", "File", () => SaveActiveTabAs(), "Ctrl+S")
        };

        CommandPalette.Show(this, commands);
    }

    private void ShowHistory()
    {
        using var form = new HistoryForm(_history);
        if (form.ShowDialog(this) == DialogResult.OK && form.SelectedSql is not null)
        {
            CreateQueryTab(form.SelectedSql);
        }
    }

    private void ShowSnippets()
    {
        using var form = new SnippetsForm(_snippetService);
        if (form.ShowDialog(this) == DialogResult.OK && form.SelectedSnippet is not null)
        {
            GetActiveEditor()?.InsertAtCaret(form.SelectedSnippet.Sql);
        }
    }

    private void ShowShortcutHelp()
    {
        using var form = new ShortcutHelpForm();
        form.ShowDialog(this);
    }

    private void OpenSqlFile()
    {
        using var dialog = new OpenFileDialog
        {
            Filter = "SQL files (*.sql)|*.sql|All files (*.*)|*.*",
            Multiselect = true
        };

        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        foreach (string file in dialog.FileNames)
        {
            try
            {
                string text = File.ReadAllText(file);
                SqlEditor editor = CreateQueryTab(text);

                if (FindTabFor(editor) is Panel page)
                {
                    _queryTabs.SetTitle(_queryTabs.IndexOf(page), Path.GetFileNameWithoutExtension(file));
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, $"Could not open '{file}':\n{ex.Message}", "Open", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }

    private Panel? FindTabFor(SqlEditor editor)
    {
        foreach (KeyValuePair<Panel, SqlEditor> pair in _editors)
        {
            if (pair.Value == editor)
            {
                return pair.Key;
            }
        }

        return null;
    }

    private void SaveActiveTabAs()
    {
        SqlEditor? editor = GetActiveEditor();
        if (editor is null)
        {
            return;
        }

        string currentTitle = _queryTabs.GetTitle(_queryTabs.SelectedIndex);

        using var dialog = new SaveFileDialog
        {
            Filter = "SQL files (*.sql)|*.sql|All files (*.*)|*.*",
            FileName = $"{(currentTitle.Length > 0 ? currentTitle : "query")}.sql"
        };

        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        try
        {
            File.WriteAllText(dialog.FileName, editor.EditorText);
            lblStatus.Text = $"Saved {Path.GetFileName(dialog.FileName)}.";
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Could not save file:\n{ex.Message}", "Save", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void CloseTabAtIndex(int index)
    {
        if (index < 0 || index >= _queryTabs.Count)
        {
            return;
        }

        if (_queryTabs.Count == 1)
        {
            Panel? only = _queryTabs.PageAt(0);

            if (only is not null && _editors.TryGetValue(only, out SqlEditor? editor))
            {
                editor.EditorText = string.Empty;
            }

            return;
        }

        Panel? page = _queryTabs.PageAt(index);
        _queryTabs.RemoveAt(index);

        if (page is not null)
        {
            _editors.Remove(page);
        }
    }

    private void CloseOtherTabs(int keepIndex)
    {
        if (keepIndex < 0)
        {
            return;
        }

        for (int i = _queryTabs.Count - 1; i >= 0; i--)
        {
            if (i != keepIndex)
            {
                CloseTabAtIndex(i);
            }
        }
    }

    private void CloseAllTabs()
    {
        for (int i = _queryTabs.Count - 1; i >= 0; i--)
        {
            CloseTabAtIndex(i);
        }
    }

    private void DuplicateActiveTab()
    {
        SqlEditor? editor = GetActiveEditor();
        if (editor is null)
        {
            return;
        }

        CreateQueryTab(editor.EditorText);
    }

    private void RenameActiveTab()
    {
        Panel? page = _queryTabs.SelectedPage;

        if (page is null)
        {
            return;
        }

        string current = _queryTabs.GetTitle(_queryTabs.IndexOf(page));

        using var dialog = new RenameDialog(current);
        if (dialog.ShowDialog(this) == DialogResult.OK && dialog.Value.Length > 0)
        {
            _queryTabs.SetTitle(_queryTabs.IndexOf(page), dialog.Value);
        }
    }

    private void OnProfileSelected()
    {
        if (_connectionBar.Profiles.SelectedItem is ConnectionProfile profile)
        {
            ApplyProfile(profile);

            // Remember the profile so the next launch pre-fills the connection fields.
            SettingsStore.Current.LastProfileId = profile.Id;
            SettingsStore.Save();
        }
    }

    private void ManageProfiles()
    {
        using var form = new ConnectionProfilesForm(_profileService);
        form.ShowDialog(this);
        PopulateProfileCombo();
    }

    private void ShowServerDashboard()
    {
        if (!_connection.IsConnected)
        {
            _toast.Show(this, "Connect to a server first.", ToastSeverity.Warning);
            return;
        }

        using var form = new ServerDashboardForm(_connection);
        form.ShowDialog(this);
    }

    private void ShowProcessList()
    {
        if (!_connection.IsConnected)
        {
            _toast.Show(this, "Connect to a server first.", ToastSeverity.Warning);
            return;
        }

        using var form = new ProcessListForm(_connection);
        form.ShowDialog(this);
    }

    private void ShowSessionVariables()
    {
        if (!_connection.IsConnected)
        {
            _toast.Show(this, "Connect to a server first.", ToastSeverity.Warning);
            return;
        }

        using var form = new SessionVariablesForm(_connection);
        form.ShowDialog(this);
    }

    private void PopulateProfileCombo()
    {
        _connectionBar.Profiles.ClearItems();

        foreach (ConnectionProfile profile in _profileService.Profiles)
        {
            _connectionBar.Profiles.Items.Add(profile);
        }

        _connectionBar.Profiles.DisplayMember = nameof(ConnectionProfile.DisplayName);

        ConnectionProfile? last = _profileService.Find(SettingsStore.Current.LastProfileId);
        if (last is not null)
        {
            _connectionBar.Profiles.SelectedItem = last;
        }
    }

    private void ApplyProfile(ConnectionProfile profile)
    {
        _connectionBar.Host.Value = profile.Host;
        _connectionBar.Port.Value = profile.Port.ToString();
        _connectionBar.User.Value = profile.User;
        _connectionBar.Password.Value = profile.GetPassword();
        _connectionBar.Database.Text = profile.Database ?? string.Empty;
    }

    /// <summary>
    /// Qualifies a table, procedure or function name with its database unless that
    /// database is already the default one.
    /// </summary>
    private string QualifyName(string database, string name) =>
        SqlNaming.QualifyName(database, name, _connection.DefaultDatabase);

    /// <summary>
    /// A USE statement is only needed when the object lives in another database.
    /// </summary>
    private string UseStatement(string database) =>
        SqlNaming.UseStatement(database, _connection.DefaultDatabase);

    private bool IsDefaultDatabase(string database) =>
        SqlNaming.IsDefaultDatabase(database, _connection.DefaultDatabase);

    /// <summary>
    /// The plain database name of a tree node, without the "default" marker.
    /// </summary>
    private static string DatabaseNameOf(TreeNode? node)
    {
        if (node is null)
        {
            return string.Empty;
        }

        if (!string.IsNullOrEmpty(node.Name))
        {
            return node.Name;
        }

        const string marker = " (default)";
        return node.Text.EndsWith(marker, StringComparison.OrdinalIgnoreCase)
            ? node.Text[..^marker.Length]
            : node.Text;
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        switch (keyData)
        {
            case Keys.Control | Keys.Q:
                CreateQueryTab();
                return true;

            case Keys.Control | Keys.Shift | Keys.P:
                ShowCommandPalette();
                return true;

            case Keys.Control | Keys.Shift | Keys.A:
                OpenAiChat();
                return true;

            case Keys.Control | Keys.Shift | Keys.K:
                _ = CancelQueryAsync();
                return true;

            case Keys.Control | Keys.W:
                CloseTabAtIndex(_queryTabs.SelectedIndex);
                return true;

            case Keys.Control | Keys.S:
                SaveActiveTabAs();
                return true;

            case Keys.Control | Keys.O:
                OpenSqlFile();
                return true;

            case Keys.Control | Keys.Shift | Keys.F:
                FormatActiveQuery();
                return true;

            case Keys.Control | Keys.Alt | Keys.H:
                ShowHistory();
                return true;

            case Keys.Control | Keys.Alt | Keys.S:
                ShowSnippets();
                return true;

            case Keys.Control | Keys.D:
                ToggleConnection();
                return true;

            case Keys.F1:
                ShowShortcutHelp();
                return true;
        }

        return base.ProcessCmdKey(ref msg, keyData);
    }

    private bool RestoreSession()
    {
        if (!SettingsStore.Current.RestoreSession || SettingsStore.Current.OpenTabs.Count == 0)
        {
            return false;
        }

        foreach (SessionTab sessionTab in SettingsStore.Current.OpenTabs)
        {
            SqlEditor editor = CreateQueryTab(sessionTab.Text);
            if (FindTabFor(editor) is Panel page)
            {
                _queryTabs.SetTitle(_queryTabs.IndexOf(page), sessionTab.Title);
            }
        }

        return true;
    }

    private void SaveSession()
    {
        AppSettings settings = SettingsStore.Current;
        settings.OpenTabs = _queryTabs.Pages
            .Select(page =>
            {
                SqlEditor? editor = _editors.TryGetValue(page, out SqlEditor? found) ? found : null;
                return new SessionTab
                {
                    Title = _queryTabs.GetTitle(_queryTabs.IndexOf(page)),
                    Text = editor?.EditorText ?? string.Empty,
                    CaretPosition = editor?.CaretPosition ?? 0
                };
            })
            .ToList();

        settings.ActiveTabTitle = _queryTabs.GetTitle(_queryTabs.SelectedIndex);
        settings.SidebarWidth = mainSplit.SplitterDistance;
        settings.EditorSplitDistance = rightSplit.SplitterDistance;
        SettingsStore.Save();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        _schemaFilterTimer.Stop();
        _schemaFilterTimer.Dispose();
        SaveSession();
        _history.Save();
        _snippetService.Save();
        _profileService.Save();
        _queryService.Dispose();
        _connection.Dispose();
        ThemeManager.UnregisterRoot(this);
        base.OnFormClosing(e);
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        ApplySplitterPositions();
    }

    private void ApplySplitterPositions()
    {
        int maxSidebar = Math.Max(
            mainSplit.Panel1MinSize,
            mainSplit.Width - mainSplit.Panel2MinSize - mainSplit.SplitterWidth);

        mainSplit.SplitterDistance = Math.Clamp(
            SettingsStore.Current.SidebarWidth,
            mainSplit.Panel1MinSize,
            maxSidebar);

        int maxEditor = Math.Max(
            rightSplit.Panel1MinSize,
            rightSplit.Height - rightSplit.Panel2MinSize - rightSplit.SplitterWidth);

        rightSplit.SplitterDistance = Math.Clamp(
            SettingsStore.Current.EditorSplitDistance,
            rightSplit.Panel1MinSize,
            maxEditor);
    }

    private static string GetAppTitle()
    {
        return $"SQLSpark v{GetAppVersion()}";
    }

    private static string GetAppVersion()
    {
        string? rawVersion = typeof(MainForm).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
            ?? Application.ProductVersion;
        return string.IsNullOrWhiteSpace(rawVersion)
            ? "2.1"
            : rawVersion.Split('+')[0];
    }

    private void ShowAboutContact()
    {
        using var dialog = new AboutContactForm(
            GetAppVersion(),
            _connection.ServerDescription,
            () => CheckForUpdatesAsync(silent: false));
        dialog.ShowDialog(this);
    }

    private async Task CheckForUpdatesAsync(bool silent)
    {
        string currentVersion = GetAppVersion();
        try
        {
            if (!silent)
            {
                lblStatus.Text = "Checking for updates…";
            }

            UpdateInfo? update = await _updateService.CheckForUpdateAsync(currentVersion);
            if (IsDisposed)
            {
                return;
            }

            if (update is null)
            {
                if (!silent)
                {
                    lblStatus.Text = $"You are on the latest version (SQLSpark v{currentVersion}).";
                    MessageBox.Show(
                        this,
                        $"You're already running the latest version (SQLSpark v{currentVersion}).",
                        "No Updates Available",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Information);
                }
                return;
            }

            lblStatus.Text = $"Update available: SQLSpark v{update.VersionText}";
            using var dialog = new UpdateDialog(_updateService, update, currentVersion);
            if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                Close();
            }
        }
        catch (Exception ex)
        {
            if (!silent && !IsDisposed)
            {
                lblStatus.Text = "Could not check for updates.";
                MessageBox.Show(
                    this,
                    $"Could not check for updates:\n{ex.Message}",
                    "Update Check Failed",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
            }
        }
    }
}