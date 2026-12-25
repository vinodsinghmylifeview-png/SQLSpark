using MySqlQueryBrowser.Services;
using Xunit;

namespace MySqlQueryBrowser.Tests;

public class SqlFormatterTests
{
    [Fact]
    public void UppercasesKeywords()
    {
        string formatted = SqlFormatter.Format("select id from users");

        Assert.Contains("SELECT", formatted);
        Assert.Contains("FROM", formatted);
        Assert.DoesNotContain("select ", formatted);
    }

    [Fact]
    public void PreservesStringLiterals()
    {
        string formatted = SqlFormatter.Format("select 'Hello World' as greeting from t");

        Assert.Contains("'Hello World'", formatted);
    }

    [Fact]
    public void PreservesComments()
    {
        string formatted = SqlFormatter.Format("select 1 -- keep me\nfrom t");

        Assert.Contains("-- keep me", formatted);
    }

    [Fact]
    public void BreaksOnMajorClauses()
    {
        string formatted = SqlFormatter.Format("select a from b where c = 1 order by a");

        string[] lines = formatted.Split("\r\n", StringSplitOptions.RemoveEmptyEntries);

        Assert.True(lines.Length >= 3, $"expected at least 3 lines, got {lines.Length}: {formatted}");
        Assert.StartsWith("SELECT", lines[0]);
        Assert.StartsWith("FROM", lines[1]);
        Assert.StartsWith("WHERE", lines[2]);
    }

    [Fact]
    public void IndentsSubQueries()
    {
        string formatted = SqlFormatter.Format("select * from (select id from inner_table) x");

        Assert.Contains("\r\n    SELECT id", formatted);
    }

    [Fact]
    public void BreaksSelectListOnCommas()
    {
        string formatted = SqlFormatter.Format("select a, b, c from t");

        Assert.Contains("\r\n    b,", formatted);
    }

    [Fact]
    public void KeepsIdentifierCasing()
    {
        string formatted = SqlFormatter.Format("select customerId from myTable");

        Assert.Contains("customerId", formatted);
        Assert.Contains("myTable", formatted);
    }

    [Fact]
    public void AddsSpaceAfterSelectStar()
    {
        string formatted = SqlFormatter.Format("select * from t");

        Assert.Contains("SELECT *", formatted);
    }

    [Fact]
    public void EmptyInputIsReturnedUnchanged()
    {
        Assert.Equal(string.Empty, SqlFormatter.Format(string.Empty));
        Assert.Equal("   ", SqlFormatter.Format("   "));
    }

    [Fact]
    public void KeepsFunctionCallArgumentsOnOneLine()
    {
        string formatted = SqlFormatter.Format("select Round(TaxAfterRebate*0.1, 0) into v from t");

        Assert.Contains("Round(", formatted);
        Assert.DoesNotContain("0, 0\n", formatted);
        Assert.DoesNotContain("0, 0\r\n", formatted);

        string[] lines = formatted.Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        Assert.All(lines, line => Assert.DoesNotContain("0, 0", line.Split('\n')[0].Split(')')[0] + ")"));
    }

    [Fact]
    public void KeepsTypeParametersOnOneLine()
    {
        string formatted = SqlFormatter.Format("declare x decimal(16, 2) default 0;");

        Assert.Contains("DECIMAL(16, 2)", formatted);
        Assert.DoesNotContain("DECIMAL (", formatted);
    }

    [Fact]
    public void DoesNotPutASpaceBetweenATypeAndItsParameters()
    {
        string formatted = SqlFormatter.Format("create table t (a varchar(50), b decimal(16, 2))");

        Assert.Contains("VARCHAR(50)", formatted);
        Assert.Contains("DECIMAL(16, 2)", formatted);
    }

    [Fact]
    public void PutsASpaceBetweenAKeywordAndANumber()
    {
        string formatted = SqlFormatter.Format("select * from t limit 1");

        Assert.Contains("LIMIT 1", formatted);
    }

    [Fact]
    public void PutsASpaceAfterDefaultAndBeforeZero()
    {
        string formatted = SqlFormatter.Format("declare x decimal(16,2) default 0;");

        Assert.Contains("DEFAULT 0", formatted);
    }

    [Fact]
    public void DedentsEndIfToTheLevelOfItsIf()
    {
        string formatted = SqlFormatter.Format("BEGIN IF a = 1 THEN SELECT 1; END IF; END");

        string[] lines = formatted.Split("\r\n", StringSplitOptions.RemoveEmptyEntries);

        Assert.Equal("BEGIN", lines[0]);
        Assert.Equal("    IF a = 1 THEN", lines[1]);
        Assert.Equal("        SELECT 1;", lines[2]);
        Assert.Equal("    END IF;", lines[3]);
        Assert.Equal("END", lines[4]);
    }

