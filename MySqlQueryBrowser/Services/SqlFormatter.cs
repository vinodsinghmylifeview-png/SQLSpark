using System.Text;

namespace MySqlQueryBrowser.Services;

/// <summary>
/// A keyword aware SQL pretty printer. String literals and comments are preserved
/// verbatim; only layout and keyword casing are normalised.
/// </summary>
public static class SqlFormatter
{
    /// <summary>
    /// A parenthesis group. Only sub-queries are laid out over several lines - a
    /// function call or a type such as DECIMAL(16, 2) is always kept intact.
    /// </summary>
    private sealed class Frame
    {
        public bool Multiline;

        public bool IsList;
    }

    private static readonly HashSet<string> MajorKeywords = new(StringComparer.OrdinalIgnoreCase)
    {
        "SELECT", "FROM", "WHERE", "GROUP", "HAVING", "ORDER", "LIMIT", "OFFSET",
        "UNION", "EXCEPT", "INTERSECT", "JOIN", "INNER", "LEFT", "RIGHT", "CROSS",
        "FULL", "NATURAL", "STRAIGHT_JOIN", "SET", "INSERT", "UPDATE", "DELETE",
        "REPLACE", "CREATE", "ALTER", "DROP", "TRUNCATE", "RENAME", "GRANT", "REVOKE",
        "COMMIT", "ROLLBACK", "START", "BEGIN", "CALL", "DO", "WITH", "SHOW", "USE",
        "EXPLAIN", "DESCRIBE", "ANALYZE", "LOCK", "UNLOCK", "PREPARE", "EXECUTE",
        "DEALLOCATE", "OPTIMIZE", "REPAIR", "CHECK", "FLUSH", "KILL", "RESET",
        "HANDLER", "LOAD", "INSTALL", "UNINSTALL", "CASE", "WHEN", "DECLARE",
        "OPEN", "CLOSE", "FETCH", "RETURN", "WHILE", "LOOP", "LEAVE", "ITERATE",
        "REPEAT", "UNTIL", "SIGNAL", "RESIGNAL", "IF", "ELSEIF"
    };

    /// <summary>Words that must never start a new line.</summary>
    private static readonly HashSet<string> NeverBreakBefore = new(StringComparer.OrdinalIgnoreCase)
    {
        "INTO", "THEN", "WHEN", "ON", "USING", "AND", "OR", "NOT", "IS",
        "LIKE", "BETWEEN", "AS", "BY", "DISTINCT", "ALL", "ANY", "SOME", "EXISTS",
        "IF", "WHILE", "LOOP", "UNTIL", "DO", "REPEAT", "LEAVE", "ITERATE"
    };

    /// <summary>Words after which the statement body starts on a new line.</summary>
    private static readonly HashSet<string> BodyAfter = new(StringComparer.OrdinalIgnoreCase)
    {
        "THEN"
    };

    /// <summary>Words that open a block and increase the indentation.</summary>
    private static readonly HashSet<string> BlockStart = new(StringComparer.OrdinalIgnoreCase)
    {
        "BEGIN", "DO", "LOOP", "WHILE", "REPEAT"
    };

