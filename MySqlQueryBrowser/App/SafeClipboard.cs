using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace MySqlQueryBrowser.App;

public static class SafeClipboard
{
    public static bool SetText(string text)
    {
        for (int attempt = 0; attempt < 6; attempt++)
        {
            try
            {
                Clipboard.SetText(text);
                return true;
            }
            catch (ExternalException)
            {
                Thread.Sleep(40 * (attempt + 1));
            }
            catch (ThreadStateException)
            {
                Thread.Sleep(40);
            }
        }

        return false;
    }

    public static string GetText()
    {
        for (int attempt = 0; attempt < 6; attempt++)
        {
            try
            {
                return Clipboard.ContainsText() ? Clipboard.GetText() : string.Empty;
            }
            catch (ExternalException)
            {
                Thread.Sleep(40 * (attempt + 1));
            }
            catch (ThreadStateException)
            {
                Thread.Sleep(40);
            }
        }

        return string.Empty;
    }
}
