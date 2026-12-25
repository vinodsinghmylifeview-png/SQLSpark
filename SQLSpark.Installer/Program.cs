using System.Windows.Forms;

namespace SQLSpark.Installer;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();

        bool uninstallMode = args.Any(a =>
            a.Equals("/uninstall", StringComparison.OrdinalIgnoreCase) ||
            a.Equals("--uninstall", StringComparison.OrdinalIgnoreCase));

        if (uninstallMode)
        {
            Uninstaller.RunInteractive();
            return;
        }

        Application.Run(new InstallerForm());
    }
}