    /// <summary>
    /// Single-word keywords are uppercased; identifiers keep their original casing.
    /// </summary>
    private static readonly HashSet<string> Keywords = new(StringComparer.OrdinalIgnoreCase)
    {
        "ADD", "ALL", "ALTER", "AND", "AS", "ASC", "ASENSITIVE", "BEFORE", "BETWEEN", "BIGINT",
        "BINARY", "BLOB", "BOTH", "BY", "CALL", "CASCADE", "CASE", "CHANGE", "CHAR", "CHARACTER",
        "CHECK", "COLLATE", "COLUMN", "CONDITION", "CONSTRAINT", "CONTINUE", "CONVERT", "CREATE",
        "CROSS", "CURRENT_DATE", "CURRENT_TIME", "CURRENT_TIMESTAMP", "CURRENT_USER", "CURSOR",
        "DATABASE", "DATABASES", "DAY_HOUR", "DAY_MICROSECOND", "DAY_MINUTE", "DAY_SECOND", "DEC",
        "DECIMAL", "DECLARE", "DEFAULT", "DELAYED", "DELETE", "DESC", "DESCRIBE", "DETERMINISTIC",
        "DISTINCT", "DISTINCTROW", "DIV", "DO", "DOUBLE", "DROP", "DUAL", "EACH", "ELSE", "ELSEIF",
        "ENCLOSED", "ESCAPED", "EXISTS", "EXIT", "EXPLAIN", "FALSE", "FETCH", "FLOAT", "FOR",
        "FORCE", "FOREIGN", "FROM", "FULLTEXT", "FUNCTION", "GENERATED", "GRANT", "GROUP", "HAVING",
        "HIGH_PRIORITY", "HOUR_MICROSECOND", "HOUR_MINUTE", "HOUR_SECOND", "IF", "IGNORE", "IN",
        "INDEX", "INFILE", "INNER", "INOUT", "INSENSITIVE", "INSERT", "INT", "INTEGER", "INTERVAL",
        "INTO", "IS", "ITERATE", "JOIN", "KEY", "KEYS", "KILL", "LEADING", "LEAVE", "LEFT", "LIKE",
        "LIMIT", "LINEAR", "LINES", "LOAD", "LOCALTIME", "LOCALTIMESTAMP", "LOCK", "LONG", "LONGBLOB",
        "LONGTEXT", "LOOP", "LOW_PRIORITY", "MATCH", "MEDIUMBLOB", "MEDIUMINT", "MEDIUMTEXT",
        "MIDDLEINT", "MINUTE_MICROSECOND", "MINUTE_SECOND", "MOD", "MODIFIES", "NATURAL", "NOT",
        "NO_WRITE_TO_BINLOG", "NULL", "NUMERIC", "ON", "OPTIMIZE", "OPTION", "OR", "ORDER", "OUT",
        "OUTER", "OUTFILE", "PRECISION", "PRIMARY", "PROCEDURE", "PURGE", "RANGE", "READ", "READS",
        "READ_WRITE", "REAL", "RECURSIVE", "REFERENCES", "REGEXP", "RELEASE", "RENAME", "REPEAT",
        "REPLACE", "REQUIRE", "RESTRICT", "RETURN", "REVOKE", "RIGHT", "RLIKE", "SCHEMA", "SCHEMAS",
        "SECOND_MICROSECOND", "SELECT", "SENSITIVE", "SEPARATOR", "SET", "SHOW", "SMALLINT", "SPATIAL",
        "SPECIFIC", "SQL", "SQLEXCEPTION", "SQLSTATE", "SQLWARNING", "SQL_BIG_RESULT", "SQL_CALC_FOUND_ROWS",
        "SQL_SMALL_RESULT", "SSL", "STARTING", "STRAIGHT_JOIN", "TABLE", "TERMINATED", "THEN", "TINYBLOB",
        "TINYINT", "TINYTEXT", "TO", "TRAILING", "TRIGGER", "TRUE", "UNDO", "UNION", "UNIQUE",
        "UNLOCK", "UNSIGNED", "UPDATE", "USAGE", "USE", "USING", "UTC_DATE", "UTC_TIME",
        "UTC_TIMESTAMP", "VALUES", "VARBINARY", "VARCHAR", "VARCHARACTER", "VARYING", "WHEN", "WHERE",
        "WHILE", "WITH", "WRITE", "XOR", "YEAR_MONTH", "ZEROFILL", "BEGIN", "END", "REPEAT", "UNTIL",
        "DECLARE", "OPEN", "CLOSE", "RETURN", "LEAVE", "ITERATE", "SIGNAL", "RESIGNAL", "GET", "DIAGNOSTICS"
    };

    /// <summary>
    /// Data types are written without a space before their parameter list, so
    /// DECIMAL(16, 2) is not turned into DECIMAL (16, 2).
    /// </summary>
    private static readonly HashSet<string> TypeKeywords = new(StringComparer.OrdinalIgnoreCase)
    {
        "DECIMAL", "NUMERIC", "DEC", "FIXED", "FLOAT", "DOUBLE", "REAL", "INT", "INTEGER",
        "TINYINT", "SMALLINT", "MEDIUMINT", "BIGINT", "BOOL", "BOOLEAN", "SERIAL", "CHAR",
        "VARCHAR", "NCHAR", "NVARCHAR", "BINARY", "VARBINARY", "TINYBLOB", "BLOB",
        "MEDIUMBLOB", "LONGBLOB", "TINYTEXT", "TEXT", "MEDIUMTEXT", "LONGTEXT", "ENUM",
        "SET", "DATE", "DATETIME", "TIMESTAMP", "TIME", "YEAR", "BIT", "JSON", "GEOMETRY"
    };



