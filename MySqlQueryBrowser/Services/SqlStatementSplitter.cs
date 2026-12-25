using System.Text;

namespace MySqlQueryBrowser.Services;

public readonly record struct SqlSpan(int Start, int Length)
{
    public int End => Start + Length;

    public override string ToString() => $"[{Start}..{End})";
}

/// <summary>
/// Splits SQL text into individual statements while respecting string literals,
/// quoted identifiers and comments.
/// </summary>
public static class SqlStatementSplitter
{
    public static List<string> Split(string sql)
    {
        List<string> result = new();

        foreach (SqlSpan span in Scan(sql))
        {
            string text = sql.Substring(span.Start, span.Length).Trim();
            if (text.Length > 0)
            {
                result.Add(text);
            }
        }

        return result;
    }

    public static List<SqlSpan> Spans(string sql) => Scan(sql).ToList();

    /// <summary>
    /// Returns the statement that contains the caret. When the caret sits between
    /// statements the following statement is returned.
    /// </summary>
    public static SqlSpan? FindStatementAt(string sql, int caret)
    {
        if (string.IsNullOrEmpty(sql))
        {
            return null;
        }

        caret = Math.Clamp(caret, 0, sql.Length);
        List<SqlSpan> spans = Scan(sql).ToList();

        if (spans.Count == 0)
        {
            return null;
        }

        foreach (SqlSpan span in spans)
        {
            if (caret >= span.Start && caret <= span.End)
            {
                return span;
            }
        }

        foreach (SqlSpan span in spans)
        {
            if (span.Start > caret)
            {
                return span;
            }
        }

        return spans[^1];
    }

    public static string ExtractStatement(string sql, int caret)
    {
        SqlSpan? span = FindStatementAt(sql, caret);
        return span is null ? string.Empty : sql.Substring(span.Value.Start, span.Value.Length).Trim();
    }

    /// <summary>
    /// Finds user-variable style parameters such as <c>@name</c> or <c>@@name</c>.
    /// </summary>
    public static List<string> ExtractParameters(string sql)
    {
        List<string> found = new();
        HashSet<string> seen = new(StringComparer.OrdinalIgnoreCase);
        int i = 0;

        while (i < sql.Length)
        {
            char c = sql[i];

            if (c == '\'' || c == '"' || c == '`')
            {
                i = SkipQuoted(sql, i, c);
                continue;
            }

            if (IsLineCommentStart(sql, i))
            {
                i = SkipLineComment(sql, i);
                continue;
            }

            if (c == '/' && i + 1 < sql.Length && sql[i + 1] == '*')
            {
                i = SkipBlockComment(sql, i);
                continue;
            }

            if (c == '@')
            {
                int nameStart = i + 1;
                int j = nameStart;

                if (j < sql.Length && sql[j] == '@')
                {
                    j++;
                }

                while (j < sql.Length && (char.IsLetterOrDigit(sql[j]) || sql[j] == '_' || sql[j] == '$'))
                {
                    j++;
                }

                if (j > nameStart)
                {
                    string name = sql[nameStart..j];
                    if (seen.Add(name))
                    {
                        found.Add(name);
                    }
                }

                i = j;
                continue;
            }

            i++;
        }

        return found;
    }

