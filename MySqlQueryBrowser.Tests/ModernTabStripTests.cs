using System.Reflection;
using System.Windows.Forms;
using MySqlQueryBrowser.Controls;
using Xunit;

namespace MySqlQueryBrowser.Tests;

public class ModernTabStripTests
{
    [Fact]
    public void ArrowKeysNavigateBetweenTabs()
    {
        using var strip = new ModernTabStrip();
        strip.AddTab("Result 1");
        strip.AddTab("Result 2");
        strip.AddTab("Result 3");
        strip.SelectedIndex = 0;

        MethodInfo onKeyDown = typeof(Control).GetMethod(
            "OnKeyDown",
            BindingFlags.Instance | BindingFlags.NonPublic)!;

        onKeyDown.Invoke(strip, new object[] { new KeyEventArgs(Keys.Right) });
        Assert.Equal(1, strip.SelectedIndex);

        onKeyDown.Invoke(strip, new object[] { new KeyEventArgs(Keys.Down) });
        Assert.Equal(2, strip.SelectedIndex);

        onKeyDown.Invoke(strip, new object[] { new KeyEventArgs(Keys.Left) });
        Assert.Equal(1, strip.SelectedIndex);

        onKeyDown.Invoke(strip, new object[] { new KeyEventArgs(Keys.Up) });
        Assert.Equal(0, strip.SelectedIndex);

        onKeyDown.Invoke(strip, new object[] { new KeyEventArgs(Keys.End) });
        Assert.Equal(2, strip.SelectedIndex);

        onKeyDown.Invoke(strip, new object[] { new KeyEventArgs(Keys.Home) });
        Assert.Equal(0, strip.SelectedIndex);
    }
}
