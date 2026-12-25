using MySqlQueryBrowser.Services;
using Xunit;

namespace MySqlQueryBrowser.Tests;

public class RoutineDebugServiceTests
{
    [Fact]
    public void ATraceRowIsRecognised()
    {
        RoutineTraceRow? row = RoutineDebugService.ParseTraceRow(new object?[]
        {
            RoutineInstrumenter.Marker, 12, 37, "branch", "v_amount > 0", "taken"
        });

        Assert.NotNull(row);
        Assert.Equal(12, row.PointId);
        Assert.Equal(37, row.Line);
        Assert.Equal("branch", row.Kind);
        Assert.Equal("v_amount > 0", row.Name);
        Assert.Equal("taken", row.Value);
    }

    [Fact]
    public void TheOutputOfTheRoutineIsNotATraceRow()
    {
        RoutineTraceRow? row = RoutineDebugService.ParseTraceRow(new object?[] { "some value", 1, 2 });

        Assert.Null(row);
    }

    [Fact]
    public void ATraceRowWithoutTheMarkerIsNotATraceRow()
    {
        RoutineTraceRow? row = RoutineDebugService.ParseTraceRow(new object?[] { "other", 1, 2, "stmt", "x", null });

        Assert.Null(row);
    }

    [Fact]
    public void ATraceRowWithTooFewColumnsIsNotATraceRow()
    {
        RoutineTraceRow? row = RoutineDebugService.ParseTraceRow(new object?[] { RoutineInstrumenter.Marker, 1 });

        Assert.Null(row);
    }

    [Fact]
    public void ATraceRowWithoutAValueHasNoValue()
    {
        RoutineTraceRow? row = RoutineDebugService.ParseTraceRow(new object?[]
        {
            RoutineInstrumenter.Marker, 1, 2, "stmt", "SET x = 1", DBNull.Value
        });

        Assert.NotNull(row);
        Assert.Null(row.Value);
    }

    [Fact]
    public void TheMarkerIsTheOneOfTheInstrumenter()
    {
        Assert.Equal("__DBG_TRACE__", RoutineInstrumenter.Marker);
    }
}