    public static string Format(string sql)
    {
        if (string.IsNullOrWhiteSpace(sql))
        {
            return sql;
        }

        List<SqlToken> tokens = SqlTokenizer.Tokenize(sql);

        if (tokens.Count == 0)
        {
            return sql.Trim();
        }

        StringBuilder output = new();
        Stack<Frame> frames = new();
        frames.Push(new Frame());

        int indent = 0;
        int caseDepth = 0;
        string activeDelimiter = ";";
        bool lineHasContent = false;
        bool pendingIndent = false;
        int? pendingIndentOverride = null;
        string previousWord = string.Empty;
        SqlTokenKind previousKind = SqlTokenKind.Punctuation;
        string previousText = string.Empty;

        // The body of an ELSEIF branch has the same indentation as the body of the IF
        // it belongs to. The ELSEIF therefore restores that level itself, so a THEN
        // that follows it must not indent a second time.
        bool bodyIndentApplied = false;

        // The indentation is written lazily, so a token that changes the indent
        // (such as END) is still placed at the correct column.
        void NewLine(int? overrideIndent = null)
        {
            output.Append("\r\n");
            pendingIndent = true;
            pendingIndentOverride = overrideIndent;
            lineHasContent = false;
        }

        void Write(string text, bool spaceBefore)
        {
            if (pendingIndent)
            {
                int level = pendingIndentOverride ?? indent;
                output.Append(' ', level * 4);
                pendingIndent = false;
                pendingIndentOverride = null;
            }
            else if (lineHasContent && spaceBefore)
            {
                output.Append(' ');
            }

            output.Append(text);
            lineHasContent = true;
        }

        for (int i = 0; i < tokens.Count; i++)
        {
            SqlToken token = tokens[i];

            switch (token.Kind)
            {
                case SqlTokenKind.LineComment:
                {
                    if (token.NewLineBefore && lineHasContent)
                    {
                        NewLine();
                    }

                    Write(token.Text, previousKind != SqlTokenKind.Punctuation || previousText != "(");

                    // A line comment always ends its line, otherwise the next keyword
                    // would be appended to the comment text.
                    NewLine();
                    break;
                }

                case SqlTokenKind.BlockComment:
                {
                    if (token.NewLineBefore && lineHasContent)
                    {
                        NewLine();
                    }

                    Write(token.Text, previousKind != SqlTokenKind.Punctuation || previousText != "(");
                    break;
                }

                case SqlTokenKind.String:
                {
                    bool space = previousKind != SqlTokenKind.Punctuation || previousText != "(";
                    Write(token.Text, space);
                    lineHasContent = true;
                    break;
                }

                case SqlTokenKind.Number:
                {
                    bool space = previousKind != SqlTokenKind.Punctuation || previousText != "(";
                    Write(token.Text, space);
                    lineHasContent = true;
                    break;
                }

                case SqlTokenKind.Word:
                {
                    string word = token.Text;

                    if (word.Equals("DELIMITER", StringComparison.OrdinalIgnoreCase) &&
                        frames.Count == 1)
                    {
                        StringBuilder argBuilder = new();
                        while (i + 1 < tokens.Count && !tokens[i + 1].NewLineBefore)
                        {
                            i++;
                            argBuilder.Append(tokens[i].Text);
                        }

                        string arg = argBuilder.ToString().Trim();
                        if (lineHasContent)
                        {
                            NewLine(0);
                        }

                        Write(arg.Length > 0 ? $"DELIMITER {arg}" : "DELIMITER", false);
                        if (arg.Length > 0)
                        {
                            activeDelimiter = arg;
                        }

                        NewLine(0);
                        previousWord = "DELIMITER";
                        previousKind = SqlTokenKind.Word;
                        previousText = arg;
                        continue;
                    }

                    if (activeDelimiter != ";" && word.Equals(activeDelimiter, StringComparison.Ordinal))
                    {
                        Write(activeDelimiter, false);
                        NewLine(0);
                        previousWord = string.Empty;
                        previousKind = SqlTokenKind.Punctuation;
                        previousText = activeDelimiter;
                        continue;
                    }

                    bool trailingDelimiter = false;
                    if (activeDelimiter != ";" &&
                        word.Length > activeDelimiter.Length &&
                        word.EndsWith(activeDelimiter, StringComparison.Ordinal))
                    {
                        word = word[..^activeDelimiter.Length];
                        trailingDelimiter = true;
                    }

                    bool isKeyword = Keywords.Contains(word);
                    string rendered = isKeyword ? word.ToUpperInvariant() : word;

                    bool isElse = word.Equals("ELSE", StringComparison.OrdinalIgnoreCase);
                    bool isElseIf = word.Equals("ELSEIF", StringComparison.OrdinalIgnoreCase);
                    bool isEnd = word.Equals("END", StringComparison.OrdinalIgnoreCase);
                    bool isThen = word.Equals("THEN", StringComparison.OrdinalIgnoreCase);

                    // A CASE expression uses ELSE/END for its own branches, which must not
                    // change the block indentation.
                    bool insideCase = caseDepth > 0;

                    bool breakBefore =
                        lineHasContent &&
                        MajorKeywords.Contains(word) &&
                        !NeverBreakBefore.Contains(word) &&
                        !previousWord.Equals("END", StringComparison.OrdinalIgnoreCase) &&
                        !previousWord.Equals("ELSE", StringComparison.OrdinalIgnoreCase);

                    // The indentation is adjusted before the keyword is written so that it
                    // lands on the correct line.
                    if (isEnd)
                    {
                        bodyIndentApplied = false;

                        if (insideCase)
                        {
                            caseDepth--;
                        }
                        else
                        {
                            indent = Math.Max(0, indent - 1);
                        }
                    }
                    else if ((isElse || isElseIf) && !insideCase)
                    {
                        // ELSE and ELSEIF belong to the level of the IF they close.
                        indent = Math.Max(0, indent - 1);
                    }
                    else if (word.Equals("IF", StringComparison.OrdinalIgnoreCase) && !IsFunctionCall(tokens, i))
                    {
                        // A statement IF starts a new block, so it may carry its own
                        // THEN. The IF() function does not.
                        bodyIndentApplied = false;
                    }

                    if (breakBefore)
                    {
                        NewLine();
                    }


                    bool space = previousKind != SqlTokenKind.Punctuation || previousText != "(";

                    // Keep `user`@`host` together.
                    if (previousKind == SqlTokenKind.Word &&
                        ((previousText.EndsWith('`') && word.StartsWith('@')) ||
                         (previousText.EndsWith('@') && word.StartsWith('`'))))
                    {
                        space = false;
                    }

                    Write(rendered, space);

                    if (word.Equals("CASE", StringComparison.OrdinalIgnoreCase))
                    {
                        caseDepth++;
                    }

                    if (!insideCase)
                    {
                        if (isElse)
                        {
                            // The body of the ELSE branch is indented one level.
                            indent++;
                            NewLine();
                        }
                        else if (isElseIf)
                        {
                            // The body of the ELSEIF branch has the same indentation as
                            // the body of the IF it belongs to. A THEN that follows it
                            // must therefore not indent a second time.
                            indent++;
                            bodyIndentApplied = true;

                            // An ELSEIF without a condition has no statement of its own
                            // on that line, so the body starts on the next one.
                            if (!HasCondition(tokens, i))
                            {
                                NewLine();
                            }
                        }
                        else if (isThen)
                        {
                            if (bodyIndentApplied)
                            {
                                bodyIndentApplied = false;
                            }
                            else
                            {
                                // The statement body starts on the next, indented, line.
                                indent++;
                            }

                            NewLine();
                        }
                        else if (BlockStart.Contains(word))
                        {
                            bodyIndentApplied = false;

                            // The statement body starts on the next, indented, line.
                            indent++;
                            NewLine();
                        }
                    }


                    if (trailingDelimiter)
                    {
                        Write(activeDelimiter, false);
                        NewLine(0);
                        previousWord = string.Empty;
                        previousKind = SqlTokenKind.Punctuation;
                        previousText = activeDelimiter;
                        continue;
                    }

                    previousWord = word;
                    break;
                }

                case SqlTokenKind.Punctuation:
                {
                    char c = token.Text[0];

                    switch (c)
                    {
                        case '(':
                        {
                            bool space;

                            if (previousKind == SqlTokenKind.Word)
                            {
                                // A keyword such as IN or VALUES is followed by a space,
                                // a function name and a data type are not.
                                space = Keywords.Contains(previousWord) && !TypeKeywords.Contains(previousWord);
                            }
                            else
                            {
                                space = previousKind != SqlTokenKind.Punctuation || previousText != "(";
                            }

                            Write("(", space);
                            lineHasContent = true;

                            var frame = new Frame
                            {
                                Multiline = IsSubQueryStart(tokens, i)
                            };

                            frames.Push(frame);

                            if (frame.Multiline)
                            {
                                indent++;
                                NewLine();
                                lineHasContent = false;
                            }

                            break;
                        }

                        case ')':
                        {
                            if (frames.Count > 1)
                            {
                                Frame frame = frames.Pop();

                                if (frame.Multiline)
                                {
                                    indent = Math.Max(0, indent - 1);
                                    NewLine();
                                    lineHasContent = false;
                                }
                            }

                            Write(")", false);
                            lineHasContent = true;
                            break;
                        }

                        case ',':
                        {
                            Write(",", false);

                            if (frames.Peek().IsList)
                            {
                                NewLine(indent + 1);
                            }

                            break;
                        }

                        case ';':
                        {
                            Write(";", false);
                            lineHasContent = true;
                            NewLine();
                            lineHasContent = false;
                            break;
                        }

                        case '.':
                        {
                            Write(".", false);
                            lineHasContent = true;
                            break;
                        }

                        default:
                        {
                            bool space = previousKind switch
                            {
                                SqlTokenKind.Punctuation => previousText != "(" && previousText != ".",
                                _ => true
                            };

                            Write(token.Text, space);
                            lineHasContent = true;
                            break;
                        }
                    }

                    break;
                }
            }

            previousKind = token.Kind;
            previousText = token.Text;

            if (token.Kind == SqlTokenKind.Word && MajorKeywords.Contains(token.Text) &&
                (token.Text.Equals("SELECT", StringComparison.OrdinalIgnoreCase) ||
                 token.Text.Equals("VALUES", StringComparison.OrdinalIgnoreCase)))
            {
                frames.Peek().IsList = true;
            }
        }

        string result = output.ToString();
        string[] lines = result.Replace("\r\n", "\n").Split('\n');
        List<string> cleaned = new(lines.Length);

        foreach (string line in lines)
        {
            string trimmed = line.TrimEnd();

            if (trimmed.Length > 0)
            {
                cleaned.Add(trimmed);
            }
        }

        while (cleaned.Count > 0 && cleaned[^1].Length == 0)
        {
            cleaned.RemoveAt(cleaned.Count - 1);
        }

        return string.Join("\r\n", cleaned);
    }

