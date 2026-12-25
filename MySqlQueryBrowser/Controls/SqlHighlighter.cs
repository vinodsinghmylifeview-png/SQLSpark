using System.Text.RegularExpressions;
using FastColoredTextBoxNS;

namespace MySqlQueryBrowser.Controls;

/// <summary>
/// Extends the FastColoredTextBox SQL highlighter for MySQL:
/// <list type="bullet">
///   <item>the built-in keyword list is T-SQL oriented and misses most MySQL keywords,
///   so they are merged into it;</item>
///   <item>the built-in string pattern cannot match short literals and treats doubled
///   quotes incorrectly, so it is replaced by a correct one;</item>
///   <item>the keyword rule runs after the string rule and the keyword layer wins over
///   the string layer, which highlighted keywords inside string literals. The literals
///   are therefore repainted once the other rules have run.</item>
/// </list>
/// </summary>
public sealed class SqlHighlighter : SyntaxHighlighter
{
    /// <summary>MySQL keywords that the built-in list does not contain.</summary>
    public const string MySqlKeywords =
        "ANALYZE|ASENSITIVE|AUTO_INCREMENT|BIGINT|BINARY|BIT|BLOB|BOOL|BOOLEAN|" +
        "CALL|CHARSET|CHARACTER|COLLATION|CONNECTION|CONVERT|CURRENT_USER|" +
        "DEFINER|DELAYED|DELIMITER|DESCRIBE|DIV|DOES|DUPLICATE|" +
        "ELSEIF|ENCLOSED|ENGINE|ENUM|ESCAPED|EVENT|EXPLAIN|" +
        "FIELDS|FIXED|FLOAT|FULLTEXT|GENERATED|GROUPING|" +
        "HASH|IDENTIFIED|IGNORE|INFILE|INVISIBLE|JSON|" +
        "KEYS|LONGBLOB|LONGTEXT|LOCK|MEDIUMBLOB|MEDIUMINT|MEDIUMTEXT|" +
        "MODIFY|NONE|NOWAIT|OFFSETS|OPTIMIZE|" +
        "PRECISION|QUICK|READS|REGEXP|RENAME|REPLACE|RESTART|" +
        "SHOW|SIGNED|SMALLINT|SPATIAL|SPECIFIC|SQL_BIG_RESULT|SQL_CALC_FOUND_ROWS|" +
        "SQL_SMALL_RESULT|SSL|STARTING|STRAIGHT_JOIN|" +
        "TABLES|TEMPORARY|TINYBLOB|TINYINT|TINYTEXT|TRIGGERS|TRUNCATE|" +
        "UNION|UNLOCK|UNSIGNED|USAGE|VALUES|VARBINARY|VARCHAR|VIEW|VISIBLE|" +
        "WHILE|WORK|WITH|WRITETEXT|XML|YEAR|ZEROFILL|CREATE DEFINER";

