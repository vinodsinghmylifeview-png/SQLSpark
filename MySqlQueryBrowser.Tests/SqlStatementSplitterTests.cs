using MySqlQueryBrowser.Services;
using Xunit;

namespace MySqlQueryBrowser.Tests;

public class SqlStatementSplitterTests
{
    [Fact]
    public void SplitsOnTopLevelSemicolons()
    {
        List<string> statements = SqlStatementSplitter.Split("SELECT 1; SELECT 2; SELECT 3");

        Assert.Equal(new[] { "SELECT 1;", "SELECT 2;", "SELECT 3" }, statements);
    }

    [Fact]
    public void IgnoresSemicolonsInsideStringLiterals()
    {
        List<string> statements = SqlStatementSplitter.Split("SELECT 'a;b' AS x; SELECT 2");

        Assert.Equal(new[] { "SELECT 'a;b' AS x;", "SELECT 2" }, statements);
    }

    [Fact]
    public void IgnoresSemicolonsInsideQuotedIdentifiers()
    {
        List<string> statements = SqlStatementSplitter.Split("SELECT `we;ird` FROM t; SELECT 2");

        Assert.Equal(2, statements.Count);
        Assert.Contains("`we;ird`", statements[0]);
    }

    [Fact]
    public void IgnoresSemicolonsInsideBlockComments()
    {
        List<string> statements = SqlStatementSplitter.Split("/* a; b */ SELECT 1; SELECT 2");

        Assert.Equal(2, statements.Count);
    }

    [Fact]
    public void IgnoresSemicolonsInsideLineComments()
    {
        List<string> statements = SqlStatementSplitter.Split("SELECT 1 -- trailing ; comment\n; SELECT 2");

        Assert.Equal(2, statements.Count);
    }

    [Fact]
    public void HandlesEscapedQuotes()
    {
        List<string> statements = SqlStatementSplitter.Split(@"SELECT 'it\'s; here' AS x; SELECT 2");

        Assert.Equal(2, statements.Count);
    }

    [Fact]
    public void HandlesDoubledQuotes()
    {
        List<string> statements = SqlStatementSplitter.Split("SELECT 'it''s; here' AS x; SELECT 2");

        Assert.Equal(2, statements.Count);
    }

    [Fact]
    public void FindsStatementAtCaret()
    {
        const string sql = "SELECT 1;\nSELECT 2;\nSELECT 3;";

        string first = SqlStatementSplitter.ExtractStatement(sql, 3);
        string second = SqlStatementSplitter.ExtractStatement(sql, 12);
        string third = SqlStatementSplitter.ExtractStatement(sql, 22);

        Assert.Contains("SELECT 1", first);
        Assert.Contains("SELECT 2", second);
        Assert.Contains("SELECT 3", third);
    }

    [Fact]
    public void ExtractsParametersOutsideLiterals()
    {
        List<string> parameters = SqlStatementSplitter.ExtractParameters("SELECT * FROM t WHERE id = @id AND name = '@notaparam' AND x = @other");

        Assert.Equal(new[] { "id", "other" }, parameters);
    }

    [Fact]
    public void EmptyInputProducesNoStatements()
    {
        Assert.Empty(SqlStatementSplitter.Split("   "));
        Assert.Empty(SqlStatementSplitter.Split(string.Empty));
    }

    [Fact]
    public void KeepsCreateProcedureBodyInOneStatement()
    {
        const string script = @"USE `comp1`;

DROP PROCEDURE IF EXISTS `comp1`.`AddState`;
-- DDL for `comp1`.`AddState`
CREATE DEFINER=`root`@`localhost` PROCEDURE `comp1`.`AddState`()
BEGIN
  declare var_Count double default 0;
  select count(*) into var_count from statecode where StateName='TELANGANA';
  if var_count = 0 then
    insert into statecode(StateCode,StateName) values(36,'TELANGANA');
  end if;
end";

        List<string> statements = SqlStatementSplitter.Split(script);

        Assert.Equal(3, statements.Count);
        Assert.Equal("USE `comp1`;", statements[0]);
        Assert.Equal("DROP PROCEDURE IF EXISTS `comp1`.`AddState`;", statements[1]);
        Assert.Contains("BEGIN", statements[2]);
        Assert.Contains("end if;", statements[2]);
        Assert.EndsWith("end", statements[2].TrimEnd());
    }