    private static bool IsSubQueryStart(List<SqlToken> tokens, int openIndex)
    {
        for (int i = openIndex + 1; i < tokens.Count; i++)
        {
            SqlToken token = tokens[i];

            if (token.Kind == SqlTokenKind.Word)
            {
                return token.Text.Equals("SELECT", StringComparison.OrdinalIgnoreCase);
            }

            if (token.Kind == SqlTokenKind.Punctuation && token.Text == "(")
            {
                return false;
            }
        }

        return false;
    }

    /// <summary>
    /// Tells whether the ELSEIF at the given position is followed by a condition. An
    /// ELSEIF without a condition ends the statement it belongs to.
    /// </summary>
    private static bool HasCondition(List<SqlToken> tokens, int index)
    {
        for (int i = index + 1; i < tokens.Count; i++)
        {
            SqlToken token = tokens[i];

            if (token.Kind == SqlTokenKind.Word && token.Text.Equals("THEN", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            if (token.Kind == SqlTokenKind.Punctuation && token.Text == ";")
            {
                return false;
            }
        }

        return false;
    }

    /// <summary>
    /// Tells a statement IF from the IF() function, which is followed by a bracket.
    /// </summary>
    private static bool IsFunctionCall(List<SqlToken> tokens, int index)
    {
        return index + 1 < tokens.Count
            && tokens[index + 1].Kind == SqlTokenKind.Punctuation
            && tokens[index + 1].Text == "(";
    }

    private static void Append(StringBuilder output, string text, bool lineHasContent, bool spaceBefore)
    {
        if (lineHasContent && spaceBefore)
        {
            output.Append(' ');
        }

        output.Append(text);
    }

    private static void NewLine(StringBuilder output, int indent)
    {
        output.Append("\r\n");
        output.Append(' ', indent * 4);
    }

}