    private static IEnumerable<SqlSpan> Scan(string sql)
    {
        if (string.IsNullOrEmpty(sql))
        {
            yield break;
        }

        int i = 0;
        int start = 0;
        string delimiter = ";";

        // Stored routine bodies contain semicolons that do not terminate a statement.
        // The block counters keep a CREATE PROCEDURE in one piece when delimiter is ';'.
        int blockDepth = 0;
        int ifDepth = 0;
        int caseDepth = 0;
        bool skipNextWord = false;

        while (i < sql.Length)
        {
            if ((i == 0 || sql[i - 1] == '\n') &&
                blockDepth == 0 &&
                ifDepth == 0 &&
                TryReadDelimiterDirective(sql, i, out string nextDelimiter, out int afterDirective))
            {
                if (start < i && !IsBlank(sql[start..i]))
                {
                    yield return new SqlSpan(start, i - start);
                }

                delimiter = nextDelimiter;
                i = afterDirective;
                start = i;
                continue;
            }

            char c = sql[i];

            if (c is '\'' or '"' or '`')
            {
                i = SkipQuoted(sql, i, c);
                continue;
            }

            if (IsLineCommentStart(sql, i))
            {
                i = SkipLineComment(sql, i);
                continue;
            }

            if (c == '/' && i + 1 < sql.Length && sql[i + 1] == '*')
            {
                i = SkipBlockComment(sql, i);
                continue;
            }

            if (delimiter != ";" && sql.AsSpan(i).StartsWith(delimiter, StringComparison.Ordinal))
            {
                if (start < i && !IsBlank(sql[start..i]))
                {
                    yield return new SqlSpan(start, i - start);
                }

                i += delimiter.Length;
                start = i;
                continue;
            }

            if (char.IsLetter(c) || c == '_' || c == '$')
            {
                int wordStart = i;

                while (i < sql.Length &&
                       (char.IsLetterOrDigit(sql[i]) || sql[i] == '_' || sql[i] == '$') &&
                       !(delimiter != ";" && sql.AsSpan(i).StartsWith(delimiter, StringComparison.Ordinal)))
                {
                    i++;
                }

                if (delimiter != ";")
                {
                    continue;
                }

                string word = sql[wordStart..i];

                if (skipNextWord)
                {
                    skipNextWord = false;
                    continue;
                }

                if (word.Equals("BEGIN", StringComparison.OrdinalIgnoreCase))
                {
                    blockDepth++;
                }
                else if (word.Equals("CASE", StringComparison.OrdinalIgnoreCase))
                {
                    caseDepth++;
                }
                else if (word.Equals("IF", StringComparison.OrdinalIgnoreCase))
                {
                    // IF(a, b, c) is the conditional function and "IF EXISTS" / "IF NOT"
                    // are clauses - neither of them opens a block.
                    string? next = PeekWord(sql, i);

                    bool isBlock = !IsFollowedBy(sql, i, '(') &&
                                   next is not null &&
                                   !next.Equals("EXISTS", StringComparison.OrdinalIgnoreCase) &&
                                   !next.Equals("NOT", StringComparison.OrdinalIgnoreCase);

                    if (isBlock)
                    {
                        ifDepth++;
                    }
                }
                else if (word.Equals("LOOP", StringComparison.OrdinalIgnoreCase) ||
                         word.Equals("WHILE", StringComparison.OrdinalIgnoreCase) ||
                         word.Equals("REPEAT", StringComparison.OrdinalIgnoreCase))
                {
                    blockDepth++;
                }
                else if (word.Equals("END", StringComparison.OrdinalIgnoreCase))
                {
                    string? next = PeekWord(sql, i);

                    if (next is not null && next.Equals("IF", StringComparison.OrdinalIgnoreCase))
                    {
                        ifDepth = Math.Max(0, ifDepth - 1);
                        skipNextWord = true;
                    }
                    else if (next is not null &&
                             (next.Equals("LOOP", StringComparison.OrdinalIgnoreCase) ||
                              next.Equals("WHILE", StringComparison.OrdinalIgnoreCase) ||
                              next.Equals("REPEAT", StringComparison.OrdinalIgnoreCase)))
                    {
                        blockDepth = Math.Max(0, blockDepth - 1);
                        skipNextWord = true;
                    }
                    else if (next is not null && next.Equals("CASE", StringComparison.OrdinalIgnoreCase) && caseDepth > 0)
                    {
                        caseDepth--;
                        skipNextWord = true;
                    }
                    else if (caseDepth > 0)
                    {
                        caseDepth--;
                    }
                    else
                    {
                        blockDepth = Math.Max(0, blockDepth - 1);
                    }
                }

                continue;
            }

            if (delimiter == ";" && c == ';')
            {
                if (blockDepth == 0 && ifDepth == 0)
                {
                    yield return new SqlSpan(start, i + 1 - start);
                    i++;
                    start = i;
                    continue;
                }

                i++;
                continue;
            }

            i++;
        }

        if (start < sql.Length)
        {
            string tail = sql[start..];
            if (!IsBlank(tail))
            {
                yield return new SqlSpan(start, sql.Length - start);
            }
        }
    }

