using System.Drawing;
using System.Threading;
using System.Windows.Forms;
using FastColoredTextBoxNS;
using MySqlQueryBrowser.Controls;
using Xunit;

namespace MySqlQueryBrowser.Tests;

public class SqlEditorTests
{
    private static void RunOnSta(Action action)
    {
        Exception? caught = null;
        var thread = new Thread(() =>
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                caught = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (caught is not null)
        {
            throw new Exception("STA thread failed", caught);
        }
    }

    [Fact]
    public void EndDoesNotShiftBackWhenTypingInIfStatement()
    {
        RunOnSta(() =>
        {
            using var form = new Form { Size = new Size(400, 200) };
            using var editor = new SqlEditor { Dock = DockStyle.Fill };
            form.Controls.Add(editor);
            form.Show();

            Assert.False(editor.Editor.AutoIndentChars);

            editor.EditorText = "IF a = 1 THEN\r\n    SELECT 1;\r\n    EN";
            editor.Editor.SelectionStart = editor.EditorText.Length;
            editor.Editor.InsertText("D");
            editor.Editor.ProcessKey(Keys.Enter);
            Application.DoEvents();

            Assert.Equal("    END", editor.Editor.Lines[2]);
        });
    }

    [Fact]
    public void AcceptingCompletionWithTabKeepsCaretOnSameLineAndPreservesScroll()
    {
        RunOnSta(() =>
        {
            using var form = new Form { Size = new Size(400, 200) };
            using var editor = new SqlEditor { Dock = DockStyle.Fill };
            form.Controls.Add(editor);
            form.Show();

            editor.CompletionProvider = _ => new[] { new CompletionItem("SELECT", "keyword") };

            var lines = new string[40];
            for (int i = 0; i < 39; i++)
            {
                lines[i] = $"SELECT {i};";
            }
            lines[39] = "se";
            string initial = string.Join("\r\n", lines);

            editor.EditorText = initial;
            editor.Editor.SelectionStart = initial.Length;
            editor.Editor.DoCaretVisible();
            Application.DoEvents();

            int scrollBefore = editor.Editor.VerticalScroll.Value;
            Assert.True(scrollBefore > 0, $"Expected VerticalScroll > 0, got {scrollBefore}");

            // Typing 'l' triggers completion popup on line 39
            editor.Editor.InsertText("l");
            Application.DoEvents();

            // Simulate Tab key via reflection/OnKeyDown on the editor control
            var onKeyDown = typeof(Control).GetMethod(
                "OnKeyDown",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            var keyArgs = new KeyEventArgs(Keys.Tab);
            onKeyDown!.Invoke(editor.Editor, new object[] { keyArgs });
            Application.DoEvents();

            Assert.True(keyArgs.Handled);
            Assert.True(keyArgs.SuppressKeyPress);
            Assert.Equal("SELECT", editor.Editor.Lines[39]);
            Assert.Equal(39, editor.Editor.Selection.Start.iLine);
            Assert.Equal("SELECT".Length, editor.Editor.Selection.Start.iChar);
            Assert.True(editor.Editor.VerticalScroll.Value > 0);
        });
    }

    [Fact]
    public void CtrlYRedoesUndoneEdit()
    {
        RunOnSta(() =>
        {
            using var form = new Form { Size = new Size(400, 200) };
            using var editor = new SqlEditor { Dock = DockStyle.Fill };
            form.Controls.Add(editor);
            form.Show();

            editor.Editor.InsertText("SELECT 1;");
            editor.Editor.ProcessKey(Keys.Control | Keys.Z);
            Assert.Equal(string.Empty, editor.EditorText);

            editor.Editor.ProcessKey(Keys.Control | Keys.Y);
            Assert.Equal("SELECT 1;", editor.EditorText);
        });
    }

    [Fact]
    public void ToggleCommentSelectedUsesLineCommentForSingleLine()
    {
        RunOnSta(() =>
        {
            using var form = new Form { Size = new Size(400, 200) };
            using var editor = new SqlEditor { Dock = DockStyle.Fill };
            form.Controls.Add(editor);
            form.Show();

            editor.EditorText = "SELECT 1;\r\nSELECT 2;";
            editor.Editor.SelectionStart = 0;
            editor.Editor.SelectionLength = "SELECT 1;".Length;

            editor.ToggleCommentSelected();
            Assert.Equal("-- SELECT 1;\r\nSELECT 2;", editor.EditorText);

            editor.ToggleCommentSelected();
            Assert.Equal("SELECT 1;\r\nSELECT 2;", editor.EditorText);
        });
    }

    [Fact]
    public void ToggleCommentSelectedUsesBlockCommentForMultipleLines()
    {
        RunOnSta(() =>
        {
            using var form = new Form { Size = new Size(400, 200) };
            using var editor = new SqlEditor { Dock = DockStyle.Fill };
            form.Controls.Add(editor);
            form.Show();

            editor.EditorText = "SELECT 1;\r\nSELECT 2;";
            editor.SelectAll();

            editor.ToggleCommentSelected();
            Assert.Equal("/*SELECT 1;\r\nSELECT 2;*/", editor.EditorText);

            editor.ToggleCommentSelected();
            Assert.Equal("SELECT 1;\r\nSELECT 2;", editor.EditorText);
        });
    }

    [Fact]
    public void ConnectionBarPlacesCommentButtonAfterFormatButtonAndRaisesEvent()
    {
        RunOnSta(() =>
        {
            using var bar = new ConnectionBar();
            Control? actionsPanel = bar.FormatButton.Parent;
            Assert.NotNull(actionsPanel);

            int formatIndex = actionsPanel!.Controls.IndexOf(bar.FormatButton);
            int commentIndex = actionsPanel.Controls.IndexOf(bar.CommentButton);
            Assert.Equal(formatIndex + 1, commentIndex);

            bool clicked = false;
            bar.CommentClicked += (_, _) => clicked = true;
            var onClick = typeof(Control).GetMethod(
                "OnClick",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            onClick!.Invoke(bar.CommentButton, new object[] { EventArgs.Empty });
            Assert.True(clicked);
        });
    }
}
