using System.Windows.Forms;
using MySqlQueryBrowser.App;
using MySqlQueryBrowser.Forms;

namespace MySqlQueryBrowser;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);

        Application.ThreadException += (_, e) => ReportCrash(e.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, e) => ReportCrash(e.ExceptionObject as Exception);

        SettingsStore.Load();
        ThemeManager.Initialize(SettingsStore.ResolveThemeMode());

        try
        {
            Application.Run(new MainForm());
        }
        catch (Exception ex)
        {
            ReportCrash(ex);
        }
    }

    private static void ReportCrash(Exception? exception)
    {
        if (exception is null)
        {
            return;
        }

        try
        {
            string logPath = Path.Combine(SettingsStore.DirectoryPath, "crash.log");
            Directory.CreateDirectory(SettingsStore.DirectoryPath);
            File.AppendAllText(
                logPath,
                $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}{Environment.NewLine}{exception}{Environment.NewLine}{new string('-', 60)}{Environment.NewLine}");
        }
        catch
        {
            // Logging failures must never mask the original error.
        }

        try
        {
            MessageBox.Show(
                exception.ToString(),
                "Unexpected error",
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
        }
        catch
        {
            // Nothing more we can do at this point.
        }
    }
}
