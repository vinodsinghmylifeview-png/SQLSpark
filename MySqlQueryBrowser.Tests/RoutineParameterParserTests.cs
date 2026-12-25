using MySqlQueryBrowser.Services;
using Xunit;

namespace MySqlQueryBrowser.Tests;

public class RoutineParameterParserTests
{
    [Fact]
    public void ParsesInParametersFromMySql50Ddl()
    {
        const string ddl = "CREATE DEFINER=`root`@`localhost` PROCEDURE `comp1`.`AdjustComputationView`(" +
                           "`args_CompanyID` decimal,`args_FYear` decimal)";

        List<RoutineParameter> parameters = RoutineParameterParser.Parse(ddl, "AdjustComputationView");

        Assert.Equal(2, parameters.Count);
        Assert.Equal("args_CompanyID", parameters[0].Name);
        Assert.Equal("decimal", parameters[0].DataType);
        Assert.Equal("IN", parameters[0].Mode);
        Assert.Equal("args_FYear", parameters[1].Name);
    }

    [Fact]
    public void ParsesUnqualifiedRoutineName()
    {
        const string ddl = "CREATE DEFINER=`root`@`localhost` PROCEDURE `AddState`()";

        Assert.Empty(RoutineParameterParser.Parse(ddl, "AddState"));
    }

    [Fact]
    public void ParsesInOutParameters()
    {
        const string ddl = "CREATE DEFINER=`root`@`localhost` PROCEDURE `comp1`.`AdjustMentValues`(" +
                           "INOUT `AdjustMentAmount` decimal, INOUT `LossAmount` decimal)";

        List<RoutineParameter> parameters = RoutineParameterParser.Parse(ddl, "AdjustMentValues");

        Assert.Equal(2, parameters.Count);
        Assert.Equal("INOUT", parameters[0].Mode);
        Assert.Equal("AdjustMentAmount", parameters[0].Name);
        Assert.Equal("INOUT", parameters[1].Mode);
    }

    [Fact]
    public void ParsesOutParameter()
    {
        const string ddl = "CREATE DEFINER=`root`@`localhost` PROCEDURE `p`(OUT `result` int)";

        List<RoutineParameter> parameters = RoutineParameterParser.Parse(ddl, "p");

        Assert.Single(parameters);
        Assert.Equal("OUT", parameters[0].Mode);
        Assert.Equal("result", parameters[0].Name);
        Assert.Equal("int", parameters[0].DataType);
    }

    [Fact]
    public void DoesNotMistakeParameterNamedInputForMode()
    {
        const string ddl = "CREATE DEFINER=`root`@`localhost` PROCEDURE `p`(`input` varchar(10))";

        List<RoutineParameter> parameters = RoutineParameterParser.Parse(ddl, "p");

        Assert.Single(parameters);
        Assert.Equal("input", parameters[0].Name);
        Assert.Equal("IN", parameters[0].Mode);
        Assert.Equal("varchar", parameters[0].DataType);
    }

    [Fact]
    public void SplitsParametersOnTopLevelCommasOnly()
    {
        const string ddl = "CREATE DEFINER=`root`@`localhost` PROCEDURE `p`(" +
                           "`a` decimal(10,2), `b` varchar(20), `c` int)";

        List<RoutineParameter> parameters = RoutineParameterParser.Parse(ddl, "p");

        Assert.Equal(3, parameters.Count);
        Assert.Equal("a", parameters[0].Name);
        Assert.Equal("decimal", parameters[0].DataType);
        Assert.Equal("b", parameters[1].Name);
        Assert.Equal("varchar", parameters[1].DataType);
        Assert.Equal("c", parameters[2].Name);
    }

    [Fact]
    public void IgnoresCommasInsideStringLiterals()
    {
        const string ddl = "CREATE DEFINER=`root`@`localhost` PROCEDURE `p`(`a` varchar(20) DEFAULT 'x,y')";

        List<RoutineParameter> parameters = RoutineParameterParser.Parse(ddl, "p");

        Assert.Single(parameters);
        Assert.Equal("a", parameters[0].Name);
    }

    [Fact]
    public void ParsesModernDdlWithBody()
    {
        const string ddl = "CREATE DEFINER=`root`@`localhost` PROCEDURE `comp1`.`proc`(" +
                           "`IN` `p_in` int, `IN` `p_out` varchar(10)) BEGIN SELECT 1; END";

        List<RoutineParameter> parameters = RoutineParameterParser.Parse(ddl, "proc");

        Assert.Equal(2, parameters.Count);
        Assert.Equal("p_in", parameters[0].Name);
        Assert.Equal("p_out", parameters[1].Name);
    }

    [Fact]
    public void ReturnsEmptyForMissingRoutine()
    {
        Assert.Empty(RoutineParameterParser.Parse("CREATE DEFINER=`root`@`localhost` PROCEDURE `x`()", "other"));
        Assert.Empty(RoutineParameterParser.Parse(string.Empty, "x"));
    }
}
