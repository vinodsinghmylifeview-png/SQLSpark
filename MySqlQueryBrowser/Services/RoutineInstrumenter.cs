using System.Text;

namespace MySqlQueryBrowser.Services;

/// <summary>A point of the routine body that is traced.</summary>
public sealed record RoutineTracePoint(int Id, int Line, string Kind, string Name);

    /// <summary>The instrumented copy of a routine, ready to be executed.</summary>
public sealed class InstrumentedRoutine
    {
        /// <summary>The body of the copy, a block of its own.</summary>
        public string Sql { get; init; } = string.Empty;

        /// <summary>The definitions of the parameters, as they are written in the DDL.</summary>
        public IReadOnlyList<string> ParameterDefinitions { get; init; } = Array.Empty<string>();

        /// <summary>The type that the routine returns, empty for a procedure.</summary>
        public string ReturnType { get; init; } = string.Empty;

        /// <summary>The traced points of the body, in the order of the source.</summary>
        public IReadOnlyList<RoutineTracePoint> Points { get; init; } = Array.Empty<RoutineTracePoint>();

        /// <summary>The local variables of the body.</summary>
        public IReadOnlyList<string> Variables { get; init; } = Array.Empty<string>();

        /// <summary>The parameters that are written back to the caller.</summary>
        public IReadOnlyList<string> OutputVariables { get; init; } = Array.Empty<string>();
    }

/// <summary>
/// Builds an instrumented copy of a stored procedure or function. The copy returns
/// the flow of the execution and the values of the variables while it runs, without
/// changing the routine that is stored on the server.
/// </summary>
public static class RoutineInstrumenter
{
    /// <summary>The marker in the first column of a trace row.</summary>
    public const string Marker = "__DBG_TRACE__";

    /// <summary>The label of the block of the body, used by the copy of a function.</summary>
    public const string BodyLabel = "__dbg_body";

