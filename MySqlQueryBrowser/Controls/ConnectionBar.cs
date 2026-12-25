using System.Drawing;
using System.Windows.Forms;
using MySqlQueryBrowser.App;

namespace MySqlQueryBrowser.Controls;

public sealed class ConnectionBar : UserControl, IThemedControl
{
    private readonly TableLayoutPanel _layout;
    private readonly Panel _actions;

    public ThemedCombo Profiles { get; }

    public ThemedInput Host { get; }

    public ThemedInput Port { get; }

    public ThemedInput User { get; }

    public ThemedInput Password { get; }

    public ThemedCombo Database { get; }

    public ThemedButton ConnectButton { get; }

    public ThemedButton NewTabButton { get; }

    public ThemedButton RunButton { get; }

    public ThemedButton CancelButton { get; }

    public ThemedButton FormatButton { get; }

    public ThemedButton CommentButton { get; }

    public ThemedButton ExplainButton { get; }

    public ThemedButton ExportButton { get; }

    public ThemedButton HistoryButton { get; }

    public ThemedButton SnippetsButton { get; }

    public ThemedButton AiChatButton { get; }

    public ThemedButton PaletteButton { get; }

    public ThemedButton ThemeButton { get; }

    public ThemedButton ProfilesButton { get; }

    public ThemedButton HelpButton { get; }

    public event EventHandler? ConnectClicked;

    public event EventHandler? NewTabClicked;

    public event EventHandler? RunClicked;

    public event EventHandler? CancelClicked;

    public event EventHandler? FormatClicked;

    public event EventHandler? CommentClicked;

    public event EventHandler? ExplainClicked;

    public event EventHandler? ExportClicked;

    public event EventHandler? HistoryClicked;

    public event EventHandler? SnippetsClicked;

    public event EventHandler? AiChatClicked;

    public event EventHandler? PaletteClicked;

    public event EventHandler? ThemeClicked;

    public event EventHandler? ProfilesClicked;

    public event EventHandler? HelpClicked;

    public event EventHandler? DatabaseChanged;

    public ConnectionBar()
    {
        Dock = DockStyle.Top;
        Height = Theme.ToolbarHeight ;
        BackColor = Color.Transparent;
        Padding = new Padding(10, 6, 10, 6);

        _layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 14,
            RowCount = 1,
            BackColor = Color.Transparent,
            Margin = Padding.Empty
        };

