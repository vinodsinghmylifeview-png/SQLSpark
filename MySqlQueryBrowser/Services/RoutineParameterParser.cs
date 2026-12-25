namespace MySqlQueryBrowser.Services;

public sealed record RoutineParameter(string Name, string DataType, string Mode);

/// <summary>
/// Extracts the parameter list of a stored routine from its <c>SHOW CREATE</c> DDL.
/// Used as a fallback on servers that do not expose
/// <c>information_schema.PARAMETERS</c> (MySQL 5.0 and older).
/// </summary>
public static class RoutineParameterParser
{
    public static List<RoutineParameter> Parse(string createSql, string routineName)
    {
        List<RoutineParameter> parameters = new();

        if (string.IsNullOrWhiteSpace(createSql))
        {
            return parameters;
        }

        int open = FindParameterListStart(createSql, routineName);

        if (open < 0)
        {
            return parameters;
        }

        int close = FindMatchingParen(createSql, open);

        if (close < 0)
        {
            return parameters;
        }

        foreach (string part in SplitTopLevel(createSql[(open + 1)..close]))
        {
            RoutineParameter? parameter = ParseParameter(part);

            if (parameter is not null)
            {
                parameters.Add(parameter);
            }
        }

        return parameters;
    }

    private static int FindParameterListStart(string sql, string routineName)
    {
        // Look for the routine name followed by the parameter list. The name may be
        // quoted or bare, and the bare form must be followed by '(' so that a
        // parameter whose name merely contains the routine name is not matched.
        foreach (string candidate in new[] { $"`{routineName}`", routineName })
        {
            int searchFrom = 0;

            while (searchFrom < sql.Length)
            {
                int found = sql.IndexOf(candidate, searchFrom, StringComparison.OrdinalIgnoreCase);

                if (found < 0)
                {
                    break;
                }

                int after = found + candidate.Length;

                // Skip the closing backtick of a quoted identifier.
                if (after < sql.Length && sql[after] == '`')
                {
                    after++;
                }

                if (after < sql.Length && sql[after] == '(')
                {
                    return after;
                }

                searchFrom = found + 1;
            }
        }

        return -1;
    }

    private static int FindMatchingParen(string sql, int openIndex)
    {
        int depth = 0;
        bool inBacktick = false;
        bool inSingle = false;
        bool inDouble = false;

        for (int i = openIndex; i < sql.Length; i++)
        {
            char c = sql[i];

            if (inBacktick)
            {
                if (c == '`')
                {
                    inBacktick = false;
                }

                continue;
            }

            if (inSingle)
            {
                if (c == '\\')
                {
                    i++;
                }
                else if (c == '\'')
                {
                    inSingle = false;
                }

                continue;
            }

            if (inDouble)
            {
                if (c == '\\')
                {
                    i++;
                }
                else if (c == '"')
                {
                    inDouble = false;
                }

                continue;
            }

            switch (c)
            {
                case '`':
                    inBacktick = true;
                    break;
                case '\'':
                    inSingle = true;
                    break;
                case '"':
                    inDouble = true;
                    break;
                case '(':
                    depth++;
                    break;
                case ')':
                    depth--;
                    if (depth == 0)
                    {
                        return i;
                    }

                    break;
            }
        }

        return -1;
    }

    private static List<string> SplitTopLevel(string text)
    {
        List<string> parts = new();
        int depth = 0;
        int start = 0;
        bool inBacktick = false;
        bool inSingle = false;
        bool inDouble = false;

        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];

            if (inBacktick)
            {
                if (c == '`')
                {
                    inBacktick = false;
                }

                continue;
            }

            if (inSingle)
            {
                if (c == '\\')
                {
                    i++;
                }
                else if (c == '\'')
                {
                    inSingle = false;
                }

                continue;
            }

            if (inDouble)
            {
                if (c == '\\')
                {
                    i++;
                }
                else if (c == '"')
                {
                    inDouble = false;
                }

                continue;
            }

            switch (c)
            {
                case '`':
                    inBacktick = true;
                    break;
                case '\'':
                    inSingle = true;
                    break;
                case '"':
                    inDouble = true;
                    break;
                case '(':
                    depth++;
                    break;
                case ')':
                    depth--;
                    break;
                case ',' when depth == 0:
                    parts.Add(text[start..i]);
                    start = i + 1;
                    break;
            }
        }

        parts.Add(text[start..]);

        return parts;
    }

    private static RoutineParameter? ParseParameter(string text)
    {
        string rest = text.Trim();

        if (rest.Length == 0)
        {
            return null;
        }

        // The mode is optional and defaults to IN. It may be written as a bare
        // keyword ("IN p int") or, on MySQL 8, as a quoted identifier ("`IN` `p` int").
        string mode = "IN";

        if (TryStripKeyword(ref rest, "INOUT", out string keyword))
        {
            mode = keyword;
        }
        else if (TryStripKeyword(ref rest, "OUT", out keyword))
        {
            mode = keyword;
        }
        else if (TryStripKeyword(ref rest, "IN", out keyword))
        {
            mode = keyword;
        }
        else if (TryStripQuotedMode(ref rest, out keyword))
        {
            mode = keyword;
        }

        if (rest.Length == 0)
        {
            return null;
        }

        string name;

        if (rest[0] == '`')
        {
            int end = rest.IndexOf('`', 1);

            if (end < 0)
            {
                return null;
            }

            name = rest[1..end];
            rest = rest[(end + 1)..].Trim();
        }
        else
        {
            int space = rest.IndexOfAny(new[] { ' ', '\t', '\r', '\n' });

            if (space < 0)
            {
                name = rest;
                rest = string.Empty;
            }
            else
            {
                name = rest[..space];
                rest = rest[space..].Trim();
            }
        }

        if (name.Length == 0)
        {
            return null;
        }

        return new RoutineParameter(name, ExtractDataType(rest), mode);
    }

    private static bool TryStripQuotedMode(ref string text, out string mode)
    {
        mode = string.Empty;

        if (!text.StartsWith('`'))
        {
            return false;
        }

        int end = text.IndexOf('`', 1);

        if (end < 0)
        {
            return false;
        }

        string token = text[1..end];

        if (!token.Equals("IN", StringComparison.OrdinalIgnoreCase)
            && !token.Equals("OUT", StringComparison.OrdinalIgnoreCase)
            && !token.Equals("INOUT", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        mode = token.ToUpperInvariant();
        text = text[(end + 1)..].TrimStart();
        return true;
    }

    private static bool TryStripKeyword(ref string text, string keyword, out string mode)
    {
        if (!text.StartsWith(keyword, StringComparison.OrdinalIgnoreCase))
        {
            mode = string.Empty;
            return false;
        }

        // The mode keyword must be followed by whitespace so that a parameter
        // called "input" is not mistaken for the mode "IN".
        if (text.Length <= keyword.Length || !char.IsWhiteSpace(text[keyword.Length]))
        {
            mode = string.Empty;
            return false;
        }

        mode = keyword.ToUpperInvariant();
        text = text[keyword.Length..].TrimStart();
        return true;
    }

    private static string ExtractDataType(string type)
    {
        int length = 0;

        while (length < type.Length && (char.IsLetterOrDigit(type[length]) || type[length] == '_'))
        {
            length++;
        }

        return length > 0 ? type[..length].ToLowerInvariant() : "varchar";
    }
}