    private static readonly HashSet<string> CharacteristicWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "DETERMINISTIC", "NOT", "NO", "CONTAINS", "READS", "MODIFIES", "SQL",
        "SECURITY", "DEFINER", "INVOKER", "LANGUAGE", "SQL_DATA", "NONE"
    };

    private static readonly HashSet<string> BlockEnders = new(StringComparer.OrdinalIgnoreCase)
    {
        "IF", "CASE", "LOOP", "WHILE", "REPEAT"
    };

    /// <summary>
    /// Instruments the routine. The parameter values are used as the initial values of
    /// the parameters, so the copy behaves like a call of the original routine.
    /// </summary>
    public static InstrumentedRoutine Instrument(
        string createSql,
        string routineName,
        bool isProcedure,
        IReadOnlyList<RoutineParameter> parameters,
        IReadOnlyDictionary<string, string?> parameterValues)
    {
        List<SqlToken> tokens = SqlTokenizer.Tokenize(createSql);

        if (!TryFindBody(tokens, createSql, out int bodyStart, out int bodyEnd, out bool isBlock, out int parameterStart, out int parameterEnd, out string returnType))
        {
            return new InstrumentedRoutine();
        }

        List<string> parameterDefinitions = ExtractParameterDefinitions(tokens, createSql, parameterStart, parameterEnd);

        string body = createSql[bodyStart..bodyEnd];
        List<SqlToken> bodyTokens = SqlTokenizer.Tokenize(body);

        var scanner = new BodyScanner(body, bodyTokens, bodyStart, createSql, isProcedure);
        scanner.Scan();

        var variables = new List<string>();
        variables.AddRange(scanner.DeclaredVariables);

        foreach (RoutineParameter parameter in parameters)
        {
            if (!variables.Contains(parameter.Name, StringComparer.OrdinalIgnoreCase))
            {
                variables.Add(parameter.Name);
            }
        }

        // The parameters of the copy are the parameters of the original routine, so the
        // values of the IN and INOUT parameters can be read at the end of the run.
        List<string> outputs = parameters
            .Where(p => !string.Equals(p.Mode, "IN", StringComparison.OrdinalIgnoreCase))
            .Select(p => p.Name)
            .ToList();

        var sql = new StringBuilder();
        sql.Append("BEGIN\r\n");

        if (!isProcedure)
        {
            // The copy of a function runs as a procedure, so the body sits in a labelled
            // block that the RETURN can leave.
            sql.Append(BodyLabel).Append(": BEGIN\r\n");
        }

        sql.Append(scanner.InstrumentedBody);

        foreach (string output in outputs)
        {
            sql.Append("\r\nSELECT '").Append(Marker).Append("', 0, 0, 'out', '")
                .Append(output).Append("', CAST(").Append(output).Append(" AS CHAR);");
        }

        if (!isProcedure)
        {
            sql.Append("\r\nEND ").Append(BodyLabel).Append(';');
        }

        sql.Append("\r\nEND;");

        return new InstrumentedRoutine
        {
            Sql = sql.ToString(),
            ParameterDefinitions = parameterDefinitions,
            ReturnType = returnType,
            Points = scanner.Points,
            Variables = variables,
            OutputVariables = outputs
        };
    }

    /// <summary>Turns a value of the parameter prompt into a SQL literal.</summary>
    public static string ToLiteral(string? value)
    {
        if (value is null)
        {
            return "NULL";
        }

        return "'" + value.Replace("'", "''", StringComparison.Ordinal) + "'";
    }

    /// <summary>
    /// Reads the definitions of the parameters from the DDL, so that the copy is
    /// declared with the same parameters as the original routine.
    /// </summary>
    private static List<string> ExtractParameterDefinitions(
        List<SqlToken> tokens,
        string createSql,
        int parameterStart,
        int parameterEnd)
    {
        List<string> definitions = new();

        if (parameterStart < 0 || parameterEnd <= parameterStart)
        {
            return definitions;
        }

        int depth = 0;
        int start = parameterStart;

        for (int i = parameterStart; i <= parameterEnd; i++)
        {
            bool isEnd = i == parameterEnd;

            if (!isEnd && tokens[i].Kind == SqlTokenKind.Punctuation)
            {
                if (tokens[i].Text == "(")
                {
                    depth++;
                }
                else if (tokens[i].Text == ")")
                {
                    depth--;
                }
                else if (tokens[i].Text == "," && depth == 0)
                {
                    AddParameterDefinition(tokens, createSql, start, i, definitions);
                    start = i + 1;
                }
            }
        }

        AddParameterDefinition(tokens, createSql, start, parameterEnd, definitions);

        return definitions;
    }

    private static void AddParameterDefinition(
        List<SqlToken> tokens,
        string createSql,
        int start,
        int end,
        List<string> definitions)
    {
        if (start >= end)
        {
            return;
        }

        int from = tokens[start].Offset;
        int to = tokens[end - 1].Offset + tokens[end - 1].Text.Length;

        if (to <= from)
        {
            return;
        }

        definitions.Add(createSql[from..to].Trim());
    }

    /// <summary>
    /// Finds the body of the routine inside its DDL. The characteristics of the routine
    /// sit between the parameter list and the body and are skipped.
    /// </summary>
    private static bool TryFindBody(List<SqlToken> tokens, string createSql, out int bodyStart, out int bodyEnd, out bool isBlock, out int parameterStart, out int parameterEnd, out string returnType)
    {
        bodyStart = 0;
        bodyEnd = 0;
        isBlock = false;
        parameterStart = -1;
        parameterEnd = -1;
        returnType = string.Empty;

        int index = -1;

        for (int i = 0; i < tokens.Count; i++)
        {
            if (tokens[i].Kind == SqlTokenKind.Word &&
                (tokens[i].Text.Equals("PROCEDURE", StringComparison.OrdinalIgnoreCase) ||
                 tokens[i].Text.Equals("FUNCTION", StringComparison.OrdinalIgnoreCase)))
            {
                index = i;
                break;
            }
        }

        if (index < 0)
        {
            return false;
        }

        // The parameter list.
        int open = -1;

        for (int i = index + 1; i < tokens.Count; i++)
        {
            if (tokens[i].Kind == SqlTokenKind.Punctuation && tokens[i].Text == "(")
            {
                open = i;
                break;
            }
        }

        if (open < 0)
        {
            return false;
        }

        int close = -1;
        int depth = 0;

        for (int i = open; i < tokens.Count; i++)
        {
            if (tokens[i].Kind != SqlTokenKind.Punctuation)
            {
                continue;
            }

            if (tokens[i].Text == "(")
            {
                depth++;
            }
            else if (tokens[i].Text == ")")
            {
                depth--;

                if (depth == 0)
                {
                    close = i;
                    break;
                }
            }
        }

        if (close < 0)
        {
            return false;
        }

        parameterStart = open + 1;
        parameterEnd = close;

        // The characteristics between the parameter list and the body.
        int body = close + 1;

        while (body < tokens.Count)
        {
            SqlToken token = tokens[body];

            if (token.Kind == SqlTokenKind.Word)
            {
                if (token.Text.Equals("COMMENT", StringComparison.OrdinalIgnoreCase))
                {
                    body += 2;
                    continue;
                }

                if (token.Text.Equals("RETURNS", StringComparison.OrdinalIgnoreCase))
                {
                    body++;

                    int returnStart = body < tokens.Count ? tokens[body].Offset : 0;

                    if (body < tokens.Count && tokens[body].Kind == SqlTokenKind.Word)
                    {
                        body++;
                    }

                    if (body < tokens.Count && tokens[body].Kind == SqlTokenKind.Punctuation && tokens[body].Text == "(")
                    {
                        int nested = 0;

                        while (body < tokens.Count)
                        {
                            if (tokens[body].Kind == SqlTokenKind.Punctuation && tokens[body].Text == "(")
                            {
                                nested++;
                            }
                            else if (tokens[body].Kind == SqlTokenKind.Punctuation && tokens[body].Text == ")")
                            {
                                nested--;

                                if (nested == 0)
                                {
                                    body++;
                                    break;
                                }
                            }

                            body++;
                        }
                    }

                    int returnEnd = body > 0 ? tokens[body - 1].Offset + tokens[body - 1].Text.Length : returnStart;

                    if (returnEnd > returnStart)
                    {
                        returnType = createSql[returnStart..returnEnd].Trim();
                    }

                    continue;
                }

                if (token.Text.Equals("CHARSET", StringComparison.OrdinalIgnoreCase) ||
                    token.Text.Equals("COLLATE", StringComparison.OrdinalIgnoreCase))
                {
                    // The name of the character set or of the collation follows.
                    body += 2;
                    continue;
                }

                if (CharacteristicWords.Contains(token.Text))
                {
                    body++;
                    continue;
                }
            }

            break;
        }

        if (body >= tokens.Count)
        {
            return false;
        }

        int start = tokens[body].Offset;

        if (tokens[body].Kind == SqlTokenKind.Word && tokens[body].Text.Equals("BEGIN", StringComparison.OrdinalIgnoreCase))
        {
            isBlock = true;
            int end = FindBlockEnd(tokens, body);

            if (end < 0)
            {
                return false;
            }

            // The body is the part between BEGIN and END.
            int innerStart = tokens[body].Offset + tokens[body].Text.Length;
            int innerEnd = end > body ? tokens[end].Offset : createLengthFallback;

            bodyStart = innerStart;
            bodyEnd = innerEnd;
            return true;
        }

        // A routine with a single statement as its body.
        int single = body;

        while (single < tokens.Count)
        {
            if (tokens[single].Kind == SqlTokenKind.Punctuation && tokens[single].Text == ";")
            {
                break;
            }

            single++;
        }

        bodyStart = start;
        bodyEnd = single < tokens.Count ? tokens[single].Offset : tokens[^1].Offset + tokens[^1].Text.Length;
        return true;
    }

    private const int createLengthFallback = 0;

    /// <summary>Finds the END that closes the BEGIN at the given position.</summary>
    private static int FindBlockEnd(List<SqlToken> tokens, int beginIndex)
    {
        int depth = 0;

        for (int i = beginIndex; i < tokens.Count; i++)
        {
            if (tokens[i].Kind != SqlTokenKind.Word)
            {
                continue;
            }

            if (tokens[i].Text.Equals("CASE", StringComparison.OrdinalIgnoreCase))
            {
                // A CASE expression ends with a plain END, which does not close the
                // block, so the whole expression is skipped.
                i = SkipCaseExpression(tokens, i);
                continue;
            }

            if (tokens[i].Text.Equals("BEGIN", StringComparison.OrdinalIgnoreCase))
            {
                depth++;
                continue;
            }

            if (!tokens[i].Text.Equals("END", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            bool isBlockEnd = i + 1 < tokens.Count &&
                              tokens[i + 1].Kind == SqlTokenKind.Word &&
                              BlockEnders.Contains(tokens[i + 1].Text);

            if (isBlockEnd)
            {
                continue;
            }

            depth--;

            if (depth == 0)
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>
    /// Returns the index of the END that closes a CASE. For a CASE statement that is
    /// the "END CASE", for a CASE expression the plain END.
    /// </summary>
    private static int SkipCaseExpression(List<SqlToken> tokens, int caseIndex)
    {
        int depth = 0;

        for (int i = caseIndex; i < tokens.Count; i++)
        {
            if (tokens[i].Kind != SqlTokenKind.Word)
            {
                continue;
            }

            if (tokens[i].Text.Equals("CASE", StringComparison.OrdinalIgnoreCase))
            {
                depth++;
                continue;
            }

            if (!tokens[i].Text.Equals("END", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            depth--;

            if (depth <= 0)
            {
                bool isStatementCase = i + 1 < tokens.Count &&
                                       tokens[i + 1].Kind == SqlTokenKind.Word &&
                                       tokens[i + 1].Text.Equals("CASE", StringComparison.OrdinalIgnoreCase);

                return isStatementCase ? i + 1 : i;
            }
        }

        return caseIndex;
    }

    /// <summary>
    /// Walks the body of the routine and collects the places where the trace has to be
    /// written.
    /// </summary>
    /// <summary>
    /// Walks the body of the routine and collects the places where the trace has to be
    /// written.
    /// </summary>
    private sealed class BodyScanner
    {
        private readonly string _body;
        private readonly List<SqlToken> _tokens;
        private readonly int _bodyOffset;
        private readonly string _createSql;
        private readonly bool _isProcedure;
        private readonly List<Insertion> _insertions = new();
        private readonly List<RoutineTracePoint> _points = new();

        public BodyScanner(string body, List<SqlToken> tokens, int bodyOffset, string createSql, bool isProcedure)
        {
            _body = body;
            _tokens = tokens;
            _bodyOffset = bodyOffset;
            _createSql = createSql;
            _isProcedure = isProcedure;
        }

        public List<string> DeclaredVariables { get; } = new();

        public IReadOnlyList<RoutineTracePoint> Points => _points;

        public string InstrumentedBody { get; private set; } = string.Empty;

        public void Scan()
        {
            int index = 0;
            int statementStart = 0;

            while (index < _tokens.Count)
            {
                SqlToken token = _tokens[index];

                if (token.Kind != SqlTokenKind.Word)
                {
                    if (token.Kind == SqlTokenKind.Punctuation && token.Text == ";")
                    {
                        AddStatementRow(statementStart, index);
                        statementStart = index + 1;
                    }

                    index++;
                    continue;
                }

                string word = token.Text;

                if (word.Equals("DECLARE", StringComparison.OrdinalIgnoreCase))
                {
                    index = SkipDeclaration(index);
                    statementStart = index;
                    continue;
                }

                if (word.Equals("RETURN", StringComparison.OrdinalIgnoreCase) && !IsFunctionCall(_tokens, index))
                {
                    index = ReplaceReturn(index, _isProcedure);
                    statementStart = index;
                    continue;
                }

                if (word.Equals("END", StringComparison.OrdinalIgnoreCase))
                {
                    // "END IF", "END CASE", "END LOOP" and "END WHILE" close a block and
                    // must not be read as the start of a new one.
                    index++;

                    if (index < _tokens.Count && _tokens[index].Kind == SqlTokenKind.Word &&
                        BlockEnders.Contains(_tokens[index].Text))
                    {
                        index++;
                    }

                    statementStart = index;
                    continue;
                }

                if (word.Equals("IF", StringComparison.OrdinalIgnoreCase) && IsStatementIf(index))
                {
                    index = AddBranch(index, "IF", FindConditionEnd(index, "THEN"));
                    statementStart = index;
                    continue;
                }

                if (word.Equals("ELSEIF", StringComparison.OrdinalIgnoreCase))
                {
                    index = AddBranch(index, "ELSEIF", FindConditionEnd(index, "THEN"));
                    statementStart = index;
                    continue;
                }

                if (word.Equals("ELSE", StringComparison.OrdinalIgnoreCase))
                {
                    AddInsertion(After(index), "branch", "ELSE");
                    index++;
                    statementStart = index;
                    continue;
                }

                if (word.Equals("WHILE", StringComparison.OrdinalIgnoreCase) && !IsFunctionCall(_tokens, index))
                {
                    index = AddBranch(index, "WHILE", FindConditionEnd(index, "DO"));
                    statementStart = index;
                    continue;
                }

                if (word.Equals("LOOP", StringComparison.OrdinalIgnoreCase) && !IsFunctionCall(_tokens, index))
                {
                    AddInsertion(After(index), "branch", "LOOP");
                    index++;
                    statementStart = index;
                    continue;
                }

                if (word.Equals("REPEAT", StringComparison.OrdinalIgnoreCase) && !IsFunctionCall(_tokens, index))
                {
                    AddInsertion(After(index), "branch", "REPEAT");
                    index++;
                    statementStart = index;
                    continue;
                }

                if (word.Equals("UNTIL", StringComparison.OrdinalIgnoreCase))
                {
                    int conditionEnd = FindUntilEnd(index);

                    // The condition of an UNTIL has to be followed directly by the END
                    // of the loop, so the trace row is written in front of the UNTIL.
                    AddInsertion(_tokens[index].Offset, "branch", ConditionText(index, conditionEnd));
                    statementStart = index;
                    index = conditionEnd;
                    continue;
                }

                if (word.Equals("CASE", StringComparison.OrdinalIgnoreCase))
                {
                    if (IsStatementCase(index))
                    {
                        index = AddCaseBranches(index);
                        statementStart = index;
                    }
                    else
                    {
                        // A CASE expression is part of a statement and may not carry a
                        // trace row, so it is skipped as a whole.
                        index = SkipCaseExpression(_tokens, index) + 1;
                    }

                    continue;
                }

                index++;
            }

            BuildBody();
        }

        /// <summary>
        /// Reads a declaration and remembers the variables. The declaration itself stays
        /// in the body, it is only read.
        /// </summary>
        private int SkipDeclaration(int index)
        {
            int i = index + 1;
            var names = new List<string>();

            if (i < _tokens.Count && _tokens[i].Kind == SqlTokenKind.Word)
            {
                names.Add(_tokens[i].Text);
                i++;

                // A declaration may name several variables at once.
                while (i + 1 < _tokens.Count &&
                       _tokens[i].Kind == SqlTokenKind.Punctuation &&
                       _tokens[i].Text == "," &&
                       _tokens[i + 1].Kind == SqlTokenKind.Word)
                {
                    names.Add(_tokens[i + 1].Text);
                    i += 2;
                }
            }

            foreach (string name in names)
            {
                if (!DeclaredVariables.Contains(name, StringComparer.OrdinalIgnoreCase))
                {
                    DeclaredVariables.Add(name);
                }
            }

            while (i < _tokens.Count)
            {
                if (_tokens[i].Kind == SqlTokenKind.Punctuation && _tokens[i].Text == ";")
                {
                    return i + 1;
                }

                i++;
            }

            return i;
        }

        /// <summary>
        /// Writes a trace row in front of the RETURN of a function, so the value that
        /// the function returns is part of the trace. The copy of a function runs as a
        /// procedure, because a function must not return a result set, so the value is
        /// put into a user variable instead.
        /// </summary>
        private int ReplaceReturn(int index, bool isProcedure)
        {
            int end = index;

            while (end < _tokens.Count)
            {
                if (_tokens[end].Kind == SqlTokenKind.Punctuation && _tokens[end].Text == ";")
                {
                    break;
                }

                end++;
            }

            int expressionStart = _tokens[index].Offset + _tokens[index].Text.Length;
            string expression = end < _tokens.Count ? _body[expressionStart.._tokens[end].Offset] : string.Empty;

            int line = LineOf(_tokens[index].Offset);
            int id = _points.Count + 1;

            _points.Add(new RoutineTracePoint(id, line, "result", "RETURN"));

            string row = BuildRow(id, line, "result", "RETURN " + Shorten(expression.Trim(), 60));

            // The copy of a function runs as a procedure, so the RETURN leaves the
            // labelled block of the body and the value is put into a user variable.
            string replacement = isProcedure
                ? row
                : row + $"\r\nSET @__dbg_result = {expression.Trim()};\r\nLEAVE {RoutineInstrumenter.BodyLabel};";

            int length = (end < _tokens.Count
                ? _tokens[end].Offset + _tokens[end].Text.Length
                : _body.Length) - _tokens[index].Offset;

            _insertions.Add(new Insertion(_tokens[index].Offset, length, replacement));

            return end + 1;
        }

        private void AddStatementRow(int statementStart, int semicolonIndex)
        {
            if (statementStart >= semicolonIndex || semicolonIndex >= _tokens.Count)
            {
                return;
            }

            int start = _tokens[statementStart].Offset;
            int end = _tokens[semicolonIndex].Offset;

            if (end <= start)
            {
                return;
            }

            string text = _body[start..end].Trim();

            if (text.Length == 0)
            {
                return;
            }

            int offset = After(semicolonIndex);

            AddInsertion(offset, "stmt", Shorten(text, 80));

            foreach (string variable in AssignedVariables(text))
            {
                AddVariableRow(offset, variable);
            }
        }

        /// <summary>Finds the variables that a SET statement writes to.</summary>
        private static IEnumerable<string> AssignedVariables(string statement)
        {
            if (!statement.StartsWith("SET", StringComparison.OrdinalIgnoreCase))
            {
                yield break;
            }

            string rest = statement[3..];

            foreach (string part in rest.Split(','))
            {
                int equals = part.IndexOf('=');

                if (equals <= 0)
                {
                    continue;
                }

                string name = part[..equals].Trim().Trim('`', ' ');

                if (name.Contains(' ', StringComparison.Ordinal))
                {
                    int space = name.LastIndexOf(' ');
                    string qualifier = name[..space].Trim();

                    // "SET SESSION var = ..." writes a system variable, which is not a
                    // local variable of the routine.
                    if (qualifier.Equals("SESSION", StringComparison.OrdinalIgnoreCase) ||
                        qualifier.Equals("GLOBAL", StringComparison.OrdinalIgnoreCase) ||
                        qualifier.Equals("LOCAL", StringComparison.OrdinalIgnoreCase))
                    {
                        yield break;
                    }

                    name = name[(space + 1)..].Trim('`', ' ');
                }

                if (name.Length > 0 && (char.IsLetter(name[0]) || name[0] == '_'))
                {
                    yield return name;
                }
            }
        }

        /// <summary>Adds the trace row of a branch and returns the first token of its body.</summary>
        private int AddBranch(int index, string kind, int conditionEnd)
        {
            if (conditionEnd < 0)
            {
                AddInsertion(After(index), "branch", kind);
                return index + 1;
            }

            int body = conditionEnd + 1;
            string condition = ConditionText(index, conditionEnd);

            AddInsertion(After(conditionEnd), "branch", string.IsNullOrEmpty(condition) ? kind : condition);

            return body;
        }

        /// <summary>Adds the trace rows of the branches of a CASE statement.</summary>
        private int AddCaseBranches(int index)
        {
            int i = index + 1;

            while (i < _tokens.Count)
            {
                if (_tokens[i].Kind == SqlTokenKind.Word && _tokens[i].Text.Equals("WHEN", StringComparison.OrdinalIgnoreCase))
                {
                    int conditionEnd = FindConditionEnd(i, "THEN");

                    if (conditionEnd < 0)
                    {
                        break;
                    }

                    AddInsertion(After(conditionEnd), "branch", ConditionText(i, conditionEnd));
                    i = conditionEnd + 1;
                    continue;
                }

                if (_tokens[i].Kind == SqlTokenKind.Word && _tokens[i].Text.Equals("ELSE", StringComparison.OrdinalIgnoreCase))
                {
                    AddInsertion(After(i), "branch", "ELSE");
                    i++;
                    continue;
                }

                if (_tokens[i].Kind == SqlTokenKind.Word && _tokens[i].Text.Equals("END", StringComparison.OrdinalIgnoreCase))
                {
                    return i + 1;
                }

                i++;
            }

            return i;
        }


        /// <summary>
        /// Tells a CASE statement from a CASE expression. Only the statement has
        /// branches that may carry a trace row.
        /// </summary>
        private bool IsStatementCase(int index)
        {
            for (int i = index + 1; i < _tokens.Count; i++)
            {
                if (_tokens[i].Kind == SqlTokenKind.Punctuation && _tokens[i].Text == ";")
                {
                    return false;
                }

                if (_tokens[i].Kind == SqlTokenKind.Word && _tokens[i].Text.Equals("END", StringComparison.OrdinalIgnoreCase))
                {
                    return i + 1 < _tokens.Count &&
                           _tokens[i + 1].Kind == SqlTokenKind.Word &&
                           _tokens[i + 1].Text.Equals("CASE", StringComparison.OrdinalIgnoreCase);
                }
            }

            return false;
        }

        /// <summary>Finds the token that ends the condition of a branch.</summary>
        private int FindConditionEnd(int index, string terminator)
        {
            int depth = 0;

            for (int i = index + 1; i < _tokens.Count; i++)
            {
                SqlToken token = _tokens[i];

                if (token.Kind == SqlTokenKind.Punctuation)
                {
                    if (token.Text == "(")
                    {
                        depth++;
                    }
                    else if (token.Text == ")")
                    {
                        depth--;
                    }
                    else if (token.Text == ";" && depth == 0)
                    {
                        return -1;
                    }

                    continue;
                }

                if (token.Kind != SqlTokenKind.Word)
                {
                    continue;
                }

                // A CASE expression has THENs of its own, which do not end the condition.
                if (token.Text.Equals("CASE", StringComparison.OrdinalIgnoreCase))
                {
                    i = SkipCaseExpression(_tokens, i);
                    continue;
                }

                if (depth != 0)
                {
                    continue;
                }

                if (token.Text.Equals(terminator, StringComparison.OrdinalIgnoreCase))
                {
                    return i;
                }
            }

            return -1;
        }

        /// <summary>
        /// Finds the END that closes the REPEAT loop of an UNTIL, so that the trace row
        /// of the condition is written inside the loop.
        /// </summary>
        private int FindUntilEnd(int index)
        {
            int depth = 0;

            for (int i = index + 1; i < _tokens.Count; i++)
            {
                SqlToken token = _tokens[i];

                if (token.Kind == SqlTokenKind.Punctuation)
                {
                    if (token.Text == "(")
                    {
                        depth++;
                    }
                    else if (token.Text == ")")
                    {
                        depth--;
                    }
                    else if (token.Text == ";" && depth == 0)
                    {
                        return Math.Max(index, i - 1);
                    }
                }
                else if (token.Kind == SqlTokenKind.Word && depth == 0 &&
                         token.Text.Equals("END", StringComparison.OrdinalIgnoreCase))
                {
                    bool closesRepeat = i + 1 < _tokens.Count &&
                                       _tokens[i + 1].Kind == SqlTokenKind.Word &&
                                       _tokens[i + 1].Text.Equals("REPEAT", StringComparison.OrdinalIgnoreCase);

                    if (closesRepeat)
                    {
                        return i;
                    }
                }
            }

            return Math.Max(index, _tokens.Count - 1);
        }

        private string ConditionText(int index, int end)
        {
            if (end <= index || end >= _tokens.Count)
            {
                return string.Empty;
            }

            int start = _tokens[index].Offset + _tokens[index].Text.Length;
            int stop = _tokens[end].Offset;

            if (stop <= start)
            {
                return string.Empty;
            }

            return Shorten(_body[start..stop].Trim(), 60);
        }

        private static bool IsFunctionCall(List<SqlToken> tokens, int index)
        {
            return index + 1 < tokens.Count &&
                   tokens[index + 1].Kind == SqlTokenKind.Punctuation &&
                   tokens[index + 1].Text == "(";
        }

        /// <summary>
        /// Tells the statement "IF (a &gt; b) THEN" from the function "IF(a, b, c)".
        /// The statement form is closed by a THEN, the function by the end of the
        /// statement. The THENs of a CASE expression belong to that expression.
        /// </summary>
        private bool IsStatementIf(int index)
        {
            int depth = 0;

            for (int i = index + 1; i < _tokens.Count; i++)
            {
                SqlToken token = _tokens[i];

                if (token.Kind == SqlTokenKind.Punctuation)
                {
                    if (token.Text == "(")
                    {
                        depth++;
                    }
                    else if (token.Text == ")")
                    {
                        depth--;
                    }
                    else if (token.Text == ";" && depth <= 0)
                    {
                        return false;
                    }

                    continue;
                }

                if (token.Kind != SqlTokenKind.Word)
                {
                    continue;
                }

                if (token.Text.Equals("CASE", StringComparison.OrdinalIgnoreCase))
                {
                    i = SkipCaseExpression(_tokens, i);
                    continue;
                }

                if (depth <= 0 && token.Text.Equals("THEN", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>The position right behind a token.</summary>
        private int After(int tokenIndex)
        {
            if (tokenIndex < 0 || tokenIndex >= _tokens.Count)
            {
                return 0;
            }

            return _tokens[tokenIndex].Offset + _tokens[tokenIndex].Text.Length;
        }

        private void AddInsertion(int offset, string kind, string name)
        {
            int line = LineOf(offset);
            int id = _points.Count + 1;

            _points.Add(new RoutineTracePoint(id, line, kind, name));
            _insertions.Add(new Insertion(offset, 0, BuildRow(id, line, kind, name)));
        }

        private void AddVariableRow(int offset, string variable)
        {
            int line = LineOf(offset);
            int id = _points.Count + 1;

            _points.Add(new RoutineTracePoint(id, line, "var", variable));
            _insertions.Add(new Insertion(offset, 0, BuildRow(id, line, "var", variable, $"CAST({variable} AS CHAR)")));
        }

        private string BuildRow(int id, int line, string kind, string name, string? value = null)
        {
            string safeName = name.Replace("'", "''", StringComparison.Ordinal);

            // The row starts on a line of its own, so it never runs into the keyword
            // that comes before it.
            return $"\r\nSELECT '{Marker}', {id}, {line}, '{kind}', '{safeName}', {value ?? "NULL"};";
        }

        private int LineOf(int offset)
        {
            int position = Math.Min(_bodyOffset + offset, _createSql.Length);
            int line = 1;

            for (int i = 0; i < position; i++)
            {
                if (_createSql[i] == '\n')
                {
                    line++;
                }
            }

            return line;
        }

        private static string Shorten(string text, int length)
        {
            string collapsed = string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

            return collapsed.Length <= length ? collapsed : collapsed[..length] + "\u2026";
        }

        /// <summary>
        /// Puts the trace rows into the body of the routine. The original text is kept as
        /// it is, only the trace rows are added or a RETURN is replaced.
        /// </summary>
        private void BuildBody()
        {
            var builder = new StringBuilder();
            int position = 0;

            foreach (Insertion insertion in _insertions.OrderBy(entry => entry.Start))
            {
                int start = Math.Max(position, insertion.Start);

                if (start > position)
                {
                    builder.Append(_body[position..start]);
                }

                builder.Append(insertion.Text);
                position = Math.Max(position, insertion.Start + insertion.Length);
            }

            if (position < _body.Length)
            {
                builder.Append(_body[position..]);
            }

            InstrumentedBody = builder.ToString();
        }

        /// <summary>A trace row that is written into the body.</summary>
        private readonly record struct Insertion(int Start, int Length, string Text);
    }
}