        // 0 profile | 1 host | 2 port | 3 user | 4 password | 5 database | 6 connect | 7 spacer | 8 actions
        _layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 160));
        _layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 124));
        _layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 72));
        _layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 104));
        _layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 104));
        _layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 156));
        _layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 116));
        _layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        _layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        Profiles = new ThemedCombo { Width = 160 };
        Profiles.PlaceholderText = "Saved profiles";

        Host = new ThemedInput { Width = 124 };
        Host.PlaceholderText = "localhost";
        Host.Value = "localhost";

        Port = new ThemedInput { Width = 72 };
        Port.PlaceholderText = "3306";
        Port.Value = "3306";

        User = new ThemedInput { Width = 104 };
        User.PlaceholderText = "user";
        User.Value = "root";

        Password = new ThemedInput { Width = 104 };
        Password.PlaceholderText = "password";
        Password.UseSystemPasswordChar = true;

        Database = new ThemedCombo { Width = 156, Height = 30, IsEditable = true };
        Database.PlaceholderText = "default database";
        Database.SelectedIndexChanged += (_, _) => DatabaseChanged?.Invoke(this, EventArgs.Empty);
        Database.EnterPressed += (_, _) => DatabaseChanged?.Invoke(this, EventArgs.Empty);

        ConnectButton = new ThemedButton
        {
            Text = "Connect",
            Glyph = Glyphs.Database,
            Variant = ButtonVariant.Primary,
            Width = 112,
            Height = 30
        };
        ConnectButton.Click += (_, _) => ConnectClicked?.Invoke(this, EventArgs.Empty);

        _actions = new FlowLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Dock = DockStyle.Fill,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };

        NewTabButton = MakeIconButton(Glyphs.New, "New query (Ctrl+Q)", ButtonVariant.Primary);
        RunButton = MakeIconButton(Glyphs.Run, "Run (F5)", ButtonVariant.Success);
        CancelButton = MakeIconButton(Glyphs.Stop, "Cancel query (Ctrl+Shift+K)", ButtonVariant.Danger);
        FormatButton = MakeIconButton(Glyphs.Format, "Format SQL (Ctrl+Shift+F)", ButtonVariant.Primary);
        CommentButton = MakeIconButton(Glyphs.Comment, "Comment / uncomment selection (Ctrl+/)", ButtonVariant.Primary);
        //ExplainButton = MakeIconButton(Glyphs.Filter, "Explain query", ButtonVariant.Primary);
        //ExportButton = MakeIconButton(Glyphs.Export, "Export results", ButtonVariant.Primary);
        HistoryButton = MakeIconButton(Glyphs.History, "Query history (Ctrl+Alt+H)", ButtonVariant.Primary);
        //SnippetsButton = MakeIconButton(Glyphs.Snippet, "Snippets (Ctrl+Alt+S)", ButtonVariant.Primary);
        AiChatButton = new ThemedButton
        {
            Glyph = Glyphs.Ai,
            Text = "AI Chat",
            ShowGlyph = true,
            ShowLabel = true,
            Variant = ButtonVariant.Ai,
            Width = 86,
            Height = 30,
            CornerRadius = 15,
            Font = Theme.UiFont(8.75f, FontStyle.Bold),
            Margin = new Padding(6, 0, 6, 0)
        };
        new ToolTip().SetToolTip(AiChatButton, "AI SQL Chat (Ctrl+Shift+A)");
        PaletteButton = MakeIconButton(Glyphs.Palette, "Command palette (Ctrl+Shift+P)", ButtonVariant.Primary);
        ProfilesButton = MakeIconButton(Glyphs.Settings, "Manage connection profiles", ButtonVariant.Primary);
        ThemeButton = MakeIconButton(Glyphs.Theme, "Toggle light/dark theme", ButtonVariant.Primary);
        HelpButton = MakeIconButton(Glyphs.Help, "About & Contact Us", ButtonVariant.Primary);

        NewTabButton.Click += (_, _) => NewTabClicked?.Invoke(this, EventArgs.Empty);
        RunButton.Click += (_, _) => RunClicked?.Invoke(this, EventArgs.Empty);
        CancelButton.Click += (_, _) => CancelClicked?.Invoke(this, EventArgs.Empty);
        FormatButton.Click += (_, _) => FormatClicked?.Invoke(this, EventArgs.Empty);
        CommentButton.Click += (_, _) => CommentClicked?.Invoke(this, EventArgs.Empty);
        //ExplainButton.Click += (_, _) => ExplainClicked?.Invoke(this, EventArgs.Empty);
        //ExportButton.Click += (_, _) => ExportClicked?.Invoke(this, EventArgs.Empty);
        HistoryButton.Click += (_, _) => HistoryClicked?.Invoke(this, EventArgs.Empty);
        //SnippetsButton.Click += (_, _) => SnippetsClicked?.Invoke(this, EventArgs.Empty);
        AiChatButton.Click += (_, _) => AiChatClicked?.Invoke(this, EventArgs.Empty);
        PaletteButton.Click += (_, _) => PaletteClicked?.Invoke(this, EventArgs.Empty);
        ProfilesButton.Click += (_, _) => ProfilesClicked?.Invoke(this, EventArgs.Empty);
        ThemeButton.Click += (_, _) => ThemeClicked?.Invoke(this, EventArgs.Empty);
        HelpButton.Click += (_, _) => HelpClicked?.Invoke(this, EventArgs.Empty);

        _actions.Controls.Add(AiChatButton);
        _actions.Controls.Add(NewTabButton);
        _actions.Controls.Add(RunButton);
        _actions.Controls.Add(CancelButton);
        _actions.Controls.Add(FormatButton);
        _actions.Controls.Add(CommentButton);
        _actions.Controls.Add(ExplainButton);
        _actions.Controls.Add(ExportButton);
        _actions.Controls.Add(HistoryButton);
        _actions.Controls.Add(SnippetsButton);
        _actions.Controls.Add(PaletteButton);
        _actions.Controls.Add(ProfilesButton);
        _actions.Controls.Add(ThemeButton);
        _actions.Controls.Add(HelpButton);

        _layout.Controls.Add(Profiles, 0, 0);
        _layout.Controls.Add(Host, 1, 0);
        _layout.Controls.Add(Port, 2, 0);
        _layout.Controls.Add(User, 3, 0);
        _layout.Controls.Add(Password, 4, 0);
        _layout.Controls.Add(Database, 5, 0);
        _layout.Controls.Add(ConnectButton, 6, 0);
        _layout.Controls.Add(_actions, 8, 0);

        Controls.Add(_layout);
        ApplyTheme(ThemeManager.Current);
    }

    private ThemedButton MakeIconButton(char glyph, string hint, ButtonVariant variant = ButtonVariant.Ghost)
    {
        var button = new ThemedButton
        {
            Glyph = glyph,
            ShowLabel = false,
            Variant = variant,
            Width = 32,
            Height = 30,
            Margin = new Padding(2, 0, 2, 0)
        };

        var toolTip = new ToolTip();
        toolTip.SetToolTip(button, hint);

        return button;
    }

    public void SetConnectedState(bool connected)
    {
        ConnectButton.Text = connected ? "Disconnect" : "Connect";
        ConnectButton.Glyph = connected ? Glyphs.Close : Glyphs.Database;
        ConnectButton.Variant = connected ? ButtonVariant.Danger : ButtonVariant.Primary;
    }

    public void ApplyTheme(ThemePalette palette)
    {
        BackColor = palette.SurfaceAlt;
        _layout.BackColor = palette.SurfaceAlt;
        _actions.BackColor = palette.SurfaceAlt;

        Profiles.ApplyTheme(palette);
        Host.ApplyTheme(palette);
        Port.ApplyTheme(palette);
        User.ApplyTheme(palette);
        Password.ApplyTheme(palette);
        Database.ApplyTheme(palette);
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (Width <= 0 || Height < 3)
        {
            return;
        }

        ThemePalette palette = ThemeManager.Current;
        var stripe = new Rectangle(0, Height - 3, Width, 3);
        GraphicsUtil.FillRoundedGradient(e.Graphics, stripe, 0, palette.Accent, palette.AccentSecondary);
    }
}
