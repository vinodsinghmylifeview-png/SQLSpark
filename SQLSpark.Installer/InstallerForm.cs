using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO.Compression;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

namespace SQLSpark.Installer;

public sealed class InstallerForm : Form
{
    private const string AppName = "SQLSpark";
    private const string AppVersion = "2.2";
    private const string Publisher = "SQLSpark";
    private const string ExeName = "SQLSpark.exe";
    private const string UninstallKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\SQLSpark";

    private readonly TextBox _installPathBox;
    private readonly Button _browseButton;
    private readonly CheckBox _desktopShortcutCheck;
    private readonly CheckBox _startMenuShortcutCheck;
    private readonly CheckBox _launchAfterCheck;
    private readonly ProgressBar _progressBar;
    private readonly Label _statusLabel;
    private readonly Button _installButton;
    private readonly Button _closeButton;
    private bool _installed;
    private string? _installedExePath;

    public InstallerForm()
    {
        Text = $"{AppName} v{AppVersion} Setup";
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = true;
        ClientSize = new Size(560, 390);
        BackColor = Color.FromArgb(248, 250, 255);
        ForeColor = Color.FromArgb(24, 30, 48);
        Font = new Font("Segoe UI", 9.25f);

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

        // Gradient header banner
        var header = new Panel { Dock = DockStyle.Top, Height = 96 };
        header.Paint += (_, e) =>
        {
            using var brush = new LinearGradientBrush(
                header.ClientRectangle,
                Color.FromArgb(91, 91, 240),
                Color.FromArgb(6, 182, 212),
                LinearGradientMode.Horizontal);
            e.Graphics.FillRectangle(brush, header.ClientRectangle);
        };

        Image? logo = LoadEmbeddedImage("SQLSpark.logo.png");
        if (logo is not null)
        {
            header.Controls.Add(new PictureBox
            {
                Image = logo,
                SizeMode = PictureBoxSizeMode.Zoom,
                Bounds = new Rectangle(24, 20, 56, 56),
                BackColor = Color.Transparent
            });
        }

        header.Controls.Add(new Label
        {
            Text = "SQLSpark",
            Font = new Font("Segoe UI", 20f, FontStyle.Bold),
            ForeColor = Color.White,
            BackColor = Color.Transparent,
            AutoSize = true,
            Location = new Point(92, 18)
        });

        header.Controls.Add(new Label
        {
            Text = $"Modern SQL Client for MySQL  •  Version {AppVersion}",
            Font = new Font("Segoe UI", 9.5f),
            ForeColor = Color.FromArgb(230, 244, 255),
            BackColor = Color.Transparent,
            AutoSize = true,
            Location = new Point(94, 56)
        });

        string defaultDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            AppName);

        var pathLabel = new Label
        {
            Text = "Installation folder:",
            Location = new Point(26, 118),
            AutoSize = true,
            Font = new Font("Segoe UI", 9.25f, FontStyle.Bold)
        };

        _installPathBox = new TextBox
        {
            Text = defaultDir,
            Location = new Point(26, 142),
            Width = 420
        };

