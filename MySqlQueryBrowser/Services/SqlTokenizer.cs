namespace MySqlQueryBrowser.Services;

/// <summary>The kind of a token of the SQL text.</summary>
public enum SqlTokenKind
{
    Word,
    Number,
    String,
    LineComment,
    BlockComment,
    Punctuation
}

/// <summary>A token of the SQL text together with its position in the source.</summary>
public readonly record struct SqlToken(SqlTokenKind Kind, string Text, int Offset, bool NewLineBefore);

/// <summary>
/// Splits SQL text into tokens. String literals, quoted identifiers and comments are
/// kept as one token, so the text can be put together again without losing anything.
/// </summary>
public static class SqlTokenizer
{
    private static readonly HashSet<string> OperatorCharacters = new(StringComparer.Ordinal)
    {
        "=", "<", ">", "+", "-", "*", "/", "%", "<>", "<=", ">=", "!=", "||", "&&", "^", "&", "|", "~", "!"
    };

    public static List<SqlToken> Tokenize(string sql)
    {
        List<SqlToken> tokens = new();
        int i = 0;
        bool pendingNewLine = false;

        while (i < sql.Length)
        {
            char c = sql[i];

            if (char.IsWhiteSpace(c))
            {
                if (c == '\n')
                {
                    pendingNewLine = true;
                }

                i++;
                continue;
            }

            if (c == '-' && i + 1 < sql.Length && sql[i + 1] == '-')
            {
                int start = i;
                while (i < sql.Length && sql[i] != '\n')
                {
                    i++;
                }

                tokens.Add(new SqlToken(SqlTokenKind.LineComment, sql[start..i], start, pendingNewLine));
                pendingNewLine = false;
                continue;
            }

            if (c == '#')
            {
                int start = i;
                while (i < sql.Length && sql[i] != '\n')
                {
                    i++;
                }

                tokens.Add(new SqlToken(SqlTokenKind.LineComment, sql[start..i], start, pendingNewLine));
                pendingNewLine = false;
                continue;
            }

            if (c == '/' && i + 1 < sql.Length && sql[i + 1] == '*')
            {
                int start = i;
                i += 2;

                while (i < sql.Length && !(sql[i] == '*' && i + 1 < sql.Length && sql[i + 1] == '/'))
                {
                    if (sql[i] == '\n')
                    {
                        pendingNewLine = true;
                    }

                    i++;
                }

                i = Math.Min(sql.Length, i + 2);
                tokens.Add(new SqlToken(SqlTokenKind.BlockComment, sql[start..i], start, pendingNewLine));
                pendingNewLine = false;
                continue;
            }

            if (c is '\'' or '"')
            {
                int start = i;
                char quote = c;
                i++;

                while (i < sql.Length)
                {
                    if (sql[i] == '\\' && i + 1 < sql.Length)
                    {
                        i += 2;
                        continue;
                    }

                    if (sql[i] == quote)
                    {
                        if (i + 1 < sql.Length && sql[i + 1] == quote)
                        {
                            i += 2;
                            continue;
                        }

                        i++;
                        break;
                    }

                    i++;
                }

                tokens.Add(new SqlToken(SqlTokenKind.String, sql[start..i], start, pendingNewLine));
                pendingNewLine = false;
                continue;
            }

            if (c == '`')
            {
                int start = i;
                i++;

                while (i < sql.Length)
                {
                    if (sql[i] == '`')
                    {
                        if (i + 1 < sql.Length && sql[i + 1] == '`')
                        {
                            i += 2;
                            continue;
                        }

                        i++;
                        break;
                    }

                    i++;
                }

                tokens.Add(new SqlToken(SqlTokenKind.Word, sql[start..i], start, pendingNewLine));
                pendingNewLine = false;
                continue;
            }

            if (char.IsDigit(c) || (c == '.' && i + 1 < sql.Length && char.IsDigit(sql[i + 1])))
            {
                int start = i;
                while (i < sql.Length && (char.IsLetterOrDigit(sql[i]) || sql[i] == '.'))
                {
                    i++;
                }

                tokens.Add(new SqlToken(SqlTokenKind.Number, sql[start..i], start, pendingNewLine));
                pendingNewLine = false;
                continue;
            }

            if (char.IsLetter(c) || c == '_' || c == '$' || c == '@')
            {
                int start = i;
                while (i < sql.Length && (char.IsLetterOrDigit(sql[i]) || sql[i] == '_' || sql[i] == '$' || sql[i] == '@'))
                {
                    i++;
                }

                tokens.Add(new SqlToken(SqlTokenKind.Word, sql[start..i], start, pendingNewLine));
                pendingNewLine = false;
                continue;
            }

            if (OperatorCharacters.Contains(c.ToString()))
            {
                int start = i;
                i++;

                while (i < sql.Length && OperatorCharacters.Contains(sql[i].ToString()) && sql[i] != '!' && sql[i] != '~')
                {
                    i++;
                }

                tokens.Add(new SqlToken(SqlTokenKind.Punctuation, sql[start..i], start, pendingNewLine));
                pendingNewLine = false;
                continue;
            }

            tokens.Add(new SqlToken(SqlTokenKind.Punctuation, c.ToString(), i, pendingNewLine));
            pendingNewLine = false;
            i++;
        }

        return tokens;
    }
}