    [Fact]
    public void DedentsEndToTheTopLevel()
    {
        string formatted = SqlFormatter.Format("BEGIN SELECT 1; END");

        string[] lines = formatted.Split("\r\n", StringSplitOptions.RemoveEmptyEntries);

        Assert.Equal("BEGIN", lines[0]);
        Assert.Equal("    SELECT 1;", lines[1]);
        Assert.Equal("END", lines[2]);
    }

    [Fact]
    public void KeepsUserAtHostTogether()
    {
        string formatted = SqlFormatter.Format("create definer=`root`@`localhost` procedure p() begin end");

        Assert.Contains("`root`@`localhost`", formatted);
    }

    [Fact]
    public void LineCommentDoesNotSwallowTheFollowingKeyword()
    {
        string formatted = SqlFormatter.Format(
            "BEGIN -- Comment1\n IF a = 1 THEN SET x = 1; -- Comment 2\n ELSE SET x = 2; END IF; END");

        string[] lines = formatted.Split("\r\n", StringSplitOptions.RemoveEmptyEntries);

        Assert.Contains(lines, l => l.Trim() == "-- Comment1");
        Assert.Contains(lines, l => l.TrimStart().StartsWith("IF a = 1 THEN", StringComparison.Ordinal));
        Assert.Contains(lines, l => l.Trim() == "-- Comment 2");
        Assert.Contains(lines, l => l.TrimStart().StartsWith("ELSE", StringComparison.Ordinal));
        Assert.Contains(lines, l => l.Trim() == "END");
    }

    [Fact]
    public void TrailingCommentStaysOnItsStatement()
    {
        string formatted = SqlFormatter.Format("SELECT 1; -- trailing note\nSELECT 2;");

        Assert.Contains("-- trailing note", formatted);
        Assert.Contains("SELECT 2;", formatted);
    }

    [Fact]
    public void BlockCommentStaysInline()
    {
        string formatted = SqlFormatter.Format("SELECT /* hint */ 1 FROM t;");

        Assert.Contains("/* hint */", formatted);
    }

    [Fact]
    public void ElseIsAtTheSameLevelAsItsIf()
    {
        string formatted = SqlFormatter.Format(
            "BEGIN IF a = 1 THEN SELECT 1; ELSE SELECT 2; END IF; END");

        string[] lines = formatted.Split("\r\n", StringSplitOptions.RemoveEmptyEntries);

        int ifIndex = Array.FindIndex(lines, l => l.TrimStart().StartsWith("IF ", StringComparison.Ordinal));
        int elseIndex = Array.FindIndex(lines, l => l.TrimStart().StartsWith("ELSE", StringComparison.Ordinal));
        int endIndex = Array.FindIndex(lines, l => l.TrimStart().StartsWith("END IF", StringComparison.Ordinal));

        Assert.True(ifIndex >= 0 && elseIndex > ifIndex && endIndex > elseIndex);
        Assert.Equal(IndentOf(lines[ifIndex]), IndentOf(lines[elseIndex]));
        Assert.Equal(IndentOf(lines[ifIndex]), IndentOf(lines[endIndex]));
    }

    [Fact]
    public void ElseIfKeepsItsConditionOnTheSameLine()
    {
        string formatted = SqlFormatter.Format(
            "IF a = 1 THEN SET x = 1; ELSEIF b = 2 THEN SET x = 2; END IF;");

        string[] lines = formatted.Split("\r\n", StringSplitOptions.RemoveEmptyEntries);

        Assert.Contains(lines, l => l.TrimStart().StartsWith("ELSEIF b = 2 THEN", StringComparison.Ordinal));
        Assert.DoesNotContain(lines, l => l.Trim() == "ELSEIF");
    }

    [Fact]
    public void NestedIfBlocksIndentIndependently()
    {
        string formatted = SqlFormatter.Format(
            "IF a = 1 THEN IF b = 2 THEN SET x = 1; END IF; ELSE SET y = 2; END IF;");

        string[] lines = formatted.Split("\r\n", StringSplitOptions.RemoveEmptyEntries);

        int outerIf = Array.FindIndex(lines, l => l.TrimStart().StartsWith("IF a = 1", StringComparison.Ordinal));
        int innerIf = Array.FindIndex(lines, l => l.TrimStart().StartsWith("IF b = 2", StringComparison.Ordinal));
        int elseLine = Array.FindIndex(lines, l => l.TrimStart().StartsWith("ELSE", StringComparison.Ordinal));

        Assert.Equal(IndentOf(lines[outerIf]) + 4, IndentOf(lines[innerIf]));
        Assert.Equal(IndentOf(lines[outerIf]), IndentOf(lines[elseLine]));
    }