        _browseButton = new Button
        {
            Text = "Browse…",
            Location = new Point(454, 140),
            Size = new Size(80, 27)
        };
        _browseButton.Click += (_, _) =>
        {
            using var dialog = new FolderBrowserDialog
            {
                Description = "Choose the installation folder for SQLSpark",
                SelectedPath = _installPathBox.Text
            };
            if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                _installPathBox.Text = Path.Combine(dialog.SelectedPath, AppName);
            }
        };

        _desktopShortcutCheck = new CheckBox
        {
            Text = "Create Desktop shortcut",
            Checked = true,
            AutoSize = true,
            Location = new Point(26, 184)
        };

        _startMenuShortcutCheck = new CheckBox
        {
            Text = "Create Start Menu shortcut",
            Checked = true,
            AutoSize = true,
            Location = new Point(26, 212)
        };

        _launchAfterCheck = new CheckBox
        {
            Text = "Launch SQLSpark after installation",
            Checked = true,
            AutoSize = true,
            Location = new Point(26, 240)
        };

        _progressBar = new ProgressBar
        {
            Location = new Point(26, 282),
            Size = new Size(508, 18),
            Minimum = 0,
            Maximum = 100
        };

        _statusLabel = new Label
        {
            Text = "Ready to install SQLSpark.",
            Location = new Point(26, 306),
            Size = new Size(508, 22),
            ForeColor = Color.FromArgb(100, 112, 136)
        };

        var footerLine = new Panel
        {
            Location = new Point(0, 336),
            Size = new Size(560, 1),
            BackColor = Color.FromArgb(212, 221, 238)
        };

        _installButton = new Button
        {
            Text = "Install",
            Location = new Point(352, 348),
            Size = new Size(92, 30),
            BackColor = Color.FromArgb(91, 91, 240),
            ForeColor = Color.White,
            FlatStyle = FlatStyle.Flat,
            Font = new Font("Segoe UI", 9.25f, FontStyle.Bold),
            Cursor = Cursors.Hand
        };
        _installButton.FlatAppearance.BorderSize = 0;
        _installButton.Click += async (_, _) => await OnInstallOrFinishAsync();

        _closeButton = new Button
        {
            Text = "Cancel",
            Location = new Point(452, 348),
            Size = new Size(82, 30),
            DialogResult = DialogResult.Cancel
        };
        _closeButton.Click += (_, _) => Close();
        CancelButton = _closeButton;

        Controls.Add(header);
        Controls.Add(pathLabel);
        Controls.Add(_installPathBox);
        Controls.Add(_browseButton);
        Controls.Add(_desktopShortcutCheck);
        Controls.Add(_startMenuShortcutCheck);
        Controls.Add(_launchAfterCheck);
        Controls.Add(_progressBar);
        Controls.Add(_statusLabel);
        Controls.Add(footerLine);
        Controls.Add(_installButton);
        Controls.Add(_closeButton);
    }

    private async Task OnInstallOrFinishAsync()
    {
        if (_installed)
        {
            if (_launchAfterCheck.Checked && !string.IsNullOrEmpty(_installedExePath) && File.Exists(_installedExePath))
            {
                Process.Start(new ProcessStartInfo(_installedExePath) { UseShellExecute = true });
            }
            Close();
            return;
        }

        string targetDir = _installPathBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(targetDir))
        {
            MessageBox.Show(this, "Please select a valid installation folder.", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        SetControlsEnabled(false);

        try
        {
            await Task.Run(() => PerformInstall(targetDir));
            _installed = true;
            _installedExePath = Path.Combine(targetDir, ExeName);
            _progressBar.Value = 100;
            _statusLabel.Text = "SQLSpark installed successfully!";
            _installButton.Text = "Finish";
            _installButton.Enabled = true;
            _closeButton.Enabled = true;
            _closeButton.Text = "Close";
        }
        catch (Exception ex)
        {
            _statusLabel.Text = $"Installation failed: {ex.Message}";
            MessageBox.Show(this, $"Installation failed:\n{ex.Message}", Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
            SetControlsEnabled(true);
        }
    }

    private void PerformInstall(string targetDir)
    {
        Assembly asm = Assembly.GetExecutingAssembly();
        using Stream? payloadStream = asm.GetManifestResourceStream("SQLSpark.payload.zip");
        if (payloadStream is null)
        {
            throw new InvalidOperationException("Installer payload is missing. Build the installer using Installer\\build-installer.ps1.");
        }

        Report(5, "Preparing installation folder…");
        Directory.CreateDirectory(targetDir);

        using var archive = new ZipArchive(payloadStream, ZipArchiveMode.Read);
        int total = Math.Max(1, archive.Entries.Count);
        int count = 0;

        foreach (ZipArchiveEntry entry in archive.Entries)
        {
            string destinationPath = Path.GetFullPath(Path.Combine(targetDir, entry.FullName));
            if (!destinationPath.StartsWith(Path.GetFullPath(targetDir), StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (string.IsNullOrEmpty(entry.Name))
            {
                Directory.CreateDirectory(destinationPath);
            }
            else
            {
                Directory.CreateDirectory(Path.GetDirectoryName(destinationPath)!);
                entry.ExtractToFile(destinationPath, overwrite: true);
            }

            count++;
            int pct = 5 + (int)(count * 80.0 / total);
            if (count == total || count % 5 == 0)
            {
                Report(pct, $"Extracting files ({count}/{total})…");
            }
        }

        string exePath = Path.Combine(targetDir, ExeName);
        string iconPath = Path.Combine(targetDir, "sqlspark.ico");
        if (!File.Exists(iconPath))
        {
            iconPath = exePath;
        }

        // Copy installer itself as uninstaller
        string uninstallerPath = Path.Combine(targetDir, "Uninstall-SQLSpark.exe");
        try
        {
            string currentExe = Application.ExecutablePath;
            if (!string.Equals(Path.GetFullPath(currentExe), Path.GetFullPath(uninstallerPath), StringComparison.OrdinalIgnoreCase))
            {
                File.Copy(currentExe, uninstallerPath, overwrite: true);
            }
        }
        catch
        {
        }

        Report(90, "Creating shortcuts…");
        if (_desktopShortcutCheck.Checked)
        {
            string desktopLnk = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), $"{AppName}.lnk");
            CreateShortcut(desktopLnk, exePath, targetDir, iconPath, "SQLSpark — Modern SQL Client for MySQL");
        }

        if (_startMenuShortcutCheck.Checked)
        {
            string programsDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), AppName);
            Directory.CreateDirectory(programsDir);
            CreateShortcut(Path.Combine(programsDir, $"{AppName}.lnk"), exePath, targetDir, iconPath, "SQLSpark — Modern SQL Client for MySQL");
            if (File.Exists(uninstallerPath))
            {
                CreateShortcut(Path.Combine(programsDir, $"Uninstall {AppName}.lnk"), uninstallerPath, targetDir, iconPath, "Uninstall SQLSpark", "/uninstall");
            }
        }

        Report(96, "Registering application…");
        RegisterUninstallEntry(targetDir, iconPath, uninstallerPath);
    }

    private static void RegisterUninstallEntry(string targetDir, string iconPath, string uninstallerPath)
    {
        using RegistryKey key = Registry.CurrentUser.CreateSubKey(UninstallKeyPath);
        key.SetValue("DisplayName", AppName);
        key.SetValue("DisplayVersion", AppVersion);
        key.SetValue("Publisher", Publisher);
        key.SetValue("InstallLocation", targetDir);
        key.SetValue("DisplayIcon", iconPath);
        key.SetValue("UninstallString", $"\"{uninstallerPath}\" /uninstall");
        key.SetValue("NoModify", 1, RegistryValueKind.DWord);
        key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
    }

    private static void CreateShortcut(string shortcutPath, string targetPath, string workingDir, string iconPath, string description, string arguments = "")
    {
        Type? shellType = Type.GetTypeFromProgID("WScript.Shell");
        if (shellType is null)
        {
            return;
        }

        dynamic shell = Activator.CreateInstance(shellType)!;
        dynamic shortcut = shell.CreateShortcut(shortcutPath);
        shortcut.TargetPath = targetPath;
        shortcut.WorkingDirectory = workingDir;
        shortcut.Description = description;
        shortcut.IconLocation = iconPath;
        if (!string.IsNullOrEmpty(arguments))
        {
            shortcut.Arguments = arguments;
        }
        shortcut.Save();
        Marshal.FinalReleaseComObject(shortcut);
        Marshal.FinalReleaseComObject(shell);
    }

    private void Report(int percent, string text)
    {
        if (InvokeRequired)
        {
            BeginInvoke(() => Report(percent, text));
            return;
        }

        _progressBar.Value = Math.Clamp(percent, 0, 100);
        _statusLabel.Text = text;
    }

    private void SetControlsEnabled(bool enabled)
    {
        _installPathBox.Enabled = enabled;
        _browseButton.Enabled = enabled;
        _desktopShortcutCheck.Enabled = enabled;
        _startMenuShortcutCheck.Enabled = enabled;
        _launchAfterCheck.Enabled = enabled;
        _installButton.Enabled = enabled;
        _closeButton.Enabled = enabled;
    }

    private static Image? LoadEmbeddedImage(string resourceName)
    {
        using Stream? stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(resourceName);
        return stream is null ? null : Image.FromStream(stream);
    }
}

