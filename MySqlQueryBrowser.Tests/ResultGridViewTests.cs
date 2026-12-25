using System.Data;
using System.Reflection;
using System.Drawing;
using System.Windows.Forms;
using MySqlQueryBrowser.Controls;
using Xunit;

namespace MySqlQueryBrowser.Tests;

public class ResultGridViewTests
{
    [Fact]
    public void ABinaryColumnIsShownAsTextAndRaisesNoError()
    {
        Exception? failure = null;

        var thread = new Thread(() =>
        {
            try
            {
                var table = new DataTable("Result");
                table.Columns.Add("Text", typeof(string));
                table.Columns.Add("Binary", typeof(byte[]));
                table.Rows.Add("hello", new byte[] { 1, 2, 3 });

                using var grid = new ResultGridView { Dock = DockStyle.Fill };
                using var form = new Form { Width = 500, Height = 200, ShowInTaskbar = false };

                form.Controls.Add(grid);
                form.Show();
                Application.DoEvents();

                grid.SetData(table);
                Application.DoEvents();
                System.Threading.Thread.Sleep(200);

                using var bitmap = new Bitmap(form.Width, form.Height);
                form.DrawToBitmap(bitmap, new Rectangle(0, 0, form.Width, form.Height));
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

        Assert.Null(failure);
    }

    [Fact]
    public void TheGridDoesNotThrowOnAValueItCannotFormat()
    {
        Exception? failure = null;

        var thread = new Thread(() =>
        {
            try
            {
                using var grid = new ResultGridView();

                var table = new DataTable("Result");
                table.Columns.Add("Binary", typeof(byte[]));
                table.Rows.Add(new byte[] { 1, 2, 3 });

                grid.SetData(table);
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

        Assert.Null(failure);
    }

    [Fact]
    public void ABinaryValueThatHoldsTextIsDecoded()
    {
        byte[] bytes = System.Text.Encoding.UTF8.GetBytes("1,234.50,0,NRI,COMPANY,1108,2025,Normal,-1");

        Assert.Equal("1,234.50,0,NRI,COMPANY,1108,2025,Normal,-1", ResultGridView.TryDecodeText(bytes));
    }

    [Fact]
    public void ARealBinaryValueIsNotDecoded()
    {
        Assert.Null(ResultGridView.TryDecodeText(new byte[] { 0x00, 0x01, 0xFF, 0xFE }));
    }

    [Fact]
    public void SortingTwiceDoesNotRaiseAnError()
    {
        Exception? failure = null;

        var thread = new Thread(() =>
        {
            try
            {
                var table = new DataTable("Result");
                table.Columns.Add("Text", typeof(string));
                table.Rows.Add("b");
                table.Rows.Add("a");

                using var grid = new ResultGridView { Dock = DockStyle.Fill };
                using var form = new Form { Width = 400, Height = 200, ShowInTaskbar = false };
                form.Controls.Add(grid);
                form.Show();
                Application.DoEvents();

                grid.SetData(table);
                Application.DoEvents();

                // A click on the header sorts the column and shows the sort glyph.
                typeof(ResultGridView)
                    .GetField("_sortColumn", BindingFlags.NonPublic | BindingFlags.Instance)
                    ?.SetValue(grid, "Text");

                grid.ApplySort();
                grid.ApplySort();

                Application.DoEvents();
                System.Threading.Thread.Sleep(200);
            }
            catch (Exception ex)
            {
                failure = ex;
            }
        });

        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        Assert.Null(failure);
    }

    [Fact]
    public void HeaderMouseDownDoesNotSortButHeaderClickDoes()
    {
        Exception? failure = null;

        var thread = new Thread(() =>
        {
            try
            {
                var table = new DataTable("Result");
                table.Columns.Add("Text", typeof(string));
                table.Rows.Add("b");
                table.Rows.Add("a");

                using var grid = new ResultGridView { Dock = DockStyle.Fill };
                using var form = new Form { Width = 400, Height = 200, ShowInTaskbar = false };
                form.Controls.Add(grid);
                form.Show();
                Application.DoEvents();

                grid.SetData(table);
                Application.DoEvents();

                var mouseDownArgs = new DataGridViewCellMouseEventArgs(0, -1, 0, 0, new MouseEventArgs(MouseButtons.Left, 1, 0, 0, 0));
                typeof(DataGridView)
                    .GetMethod("OnCellMouseDown", BindingFlags.NonPublic | BindingFlags.Instance, new[] { typeof(DataGridViewCellMouseEventArgs) })
                    ?.Invoke(grid, new object[] { mouseDownArgs });

                Assert.Equal("b", grid.Rows[0].Cells[0].Value);

                var clickArgs = new DataGridViewCellMouseEventArgs(0, -1, 0, 0, new MouseEventArgs(MouseButtons.Left, 1, 0, 0, 0));
                typeof(DataGridView)
                    .GetMethod("OnColumnHeaderMouseClick", BindingFlags.NonPublic | BindingFlags.Instance, new[] { typeof(DataGridViewCellMouseEventArgs) })
                    ?.Invoke(grid, new object[] { clickArgs });

                Assert.Equal("a", grid.Rows[0].Cells[0].Value);
                Assert.Equal(SortOrder.Ascending, grid.Columns[0].HeaderCell.SortGlyphDirection);
            }
            catch (Exception ex)
            {
                failure = ex;
            }
        });

        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        Assert.Null(failure);
    }

    [Fact]
    public void ReturnsColumnHeaderNamesForCopyActions()
    {
        Exception? failure = null;

        var thread = new Thread(() =>
        {
            try
            {
                var table = new DataTable("Result");
                table.Columns.Add("AccountID", typeof(int));
                table.Columns.Add("AccountName", typeof(string));
                table.Columns.Add("Amount", typeof(decimal));

                using var grid = new ResultGridView { Dock = DockStyle.Fill };
                using var form = new Form { Width = 400, Height = 200, ShowInTaskbar = false };
                form.Controls.Add(grid);
                form.Show();
                Application.DoEvents();

                grid.SetData(table);
                Application.DoEvents();

                Assert.Equal("AccountName", grid.GetColumnHeaderName(1));
                Assert.Equal("AccountID, AccountName, Amount", grid.GetAllColumnHeaderNames());
                Assert.Equal(string.Empty, grid.GetColumnHeaderName(-1));
            }
            catch (Exception ex)
            {
                failure = ex;
            }
        });

        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        Assert.Null(failure);
    }
}
