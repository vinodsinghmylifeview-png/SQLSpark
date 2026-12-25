using MySqlQueryBrowser.Services;
using Xunit;

namespace MySqlQueryBrowser.Tests;

public class RoutineInstrumenterTests
{
    private const string ProcedureDdl = @"CREATE DEFINER=`root`@`localhost` PROCEDURE `comp1`.`AdjustMentValues`(INOUT AdjustMentAmount DECIMAL(16, 2), INOUT LossAmount DECIMAL(16, 2))
BEGIN
    DECLARE v_tax DECIMAL(16, 2) DEFAULT 0;
    IF AdjustMentAmount IS NULL THEN
        SET AdjustMentAmount = 0;
    END IF;
    IF AdjustMentAmount > 0 AND LossAmount < 0 THEN
        IF (AdjustMentAmount + LossAmount) >= 0 THEN
            SET LossAmount = 0;
        ELSE
            SET LossAmount = AdjustMentAmount + LossAmount;
        END IF;
    END IF;
    SET v_tax = AdjustMentAmount * 0.1;
END";

    private const string FunctionDdl = @"CREATE DEFINER=`root`@`localhost` FUNCTION `comp1`.`TotalTax`(p_amount DECIMAL(16, 2)) RETURNS DECIMAL(16, 2)
DETERMINISTIC
BEGIN
    DECLARE v_tax DECIMAL(16, 2);
    SET v_tax = p_amount * 0.1;
    RETURN v_tax;
END";

