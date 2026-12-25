using System.Data;
using System.Globalization;
using System.Text;
using System.Text.Json;
using ClosedXML.Excel;

namespace MySqlQueryBrowser.Services;

public enum ExportFormat
{
    Csv,
    Tsv,
    Json,
    Markdown,
    Html,
    SqlInserts,
    Excel
}

public static class ExportService
{
    public static string ToDelimited(DataTable table, char delimiter)
    {
        StringBuilder builder = new();
        List<string> headers = table.Columns.Cast<DataColumn>().Select(c => c.ColumnName).ToList();

        builder.AppendLine(string.Join(delimiter.ToString(), headers.Select(header => EscapeDelimited(header))));

        foreach (DataRow row in table.Rows)
        {
            IEnumerable<string> values = row.ItemArray.Select(v => v is null or DBNull
                ? string.Empty
                : Convert.ToString(v, CultureInfo.InvariantCulture) ?? string.Empty);

            builder.AppendLine(string.Join(delimiter.ToString(), values.Select(v => EscapeDelimited(v, delimiter))));
        }

        return builder.ToString();
    }

    public static string ToCsv(DataTable table) => ToDelimited(table, ',');

    public static string ToTsv(DataTable table) => ToDelimited(table, '\t');

    private static string EscapeDelimited(string value, char delimiter = ',')
    {
        bool needsQuotes = value.Contains(delimiter) || value.Contains('"') || value.Contains('\n') || value.Contains('\r');

        if (!needsQuotes)
        {
            return value;
        }

        return $"\"{value.Replace("\"", "\"\"")}\"";
    }

    public static string ToJson(DataTable table)
    {
        using MemoryStream stream = new();
        using (Utf8JsonWriter writer = new(stream, new JsonWriterOptions { Indented = true }))
        {
            writer.WriteStartArray();

            foreach (DataRow row in table.Rows)
            {
                writer.WriteStartObject();

                for (int i = 0; i < table.Columns.Count; i++)
                {
                    object value = row[i];
                    writer.WritePropertyName(table.Columns[i].ColumnName);

                    if (value is null or DBNull)
                    {
                        writer.WriteNullValue();
                    }
                    else
                    {
                        Type type = value.GetType();
                        if (type == typeof(byte[]))
                        {
                            writer.WriteStringValue(Convert.ToBase64String((byte[])value));
                        }
                        else if (type == typeof(DateTime))
                        {
                            writer.WriteStringValue(((DateTime)value).ToString("O", CultureInfo.InvariantCulture));
                        }
                        else if (type == typeof(bool))
                        {
                            writer.WriteBooleanValue((bool)value);
                        }
                        else if (type == typeof(byte) || type == typeof(sbyte) || type == typeof(short)
                                 || type == typeof(ushort) || type == typeof(int) || type == typeof(uint)
                                 || type == typeof(long) || type == typeof(ulong))
                        {
                            writer.WriteNumberValue(Convert.ToInt64(value, CultureInfo.InvariantCulture));
                        }
                        else if (type == typeof(float) || type == typeof(double) || type == typeof(decimal))
                        {
                            writer.WriteNumberValue(Convert.ToDouble(value, CultureInfo.InvariantCulture));
                        }
                        else
                        {
                            writer.WriteStringValue(Convert.ToString(value, CultureInfo.InvariantCulture));
                        }
                    }
                }

                writer.WriteEndObject();
            }

            writer.WriteEndArray();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    public static string ToMarkdown(DataTable table)
    {
        StringBuilder builder = new();
        List<string> headers = table.Columns.Cast<DataColumn>().Select(c => c.ColumnName).ToList();

        builder.Append("| ").Append(string.Join(" | ", headers.Select(EscapeMarkdown))).AppendLine(" |");
        builder.Append('|').Append(string.Join('|', headers.Select(_ => " --- "))).AppendLine("|");

        foreach (DataRow row in table.Rows)
        {
            IEnumerable<string> values = row.ItemArray.Select(v => v is null or DBNull
                ? "NULL"
                : Convert.ToString(v, CultureInfo.InvariantCulture) ?? string.Empty);

            builder.Append("| ").Append(string.Join(" | ", values.Select(EscapeMarkdown))).AppendLine(" |");
        }

        return builder.ToString();
    }

    private static string EscapeMarkdown(string value) => value.Replace("|", "\\|");

    public static string ToHtml(DataTable table)
    {
        StringBuilder builder = new();
        builder.AppendLine("<table border=\"1\" cellspacing=\"0\" cellpadding=\"4\">");
        builder.AppendLine("<thead><tr>");

        foreach (DataColumn column in table.Columns)
        {
            builder.AppendLine($"<th>{System.Net.WebUtility.HtmlEncode(column.ColumnName)}</th>");
        }

        builder.AppendLine("</tr></thead><tbody>");

        foreach (DataRow row in table.Rows)
        {
            builder.AppendLine("<tr>");
            foreach (object? value in row.ItemArray)
            {
                string text = value is null or DBNull
                    ? "NULL"
                    : Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty;

                builder.AppendLine($"<td>{System.Net.WebUtility.HtmlEncode(text)}</td>");
            }

            builder.AppendLine("</tr>");
        }

        builder.AppendLine("</tbody></table>");
        return builder.ToString();
    }

    public static string ToSqlInserts(DataTable table, string targetTable)
    {
        StringBuilder builder = new();
        List<string> columns = table.Columns.Cast<DataColumn>().Select(c => $"`{c.ColumnName.Replace("`", "``")}`").ToList();

        foreach (DataRow row in table.Rows)
        {
            List<string> values = new();

            foreach (object? value in row.ItemArray)
            {
                values.Add(value is null or DBNull ? "NULL" : ToSqlLiteral(value));
            }

            builder.AppendLine($"INSERT INTO `{targetTable.Replace("`", "``")}` ({string.Join(", ", columns)}) VALUES ({string.Join(", ", values)});");
        }

        return builder.ToString();
    }

    public static string ToSqlLiteral(object value)
    {
        switch (value)
        {
            case bool boolean:
                return boolean ? "1" : "0";
            case DateTime dateTime:
                return $"'{dateTime.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)}'";
            case byte[] bytes:
                return $"X'{Convert.ToHexString(bytes)}'";
            case double or float or decimal:
                return Convert.ToString(value, CultureInfo.InvariantCulture) ?? "0";
            default:
                string text = Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty;
                return $"'{text.Replace("\\", "\\\\").Replace("'", "''")}'";
        }
    }

    public static void WriteExcel(DataTable table, string path, string? sheetName = null)
    {
        using XLWorkbook workbook = new();
        IXLWorksheet sheet = workbook.Worksheets.Add(string.IsNullOrWhiteSpace(sheetName) ? "Results" : sheetName!);

        int rowIndex = 1;
        foreach (DataColumn column in table.Columns)
        {
            IXLCell cell = sheet.Cell(rowIndex, column.Ordinal + 1);
            cell.Value = column.ColumnName;
            cell.Style.Font.Bold = true;
        }

        rowIndex++;

        foreach (DataRow row in table.Rows)
        {
            for (int i = 0; i < table.Columns.Count; i++)
            {
                object value = row[i];
                IXLCell cell = sheet.Cell(rowIndex, i + 1);

                if (value is null or DBNull)
                {
                    continue;
                }

                switch (value)
                {
                    case DateTime dateTime:
                        cell.Value = dateTime;
                        cell.Style.NumberFormat.Format = "yyyy-mm-dd hh:mm:ss";
                        break;
                    case bool boolean:
                        cell.Value = boolean;
                        break;
                    case byte[] bytes:
                        cell.Value = Convert.ToBase64String(bytes);
                        break;
                    case IFormattable formattable:
                        cell.Value = formattable.ToString(null, CultureInfo.InvariantCulture);
                        break;
                    default:
                        cell.Value = Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty;
                        break;
                }
            }

            rowIndex++;
        }

        if (table.Columns.Count > 0)
        {
            sheet.Columns(1, table.Columns.Count).AdjustToContents();
        }

        workbook.SaveAs(path);
    }

    public static void Save(DataTable table, ExportFormat format, string path, string? targetTable = null)
    {
        switch (format)
        {
            case ExportFormat.Csv:
                File.WriteAllText(path, ToCsv(table), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
                break;
            case ExportFormat.Tsv:
                File.WriteAllText(path, ToTsv(table), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
                break;
            case ExportFormat.Json:
                File.WriteAllText(path, ToJson(table), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
                break;
            case ExportFormat.Markdown:
                File.WriteAllText(path, ToMarkdown(table), new UTF8Encoding(false));
                break;
            case ExportFormat.Html:
                File.WriteAllText(path, ToHtml(table), new UTF8Encoding(false));
                break;
            case ExportFormat.SqlInserts:
                File.WriteAllText(path, ToSqlInserts(table, targetTable ?? "target_table"), new UTF8Encoding(false));
                break;
            case ExportFormat.Excel:
                WriteExcel(table, path, targetTable);
                break;
        }
    }

    public static string DescribeFormat(ExportFormat format) => format switch
    {
        ExportFormat.Csv => "CSV files (*.csv)|*.csv",
        ExportFormat.Tsv => "TSV files (*.tsv)|*.tsv",
        ExportFormat.Json => "JSON files (*.json)|*.json",
        ExportFormat.Markdown => "Markdown files (*.md)|*.md",
        ExportFormat.Html => "HTML files (*.html)|*.html",
        ExportFormat.SqlInserts => "SQL files (*.sql)|*.sql",
        ExportFormat.Excel => "Excel workbook (*.xlsx)|*.xlsx",
        _ => "All files (*.*)|*.*"
    };

    public static string DefaultExtension(ExportFormat format) => format switch
    {
        ExportFormat.Csv => ".csv",
        ExportFormat.Tsv => ".tsv",
        ExportFormat.Json => ".json",
        ExportFormat.Markdown => ".md",
        ExportFormat.Html => ".html",
        ExportFormat.SqlInserts => ".sql",
        ExportFormat.Excel => ".xlsx",
        _ => ".txt"
    };
}