internal static class Uninstaller
{
    private const string AppName = "SQLSpark";
    private const string UninstallKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\SQLSpark";

    public static void RunInteractive()
    {
        DialogResult confirm = MessageBox.Show(
            $"Are you sure you want to uninstall {AppName}?",
            $"Uninstall {AppName}",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Question);

        if (confirm != DialogResult.Yes)
        {
            return;
        }

        string? installDir = null;
        using (RegistryKey? key = Registry.CurrentUser.OpenSubKey(UninstallKeyPath))
        {
            installDir = key?.GetValue("InstallLocation") as string;
        }

        if (string.IsNullOrWhiteSpace(installDir))
        {
            installDir = Path.GetDirectoryName(Application.ExecutablePath);
        }

        // Remove shortcuts
        string desktopLnk = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), $"{AppName}.lnk");
        if (File.Exists(desktopLnk))
        {
            File.Delete(desktopLnk);
        }

        string startMenuDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), AppName);
        if (Directory.Exists(startMenuDir))
        {
            Directory.Delete(startMenuDir, recursive: true);
        }

        Registry.CurrentUser.DeleteSubKeyTree(UninstallKeyPath, throwOnMissingSubKey: false);

        if (!string.IsNullOrWhiteSpace(installDir) && Directory.Exists(installDir))
        {
            // Defer deleting install folder until this uninstaller exits.
            Process.Start(new ProcessStartInfo
            {
                FileName = "cmd.exe",
                Arguments = $"/c timeout /t 2 /nobreak >nul & rmdir /s /q \"{installDir}\"",
                CreateNoWindow = true,
                UseShellExecute = false
            });
        }

        MessageBox.Show(
            $"{AppName} has been uninstalled.",
            $"Uninstall {AppName}",
            MessageBoxButtons.OK,
            MessageBoxIcon.Information);
    }
}
