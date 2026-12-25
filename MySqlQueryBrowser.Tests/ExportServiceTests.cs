using System.Data;
using MySqlQueryBrowser.Services;
using Xunit;

namespace MySqlQueryBrowser.Tests;

public class ExportServiceTests
{
    private static DataTable BuildTable()
    {
        DataTable table = new("customers");
        table.Columns.Add("id", typeof(int));
        table.Columns.Add("name", typeof(string));
        table.Columns.Add("note", typeof(string));
        table.Columns.Add("balance", typeof(decimal));

        DataRow row = table.NewRow();
        row["id"] = 1;
        row["name"] = "Ada";
        row["note"] = DBNull.Value;
        row["balance"] = 10.5m;
        table.Rows.Add(row);

        DataRow second = table.NewRow();
        second["id"] = 2;
        second["name"] = "A, \"quoted\"";
        second["note"] = "line1\nline2";
        second["balance"] = 0m;
        table.Rows.Add(second);

        return table;
    }

    [Fact]
    public void CsvQuotesSeparatorsAndQuotes()
    {
        string csv = ExportService.ToCsv(BuildTable());

        Assert.Contains("\"A, \"\"quoted\"\"\"", csv);
        Assert.Contains("\"line1\nline2\"", csv);
    }

    [Fact]
    public void CsvHasHeaderRow()
    {
        string csv = ExportService.ToCsv(BuildTable());
        string[] lines = csv.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);

        Assert.Equal("id,name,note,balance", lines[0]);
    }

    [Fact]
    public void JsonProducesArrayOfObjects()
    {
        string json = ExportService.ToJson(BuildTable());

        Assert.StartsWith("[", json);
        Assert.Contains("\"name\": \"Ada\"", json);
        Assert.Contains("\"note\": null", json);
    }

    [Fact]
    public void MarkdownProducesTable()
    {
        string markdown = ExportService.ToMarkdown(BuildTable());

        Assert.Contains("| id | name | note | balance |", markdown);
        Assert.Contains("| --- |", markdown);
    }

    [Fact]
    public void SqlInsertsEscapeValues()
    {
        string sql = ExportService.ToSqlInserts(BuildTable(), "my_table");

        Assert.Contains("INSERT INTO `my_table`", sql);
        Assert.Contains("'A, \"quoted\"'", sql);
        Assert.Contains("NULL", sql);
    }

    [Fact]
    public void ExcelExportWritesWorkbook()
    {
        string path = Path.Combine(Path.GetTempPath(), $"export-{Guid.NewGuid():N}.xlsx");

        try
        {
            ExportService.WriteExcel(BuildTable(), path, "Sheet1");

            Assert.True(File.Exists(path));
            Assert.True(new FileInfo(path).Length > 0);
        }
        finally
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
    }
}