    /// <summary>
    /// A correct string pattern. The built-in one cannot match literals of fewer than
    /// three characters and does not understand doubled or escaped quotes.
    /// </summary>
    private static readonly Regex LiteralPattern = new(
        @"(?:'(?:[^'\\]|\\.|'')*'|""(?:[^""\\]|\\.|"""")*"")",
        RegexOptions.Compiled);

    public SqlHighlighter(FastColoredTextBox textBox) : base(textBox)
    {
        InitSQLRegex();

        SQLKeywordsRegex = new Regex(
            BuildKeywordPattern(SQLKeywordsRegex.ToString(), MySqlKeywords),
            SQLKeywordsRegex.Options);

        SQLStringRegex = LiteralPattern;
    }
    /// <summary>The effective keyword pattern, including the MySQL keywords.</summary>
    public Regex KeywordPattern => SQLKeywordsRegex;

    /// <summary>The effective string literal pattern.</summary>
    public Regex StringPattern => SQLStringRegex;

    /// <summary>
    /// Inserts extra keywords into the existing group of a "\b(A|B)\b" pattern so the
    /// word boundaries keep working.
    /// </summary>
    public static string BuildKeywordPattern(string basePattern, string extraKeywords)
    {
        if (string.IsNullOrEmpty(basePattern) || string.IsNullOrEmpty(extraKeywords))
        {
            return basePattern;
        }

        int groupEnd = basePattern.LastIndexOf(')');

        if (groupEnd < 0)
        {
            return basePattern;
        }

        return string.Concat(basePattern.AsSpan(0, groupEnd), "|", extraKeywords, basePattern.AsSpan(groupEnd));
    }

    /// <summary>
    /// Returns the character ranges of the string literals inside <paramref name="text"/>.
    /// </summary>
    public static IReadOnlyList<(int Start, int Length)> FindStringLiterals(string text)
    {
        var result = new List<(int Start, int Length)>();

        if (string.IsNullOrEmpty(text))
        {
            return result;
        }

        foreach (Match match in LiteralPattern.Matches(text))
        {
            result.Add((match.Index, match.Length));
        }

        return result;
    }

    public override void SQLSyntaxHighlight(FastColoredTextBoxNS.Range range)
    {
        base.SQLSyntaxHighlight(range);

        ApplyMySqlFoldingMarkers(range);

        string text = range.Text;

        if (text.Length == 0)
        {
            return;
        }

        IReadOnlyList<(int Start, int Length)> literals = FindStringLiterals(text);

        if (literals.Count == 0)
        {
            return;
        }

        // The keyword rule runs after the string rule and its layer wins over the string
        // layer, so a keyword inside a literal would overwrite the string style. Every
        // rule except the string rule is therefore cleared again for the literals, which
        // keeps them looking like strings.
        Style[] rules =
        {
            KeywordStyle!,
            StatementsStyle!,
            FunctionsStyle!,
            NumberStyle!,
            TypesStyle!,
            VariableStyle!
        };

        Style[] rulesWithoutComment = Concat(rules, CommentStyle);
        Style[] rulesWithoutString = Concat(rules, StringStyle);

        // The comment rules cannot know about literals, so a "--" inside a literal would
        // turn the rest of the line into a comment. The comments are therefore found
        // again on a text where the literals are masked out.
        string masked = MaskLiterals(text, literals);
        IReadOnlyList<(int Start, int Length)> comments = FindComments(masked).ToList();

        if (CommentStyle is not null)
        {
            range.ClearStyle(new[] { CommentStyle });

            foreach ((int start, int length) in comments)
            {
                FastColoredTextBoxNS.Range comment = SubRange(range, start, length);

                if (!comment.IsEmpty)
                {
                    comment.SetStyle(CommentStyle);
                }
            }
        }

        foreach ((int start, int length) in literals)
        {
            FastColoredTextBoxNS.Range sub = SubRange(range, start, length);

            if (sub.IsEmpty)
            {
                continue;
            }

            if (IsInsideComment(comments, start, length))
            {
                // A literal inside a comment stays part of that comment.
                sub.ClearStyle(rulesWithoutString);

                if (CommentStyle is not null)
                {
                    sub.SetStyle(CommentStyle);
                }
            }
            else
            {
                sub.ClearStyle(rulesWithoutComment);
                sub.SetStyle(StringStyle!, SQLStringRegex);
            }
        }
    }

    private static readonly Regex StripLineCommentRegex = new(@"(--|#)[^\r\n]*", RegexOptions.Compiled);
    private static readonly Regex StripBlockCommentRegex = new(@"/\*.*?\*/", RegexOptions.Compiled);
    private static readonly Regex BeginRegex = new(@"^\s*BEGIN\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex IfStartRegex = new(@"^\s*IF\b(?!\s+EXISTS\b)(?!\s+NOT\s+EXISTS\b)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex IfParenRegex = new(@"^\s*IF\s*\(", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex ThenKeywordRegex = new(@"\bTHEN\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static bool IsIfStatementLine(string cleaned) =>
        IfStartRegex.IsMatch(cleaned) &&
        (!IfParenRegex.IsMatch(cleaned) || ThenKeywordRegex.IsMatch(cleaned));
    private static readonly Regex WhileStartRegex = new(@"^\s*WHILE\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex LoopStartRegex = new(@"^\s*LOOP\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex RepeatStartRegex = new(@"^\s*REPEAT\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex EndIfRegex = new(@"\bEND\s+IF\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex EndWhileRegex = new(@"\bEND\s+WHILE\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex EndLoopRegex = new(@"\bEND\s+LOOP\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex EndRepeatRegex = new(@"\bEND\s+REPEAT\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex EndCaseRegex = new(@"\bEND\s+CASE\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex EndBlockRegex = new(@"^\s*END\b(?!\s+(?:IF|WHILE|LOOP|REPEAT|CASE)\b)", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>
    /// Determines MySQL block folding markers for a single line while ignoring
    /// string literals and comments, and keeping <c>BEGIN/END</c> separate from
    /// <c>IF/END IF</c>, <c>WHILE/END WHILE</c>, <c>LOOP/END LOOP</c>, and <c>REPEAT/END REPEAT</c>.
    /// </summary>
    public static (string? StartMarker, string? EndMarker) DetectLineFolding(string line)
    {
        if (string.IsNullOrWhiteSpace(line))
        {
            return (null, null);
        }

        string cleaned = LiteralPattern.Replace(line, " ");
        cleaned = StripBlockCommentRegex.Replace(cleaned, " ");
        cleaned = StripLineCommentRegex.Replace(cleaned, string.Empty);

        if (string.IsNullOrWhiteSpace(cleaned))
        {
            return (null, null);
        }

        string? start = null;
        string? end = null;

        if (EndIfRegex.IsMatch(cleaned)) end = "SQL_IF";
        else if (EndWhileRegex.IsMatch(cleaned)) end = "SQL_WHILE";
        else if (EndLoopRegex.IsMatch(cleaned)) end = "SQL_LOOP";
        else if (EndRepeatRegex.IsMatch(cleaned)) end = "SQL_REPEAT";
        else if (EndCaseRegex.IsMatch(cleaned)) end = "SQL_CASE";
        else if (EndBlockRegex.IsMatch(cleaned)) end = "SQL_BEGIN";

        if (BeginRegex.IsMatch(cleaned)) start = "SQL_BEGIN";
        else if (IsIfStatementLine(cleaned)) start = "SQL_IF";
        else if (WhileStartRegex.IsMatch(cleaned)) start = "SQL_WHILE";
        else if (LoopStartRegex.IsMatch(cleaned)) start = "SQL_LOOP";
        else if (RepeatStartRegex.IsMatch(cleaned)) start = "SQL_REPEAT";

        // A single-line block (e.g. "IF x = 1 THEN SET y = 2; END IF;") should not fold.
        if (start is not null && start == end)
        {
            return (null, null);
        }

        return (start, end);
    }

    private static readonly Regex BlockTokenRegex = new(
        @"\b(BEGIN|CASE|END\s+IF|END\s+WHILE|END\s+LOOP|END\s+REPEAT|END\s+CASE|END)\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>
    /// Computes MySQL block folding markers across the full document so a standalone
    /// <c>END</c> that closes a <c>CASE</c> expression does not prematurely close a
    /// surrounding <c>BEGIN ... END</c> procedure or function block.
    /// </summary>
    public static (string? StartMarker, string? EndMarker)[] DetectDocumentFolding(IList<string> lines)
    {
        var result = new (string? StartMarker, string? EndMarker)[lines.Count];
        Stack<string> beginCaseStack = new();
        int ifDepth = 0;
        int whileDepth = 0;
        int loopDepth = 0;
        int repeatDepth = 0;
        bool inBlockComment = false;
        char activeQuote = '\0';

        for (int i = 0; i < lines.Count; i++)
        {
            string line = lines[i];
            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }

            string cleaned = StripCommentsStringsAndBackticks(line, ref inBlockComment, ref activeQuote);

            if (string.IsNullOrWhiteSpace(cleaned))
            {
                continue;
            }

            string? start = null;
            string? end = null;

            foreach (Match match in BlockTokenRegex.Matches(cleaned))
            {
                string token = match.Value.ToUpperInvariant();
                if (token == "BEGIN")
                {
                    beginCaseStack.Push("SQL_BEGIN");
                    start ??= "SQL_BEGIN";
                }
                else if (token == "CASE")
                {
                    beginCaseStack.Push("SQL_CASE");
                    start ??= "SQL_CASE";
                }
                else if (token.StartsWith("END ", StringComparison.Ordinal))
                {
                    if (token.EndsWith("CASE", StringComparison.Ordinal))
                    {
                        if (beginCaseStack.Count > 0 && beginCaseStack.Peek() == "SQL_CASE")
                        {
                            beginCaseStack.Pop();
                        }
                        end = "SQL_CASE";
                    }
                    else if (token.EndsWith("IF", StringComparison.Ordinal))
                    {
                        if (ifDepth > 0)
                        {
                            ifDepth--;
                            end = "SQL_IF";
                        }
                    }
                    else if (token.EndsWith("WHILE", StringComparison.Ordinal))
                    {
                        if (whileDepth > 0)
                        {
                            whileDepth--;
                            end = "SQL_WHILE";
                        }
                    }
                    else if (token.EndsWith("LOOP", StringComparison.Ordinal))
                    {
                        if (loopDepth > 0)
                        {
                            loopDepth--;
                            end = "SQL_LOOP";
                        }
                    }
                    else if (token.EndsWith("REPEAT", StringComparison.Ordinal))
                    {
                        if (repeatDepth > 0)
                        {
                            repeatDepth--;
                            end = "SQL_REPEAT";
                        }
                    }
                }
                else if (token == "END")
                {
                    string owner = beginCaseStack.Count > 0 ? beginCaseStack.Pop() : "SQL_BEGIN";
                    if (start == owner)
                    {
                        // Single-line BEGIN..END or CASE..END should not produce a fold marker.
                        start = null;
                    }
                    else
                    {
                        end = owner;
                    }
                }
            }

            if (start is null)
            {
                if (IsIfStatementLine(cleaned))
                {
                    if (end == "SQL_IF")
                    {
                        // Single-line IF ... END IF; — undo the end marker too.
                        end = null;
                    }
                    else
                    {
                        ifDepth++;
                        start = "SQL_IF";
                    }
                }
                else if (WhileStartRegex.IsMatch(cleaned))
                {
                    if (end == "SQL_WHILE")
                    {
                        end = null;
                    }
                    else
                    {
                        whileDepth++;
                        start = "SQL_WHILE";
                    }
                }
                else if (LoopStartRegex.IsMatch(cleaned))
                {
                    if (end == "SQL_LOOP")
                    {
                        end = null;
                    }
                    else
                    {
                        loopDepth++;
                        start = "SQL_LOOP";
                    }
                }
                else if (RepeatStartRegex.IsMatch(cleaned))
                {
                    if (end == "SQL_REPEAT")
                    {
                        end = null;
                    }
                    else
                    {
                        repeatDepth++;
                        start = "SQL_REPEAT";
                    }
                }
            }

            if (start is not null && start == end)
            {
                result[i] = (null, null);
            }
            else
            {
                result[i] = (start, end);
            }
        }

        return result;
    }

    private static string StripCommentsStringsAndBackticks(
        string line,
        ref bool inBlockComment,
        ref char activeQuote)
    {
        char[] buffer = line.ToCharArray();
        int i = 0;

        while (i < buffer.Length)
        {
            char c = buffer[i];

            if (inBlockComment)
            {
                if (c == '*' && i + 1 < buffer.Length && buffer[i + 1] == '/')
                {
                    buffer[i] = ' ';
                    buffer[i + 1] = ' ';
                    inBlockComment = false;
                    i += 2;
                    continue;
                }

                buffer[i] = ' ';
                i++;
                continue;
            }

            if (activeQuote != '\0')
            {
                if (activeQuote != '`' && c == '\\' && i + 1 < buffer.Length)
                {
                    buffer[i] = ' ';
                    buffer[i + 1] = ' ';
                    i += 2;
                    continue;
                }

                if (c == activeQuote)
                {
                    if (i + 1 < buffer.Length && buffer[i + 1] == activeQuote)
                    {
                        buffer[i] = ' ';
                        buffer[i + 1] = ' ';
                        i += 2;
                        continue;
                    }

                    buffer[i] = ' ';
                    activeQuote = '\0';
                    i++;
                    continue;
                }

                buffer[i] = ' ';
                i++;
                continue;
            }

            if (c == '/' && i + 1 < buffer.Length && buffer[i + 1] == '*')
            {
                buffer[i] = ' ';
                buffer[i + 1] = ' ';
                inBlockComment = true;
                i += 2;
                continue;
            }

            if (c == '#')
            {
                for (int j = i; j < buffer.Length; j++)
                {
                    buffer[j] = ' ';
                }
                break;
            }

            if (c == '-' && i + 1 < buffer.Length && buffer[i + 1] == '-')
            {
                for (int j = i; j < buffer.Length; j++)
                {
                    buffer[j] = ' ';
                }
                break;
            }

            if (c is '\'' or '"' or '`')
            {
                buffer[i] = ' ';
                activeQuote = c;
                i++;
                continue;
            }

            i++;
        }

        return new string(buffer);
    }

    /// <summary>
    /// Finds the innermost folding block (<paramref name="startLine"/>.. <paramref name="endLine"/>)
    /// that contains <paramref name="caretLine"/>, with no line-count limit.
    /// </summary>
    public static (int StartLine, int EndLine)? FindEnclosingFoldBlock(
        IList<string> lines,
        int caretLine)
    {
        if (lines.Count == 0 || caretLine < 0 || caretLine >= lines.Count)
        {
            return null;
        }

        (string? StartMarker, string? EndMarker)[] markers = DetectDocumentFolding(lines);
        Stack<(string Marker, int Line)> stack = new();
        (int StartLine, int EndLine)? best = null;

        for (int i = 0; i < markers.Length; i++)
        {
            string? start = markers[i].StartMarker;
            string? end = markers[i].EndMarker;

            if (end is not null && stack.Count > 0)
            {
                // Pop matching start marker (or top if mismatched).
                int openLine = stack.Pop().Line;
                if (openLine <= caretLine && i >= caretLine)
                {
                    if (best is null || (i - openLine) < (best.Value.EndLine - best.Value.StartLine))
                    {
                        best = (openLine, i);
                    }
                }
            }

            if (start is not null)
            {
                stack.Push((start, i));
            }
        }

        return best;
    }

    private void ApplyMySqlFoldingMarkers(FastColoredTextBoxNS.Range range)
    {
        if (currentTb.LinesCount == 0)
        {
            return;
        }

        (string? StartMarker, string? EndMarker)[] markers = DetectDocumentFolding(currentTb.Lines);

        for (int i = 0; i < currentTb.LinesCount && i < markers.Length; i++)
        {
            currentTb[i].FoldingStartMarker = markers[i].StartMarker;
            currentTb[i].FoldingEndMarker = markers[i].EndMarker;
        }
    }

    private static Style[] Concat(Style[] styles, Style? extra)
    {
        var result = new Style[styles.Length + 1];
        Array.Copy(styles, result, styles.Length);
        result[^1] = extra!;
        return result;
    }

    /// <summary>
    /// Replaces the characters of every literal with a placeholder so that the comment
    /// rules do not react to a "--" or a quote inside a literal. The length of the text
    /// is preserved, so the offsets stay valid.
    /// </summary>
    private static string MaskLiterals(string text, IReadOnlyList<(int Start, int Length)> literals)
    {
        if (literals.Count == 0)
        {
            return text;
        }

        char[] buffer = text.ToCharArray();

        foreach ((int start, int length) in literals)
        {
            for (int i = start; i < start + length && i < buffer.Length; i++)
            {
                buffer[i] = 'x';
            }
        }

        return new string(buffer);
    }

    private IEnumerable<(int Start, int Length)> FindComments(string text)
    {
        foreach (Regex? regex in new[] { SQLCommentRegex1, SQLCommentRegex2, SQLCommentRegex3, SQLCommentRegex4 })
        {
            if (regex is null)
            {
                continue;
            }

            foreach (Match match in regex.Matches(text))
            {
                if (match.Length > 0)
                {
                    yield return (match.Index, match.Length);
                }
            }
        }
    }

    private static bool IsInsideComment(IReadOnlyList<(int Start, int Length)> comments, int start, int length)
    {
        int end = start + Math.Max(length, 1) - 1;

        foreach ((int commentStart, int commentLength) in comments)
        {
            if (commentStart <= start && commentStart + commentLength - 1 >= end)
            {
                return true;
            }
        }

        return false;
    }

    private FastColoredTextBoxNS.Range SubRange(FastColoredTextBoxNS.Range parent, int offset, int length)
    {
        if (length <= 0)
        {
            return new FastColoredTextBoxNS.Range(currentTb, parent.Start, parent.Start);
        }

        int start = currentTb.PlaceToPosition(parent.Start) + offset;
        int end = start + length - 1;

        Place from = currentTb.PositionToPlace(start);
        Place to = currentTb.PositionToPlace(end);

        return new FastColoredTextBoxNS.Range(currentTb, from, to);
    }
}