    [Fact]
    public void KeepsCreateFunctionBodyInOneStatement()
    {
        const string script = @"CREATE FUNCTION `f`(a int) RETURNS int
BEGIN
  DECLARE x int;
  SET x = a + 1;
  RETURN x;
END;";

        List<string> statements = SqlStatementSplitter.Split(script);

        Assert.Single(statements);
        Assert.Contains("SET x = a + 1;", statements[0]);
    }

    [Fact]
    public void IfExistsDoesNotOpenABlock()
    {
        List<string> statements = SqlStatementSplitter.Split("DROP TABLE IF EXISTS t; SELECT 1;");

        Assert.Equal(2, statements.Count);
        Assert.Equal("DROP TABLE IF EXISTS t;", statements[0]);
    }

    [Fact]
    public void ConditionalFunctionIsNotTreatedAsABlock()
    {
        List<string> statements = SqlStatementSplitter.Split("SELECT IF(a > 0, 'x', 'y') FROM t; SELECT 2;");

        Assert.Equal(2, statements.Count);
        Assert.Contains("IF(a > 0, 'x', 'y')", statements[0]);
    }

    [Fact]
    public void CaseExpressionInsideARoutineBodyDoesNotSplit()
    {
        const string script = @"CREATE PROCEDURE p()
BEGIN
  SET x = CASE WHEN a > 0 THEN 1 ELSE 2 END;
  SET y = 2;
END;";

        List<string> statements = SqlStatementSplitter.Split(script);

        Assert.Single(statements);
        Assert.Contains("END;", statements[0]);
    }

    [Fact]
    public void IfBlockWithoutBeginStaysTogether()
    {
        const string script = @"CREATE PROCEDURE p()
IF x > 0 THEN
  SET y = 1;
END IF;";

        List<string> statements = SqlStatementSplitter.Split(script);

        Assert.Single(statements);
        Assert.Contains("END IF;", statements[0]);
    }

    [Fact]
    public void HandlesDelimiterDirectivesForProceduresAndFunctions()
    {
        const string script = @"USE `mydb`;

DELIMITER $$

DROP PROCEDURE IF EXISTS `mydb`.`p`$$
CREATE PROCEDURE `mydb`.`p`()
BEGIN
  SELECT '$$' AS marker;
  IF 1 = 1 THEN
    SELECT 1;
  END IF;
END$$

DELIMITER ;

SELECT 2;";

        List<string> statements = SqlStatementSplitter.Split(script);

        Assert.Equal(4, statements.Count);
        Assert.Equal("USE `mydb`;", statements[0]);
        Assert.Equal("DROP PROCEDURE IF EXISTS `mydb`.`p`", statements[1]);
        Assert.Contains("CREATE PROCEDURE `mydb`.`p`()", statements[2]);
        Assert.Contains("SELECT '$$' AS marker;", statements[2]);
        Assert.EndsWith("END", statements[2]);
        Assert.Equal("SELECT 2;", statements[3]);
    }

    [Fact]
    public void FormatThenSplitHandlesDelimiterProcedure()
    {
        const string script = @"DELIMITER $$

DROP PROCEDURE IF EXISTS `calculatetax`$$
CREATE DEFINER=`root`@`localhost` PROCEDURE `comp1`.`calculatetax`(args_TransID DECIMAL(16, 2))
BEGIN
  DECLARE x DECIMAL(16, 2) DEFAULT 0;
  SELECT x;
END$$

DELIMITER ;";

        string formatted = SqlFormatter.Format(script);
        List<string> statements = SqlStatementSplitter.Split(formatted);

        Assert.Equal(2, statements.Count);
        Assert.DoesNotContain(statements, s => s.Contains("DELIMITER", StringComparison.OrdinalIgnoreCase));
    }
}
