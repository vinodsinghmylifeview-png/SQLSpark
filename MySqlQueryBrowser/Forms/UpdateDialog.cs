using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using MySqlQueryBrowser.App;
using MySqlQueryBrowser.Controls;
using MySqlQueryBrowser.Services;

namespace MySqlQueryBrowser.Forms;

public sealed class UpdateDialog : Form
{
    private readonly UpdateService _updateService;
    private readonly UpdateInfo _info;
    private readonly Panel _header;
    private readonly Panel _card;
    private readonly ProgressBar _progressBar;
    private readonly Label _statusLabel;
    private readonly ThemedButton _updateButton;
    private readonly ThemedButton _laterButton;

    private CancellationTokenSource? _cts;
    private bool _downloading;

    public UpdateDialog(UpdateService updateService, UpdateInfo info, string currentVersion)
    {
        _updateService = updateService;
        _info = info;

        ThemePalette palette = ThemeManager.Current;

        Text = $"Update Available — SQLSpark v{info.VersionText}";
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ClientSize = new Size(520, 390);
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

        _header = new Panel { Dock = DockStyle.Top, Height = 82 };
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

        _header.Controls.Add(new Label
        {
            Text = "A new version of SQLSpark is available!",
            UseMnemonic = false,
            Font = Theme.UiFont(13.5f, FontStyle.Bold),
            ForeColor = Color.White,
            BackColor = Color.Transparent,
            AutoSize = true,
            Location = new Point(22, 18)
        });

        string sizeText = info.AssetSizeBytes.HasValue
            ? $"  •  {info.AssetSizeBytes.Value / 1048576.0:0.0} MB"
            : string.Empty;

        _header.Controls.Add(new Label
        {
            Text = $"Installed: v{currentVersion}   →   Latest: v{info.VersionText}{sizeText}",
            UseMnemonic = false,
            Font = Theme.UiFont(9f),
            ForeColor = Color.FromArgb(228, 240, 255),
            BackColor = Color.Transparent,
            AutoSize = true,
            Location = new Point(24, 48)
        });

        _card = new Panel
        {
            Location = new Point(20, 100),
            Size = new Size(480, 196),
            BackColor = palette.Surface
        };
        _card.Paint += (_, e) =>
        {
            if (_card.Width <= 2 || _card.Height <= 2) return;
            GraphicsUtil.SetQuality(e.Graphics);
            GraphicsUtil.DrawRounded(e.Graphics, new Rectangle(0, 0, _card.Width - 1, _card.Height - 1), 10, palette.BorderStrong);
        };

        _card.Controls.Add(new Label
        {
            Text = "What's new",
            UseMnemonic = false,
            Font = Theme.UiFont(9f, FontStyle.Bold),
            ForeColor = palette.Text,
            BackColor = palette.Surface,
            Location = new Point(16, 12),
            AutoSize = true
        });

        string notesText = string.IsNullOrWhiteSpace(info.ReleaseNotes)
            ? $"Release {info.Title} is ready to install."
            : info.ReleaseNotes.Replace("\r\n", "\n").Replace("\n", "\r\n");

        var notesBox = new TextBox
        {
            Text = notesText,
            Location = new Point(16, 36),
            Size = new Size(448, 144),
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Vertical,
            BorderStyle = BorderStyle.FixedSingle,
            BackColor = palette.EditorBg,
            ForeColor = palette.EditorFg,
            Font = Theme.UiFont(9f)
        };
        _card.Controls.Add(notesBox);

        _progressBar = new ProgressBar
        {
            Location = new Point(20, 308),
            Size = new Size(480, 16),
            Minimum = 0,
            Maximum = 100,
            Visible = false
        };

        _statusLabel = new Label
        {
            Text = info.DownloadUrl is not null
                ? "Click Update Now to download and launch the latest setup."
                : "No setup file attached — click Open Release Page to download.",
            UseMnemonic = false,
            Location = new Point(20, 330),
            Size = new Size(242, 38),
            ForeColor = palette.TextMuted,
            BackColor = palette.SurfaceSunken,
            Font = Theme.UiFont(8.25f)
        };

        _updateButton = new ThemedButton
        {
            Text = info.DownloadUrl is not null ? "Update Now" : "Open Release Page",
            Variant = ButtonVariant.Primary,
            Location = new Point(272, 336),
            Size = new Size(136, 36),
            CornerRadius = 8,
            Font = Theme.UiFont(9f, FontStyle.Bold)
        };
        _updateButton.Click += async (_, _) => await OnUpdateClickedAsync();

        _laterButton = new ThemedButton
        {
            Text = "Later",
            Variant = ButtonVariant.Secondary,
            Location = new Point(416, 336),
            Size = new Size(84, 36),
            CornerRadius = 8,
            Font = Theme.UiFont(9f)
        };
        _laterButton.Click += (_, _) =>
        {
            if (_downloading)
            {
                _cts?.Cancel();
            }
            else
            {
                DialogResult = DialogResult.Cancel;
                Close();
            }
        };

        Controls.Add(_header);
        Controls.Add(_card);
        Controls.Add(_progressBar);
        Controls.Add(_statusLabel);
        Controls.Add(_updateButton);
        Controls.Add(_laterButton);
    }

    private async Task OnUpdateClickedAsync()
    {
        if (string.IsNullOrWhiteSpace(_info.DownloadUrl))
        {
            Process.Start(new ProcessStartInfo(_info.ReleaseUrl) { UseShellExecute = true });
            DialogResult = DialogResult.Cancel;
            Close();
            return;
        }

        _downloading = true;
        _updateButton.Enabled = false;
        _laterButton.Text = "Cancel";
        _progressBar.Value = 0;
        _progressBar.Visible = true;
        _statusLabel.Text = "Connecting to GitHub…";
        _cts = new CancellationTokenSource();

        var progress = new Progress<(long BytesRead, long? TotalBytes)>(p =>
        {
            double readMb = p.BytesRead / 1048576.0;
            if (p.TotalBytes is > 0)
            {
                double totalMb = p.TotalBytes.Value / 1048576.0;
                int pct = (int)Math.Clamp(p.BytesRead * 100.0 / p.TotalBytes.Value, 0, 100);
                _progressBar.Style = ProgressBarStyle.Blocks;
                _progressBar.Value = pct;
                _statusLabel.Text = $"Downloading… {readMb:0.0} / {totalMb:0.0} MB ({pct}%)";
            }
            else
            {
                _progressBar.Style = ProgressBarStyle.Marquee;
                _statusLabel.Text = $"Downloading… {readMb:0.0} MB";
            }
        });

        try
        {
            string installerPath = await _updateService.DownloadInstallerAsync(_info, progress, _cts.Token);
            _statusLabel.Text = "Launching installer…";
            Process.Start(new ProcessStartInfo(installerPath) { UseShellExecute = true });
            DialogResult = DialogResult.OK;
            Close();
        }
        catch (OperationCanceledException)
        {
            _statusLabel.Text = "Download cancelled.";
            _progressBar.Visible = false;
            _updateButton.Enabled = true;
            _laterButton.Text = "Later";
            _downloading = false;
        }
        catch (Exception ex)
        {
            _progressBar.Visible = false;
            _statusLabel.Text = "Download failed.";
            _updateButton.Enabled = true;
            _laterButton.Text = "Later";
            _downloading = false;
            MessageBox.Show(this, $"Could not download update:\n{ex.Message}", Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            _cts?.Dispose();
            _cts = null;
        }
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        _cts?.Cancel();
        base.OnFormClosing(e);
    }
}
