using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using MySqlQueryBrowser.App;
using MySqlQueryBrowser.Controls;
using MySqlQueryBrowser.Services;

namespace MySqlQueryBrowser.Forms;

public sealed class AiChatForm : Form
{
    private readonly AiSqlService _aiService = new();
    private readonly SchemaCache _schemaCache;
    private readonly Func<string?> _getActiveDatabase;
    private readonly Action<string> _insertSql;
    private readonly Action<string> _openInNewTab;
    private readonly List<AiChatMessage> _history = new();

    private CancellationTokenSource? _cts;
    private bool _suppressQuickModelEvents;

    private readonly Panel _headerBar;
    private readonly Label _titleLabel;
    private readonly Label _subtitleLabel;
    private readonly ThemedButton _settingsToggleButton;
    private readonly ThemedButton _clearButton;

    private readonly Panel _modelBar;
    private readonly Label _quickProviderLabel;
    private readonly ComboBox _quickProviderBox;
    private readonly Label _quickModelLabel;
    private readonly ComboBox _quickModelBox;
    private readonly CheckBox _quickSchemaCheck;

    private readonly Panel _settingsHost;
    private readonly Panel _settingsCard;
    private readonly ComboBox _providerBox;
    private readonly TextBox _endpointBox;
    private readonly ComboBox _modelBox;
    private readonly TextBox _apiKeyBox;
    private readonly CheckBox _showKeyCheck;
    private readonly Label _keyHintLabel;
    private readonly CheckBox _includeSchemaCheck;
    private readonly ThemedButton _saveSettingsButton;
    private readonly ThemedButton _cancelSettingsButton;

    private readonly FlowLayoutPanel _messagesPanel;
    private readonly Panel _composerHost;
    private readonly Panel _composerBox;
    private readonly TextBox _promptBox;
    private readonly ThemedButton _sendButton;
    private readonly ThemedButton _cancelButton;
    private readonly Label _hintLabel;
    private readonly Panel _statusBar;
    private readonly Panel _statusDot;
    private readonly Label _statusLabel;

    private Color _statusDotColor = Color.FromArgb(16, 185, 129);
    private bool _promptFocused;

    public AiChatForm(
        SchemaCache schemaCache,
        Func<string?> getActiveDatabase,
        Action<string> insertSql,
        Action<string> openInNewTab)
    {
        _schemaCache = schemaCache;
        _getActiveDatabase = getActiveDatabase;
        _insertSql = insertSql;
        _openInNewTab = openInNewTab;

        Text = "AI SQL Chat — SQLSpark";
        StartPosition = FormStartPosition.CenterParent;
        Size = new Size(840, 720);
        MinimumSize = new Size(620, 520);
        Font = Theme.UiFont(9.25f);
        DoubleBuffered = true;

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
        }

        // ── Gradient Header Bar ─────────────────────────────────────────────
        _headerBar = new Panel { Dock = DockStyle.Top, Height = 64, Padding = new Padding(16, 10, 16, 10) };
        _headerBar.Paint += PaintHeaderBar;
        _headerBar.Resize += (_, _) => _headerBar.Invalidate();