    [Fact]
    public void ABareElseIfKeepsTheBodyAndTheEndIfAtTheRightLevel()
    {
        string formatted = SqlFormatter.Format(
            "IF a = 1 THEN IF b = 2 THEN SET x = 1; ELSEIF SET x = 2; END IF; END IF;");

        string[] lines = formatted.Split("\r\n", StringSplitOptions.RemoveEmptyEntries);

        int outerIf = Array.FindIndex(lines, l => l.TrimStart().StartsWith("IF a = 1", StringComparison.Ordinal));
        int innerIf = Array.FindIndex(lines, l => l.TrimStart().StartsWith("IF b = 2", StringComparison.Ordinal));
        int elseIf = Array.FindIndex(lines, l => l.TrimStart().StartsWith("ELSEIF", StringComparison.Ordinal));
        int body = Array.FindIndex(lines, l => l.TrimStart().StartsWith("SET x = 2", StringComparison.Ordinal));

        int[] endIfs = lines
            .Select((line, index) => new { line, index })
            .Where(x => x.line.TrimStart().StartsWith("END IF", StringComparison.Ordinal))
            .Select(x => x.index)
            .ToArray();

        Assert.Equal(2, endIfs.Length);

        // The ELSEIF belongs to the inner IF.
        Assert.Equal(IndentOf(lines[innerIf]), IndentOf(lines[elseIf]));

        // Its body is one level deeper than the IF it belongs to.
        Assert.Equal(IndentOf(lines[innerIf]) + 4, IndentOf(lines[body]));

        // The inner END IF closes the inner IF, the outer one closes the outer IF.
        Assert.Equal(IndentOf(lines[innerIf]), IndentOf(lines[endIfs[0]]));
        Assert.Equal(IndentOf(lines[outerIf]), IndentOf(lines[endIfs[1]]));
    }

    [Fact]
    public void ABareElseIfDoesNotBreakTheFollowingBlock()
    {
        string formatted = SqlFormatter.Format(
            "IF a = 1 THEN ELSEIF SET x = 1; END IF; IF b = 2 THEN SET y = 2; END IF;");

        string[] lines = formatted.Split("\r\n", StringSplitOptions.RemoveEmptyEntries);

        int secondIf = Array.FindIndex(lines, l => l.TrimStart().StartsWith("IF b = 2", StringComparison.Ordinal));
        int secondBody = Array.FindIndex(lines, l => l.TrimStart().StartsWith("SET y = 2", StringComparison.Ordinal));

        Assert.True(secondIf >= 0 && secondBody > secondIf);
        Assert.Equal(IndentOf(lines[secondIf]) + 4, IndentOf(lines[secondBody]));
    }

    [Fact]
    public void ABareElseIfStartsItsBodyOnANewLine()
    {
        string formatted = SqlFormatter.Format("IF a = 1 THEN SET x = 1; ELSEIF SET x = 2; END IF;");

        string[] lines = formatted.Split("\r\n", StringSplitOptions.RemoveEmptyEntries);

        int elseIf = Array.FindIndex(lines, l => l.TrimStart().StartsWith("ELSEIF", StringComparison.Ordinal));
        int body = Array.FindIndex(lines, l => l.TrimStart().StartsWith("SET x = 2", StringComparison.Ordinal));

        Assert.True(elseIf >= 0 && body > elseIf);
        Assert.Equal("ELSEIF", lines[elseIf].Trim());
        Assert.Equal(IndentOf(lines[elseIf]) + 4, IndentOf(lines[body]));
    }

    [Fact]
    public void CaseExpressionElseDoesNotChangeIndentation()    {
        string formatted = SqlFormatter.Format("SELECT CASE WHEN a > 0 THEN 1 ELSE 2 END AS v FROM t;");

        string[] lines = formatted.Split("\r\n", StringSplitOptions.RemoveEmptyEntries);

        Assert.Contains(lines, l => l.Contains("CASE WHEN a > 0 THEN 1 ELSE 2 END", StringComparison.Ordinal));
    }

    [Fact]
    public void ControlFlowKeywordSequenceIsPreserved()
    {
        const string sql = @"BEGIN
  IF a = 1 THEN
    IF b = 2 THEN
      SELECT CASE WHEN c = 3 THEN 1 ELSE 2 END;
    ELSE
      SELECT 3;
    END IF;
  ELSEIF d = 4 THEN
    SELECT 4;
  ELSE
    SELECT 5;
  END IF;
END";

        string formatted = SqlFormatter.Format(sql);

        Assert.Equal(ControlFlowKeywords(sql), ControlFlowKeywords(formatted));
    }

    private static int IndentOf(string line) => line.Length - line.TrimStart().Length;

    private static string ControlFlowKeywords(string sql)
    {
        System.Text.RegularExpressions.MatchCollection matches =
            System.Text.RegularExpressions.Regex.Matches(
                sql,
                @"(?i)\b(BEGIN|END\s+IF|ELSEIF|ELSE|THEN|END|CASE|IF|LOOP|WHILE|REPEAT)\b");

        return string.Join(" ", matches.Select(m => m.Value.ToUpperInvariant().Replace("  ", " ")));
    }
}