    private static bool TryReadDelimiterDirective(string sql, int lineStart, out string delimiter, out int nextIndex)
    {
        delimiter = string.Empty;
        nextIndex = lineStart;

        int i = lineStart;
        while (i < sql.Length && (sql[i] == ' ' || sql[i] == '\t'))
        {
            i++;
        }

        const string keyword = "DELIMITER";
        if (!sql.AsSpan(i).StartsWith(keyword, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        i += keyword.Length;
        if (i >= sql.Length || (sql[i] != ' ' && sql[i] != '\t'))
        {
            return false;
        }

        int lineEnd = i;
        while (lineEnd < sql.Length && sql[lineEnd] != '\r' && sql[lineEnd] != '\n')
        {
            lineEnd++;
        }

        string arg = sql[i..lineEnd].Trim();
        if (arg.Length == 0)
        {
            return false;
        }

        delimiter = arg;
        nextIndex = lineEnd;
        if (nextIndex < sql.Length && sql[nextIndex] == '\r')
        {
            nextIndex++;
        }
        if (nextIndex < sql.Length && sql[nextIndex] == '\n')
        {
            nextIndex++;
        }

        return true;
    }

    /// <summary>Reads the next word after the given position without consuming it.</summary>
    private static string? PeekWord(string sql, int position)
    {
        int i = position;

        while (i < sql.Length && char.IsWhiteSpace(sql[i]))
        {
            i++;
        }

        if (i >= sql.Length || !(char.IsLetter(sql[i]) || sql[i] == '_' || sql[i] == '$'))
        {
            return null;
        }

        int start = i;

        while (i < sql.Length && (char.IsLetterOrDigit(sql[i]) || sql[i] == '_' || sql[i] == '$'))
        {
            i++;
        }

        return sql[start..i];
    }

    private static bool IsFollowedBy(string sql, int position, char expected)
    {
        int i = position;

        while (i < sql.Length && char.IsWhiteSpace(sql[i]))
        {
            i++;
        }

        return i < sql.Length && sql[i] == expected;
    }

    private static bool IsLineCommentStart(string sql, int index)
    {
        if (sql[index] == '#')
        {
            return true;
        }

        if (sql[index] != '-' || index + 1 >= sql.Length || sql[index + 1] != '-')
        {
            return false;
        }

        // MySQL only treats "--" as a comment when followed by whitespace or end of line.
        return index + 2 >= sql.Length || char.IsWhiteSpace(sql[index + 2]);
    }

    private static int SkipLineComment(string sql, int index)
    {
        while (index < sql.Length && sql[index] != '\n')
        {
            index++;
        }

        return index;
    }

    private static int SkipBlockComment(string sql, int index)
    {
        index += 2;
        while (index < sql.Length)
        {
            if (sql[index] == '*' && index + 1 < sql.Length && sql[index + 1] == '/')
            {
                return index + 2;
            }

            index++;
        }

        return index;
    }

    private static int SkipQuoted(string sql, int index, char quote)
    {
        index++;

        while (index < sql.Length)
        {
            if (sql[index] == '\\' && quote != '`' && index + 1 < sql.Length)
            {
                index += 2;
                continue;
            }

            if (sql[index] == quote)
            {
                if (index + 1 < sql.Length && sql[index + 1] == quote)
                {
                    index += 2;
                    continue;
                }

                return index + 1;
            }

            index++;
        }

        return index;
    }

    public static bool IsBlank(string value)
    {
        foreach (char c in value)
        {
            if (!char.IsWhiteSpace(c))
            {
                return false;
            }
        }

        return true;
    }

    public static string NormalizeWhitespace(string value)
    {
        StringBuilder builder = new(value.Length);
        bool lastWasSpace = false;

        foreach (char c in value)
        {
            bool isSpace = char.IsWhiteSpace(c);
            if (isSpace)
            {
                if (!lastWasSpace)
                {
                    builder.Append(' ');
                }
            }
            else
            {
                builder.Append(c);
            }

            lastWasSpace = isSpace;
        }

        return builder.ToString().Trim();
    }
}