        var titleStack = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = Color.Transparent
        };

        _titleLabel = new Label
        {
            Text = "✦  AI SQL Assistant",
            UseMnemonic = false,
            Font = Theme.UiFont(13f, FontStyle.Bold),
            ForeColor = Color.White,
            BackColor = Color.Transparent,
            AutoSize = true,
            Location = new Point(0, 1)
        };

        _subtitleLabel = new Label
        {
            Text = "Google Gemini  •  Schema ON",
            UseMnemonic = false,
            Font = Theme.UiFont(8.5f),
            ForeColor = Color.FromArgb(228, 240, 255),
            BackColor = Color.Transparent,
            AutoSize = true,
            Location = new Point(2, 26)
        };

        titleStack.Controls.Add(_titleLabel);
        titleStack.Controls.Add(_subtitleLabel);

        var headerActions = new FlowLayoutPanel
        {
            Dock = DockStyle.Right,
            AutoSize = true,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            BackColor = Color.Transparent,
            Padding = new Padding(0, 6, 0, 0),
            Margin = Padding.Empty
        };

        _settingsToggleButton = new ThemedButton
        {
            Text = "Settings",
            Variant = ButtonVariant.Secondary,
            Size = new Size(92, 32),
            CornerRadius = 8,
            Margin = new Padding(0, 0, 8, 0),
            Font = Theme.UiFont(8.75f, FontStyle.Bold)
        };
        _settingsToggleButton.Click += (_, _) => ToggleSettingsPanel();

        _clearButton = new ThemedButton
        {
            Text = "Clear Chat",
            Variant = ButtonVariant.Secondary,
            Size = new Size(96, 32),
            CornerRadius = 8,
            Margin = Padding.Empty,
            Font = Theme.UiFont(8.75f, FontStyle.Bold)
        };
        _clearButton.Click += (_, _) => ClearChat();

        headerActions.Controls.Add(_settingsToggleButton);
        headerActions.Controls.Add(_clearButton);

        _headerBar.Controls.Add(titleStack);
        _headerBar.Controls.Add(headerActions);

        // ── Quick Provider & Model Switcher Bar ─────────────────────────────
        _modelBar = new Panel
        {
            Dock = DockStyle.Top,
            Height = 46,
            Padding = new Padding(14, 8, 14, 7)
        };
        _modelBar.Resize += (_, _) => _modelBar.Invalidate();
        _modelBar.Paint += (_, e) =>
        {
            if (_modelBar.Width <= 0 || _modelBar.Height <= 0) return;
            ThemePalette palette = ThemeManager.Current;
            using var pen = new Pen(palette.Border);
            e.Graphics.DrawLine(pen, 0, _modelBar.Height - 1, _modelBar.Width, _modelBar.Height - 1);
        };

        var modelBarFlow = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            AutoScroll = false,
            Margin = Padding.Empty
        };

        _quickProviderLabel = new Label
        {
            Text = "Provider:",
            UseMnemonic = false,
            AutoSize = true,
            Font = Theme.UiFont(8.5f, FontStyle.Bold),
            Padding = new Padding(0, 6, 2, 0),
            Margin = new Padding(0, 0, 2, 0)
        };

        _quickProviderBox = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList,
            Width = 178,
            Font = Theme.UiFont(8.75f),
            Margin = new Padding(0, 2, 12, 0)
        };
        foreach (AiProviderPreset preset in AiSqlService.Presets)
        {
            _quickProviderBox.Items.Add(preset.Name);
        }
        _quickProviderBox.SelectedIndexChanged += OnQuickProviderChanged;

        _quickModelLabel = new Label
        {
            Text = "Model:",
            UseMnemonic = false,
            AutoSize = true,
            Font = Theme.UiFont(8.5f, FontStyle.Bold),
            Padding = new Padding(0, 6, 2, 0),
            Margin = new Padding(0, 0, 2, 0)
        };

        _quickModelBox = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDown,
            Width = 240,
            Font = Theme.UiFont(8.75f),
            Margin = new Padding(0, 2, 14, 0)
        };
        _quickModelBox.SelectedIndexChanged += OnQuickModelSelected;
        _quickModelBox.Leave += (_, _) => CommitQuickModelText();
        _quickModelBox.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                CommitQuickModelText();
                _promptBox?.Focus();
            }
        };

        _quickSchemaCheck = new CheckBox
        {
            Text = "Schema Context",
            UseMnemonic = false,
            AutoSize = true,
            Font = Theme.UiFont(8.5f),
            Padding = new Padding(0, 4, 0, 0),
            Margin = Padding.Empty
        };
        _quickSchemaCheck.CheckedChanged += OnQuickSchemaToggled;

        modelBarFlow.Controls.Add(_quickProviderLabel);
        modelBarFlow.Controls.Add(_quickProviderBox);
        modelBarFlow.Controls.Add(_quickModelLabel);
        modelBarFlow.Controls.Add(_quickModelBox);
        modelBarFlow.Controls.Add(_quickSchemaCheck);
        _modelBar.Controls.Add(modelBarFlow);

        // ── Collapsible Settings Card ───────────────────────────────────────
        _settingsHost = new Panel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            Padding = new Padding(16, 10, 16, 4),
            Visible = false
        };

        _settingsCard = new Panel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            Padding = new Padding(16, 12, 16, 12)
        };
        _settingsCard.Paint += PaintRoundedCard;

        var settingsTitle = new Label
        {
            Text = "AI Provider & Model Configuration",
            Dock = DockStyle.Top,
            Height = 24,
            Font = Theme.UiFont(9.5f, FontStyle.Bold)
        };

        var grid = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 2,
            RowCount = 6,
            Padding = new Padding(0, 4, 0, 6)
        };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 118));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        _providerBox = new ComboBox
        {
            Dock = DockStyle.Fill,
            DropDownStyle = ComboBoxStyle.DropDownList,
            Font = Theme.UiFont(9f)
        };
        foreach (AiProviderPreset preset in AiSqlService.Presets)
        {
            _providerBox.Items.Add(preset.Name);
        }
        _providerBox.SelectedIndexChanged += OnProviderChanged;

        _endpointBox = new TextBox
        {
            Dock = DockStyle.Fill,
            BorderStyle = BorderStyle.FixedSingle,
            Font = Theme.UiFont(9f)
        };

        _modelBox = new ComboBox
        {
            Dock = DockStyle.Fill,
            DropDownStyle = ComboBoxStyle.DropDown,
            Font = Theme.UiFont(9f)
        };

        var keyRow = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            Margin = Padding.Empty,
            AutoSize = true
        };
        keyRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        keyRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        _apiKeyBox = new TextBox
        {
            Dock = DockStyle.Fill,
            BorderStyle = BorderStyle.FixedSingle,
            UseSystemPasswordChar = true,
            Font = Theme.UiFont(9f)
        };
        _showKeyCheck = new CheckBox
        {
            Text = "Show",
            AutoSize = true,
            Font = Theme.UiFont(8.5f),
            Padding = new Padding(8, 3, 0, 0)
        };
        _showKeyCheck.CheckedChanged += (_, _) => _apiKeyBox.UseSystemPasswordChar = !_showKeyCheck.Checked;
        keyRow.Controls.Add(_apiKeyBox, 0, 0);
        keyRow.Controls.Add(_showKeyCheck, 1, 0);

        _keyHintLabel = new Label
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            Font = Theme.UiFont(8.25f),
            Padding = new Padding(0, 1, 0, 4)
        };

        _includeSchemaCheck = new CheckBox
        {
            Text = "Include active database schema (tables & columns) in prompt",
            AutoSize = true,
            Font = Theme.UiFont(8.75f)
        };

        void AddSettingRow(int row, string label, Control control)
        {
            grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            var lbl = new Label
            {
                Text = label,
                AutoSize = true,
                Font = Theme.UiFont(8.75f, FontStyle.Bold),
                Padding = new Padding(0, 5, 8, 2)
            };
            grid.Controls.Add(lbl, 0, row);
            grid.Controls.Add(control, 1, row);
        }

        AddSettingRow(0, "Provider", _providerBox);
        AddSettingRow(1, "Model", _modelBox);
        AddSettingRow(2, "Endpoint URL", _endpointBox);
        AddSettingRow(3, "API Key", keyRow);
        AddSettingRow(4, string.Empty, _keyHintLabel);
        AddSettingRow(5, string.Empty, _includeSchemaCheck);

        var saveRow = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            FlowDirection = FlowDirection.RightToLeft,
            Padding = new Padding(0, 4, 0, 0)
        };

        _saveSettingsButton = new ThemedButton
        {
            Text = "Save Settings",
            Variant = ButtonVariant.Primary,
            Size = new Size(124, 32),
            CornerRadius = 8,
            Font = Theme.UiFont(8.75f, FontStyle.Bold),
            Margin = new Padding(8, 0, 0, 0)
        };
        _saveSettingsButton.Click += (_, _) => SaveSettings();

        _cancelSettingsButton = new ThemedButton
        {
            Text = "Close",
            Variant = ButtonVariant.Secondary,
            Size = new Size(80, 32),
            CornerRadius = 8,
            Font = Theme.UiFont(8.75f)
        };
        _cancelSettingsButton.Click += (_, _) => SetSettingsVisible(false);

        saveRow.Controls.Add(_saveSettingsButton);
        saveRow.Controls.Add(_cancelSettingsButton);

        _settingsCard.Controls.Add(saveRow);
        _settingsCard.Controls.Add(grid);
        _settingsCard.Controls.Add(settingsTitle);
        _settingsHost.Controls.Add(_settingsCard);

        // ── Chat Messages Area ──────────────────────────────────────────────
        _messagesPanel = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoScroll = true,
            Padding = new Padding(16, 14, 16, 12)
        };
        _messagesPanel.Resize += (_, _) => ResizeMessageCards();

        // ── Modern Composer / Input Area ────────────────────────────────────
        _composerHost = new Panel
        {
            Dock = DockStyle.Bottom,
            Height = 140,
            Padding = new Padding(16, 10, 16, 8)
        };
        _composerHost.Resize += (_, _) => _composerHost.Invalidate();
        _composerHost.Paint += (_, e) =>
        {
            if (_composerHost.Width <= 0 || _composerHost.Height <= 0) return;
            ThemePalette palette = ThemeManager.Current;
            using var pen = new Pen(palette.Border);
            e.Graphics.DrawLine(pen, 0, 0, _composerHost.Width, 0);
        };

        _composerBox = new Panel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(12, 10, 10, 10)
        };
        _composerBox.Resize += (_, _) => _composerBox.Invalidate();
        _composerBox.Paint += PaintComposerBox;

        _promptBox = new TextBox
        {
            Dock = DockStyle.Fill,
            Multiline = true,
            BorderStyle = BorderStyle.None,
            ScrollBars = ScrollBars.Vertical,
            Font = Theme.UiFont(9.75f),
            PlaceholderText = "Describe a SQL query, stored procedure, or optimization in plain English…"
        };
        _promptBox.GotFocus += (_, _) => { _promptFocused = true; _composerBox.Invalidate(); };
        _promptBox.LostFocus += (_, _) => { _promptFocused = false; _composerBox.Invalidate(); };
        _promptBox.KeyDown += async (_, e) =>
        {
            if (e.Control && e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                await SendPromptAsync();
            }
        };

        var composerActions = new FlowLayoutPanel
        {
            Dock = DockStyle.Right,
            Width = 108,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            Padding = new Padding(10, 2, 0, 0),
            Margin = Padding.Empty
        };

        _sendButton = new ThemedButton
        {
            Text = "Send  ➤",
            Variant = ButtonVariant.Primary,
            Size = new Size(94, 34),
            CornerRadius = 8,
            Font = Theme.UiFont(9f, FontStyle.Bold),
            Margin = new Padding(0, 0, 0, 6)
        };
        _sendButton.Click += async (_, _) => await SendPromptAsync();

        _cancelButton = new ThemedButton
        {
            Text = "Stop",
            Variant = ButtonVariant.Danger,
            Size = new Size(94, 28),
            CornerRadius = 8,
            Enabled = false,
            Font = Theme.UiFont(8.5f, FontStyle.Bold),
            Margin = Padding.Empty
        };
        _cancelButton.Click += (_, _) => _cts?.Cancel();

        composerActions.Controls.Add(_sendButton);
        composerActions.Controls.Add(_cancelButton);

        _composerBox.Controls.Add(_promptBox);
        _composerBox.Controls.Add(composerActions);

        _hintLabel = new Label
        {
            Dock = DockStyle.Bottom,
            Height = 22,
            UseMnemonic = false,
            Text = "Press Ctrl+Enter to send  •  Stored procedures & functions use DELIMITER $$",
            Font = Theme.UiFont(8f),
            TextAlign = ContentAlignment.BottomLeft,
            Padding = new Padding(2, 4, 0, 0)
        };

        _composerHost.Controls.Add(_composerBox);
        _composerHost.Controls.Add(_hintLabel);

        // ── Status Bar ──────────────────────────────────────────────────────
        _statusBar = new Panel
        {
            Dock = DockStyle.Bottom,
            Height = 26,
            Padding = new Padding(16, 0, 16, 0)
        };
        _statusBar.Resize += (_, _) => _statusBar.Invalidate();
        _statusBar.Paint += (_, e) =>
        {
            if (_statusBar.Width <= 0 || _statusBar.Height <= 0) return;
            ThemePalette palette = ThemeManager.Current;
            using var pen = new Pen(palette.Border);
            e.Graphics.DrawLine(pen, 0, 0, _statusBar.Width, 0);
        };

        _statusDot = new Panel
        {
            Dock = DockStyle.Left,
            Width = 14,
            BackColor = Color.Transparent
        };
        _statusDot.Paint += (_, e) =>
        {
            GraphicsUtil.SetQuality(e.Graphics);
            using var brush = new SolidBrush(_statusDotColor);
            e.Graphics.FillEllipse(brush, 1, (_statusDot.Height - 8) / 2, 8, 8);
        };

        _statusLabel = new Label
        {
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            Font = Theme.UiFont(8.25f),
            Text = "Ready."
        };

        _statusBar.Controls.Add(_statusLabel);
        _statusBar.Controls.Add(_statusDot);

        Controls.Add(_messagesPanel);
        Controls.Add(_settingsHost);
        Controls.Add(_modelBar);
        Controls.Add(_headerBar);
        Controls.Add(_composerHost);
        Controls.Add(_statusBar);

        ThemeManager.ThemeChanged += OnThemeChanged;

        LoadSettingsToUi();
        ApplyTheme(ThemeManager.Current);
        AddWelcomeCard();

        AiSettings ai = SettingsStore.Current.Ai;
        AiProviderPreset? currentPreset = FindPreset(ai.Provider);
        if ((currentPreset?.RequiresApiKey ?? false) && string.IsNullOrWhiteSpace(ai.GetApiKey()))
        {
            SetSettingsVisible(true);
            SetStatus($"Enter your {ai.Provider} API key in Settings and click Save Settings.", ThemeManager.Current.Warning);
        }
    }

    private void OnThemeChanged(object? sender, EventArgs e)
    {
        if (!IsDisposed)
        {
            ApplyTheme(ThemeManager.Current);
        }
    }

    public void ApplyTheme(ThemePalette palette)
    {
        BackColor = palette.SurfaceSunken;
        ForeColor = palette.Text;

        _modelBar.BackColor = palette.Surface;
        _quickProviderLabel.ForeColor = palette.Text;
        _quickProviderBox.BackColor = palette.SurfaceAlt;
        _quickProviderBox.ForeColor = palette.Text;
        _quickModelLabel.ForeColor = palette.Text;
        _quickModelBox.BackColor = palette.SurfaceAlt;
        _quickModelBox.ForeColor = palette.Text;
        _quickSchemaCheck.ForeColor = palette.Text;

        _settingsHost.BackColor = palette.SurfaceSunken;
        _settingsCard.BackColor = palette.Surface;
        _keyHintLabel.ForeColor = palette.TextMuted;
        _providerBox.BackColor = palette.SurfaceAlt;
        _providerBox.ForeColor = palette.Text;
        _modelBox.BackColor = palette.SurfaceAlt;
        _modelBox.ForeColor = palette.Text;
        _endpointBox.BackColor = palette.SurfaceAlt;
        _endpointBox.ForeColor = palette.Text;
        _apiKeyBox.BackColor = palette.SurfaceAlt;
        _apiKeyBox.ForeColor = palette.Text;
        _showKeyCheck.ForeColor = palette.Text;
        _includeSchemaCheck.ForeColor = palette.Text;

        _messagesPanel.BackColor = palette.SurfaceSunken;
        _composerHost.BackColor = palette.Surface;
        _composerBox.BackColor = palette.EditorBg;
        _promptBox.BackColor = palette.EditorBg;
        _promptBox.ForeColor = palette.EditorFg;
        _hintLabel.ForeColor = palette.TextMuted;

        _statusBar.BackColor = palette.SurfaceAlt;
        _statusLabel.ForeColor = palette.TextMuted;

        _headerBar.Invalidate();
        _modelBar.Invalidate();
        _settingsCard.Invalidate();
        _composerHost.Invalidate();
        _composerBox.Invalidate();
        _statusBar.Invalidate();
        _statusDot.Invalidate();
    }

    private void PaintHeaderBar(object? sender, PaintEventArgs e)
    {
        ThemePalette palette = ThemeManager.Current;
        if (_headerBar.Width <= 0 || _headerBar.Height <= 0)
        {
            return;
        }

        using var brush = new LinearGradientBrush(
            _headerBar.ClientRectangle,
            palette.Accent,
            palette.AccentSecondary,
            LinearGradientMode.Horizontal);
        e.Graphics.FillRectangle(brush, _headerBar.ClientRectangle);

        using var linePen = new Pen(GraphicsUtil.Alpha(Color.White, 55));
        e.Graphics.DrawLine(linePen, 0, _headerBar.Height - 1, _headerBar.Width, _headerBar.Height - 1);
    }

    private void PaintRoundedCard(object? sender, PaintEventArgs e)
    {
        if (sender is not Control ctrl || ctrl.Width <= 1 || ctrl.Height <= 1)
        {
            return;
        }

        ThemePalette palette = ThemeManager.Current;
        GraphicsUtil.SetQuality(e.Graphics);
        Rectangle rect = new(0, 0, ctrl.Width - 1, ctrl.Height - 1);
        GraphicsUtil.FillRounded(e.Graphics, rect, 10, palette.Surface);
        GraphicsUtil.DrawRounded(e.Graphics, rect, 10, palette.BorderStrong);
    }

    private void PaintComposerBox(object? sender, PaintEventArgs e)
    {
        if (_composerBox.Width <= 1 || _composerBox.Height <= 1)
        {
            return;
        }

        ThemePalette palette = ThemeManager.Current;
        GraphicsUtil.SetQuality(e.Graphics);
        Rectangle rect = new(0, 0, _composerBox.Width - 1, _composerBox.Height - 1);
        GraphicsUtil.FillRounded(e.Graphics, rect, 10, palette.EditorBg);
        Color border = _promptFocused ? palette.Accent : palette.BorderStrong;
        GraphicsUtil.DrawRounded(e.Graphics, rect, 10, border, _promptFocused ? 1.5f : 1f);
    }

    private void ToggleSettingsPanel()
    {
        SetSettingsVisible(!_settingsHost.Visible);
    }

    private void SetSettingsVisible(bool visible)
    {
        _settingsHost.Visible = visible;
        _settingsToggleButton.IsChecked = visible;
        _settingsToggleButton.Invalidate();
    }

    private void LoadSettingsToUi()
    {
        AiSettings ai = SettingsStore.Current.Ai;

        int index = FindPresetIndex(ai.Provider);
        _suppressQuickModelEvents = true;
        _providerBox.SelectedIndex = index;
        _quickProviderBox.SelectedIndex = index;
        _suppressQuickModelEvents = false;

        PopulateModelChoices(_providerBox.SelectedItem?.ToString(), ai.Model);
        _endpointBox.Text = ai.EndpointUrl;
        _apiKeyBox.Text = ai.GetApiKey();
        _includeSchemaCheck.Checked = ai.IncludeSchemaContext;

        _suppressQuickModelEvents = true;
        _quickSchemaCheck.Checked = ai.IncludeSchemaContext;
        _suppressQuickModelEvents = false;

        UpdateProviderHeader();
        UpdateKeyHint();
    }

    private void PopulateModelChoices(string? providerName, string? currentModel)
    {
        AiProviderPreset? preset = FindPreset(providerName);

        _suppressQuickModelEvents = true;
        _modelBox.Items.Clear();
        _quickModelBox.Items.Clear();

        if (preset is not null)
        {
            foreach (string model in preset.SuggestedModels)
            {
                _modelBox.Items.Add(model);
                _quickModelBox.Items.Add(model);
            }
        }

        string selected = !string.IsNullOrWhiteSpace(currentModel)
            ? currentModel
            : preset?.DefaultModel ?? string.Empty;

        _modelBox.Text = selected;
        _quickModelBox.Text = selected;
        _suppressQuickModelEvents = false;
    }

    private void OnProviderChanged(object? sender, EventArgs e)
    {
        if (_suppressQuickModelEvents)
        {
            return;
        }

        string? name = _providerBox.SelectedItem?.ToString();
        AiProviderPreset? preset = FindPreset(name);
        if (preset is null)
        {
            return;
        }

        _suppressQuickModelEvents = true;
        _quickProviderBox.SelectedIndex = _providerBox.SelectedIndex;
        _suppressQuickModelEvents = false;

        if (!string.IsNullOrEmpty(preset.EndpointUrl))
        {
            _endpointBox.Text = preset.EndpointUrl;
        }

        PopulateModelChoices(preset.Name, preset.DefaultModel);
        _keyHintLabel.Text = preset.KeyHint;
    }

    private void OnQuickProviderChanged(object? sender, EventArgs e)
    {
        if (_suppressQuickModelEvents)
        {
            return;
        }

        string? name = _quickProviderBox.SelectedItem?.ToString();
        AiProviderPreset? preset = FindPreset(name);
        if (preset is null)
        {
            return;
        }

        AiSettings ai = SettingsStore.Current.Ai;
        ai.Provider = preset.Name;
        if (!string.IsNullOrEmpty(preset.EndpointUrl))
        {
            ai.EndpointUrl = preset.EndpointUrl;
            _endpointBox.Text = preset.EndpointUrl;
        }

        if (!string.IsNullOrEmpty(preset.DefaultModel))
        {
            ai.Model = preset.DefaultModel;
        }

        _suppressQuickModelEvents = true;
        _providerBox.SelectedIndex = _quickProviderBox.SelectedIndex;
        _suppressQuickModelEvents = false;

        PopulateModelChoices(preset.Name, preset.DefaultModel);
        _keyHintLabel.Text = preset.KeyHint;
        SettingsStore.Save();
        UpdateProviderHeader();

        if (preset.RequiresApiKey && string.IsNullOrWhiteSpace(ai.GetApiKey()))
        {
            SetSettingsVisible(true);
            SetStatus($"Switched to {preset.Name}. Enter your API key in Settings and click Save Settings.", ThemeManager.Current.Warning);
        }
        else
        {
            SetStatus($"Switched to {preset.Name} ({ai.Model}).", ThemeManager.Current.Success);
        }
    }

    private void OnQuickModelSelected(object? sender, EventArgs e)
    {
        if (_suppressQuickModelEvents)
        {
            return;
        }

        CommitQuickModelText();
    }

    private void CommitQuickModelText()
    {
        if (_suppressQuickModelEvents)
        {
            return;
        }

        string model = _quickModelBox.Text.Trim();
        if (string.IsNullOrEmpty(model))
        {
            return;
        }

        AiSettings ai = SettingsStore.Current.Ai;
        if (string.Equals(ai.Model, model, StringComparison.Ordinal))
        {
            return;
        }

        ai.Model = model;
        _modelBox.Text = model;
        SettingsStore.Save();
        UpdateProviderHeader();
        SetStatus($"Switched model to {model}.", ThemeManager.Current.Success);
    }

    private void OnQuickSchemaToggled(object? sender, EventArgs e)
    {
        if (_suppressQuickModelEvents)
        {
            return;
        }

        AiSettings ai = SettingsStore.Current.Ai;
        ai.IncludeSchemaContext = _quickSchemaCheck.Checked;
        _includeSchemaCheck.Checked = _quickSchemaCheck.Checked;
        SettingsStore.Save();
        UpdateProviderHeader();
        SetStatus(ai.IncludeSchemaContext ? "Database schema context enabled." : "Database schema context disabled.", ThemeManager.Current.Accent);
    }

    private void UpdateKeyHint()
    {
        AiProviderPreset? preset = FindPreset(_providerBox.SelectedItem?.ToString());
        _keyHintLabel.Text = preset?.KeyHint ?? string.Empty;
    }

    private void UpdateProviderHeader()
    {
        AiSettings ai = SettingsStore.Current.Ai;
        string schemaInfo = ai.IncludeSchemaContext ? "Schema ON" : "Schema OFF";
        string? db = _getActiveDatabase();
        string dbText = string.IsNullOrWhiteSpace(db) ? "No DB selected" : $"DB: {db}";
        _subtitleLabel.Text = $"{ai.Provider}  •  {ai.Model}  •  {schemaInfo}  •  {dbText}";
    }

    private void SaveSettings()
    {
        AiSettings ai = SettingsStore.Current.Ai;
        ai.Provider = _providerBox.SelectedItem?.ToString() ?? "Google Gemini";
        ai.EndpointUrl = _endpointBox.Text.Trim();
        ai.Model = _modelBox.Text.Trim();
        ai.SetApiKey(_apiKeyBox.Text);
        ai.IncludeSchemaContext = _includeSchemaCheck.Checked;
        SettingsStore.Save();

        _suppressQuickModelEvents = true;
        _quickProviderBox.SelectedIndex = FindPresetIndex(ai.Provider);
        PopulateModelChoices(ai.Provider, ai.Model);
        _quickSchemaCheck.Checked = ai.IncludeSchemaContext;
        _suppressQuickModelEvents = false;

        UpdateProviderHeader();
        SetSettingsVisible(false);
        SetStatus($"Saved settings for {ai.Provider} ({ai.Model}).", ThemeManager.Current.Success);
    }

    private void ClearChat()
    {
        _history.Clear();
        _messagesPanel.Controls.Clear();
        AddWelcomeCard();
        SetStatus("Chat cleared.", ThemeManager.Current.Success);
    }

    private void SetStatus(string text, Color dotColor)
    {
        _statusLabel.Text = text;
        _statusDotColor = dotColor;
        _statusDot.Invalidate();
    }

    private async Task SendPromptAsync()
    {
        string prompt = _promptBox.Text.Trim();
        if (prompt.Length == 0 || _cts is not null)
        {
            return;
        }

        _promptBox.Clear();
        _history.Add(new AiChatMessage("user", prompt));
        AddUserCard(prompt);

        _sendButton.Enabled = false;
        _cancelButton.Enabled = true;
        SetStatus($"Thinking with {SettingsStore.Current.Ai.Model}…", ThemeManager.Current.Accent);
        _cts = new CancellationTokenSource();

        try
        {
            AiSqlResponse response = await _aiService.SendAsync(
                SettingsStore.Current.Ai,
                _getActiveDatabase(),
                _schemaCache,
                _history,
                _cts.Token);

            _history.Add(new AiChatMessage("assistant", response.RawText));
            AddAssistantCard(response);
            SetStatus("Done.", ThemeManager.Current.Success);
        }
        catch (OperationCanceledException)
        {
            SetStatus("Request cancelled.", ThemeManager.Current.Warning);
        }
        catch (Exception ex)
        {
            AddErrorCard(ex.Message);
            SetStatus($"Error: {ex.Message}", ThemeManager.Current.Danger);
        }
        finally
        {
            _cts?.Dispose();
            _cts = null;
            _sendButton.Enabled = true;
            _cancelButton.Enabled = false;
            _promptBox.Focus();
        }
    }

    private void AddWelcomeCard()
    {
        ThemePalette palette = ThemeManager.Current;
        int width = CardWidth();

        var card = new Panel
        {
            Width = width,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            BackColor = palette.Surface,
            Padding = new Padding(18, 16, 18, 14),
            Margin = new Padding(0, 0, 0, 12)
        };
        card.Paint += (_, e) =>
        {
            if (card.Width <= 2 || card.Height <= 2) return;
            GraphicsUtil.SetQuality(e.Graphics);
            Rectangle rect = new(0, 0, card.Width - 1, card.Height - 1);
            GraphicsUtil.DrawRounded(e.Graphics, rect, 12, palette.BorderStrong);
        };

        var layout = new TableLayoutPanel
        {
            ColumnCount = 1,
            RowCount = 3,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Width = width - 36,
            BackColor = palette.Surface,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        var title = new Label
        {
            Text = "Ask anything in plain English",
            UseMnemonic = false,
            AutoSize = true,
            MaximumSize = new Size(width - 40, 0),
            Font = Theme.UiFont(10.5f, FontStyle.Bold),
            ForeColor = palette.Text,
            BackColor = palette.Surface,
            Margin = new Padding(0, 0, 0, 4)
        };

        var subtitle = new Label
        {
            Text = "Generate MySQL queries, stored procedures, functions, triggers, or optimize slow SQL. Procedures & functions are wrapped with DELIMITER $$ so they can be saved and reused in any MySQL client.",
            UseMnemonic = false,
            AutoSize = true,
            MaximumSize = new Size(width - 40, 0),
            Font = Theme.UiFont(9f),
            ForeColor = palette.TextMuted,
            BackColor = palette.Surface,
            Margin = new Padding(0, 0, 0, 12)
        };

        var chips = new FlowLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = true,
            MaximumSize = new Size(width - 36, 0),
            BackColor = palette.Surface,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };

        string[] starters =
        {
            "Show top 10 records from the largest table",
            "Find duplicate email rows in users",
            "Create a stored procedure to upsert a customer",
            "Write a query to calculate monthly totals"
        };

        foreach (string starter in starters)
        {
            var chip = new ThemedButton
            {
                Text = starter,
                Variant = ButtonVariant.Secondary,
                AutoSize = false,
                Height = 32,
                Width = Math.Min(width - 44, TextRenderer.MeasureText(starter, Theme.UiFont(8.5f)).Width + 28),
                CornerRadius = 16,
                Font = Theme.UiFont(8.35f),
                Margin = new Padding(0, 0, 8, 8)
            };
            chip.Click += async (_, _) =>
            {
                _promptBox.Text = starter;
                await SendPromptAsync();
            };
            chips.Controls.Add(chip);
        }

        layout.Controls.Add(title, 0, 0);
        layout.Controls.Add(subtitle, 0, 1);
        layout.Controls.Add(chips, 0, 2);
        card.Controls.Add(layout);
        card.Tag = layout;
        _messagesPanel.Controls.Add(card);
    }

    private void AddUserCard(string text)
    {
        ThemePalette palette = ThemeManager.Current;
        int width = CardWidth();
        var card = new Panel
        {
            Width = width,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            BackColor = palette.AccentSoft,
            Padding = new Padding(14, 10, 14, 10),
            Margin = new Padding(0, 0, 0, 10)
        };
        card.Paint += (_, e) =>
        {
            if (card.Width <= 2 || card.Height <= 2) return;
            GraphicsUtil.SetQuality(e.Graphics);
            Rectangle rect = new(0, 0, card.Width - 1, card.Height - 1);
            GraphicsUtil.DrawRounded(e.Graphics, rect, 10, GraphicsUtil.Alpha(palette.Accent, 110));
        };

        var layout = new TableLayoutPanel
        {
            ColumnCount = 1,
            RowCount = 2,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Width = width - 28,
            BackColor = palette.AccentSoft,
            Margin = Padding.Empty
        };

        var header = new Label
        {
            Text = "You",
            UseMnemonic = false,
            AutoSize = true,
            Font = Theme.UiFont(8.5f, FontStyle.Bold),
            ForeColor = palette.Accent,
            BackColor = palette.AccentSoft,
            Margin = new Padding(0, 0, 0, 3)
        };

        var body = new Label
        {
            Text = text,
            UseMnemonic = false,
            AutoSize = true,
            MaximumSize = new Size(width - 32, 0),
            Font = Theme.UiFont(9.5f),
            ForeColor = palette.Text,
            BackColor = palette.AccentSoft,
            Margin = Padding.Empty
        };

        layout.Controls.Add(header, 0, 0);
        layout.Controls.Add(body, 0, 1);
        card.Controls.Add(layout);
        card.Tag = layout;
        _messagesPanel.Controls.Add(card);
        _messagesPanel.ScrollControlIntoView(card);
    }

    private void AddAssistantCard(AiSqlResponse response)
    {
        ThemePalette palette = ThemeManager.Current;
        int width = CardWidth();

        var card = new Panel
        {
            Width = width,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            BackColor = palette.Surface,
            Padding = new Padding(14, 12, 14, 12),
            Margin = new Padding(0, 0, 0, 10)
        };
        card.Paint += (_, e) =>
        {
            if (card.Width <= 2 || card.Height <= 2) return;
            GraphicsUtil.SetQuality(e.Graphics);
            Rectangle rect = new(0, 0, card.Width - 1, card.Height - 1);
            GraphicsUtil.DrawRounded(e.Graphics, rect, 10, palette.BorderStrong);
        };

        var layout = new TableLayoutPanel
        {
            ColumnCount = 1,
            RowCount = 3,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Width = width - 28,
            BackColor = palette.Surface,
            Margin = Padding.Empty
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        var header = new Label
        {
            Text = $"✦  AI  •  {SettingsStore.Current.Ai.Provider}  •  {SettingsStore.Current.Ai.Model}",
            UseMnemonic = false,
            AutoSize = true,
            Font = Theme.UiFont(8.5f, FontStyle.Bold),
            ForeColor = palette.Accent,
            BackColor = palette.Surface,
            Margin = new Padding(0, 0, 0, 6)
        };

        string sql = response.ExtractedSql;
        int lineCount = Math.Clamp(sql.Split('\n').Length, 2, 18);
        var sqlContainer = new Panel
        {
            Width = width - 32,
            Height = Math.Min(320, Math.Max(74, lineCount * 19 + 20)),
            Padding = new Padding(8, 6, 8, 6),
            BackColor = palette.EditorBg,
            Margin = new Padding(0, 0, 0, 10)
        };
        sqlContainer.Resize += (_, _) => sqlContainer.Invalidate();
        sqlContainer.Paint += (_, e) =>
        {
            if (sqlContainer.Width <= 2 || sqlContainer.Height <= 2) return;
            GraphicsUtil.SetQuality(e.Graphics);
            Rectangle rect = new(0, 0, sqlContainer.Width - 1, sqlContainer.Height - 1);
            GraphicsUtil.DrawRounded(e.Graphics, rect, 8, palette.Border);
        };

        var sqlBox = new TextBox
        {
            Text = sql.Replace("\r\n", "\n").Replace("\n", "\r\n"),
            Dock = DockStyle.Fill,
            Multiline = true,
            ReadOnly = true,
            WordWrap = false,
            ScrollBars = ScrollBars.Both,
            Font = Theme.MonoFont(9.5f),
            BackColor = palette.EditorBg,
            ForeColor = palette.EditorFg,
            BorderStyle = BorderStyle.None
        };
        sqlContainer.Controls.Add(sqlBox);

        var actions = new FlowLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = true,
            BackColor = palette.Surface,
            Margin = Padding.Empty
        };

        var insertBtn = new ThemedButton
        {
            Text = "Insert in Editor",
            Variant = ButtonVariant.Primary,
            Size = new Size(122, 30),
            CornerRadius = 7,
            Font = Theme.UiFont(8.5f, FontStyle.Bold),
            Margin = new Padding(0, 0, 8, 0)
        };
        insertBtn.Click += (_, _) => _insertSql(sql);

        var newTabBtn = new ThemedButton
        {
            Text = "Open in New Tab",
            Variant = ButtonVariant.Secondary,
            Size = new Size(124, 30),
            CornerRadius = 7,
            Font = Theme.UiFont(8.5f),
            Margin = new Padding(0, 0, 8, 0)
        };
        newTabBtn.Click += (_, _) => _openInNewTab(sql);

        var copyBtn = new ThemedButton
        {
            Text = "Copy SQL",
            Variant = ButtonVariant.Secondary,
            Size = new Size(92, 30),
            CornerRadius = 7,
            Font = Theme.UiFont(8.5f),
            Margin = Padding.Empty
        };
        copyBtn.Click += (_, _) =>
        {
            if (SafeClipboard.SetText(sql))
            {
                SetStatus("Copied SQL to clipboard.", ThemeManager.Current.Success);
            }
        };

        actions.Controls.Add(insertBtn);
        actions.Controls.Add(newTabBtn);
        actions.Controls.Add(copyBtn);

        layout.Controls.Add(header, 0, 0);
        layout.Controls.Add(sqlContainer, 0, 1);
        layout.Controls.Add(actions, 0, 2);
        card.Controls.Add(layout);
        card.Tag = (layout, sqlContainer);

        _messagesPanel.Controls.Add(card);
        _messagesPanel.ScrollControlIntoView(card);
    }

    private void AddErrorCard(string message)
    {
        ThemePalette palette = ThemeManager.Current;
        int width = CardWidth();
        var card = new Panel
        {
            Width = width,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            BackColor = palette.Surface,
            Padding = new Padding(16, 10, 14, 10),
            Margin = new Padding(0, 0, 0, 10)
        };
        card.Paint += (_, e) =>
        {
            if (card.Width <= 2 || card.Height <= 2) return;
            GraphicsUtil.SetQuality(e.Graphics);
            Rectangle rect = new(0, 0, card.Width - 1, card.Height - 1);
            GraphicsUtil.DrawRounded(e.Graphics, rect, 10, GraphicsUtil.Alpha(palette.Danger, 150));
            using var barBrush = new SolidBrush(palette.Danger);
            e.Graphics.FillRectangle(barBrush, 1, 8, 4, Math.Max(8, card.Height - 16));
        };

        var label = new Label
        {
            Text = message,
            UseMnemonic = false,
            AutoSize = true,
            MaximumSize = new Size(width - 34, 0),
            Font = Theme.UiFont(9f),
            ForeColor = palette.Danger,
            BackColor = palette.Surface
        };

        card.Controls.Add(label);
        _messagesPanel.Controls.Add(card);
        _messagesPanel.ScrollControlIntoView(card);
    }

    private int CardWidth() => Math.Max(340, _messagesPanel.ClientSize.Width - 36);

    private void ResizeMessageCards()
    {
        int width = CardWidth();
        _messagesPanel.SuspendLayout();
        try
        {
            foreach (Control control in _messagesPanel.Controls)
            {
                if (control is Panel panel)
                {
                    panel.Width = width;
                    if (panel.Tag is TableLayoutPanel layout)
                    {
                        int innerW = Math.Max(260, width - panel.Padding.Horizontal);
                        layout.Width = innerW;
                        foreach (Control child in layout.Controls)
                        {
                            if (child is Label lbl)
                            {
                                lbl.MaximumSize = new Size(innerW, 0);
                            }
                            else if (child is FlowLayoutPanel flow)
                            {
                                flow.MaximumSize = new Size(innerW, 0);
                            }
                        }
                    }
                    else if (panel.Tag is ValueTuple<TableLayoutPanel, Panel> tuple)
                    {
                        int innerW = Math.Max(260, width - panel.Padding.Horizontal);
                        tuple.Item1.Width = innerW;
                        tuple.Item2.Width = innerW;
                        tuple.Item2.Invalidate();
                    }
                    panel.PerformLayout();
                    panel.Invalidate();
                }
            }
        }
        finally
        {
            _messagesPanel.ResumeLayout(true);
        }
    }

    private static int FindPresetIndex(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return 0;
        for (int i = 0; i < AiSqlService.Presets.Count; i++)
        {
            string presetName = AiSqlService.Presets[i].Name;
            if (string.Equals(presetName, name, StringComparison.OrdinalIgnoreCase) ||
                presetName.StartsWith(name, StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }
        return 0;
    }

    private static AiProviderPreset? FindPreset(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return null;
        return AiSqlService.Presets.FirstOrDefault(p =>
            string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase) ||
            p.Name.StartsWith(name, StringComparison.OrdinalIgnoreCase));
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        ThemeManager.ThemeChanged -= OnThemeChanged;
        _cts?.Cancel();
        base.OnFormClosing(e);
    }
}