    private static InstrumentedRoutine InstrumentProcedure(
        IReadOnlyDictionary<string, string?>? values = null)
    {
        List<RoutineParameter> parameters = RoutineParameterParser.Parse(ProcedureDdl, "AdjustMentValues");

        return RoutineInstrumenter.Instrument(
            ProcedureDdl,
            "AdjustMentValues",
            isProcedure: true,
            parameters,
            values ?? new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase)
            {
                ["AdjustMentAmount"] = "1000",
                ["LossAmount"] = "-50"
            });
    }

    [Fact]
    public void TheLocalVariablesAreFound()
    {
        InstrumentedRoutine routine = InstrumentProcedure();

        Assert.Contains("v_tax", routine.Variables);
    }

    [Fact]
    public void TheParametersArePartOfTheVariables()
    {
        InstrumentedRoutine routine = InstrumentProcedure();

        Assert.Contains("AdjustMentAmount", routine.Variables);
        Assert.Contains("LossAmount", routine.Variables);
    }

    [Fact]
    public void TheParametersKeepTheirDefinitions()
    {
        InstrumentedRoutine routine = InstrumentProcedure();

        Assert.Equal(2, routine.ParameterDefinitions.Count);
        Assert.Contains(routine.ParameterDefinitions, d => d.Contains("AdjustMentAmount") && d.Contains("DECIMAL(16, 2)"));
        Assert.Contains(routine.ParameterDefinitions, d => d.Contains("LossAmount"));
    }

    [Fact]
    public void TheParametersAreNotDeclaredInTheBody()
    {
        InstrumentedRoutine routine = InstrumentProcedure();

        // The parameters of the copy are the parameters of the original routine, so the
        // body must not declare them a second time.
        Assert.DoesNotContain("DECLARE AdjustMentAmount", routine.Sql);
    }

    [Fact]
    public void EveryBranchIsTracedWithItsCondition()
    {
        InstrumentedRoutine routine = InstrumentProcedure();

        Assert.Contains(routine.Points, p => p.Kind == "branch" && p.Name.Contains("AdjustMentAmount IS NULL"));
        Assert.Contains(routine.Points, p => p.Kind == "branch" && p.Name.Contains("AdjustMentAmount > 0 AND LossAmount < 0"));
        Assert.Contains(routine.Points, p => p.Kind == "branch" && p.Name.Contains("(AdjustMentAmount + LossAmount) >= 0"));
        Assert.Contains(routine.Points, p => p.Kind == "branch" && p.Name == "ELSE");
    }

    [Fact]
    public void EveryStatementIsTraced()
    {
        InstrumentedRoutine routine = InstrumentProcedure();

        Assert.Contains(routine.Points, p => p.Kind == "stmt" && p.Name.Contains("SET AdjustMentAmount = 0"));
        Assert.Contains(routine.Points, p => p.Kind == "stmt" && p.Name.Contains("SET v_tax = AdjustMentAmount * 0.1"));
    }

    [Fact]
    public void TheValueOfAnAssignedVariableIsTraced()
    {
        InstrumentedRoutine routine = InstrumentProcedure();

        Assert.Contains(routine.Points, p => p.Kind == "var" && p.Name == "v_tax");
        Assert.Contains("CAST(v_tax AS CHAR)", routine.Sql);
    }

    [Fact]
    public void TheTraceRowsCarryTheMarker()
    {
        InstrumentedRoutine routine = InstrumentProcedure();

        Assert.Contains($"'{RoutineInstrumenter.Marker}'", routine.Sql);
    }

    [Fact]
    public void TheOriginalTextIsKept()
    {
        InstrumentedRoutine routine = InstrumentProcedure();

        Assert.Contains("SET LossAmount = AdjustMentAmount + LossAmount;", routine.Sql);
        Assert.Contains("END IF;", routine.Sql);
        Assert.Contains("END;", routine.Sql);
    }

    [Fact]
    public void TheLineOfTheOriginalDdlIsReported()
    {
        InstrumentedRoutine routine = InstrumentProcedure();

        // The first IF is on the fourth line of the DDL.
        RoutineTracePoint point = routine.Points.First(p => p.Kind == "branch");

        Assert.Equal(4, point.Line);
    }

    [Fact]
    public void TheOutputParametersAreReportedAtTheEnd()
    {
        InstrumentedRoutine routine = InstrumentProcedure();

        Assert.Contains("AdjustMentAmount", routine.OutputVariables);
        Assert.Contains("LossAmount", routine.OutputVariables);
        Assert.Contains("'out', 'AdjustMentAmount'", routine.Sql);
    }

    [Fact]
    public void TheBodyOfTheRoutineIsNotChangedOnTheServer()
    {
        InstrumentedRoutine routine = InstrumentProcedure();

        // The copy is a block of its own, the routine is never replaced.
        Assert.StartsWith("BEGIN", routine.Sql.TrimStart());
        Assert.DoesNotContain("CREATE PROCEDURE", routine.Sql, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("DROP PROCEDURE", routine.Sql, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void TheReturnOfAFunctionBecomesATraceRow()
    {
        List<RoutineParameter> parameters = RoutineParameterParser.Parse(FunctionDdl, "TotalTax");

        InstrumentedRoutine routine = RoutineInstrumenter.Instrument(
            FunctionDdl,
            "TotalTax",
            isProcedure: false,
            parameters,
            new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase) { ["p_amount"] = "500" });

        // The copy of a function runs as a procedure, so the RETURN leaves the labelled
        // block and the value is put into a user variable.
        Assert.Contains("SET @__dbg_result = v_tax;", routine.Sql);
        Assert.Contains($"LEAVE {RoutineInstrumenter.BodyLabel};", routine.Sql);
        Assert.Contains(routine.Points, p => p.Kind == "result");
    }

    [Fact]
    public void TheBodyOfAFunctionIsLabelled()
    {
        List<RoutineParameter> parameters = RoutineParameterParser.Parse(FunctionDdl, "TotalTax");

        InstrumentedRoutine routine = RoutineInstrumenter.Instrument(
            FunctionDdl,
            "TotalTax",
            isProcedure: false,
            parameters,
            new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase) { ["p_amount"] = "500" });

        Assert.Contains($"{RoutineInstrumenter.BodyLabel}: BEGIN", routine.Sql);
        Assert.Contains($"END {RoutineInstrumenter.BodyLabel};", routine.Sql);
    }

    [Fact]
    public void AFunctionWithoutABlockIsAlsoSupported()
    {
        const string ddl = "CREATE FUNCTION `comp1`.`Double`(p INT) RETURNS INT DETERMINISTIC RETURN p * 2";

        List<RoutineParameter> parameters = RoutineParameterParser.Parse(ddl, "Double");

        InstrumentedRoutine routine = RoutineInstrumenter.Instrument(
            ddl,
            "Double",
            isProcedure: false,
            parameters,
            new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase) { ["p"] = "21" });

        Assert.Contains("p INT", routine.ParameterDefinitions);
        Assert.Contains(routine.Points, p => p.Kind == "result");
    }

    [Fact]
    public void AValueIsTurnedIntoASafeLiteral()
    {
        Assert.Equal("'O''Brien'", RoutineInstrumenter.ToLiteral("O'Brien"));
        Assert.Equal("NULL", RoutineInstrumenter.ToLiteral(null));
    }

    [Fact]
    public void ACaseExpressionIsNoBranch()
    {
        const string ddl = @"CREATE PROCEDURE `comp1`.`p`() BEGIN
SELECT (CASE WHEN a = 1 THEN b ELSE c END) AS x FROM t;
END";

        InstrumentedRoutine routine = Instrument(ddl);

        // The ELSE of the expression belongs to the expression, not to a branch.
        Assert.DoesNotContain(routine.Points, p => p.Kind == "branch" && p.Name == "ELSE");
        Assert.Contains("CASE WHEN a = 1 THEN b ELSE c END", routine.Sql);
    }

    [Fact]
    public void ACaseExpressionDoesNotCutTheBody()
    {
        const string ddl = @"CREATE PROCEDURE `comp1`.`p`() BEGIN
SELECT (CASE WHEN a = 1 THEN b END) AS x FROM t;
SELECT 2;
END";

        InstrumentedRoutine routine = Instrument(ddl);

        // The END of the expression must not be taken for the END of the body.
        Assert.Contains("SELECT 2;", routine.Sql);
    }

    [Fact]
    public void TheIfFunctionIsNoBranch()
    {
        const string ddl = @"CREATE PROCEDURE `comp1`.`p`() BEGIN
SELECT IF(a, b, c) AS x FROM t;
END";

        InstrumentedRoutine routine = Instrument(ddl);

        Assert.DoesNotContain(routine.Points, p => p.Kind == "branch");
        Assert.Contains("IF(a, b, c)", routine.Sql);
    }

    [Fact]
    public void TheRepeatFunctionIsNoLoop()
    {
        const string ddl = @"CREATE PROCEDURE `comp1`.`p`() BEGIN
SELECT REPEAT('x', 5) AS x FROM t;
END";

        InstrumentedRoutine routine = Instrument(ddl);

        Assert.DoesNotContain(routine.Points, p => p.Kind == "branch");
        Assert.Contains("REPEAT('x', 5)", routine.Sql);
    }

    [Fact]
    public void ACharsetCharacteristicIsSkipped()
    {
        const string ddl = @"CREATE FUNCTION `comp1`.`f`(p decimal) RETURNS varchar(50) CHARSET latin1
BEGIN
DECLARE v_x INT DEFAULT 0;
SET v_x = 1;
RETURN 'x';
END";

        List<RoutineParameter> parameters = RoutineParameterParser.Parse(ddl, "f");

        InstrumentedRoutine routine = RoutineInstrumenter.Instrument(
            ddl, "f", isProcedure: false, parameters, new Dictionary<string, string?>());

        // The characteristic behind the return type must not become part of the body.
        Assert.DoesNotContain("CHARSET", routine.Sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("SET v_x = 1;", routine.Sql);
        Assert.Equal("varchar(50)", routine.ReturnType);
    }

    [Fact]
    public void ASetSessionStatementTracesNoVariable()
    {
        const string ddl = @"CREATE PROCEDURE `comp1`.`p`() BEGIN
SET SESSION sql_big_selects = 1;
SELECT 1;
END";

        InstrumentedRoutine routine = Instrument(ddl);

        // A system variable is not a variable of the routine.
        Assert.DoesNotContain(routine.Points, p => p.Kind == "var");
        Assert.Contains("SET SESSION sql_big_selects = 1;", routine.Sql);
    }

    [Fact]
    public void TheUntilConditionIsTracedInFrontOfTheUntil()
    {
        const string ddl = @"CREATE PROCEDURE `comp1`.`p`() BEGIN
DECLARE done INT DEFAULT 0;
REPEAT
    SET done = 1;
UNTIL done
END REPEAT;
END";

        InstrumentedRoutine routine = Instrument(ddl);

        // The condition of an UNTIL has to be followed directly by the END of the loop.
        int until = routine.Sql.IndexOf("UNTIL done", StringComparison.Ordinal);
        int row = routine.Sql.IndexOf("'branch', 'done'", StringComparison.Ordinal);

        Assert.True(row > 0 && until > 0);
        Assert.True(row < until);
    }

    private static InstrumentedRoutine Instrument(string ddl)
    {
        List<RoutineParameter> parameters = RoutineParameterParser.Parse(ddl, "p");

        return RoutineInstrumenter.Instrument(
            ddl,
            "p",
            isProcedure: true,
            parameters,
            new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase));
    }
}
