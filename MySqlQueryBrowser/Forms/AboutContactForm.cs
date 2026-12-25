using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using MySqlQueryBrowser.App;
using MySqlQueryBrowser.Controls;
using MySqlQueryBrowser.Services;

namespace MySqlQueryBrowser.Forms;

public sealed class AboutContactForm : Form
{
    // Update these constants with your real support details.
    private const string SupportEmail = "sqlsparksupport@gmail.com";
    private const string WebsiteUrl = "https://vinodsinghmylifeview-png.github.io/SQLSpark/";
    private const string IssuesUrl = "https://github.com/vinodsinghmylifeview-png/SQLSpark/issues";

    private readonly string _appVersion;
    private readonly string _serverDescription;
    private readonly Panel _header;
    private readonly Panel _card;
    private readonly Label _copiedLabel;

    public AboutContactForm(string appVersion, string? serverDescription = null, Func<Task>? checkForUpdates = null)
    {
        _appVersion = string.IsNullOrWhiteSpace(appVersion) ? "2.1" : appVersion;
        _serverDescription = serverDescription ?? string.Empty;

        ThemePalette palette = ThemeManager.Current;

        Text = "About & Contact Us — SQLSpark";
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ClientSize = new Size(490, 392);
        BackColor = palette.SurfaceSunken;
        ForeColor = palette.Text;
        Font = Theme.UiFont(9f);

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

        // ── Gradient Header ─────────────────────────────────────────────────
        _header = new Panel { Dock = DockStyle.Top, Height = 92 };
        _header.Resize += (_, _) => _header.Invalidate();
        _header.Paint += (_, e) =>
        {
            if (_header.Width <= 0 || _header.Height <= 0) return;
            using var brush = new LinearGradientBrush(
                _header.ClientRectangle,
                palette.Accent,
                palette.AccentSecondary,
                LinearGradientMode.Horizontal);
            e.Graphics.FillRectangle(brush, _header.ClientRectangle);
        };

        try
        {
            Icon? appIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            if (appIcon is not null)
            {
                var pic = new PictureBox
                {
                    Image = appIcon.ToBitmap(),
                    SizeMode = PictureBoxSizeMode.Zoom,
                    Bounds = new Rectangle(22, 20, 52, 52),
                    BackColor = Color.Transparent
                };
                _header.Controls.Add(pic);
            }
        }
        catch
        {
        }

        _header.Controls.Add(new Label
        {
            Text = "SQLSpark",
            UseMnemonic = false,
            Font = Theme.UiFont(19f, FontStyle.Bold),
            ForeColor = Color.White,
            BackColor = Color.Transparent,
            AutoSize = true,
            Location = new Point(88, 18)
        });

        _header.Controls.Add(new Label
        {
            Text = $"Version {_appVersion}  •  Modern SQL Client for MySQL",
            UseMnemonic = false,
            Font = Theme.UiFont(9.25f),
            ForeColor = Color.FromArgb(228, 240, 255),
            BackColor = Color.Transparent,
            AutoSize = true,
            Location = new Point(90, 54)
        });

        // ── Main Card ───────────────────────────────────────────────────────
        _card = new Panel
        {
            Location = new Point(20, 110),
            Size = new Size(450, 214),
            BackColor = palette.Surface,
            Padding = new Padding(18, 14, 18, 14)
        };
        _card.Paint += (_, e) =>
        {
            if (_card.Width <= 2 || _card.Height <= 2) return;
            GraphicsUtil.SetQuality(e.Graphics);
            Rectangle rect = new(0, 0, _card.Width - 1, _card.Height - 1);
            GraphicsUtil.DrawRounded(e.Graphics, rect, 10, palette.BorderStrong);
        };

        var aboutLabel = new Label
        {
            Text = "Need help, found a bug, or have a feature request? Reach out to us using any of the options below.",
            UseMnemonic = false,
            Font = Theme.UiFont(9f),
            ForeColor = palette.TextMuted,
            BackColor = palette.Surface,
            Location = new Point(18, 14),
            Size = new Size(414, 38)
        };

        var grid = new TableLayoutPanel
        {
            Location = new Point(18, 60),
            Size = new Size(414, 104),
            ColumnCount = 2,
            RowCount = 3,
            BackColor = palette.Surface
        };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 116));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        void AddContactRow(int row, string title, string linkText, string targetUrl)
        {
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));
            var key = new Label
            {
                Text = title,
                UseMnemonic = false,
                Font = Theme.UiFont(9f, FontStyle.Bold),
                ForeColor = palette.Text,
                BackColor = palette.Surface,
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft
            };
            var link = new LinkLabel
            {
                Text = linkText,
                UseMnemonic = false,
                Font = Theme.UiFont(9f),
                LinkColor = palette.Accent,
                ActiveLinkColor = palette.AccentHover,
                VisitedLinkColor = palette.Accent,
                BackColor = palette.Surface,
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft
            };
            link.LinkClicked += (_, _) => OpenTarget(targetUrl);
            grid.Controls.Add(key, 0, row);
            grid.Controls.Add(link, 1, row);
        }

        AddContactRow(0, "Email Support", SupportEmail, $"mailto:{SupportEmail}?subject=SQLSpark%20v{_appVersion}%20Support");
        AddContactRow(1, "Website", WebsiteUrl, WebsiteUrl);
        AddContactRow(2, "Report an Issue", IssuesUrl, IssuesUrl);

        _copiedLabel = new Label
        {
            Text = string.Empty,
            UseMnemonic = false,
            Font = Theme.UiFont(8.5f, FontStyle.Bold),
            ForeColor = palette.Success,
            BackColor = palette.Surface,
            Location = new Point(18, 174),
            Size = new Size(414, 22),
            TextAlign = ContentAlignment.MiddleLeft
        };

        _card.Controls.Add(aboutLabel);
        _card.Controls.Add(grid);
        _card.Controls.Add(_copiedLabel);

        // ── Footer Buttons ──────────────────────────────────────────────────
        var copyInfoButton = new ThemedButton
        {
            Text = "Copy Info",
            Variant = ButtonVariant.Secondary,
            Location = new Point(20, 340),
            Size = new Size(92, 34),
            CornerRadius = 8,
            Font = Theme.UiFont(8.5f, FontStyle.Bold)
        };
        copyInfoButton.Click += (_, _) => CopySupportInfo();

        var updateCheckButton = new ThemedButton
        {
            Text = "Check for Updates",
            Variant = ButtonVariant.Secondary,
            Location = new Point(120, 340),
            Size = new Size(134, 34),
            CornerRadius = 8,
            Font = Theme.UiFont(8.5f, FontStyle.Bold)
        };
        updateCheckButton.Click += async (_, _) =>
        {
            if (checkForUpdates is null) return;
            updateCheckButton.Enabled = false;
            try
            {
                await checkForUpdates();
            }
            finally
            {
                if (!IsDisposed) updateCheckButton.Enabled = true;
            }
        };

        var shortcutsButton = new ThemedButton
        {
            Text = "Shortcuts",
            Variant = ButtonVariant.Secondary,
            Location = new Point(262, 340),
            Size = new Size(92, 34),
            CornerRadius = 8,
            Font = Theme.UiFont(8.5f)
        };
        shortcutsButton.Click += (_, _) =>
        {
            using var help = new ShortcutHelpForm();
            help.ShowDialog(this);
        };

        var closeButton = new ThemedButton
        {
            Text = "Close",
            Variant = ButtonVariant.Primary,
            Location = new Point(386, 340),
            Size = new Size(84, 34),
            CornerRadius = 8,
            Font = Theme.UiFont(8.5f, FontStyle.Bold)
        };
        closeButton.Click += (_, _) => Close();

        Controls.Add(_header);
        Controls.Add(_card);
        Controls.Add(copyInfoButton);
        Controls.Add(updateCheckButton);
        Controls.Add(shortcutsButton);
        Controls.Add(closeButton);

        var hiddenCancel = new Button { Size = Size.Empty, Location = new Point(-100, -100) };
        hiddenCancel.Click += (_, _) => Close();
        Controls.Add(hiddenCancel);
        CancelButton = hiddenCancel;
    }

    private void CopySupportInfo()
    {
        string server = string.IsNullOrWhiteSpace(_serverDescription) ? "Not connected" : _serverDescription;
        string info =
            $"SQLSpark Version: {_appVersion}\r\n" +
            $"OS: {RuntimeInformation.OSDescription}\r\n" +
            $"Runtime: {RuntimeInformation.FrameworkDescription}\r\n" +
            $"Server: {server}";

        if (SafeClipboard.SetText(info))
        {
            _copiedLabel.Text = "✓ Support info copied to clipboard.";
        }
    }

    private static void OpenTarget(string target)
    {
        try
        {
            Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                $"Could not open link:\n{target}\n\n{ex.Message}",
                "SQLSpark",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
        }
    }
}
