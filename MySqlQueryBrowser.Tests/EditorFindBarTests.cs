using System.Windows.Forms;
using FastColoredTextBoxNS;
using MySqlQueryBrowser.Controls;
using Xunit;

namespace MySqlQueryBrowser.Tests;

public class EditorFindBarTests
{
    [Fact]
    public void TheSearchTextIsEscaped()
    {
        using EditorFindBar bar = CreateBar(out _, "SELECT a.b FROM t");

        bar.SearchText = "a.b";

        Assert.Equal(@"a\.b", bar.BuildPattern());
    }

    [Fact]
    public void AWholeWordSearchIsAnchored()
    {
        using EditorFindBar bar = CreateBar(out _, "SELECT a.b FROM t");

        bar.SearchText = "a";
        bar.WholeWord = true;

        Assert.Equal(@"\ba\b", bar.BuildPattern());
    }

    [Fact]
    public void TheNextMatchIsSelected()
    {
        using EditorFindBar bar = CreateBar(out FastColoredTextBox editor, "one two one two");

        bar.SearchText = "one";
        editor.SelectionStart = 0;
        editor.SelectionLength = 0;

        Assert.True(bar.FindNext());
        Assert.Equal(0, editor.SelectionStart);
        Assert.Equal("one", editor.SelectedText);

        Assert.True(bar.FindNext());
        Assert.Equal(8, editor.SelectionStart);
    }

    [Fact]
    public void ThePreviousMatchIsSelected()
    {
        using EditorFindBar bar = CreateBar(out FastColoredTextBox editor, "one two one two");

        bar.SearchText = "one";
        editor.SelectionStart = 16;
        editor.SelectionLength = 0;

        Assert.True(bar.FindPrevious());
        Assert.Equal(8, editor.SelectionStart);
    }

    [Fact]
    public void TheSearchContinuesAtTheOtherEnd()
    {
        using EditorFindBar bar = CreateBar(out FastColoredTextBox editor, "one two one two");

        bar.SearchText = "one";
        editor.SelectionStart = 8;
        editor.SelectionLength = 3;

        // The last match is behind the cursor, so the search wraps around.
        Assert.True(bar.FindNext());
        Assert.Equal(0, editor.SelectionStart);
    }

    [Fact]
    public void AnEmptySearchFindsNothing()
    {
        using EditorFindBar bar = CreateBar(out _, "one two");

        Assert.False(bar.FindNext());
    }

    [Fact]
    public void TheSearchIsNotCaseSensitiveByDefault()
    {
        using EditorFindBar bar = CreateBar(out FastColoredTextBox editor, "ONE two");

        bar.SearchText = "one";

        Assert.True(bar.FindNext());
        Assert.Equal(0, editor.SelectionStart);
    }

    [Fact]
    public void AMatchedCaseSearchOnlyFindsTheExactText()
    {
        using EditorFindBar bar = CreateBar(out FastColoredTextBox editor, "ONE two");

        bar.SearchText = "one";
        bar.MatchCase = true;

        Assert.False(bar.FindNext());
    }

    private static EditorFindBar CreateBar(out FastColoredTextBox editor, string text)
    {
        EditorFindBar? bar = null;
        FastColoredTextBox? control = null;
        Exception? failure = null;

        var thread = new Thread(() =>
        {
            try
            {
                control = new FastColoredTextBox
                {
                    Width = 400,
                    Height = 200,
                    Text = text,
                    Language = Language.SQL
                };

                using var host = new Form { Width = 420, Height = 220, ShowInTaskbar = false };
                host.Controls.Add(control);
                host.Show();
                Application.DoEvents();

                bar = new EditorFindBar(control);
                host.Controls.Add(bar);
                Application.DoEvents();
            }
            catch (Exception ex)
            {
                failure = ex;
            }
        });

        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        if (failure is not null)
        {
            throw failure;
        }

        Assert.NotNull(bar);
        Assert.NotNull(control);

        editor = control!;
        return bar!;
    }
}
