using System.Text.RegularExpressions;
using FastColoredTextBoxNS;
using MySqlQueryBrowser.Controls;
using Xunit;

namespace MySqlQueryBrowser.Tests;

public class SqlHighlighterTests
{
    [Fact]
    public void ExtendsTheKeywordGroupWithoutBreakingWordBoundaries()
    {
        const string basePattern = @"\b(ADD|ALL|AND)\b";

        string extended = SqlHighlighter.BuildKeywordPattern(basePattern, "DEFINER|ELSEIF");

        Assert.Equal(@"\b(ADD|ALL|AND|DEFINER|ELSEIF)\b", extended);
    }

    [Fact]
    public void KeepsTheTrailingGroupAndBoundary()
    {
        const string basePattern = @"\b(ADD|ALL)\b";

        string extended = SqlHighlighter.BuildKeywordPattern(basePattern, "DEFINER");

        Assert.EndsWith(@")\b", extended);
        Assert.StartsWith(@"\b(", extended);
    }

    [Theory]
    [InlineData("DEFINER")]
    [InlineData("CREATE DEFINER")]
    [InlineData("ELSEIF")]
    [InlineData("SHOW")]
    [InlineData("DESCRIBE")]
    [InlineData("EXPLAIN")]
    [InlineData("CALL")]
    [InlineData("TEMPORARY")]
    [InlineData("AUTO_INCREMENT")]
    [InlineData("ENGINE")]
    [InlineData("ZEROFILL")]
    public void MySqlKeywordsAreIncluded(string keyword)
    {
        Assert.Matches($@"(^|\|){keyword}(\||$)", SqlHighlighter.MySqlKeywords);
    }

    [Fact]
    public void EveryExtraKeywordIsAWholeWord()
    {
        foreach (string keyword in SqlHighlighter.MySqlKeywords.Split('|', StringSplitOptions.RemoveEmptyEntries))
        {
            // A keyword may consist of several words, such as "CREATE DEFINER".
            Assert.Matches("^[A-Z_]+( [A-Z_]+)*$", keyword);
        }
    }

    [Fact]
    public void AMultiWordKeywordIsMatchedAsAWhole()
    {
        SqlHighlighter highlighter = CreateHighlighter();

        Assert.Matches(Regex.Escape("CREATE DEFINER"), highlighter.KeywordPattern.ToString());
        Assert.Matches(highlighter.KeywordPattern.ToString(), "CREATE DEFINER = `root`@`localhost`");
    }

    [Fact]
    public void AMultiWordKeywordDoesNotHideTheOtherKeywords()
    {
        SqlHighlighter highlighter = CreateHighlighter();

        // Only "CREATE DEFINER" belongs to the keyword rule, a plain CREATE does not.
        Assert.DoesNotMatch("CREATE TABLE", highlighter.KeywordPattern.ToString());

        // The other MySQL keywords are still matched.
        Assert.Matches(highlighter.KeywordPattern.ToString(), "DEFINER");
        Assert.Matches(highlighter.KeywordPattern.ToString(), "ELSEIF");
    }

    [Fact]
    public void AnEmptyBasePatternIsLeftAlone()
    {
        Assert.Equal(string.Empty, SqlHighlighter.BuildKeywordPattern(string.Empty, "DEFINER"));
    }

    [Fact]
    public void ALiteralKeepsItsQuotes()
    {
        var literals = SqlHighlighter.FindStringLiterals("'abc'");

        Assert.Single(literals);
        Assert.Equal(0, literals[0].Start);
        Assert.Equal(5, literals[0].Length);
    }

    [Fact]
    public void ShortLiteralsAreRecognised()
    {
        var literals = SqlHighlighter.FindStringLiterals("'a'");

        Assert.Single(literals);
        Assert.Equal(3, literals[0].Length);
    }

    [Fact]
    public void ADoubledQuoteStaysInsideTheLiteral()
    {
        var literals = SqlHighlighter.FindStringLiterals("'it''s ok'");

        Assert.Single(literals);
        Assert.Equal(10, literals[0].Length);
    }

    [Fact]
    public void AnEscapedQuoteStaysInsideTheLiteral()
    {
        var literals = SqlHighlighter.FindStringLiterals(@"'a\'b'");

        Assert.Single(literals);
        Assert.Equal(6, literals[0].Length);
    }

    [Fact]
    public void DoubleQuotedLiteralsAreRecognised()
    {
        var literals = SqlHighlighter.FindStringLiterals("\"abc\"");

        Assert.Single(literals);
        Assert.Equal(5, literals[0].Length);
    }

    [Fact]
    public void EveryLiteralOfALineIsFound()
    {
        var literals = SqlHighlighter.FindStringLiterals("SELECT 'a', 'b', 'c' FROM t");

        Assert.Equal(3, literals.Count);
        Assert.Equal(7, literals[0].Start);
        Assert.Equal(12, literals[1].Start);
        Assert.Equal(17, literals[2].Start);
    }

    [Fact]
    public void KeywordsInsideALiteralAreCoveredByTheLiteral()
    {
        const string text = "'Tax On non residents Or sports'";

        var literals = SqlHighlighter.FindStringLiterals(text);

        Assert.Single(literals);

        (int start, int length) = literals[0];
        int end = start + length - 1;

        Assert.True(start <= text.IndexOf("On", StringComparison.Ordinal));
        Assert.True(end >= text.IndexOf("Or", StringComparison.Ordinal));
    }

    [Fact]
    public void AnUnterminatedLiteralIsIgnored()
    {
        Assert.Empty(SqlHighlighter.FindStringLiterals("'abc"));
    }

    [Fact]
    public void TextWithoutLiteralsHasNoLiterals()
    {
        Assert.Empty(SqlHighlighter.FindStringLiterals("SELECT 1 FROM t"));
    }

    [Fact]
    public void TheKeywordPatternContainsTheMySqlKeywords()
    {
        SqlHighlighter highlighter = CreateHighlighter();

        foreach (string keyword in new[] { "DEFINER", "ELSEIF", "SHOW", "DELIMITER", "AUTO_INCREMENT" })
        {
            Assert.True(highlighter.KeywordPattern.IsMatch(keyword), keyword);
        }
    }

    [Fact]
    public void TheKeywordPatternStillRespectsWordBoundaries()
    {
        SqlHighlighter highlighter = CreateHighlighter();

        Assert.DoesNotMatch("SOMETHINGDEFINER", highlighter.KeywordPattern.ToString());
    }

    [Fact]
    public void TheStringPatternMatchesWholeLiterals()
    {
        SqlHighlighter highlighter = CreateHighlighter();

        Match match = highlighter.StringPattern.Match("'Tax On Or'");

        Assert.True(match.Success);
        Assert.Equal("'Tax On Or'", match.Value);
    }

    private static SqlHighlighter CreateHighlighter()
    {
        SqlHighlighter? highlighter = null;
        Exception? failure = null;

        var thread = new Thread(() =>
        {
            try
            {
                var editor = new FastColoredTextBox();
                highlighter = new SqlHighlighter(editor);
            }
            catch (Exception ex)
            {
                failure = ex;
            }
        });

        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        if (failure is not null)
        {
            throw failure;
        }

        Assert.NotNull(highlighter);
        return highlighter!;
    }

    [Fact]
    public void DetectsDistinctFoldingMarkersForBeginAndIfBlocks()
    {
        Assert.Equal(("SQL_BEGIN", null), SqlHighlighter.DetectLineFolding("BEGIN"));
        Assert.Equal((null, "SQL_BEGIN"), SqlHighlighter.DetectLineFolding("END$$"));
        Assert.Equal(("SQL_IF", null), SqlHighlighter.DetectLineFolding("    IF var_count = 0 THEN"));
        Assert.Equal((null, "SQL_IF"), SqlHighlighter.DetectLineFolding("    END IF;"));
        Assert.Equal((null, null), SqlHighlighter.DetectLineFolding("IF(a = 1, b, c)"));
        Assert.Equal((null, null), SqlHighlighter.DetectLineFolding("DROP PROCEDURE IF EXISTS `p`$$"));
        Assert.Equal((null, null), SqlHighlighter.DetectLineFolding("IF a = 1 THEN SET b = 2; END IF;"));
        Assert.Equal(("SQL_WHILE", null), SqlHighlighter.DetectLineFolding("  WHILE i < 10 DO"));
        Assert.Equal((null, "SQL_WHILE"), SqlHighlighter.DetectLineFolding("  END WHILE;"));
    }

    [Fact]
    public void CaseExpressionEndDoesNotCloseBeginFold()
    {
        string[] lines =
        {
            "CREATE PROCEDURE `p`()",
            "BEGIN",
            "  SELECT CASE",
            "    WHEN 1 = 1 THEN 1",
            "    ELSE 0",
            "  END;",
            "  SELECT 2;",
            "END$$"
        };

        var markers = SqlHighlighter.DetectDocumentFolding(lines);

        Assert.Equal(("SQL_BEGIN", null), markers[1]);
        Assert.Equal(("SQL_CASE", null), markers[2]);
        Assert.Equal((null, "SQL_CASE"), markers[5]);
        Assert.Equal((null, "SQL_BEGIN"), markers[7]);
    }

    [Fact]
    public void ExactCalculate234AEndRepeatDoesNotStopBegin()
    {
        string sql = @"DELIMITER $$

DROP PROCEDURE IF EXISTS `Calculate234A`$$

CREATE DEFINER=`root`@`localhost` PROCEDURE `comp1`.`Calculate234A`(IN args_CompanyID DECIMAL, IN args_FYear DECIMAL)
BEGIN
  IF args_FYear >= 2019 THEN
    IF args_FYear >= 2015 AND (var_FormType='Form 1' OR var_FormType='Form 2') THEN
      SET x = 1;
    ELSEIF args_FYear >= 2014 THEN
      IF args_FYear >= 2022 THEN
        SET x = 2;
      ELSE
        SET x = 3;
      END IF;
    ELSE
      IF args_FYear >= 2022 THEN
        SET x = 4;
      ELSE
        SET x = 5;
      END IF;
    END IF;
  END IF;
  IF Val_Balance_AfterRebate > 0 THEN
    IF (dteOfApplicable > AssessmentDate) OR (args_FYear >= 2019) THEN
      IF args_FYear >= 2020 THEN
        IF args_Balance_AfterRebate - TDSPaid > var_minValue THEN
          IF percent < 90 THEN
            OPEN curSelfTaxMas;
            REPEAT
              FETCH curSelfTaxMas INTO var_Amount_N, var_DepositDate_N;
              IF NOT done THEN
                IF var_DepositDate_N <= LEFT(AssessmentDate, 6) THEN
                  IF (GetFormType(args_CompanyID) = 'Form 1') AND (IsSeniorCitizen(args_CompanyID, args_FYear) = 1) THEN
                    SET CurrentTax = 0;
                  END IF;
                  IF ((varCount_SelfTax > 1) OR (varCount_SelfTax > 0)) AND args_FYear >= 2016 THEN
                    SET varRemainingInterest = 0;
                  END IF;
                END IF;
              END IF;
              UNTIL done END REPEAT;
            CLOSE curSelfTaxMas;
          END IF;
        END IF;
      END IF;
    END IF;
  END IF;
  IF stopcalc = 1 THEN
    SELECT stopcalc;
  END IF;
END$$

DELIMITER ;";

        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                using var editor = new SqlEditor();
                editor.EditorText = sql;
                FastColoredTextBox tb = editor.Editor;
                tb.SyntaxHighlighter!.HighlightSyntax(Language.SQL, tb.Range);

                int beginLine = 5;
                int endLine = tb.LinesCount - 3; // END$$
                Assert.Equal("BEGIN", tb.Lines[beginLine].Trim());
                Assert.Equal("END$$", tb.Lines[endLine].Trim());

                var m = typeof(FastColoredTextBox)
                    .GetMethod("FindEndOfFoldingBlock", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public, new[] { typeof(int) })!;
                int foundEnd = (int)m.Invoke(tb, new object[] { beginLine })!;
                if (foundEnd != endLine)
                {
                    var dump = string.Join("\n", Enumerable.Range(0, tb.LinesCount)
                        .Where(i => tb[i].FoldingStartMarker != null || tb[i].FoldingEndMarker != null)
                        .Select(i => $"{i}: start={tb[i].FoldingStartMarker} end={tb[i].FoldingEndMarker} | {tb.Lines[i].Trim()}"));
                    Assert.Fail($"Expected end {endLine}, got {foundEnd} (line='{tb.Lines[foundEnd].Trim()}'):\n{dump}");
                }
            }
            catch (Exception ex)
            {
                failure = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        if (failure is not null)
        {
            throw failure;
        }
    }

    [Fact]
    public void FindEnclosingFoldBlockHasNo3000LineLimit()
    {
        var lines = new string[11315];
        lines[3] = "BEGIN";
        for (int i = 4; i < 11312; i++)
        {
            lines[i] = "  SET x = 1;";
        }
        lines[11312] = "END$$";

        var block = SqlHighlighter.FindEnclosingFoldBlock(lines, 3);
        Assert.Equal((3, 11312), block);

        var deepBlock = SqlHighlighter.FindEnclosingFoldBlock(lines, 5000);
        Assert.Equal((3, 11312), deepBlock);
    }

    [Fact]
    public void RepeatUntilEndRepeatDoesNotCloseBeginFold()
    {
        string[] lines =
        {
            "CREATE PROCEDURE `p`()",
            "BEGIN",
            "  IF 1 = 1 THEN",
            "    OPEN cur;",
            "    REPEAT",
            "      FETCH cur INTO x;",
            "      IF (x > 0) THEN",
            "        SET y = 1;",
            "      END IF;",
            "    UNTIL done END REPEAT;",
            "    CLOSE cur;",
            "  END IF;",
            "  SELECT 1;",
            "END$$"
        };

        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                using var editor = new SqlEditor();
                editor.EditorText = string.Join("\r\n", lines);
                FastColoredTextBox tb = editor.Editor;
                tb.SyntaxHighlighter!.SQLSyntaxHighlight(tb.Range);

                Assert.Equal("SQL_BEGIN", tb[1].FoldingStartMarker);
                Assert.Equal("SQL_REPEAT", tb[4].FoldingStartMarker);
                Assert.Equal("SQL_REPEAT", tb[9].FoldingEndMarker);
                Assert.Equal("SQL_BEGIN", tb[13].FoldingEndMarker);

                tb.CollapseFoldingBlock(1);
                Assert.Equal(VisibleState.Hidden, tb.GetVisibleState(10));
                Assert.Equal(VisibleState.Hidden, tb.GetVisibleState(12));
                Assert.Equal(VisibleState.Hidden, tb.GetVisibleState(13));
            }
            catch (Exception ex)
            {
                failure = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        if (failure is not null)
        {
            throw failure;
        }
    }

    [Fact]
    public void FoldingIgnoresUnmatchedIfInsideBegin()
    {
        var lines = new string[509];
        lines[0] = "DELIMITER $$";
        lines[5] = "BEGIN";
        for (int i = 6; i < 505; i++)
        {
            lines[i] = "  SET x = 1;";
        }
        lines[390] = "  IF percent < 90 THEN";
        lines[391] = "    REPEAT";
        lines[447] = "    UNTIL done END REPEAT;";
        lines[448] = "    CLOSE curSelfTaxMas;";
        lines[450] = "  END IF;";
        lines[505] = "END$$";
        lines[507] = "DELIMITER ;";

        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                using var editor = new SqlEditor();
                editor.EditorText = string.Join("\r\n", lines);
                FastColoredTextBox tb = editor.Editor;
                tb.SyntaxHighlighter!.SQLSyntaxHighlight(tb.Range);

                var m = typeof(FastColoredTextBox)
                    .GetMethod("FindEndOfFoldingBlock", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public, new[] { typeof(int) })!;
                int endLine = (int)m.Invoke(tb, new object[] { 5 })!;
                Assert.Equal(505, endLine);

                tb.CollapseFoldingBlock(5);
                Assert.Equal(VisibleState.Hidden, tb.GetVisibleState(448));
                Assert.Equal(VisibleState.Hidden, tb.GetVisibleState(505));
                Assert.Equal(VisibleState.Visible, tb.GetVisibleState(506));
            }
            catch (Exception ex)
            {
                failure = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        if (failure is not null)
        {
            throw failure;
        }
    }

    [Fact]
    public void MultiLineCommentAndBacktickEndDoNotCloseBeginFold()
    {
        string[] lines =
        {
            "CREATE PROCEDURE `p`()",
            "BEGIN",
            "  /* commented out",
            "  END",
            "  */",
            "  SELECT 1 AS `end`;",
            "  SELECT 2;",
            "END$$"
        };

        var markers = SqlHighlighter.DetectDocumentFolding(lines);

        Assert.Equal(("SQL_BEGIN", null), markers[1]);
        Assert.Equal((null, null), markers[3]);
        Assert.Equal((null, null), markers[5]);
        Assert.Equal((null, "SQL_BEGIN"), markers[7]);
    }

    [Fact]
    public void LargeProcedureBeginFoldsAllTheWayToEnd()
    {
        var lines = new string[11315];
        lines[0] = "DELIMITER $$";
        lines[2] = "DROP PROCEDURE IF EXISTS `calculatetax`$$";
        lines[4] = "CREATE DEFINER=`root`@`localhost` PROCEDURE `comp1`.`calculatetax`(args_TransID DECIMAL(16, 2))";
        lines[5] = "BEGIN";
        for (int i = 6; i < 11312; i++)
        {
            lines[i] = "    SET x = 1;";
        }
        lines[715] = "    IF (args_FYear >= 2024) THEN";
        lines[719] = "    ELSE";
        lines[722] = "    END IF;";
        lines[723] = "    SELECT COUNT(*) INTO var_Count";
        lines[11312] = "END$$";
        lines[11314] = "DELIMITER ;";

        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                using var editor = new SqlEditor();
                editor.EditorText = string.Join("\r\n", lines);
                FastColoredTextBox tb = editor.Editor;
                tb.SyntaxHighlighter!.SQLSyntaxHighlight(tb.Range);

                Assert.Equal("SQL_BEGIN", tb[5].FoldingStartMarker);
                Assert.Equal("SQL_IF", tb[722].FoldingEndMarker);
                Assert.Equal("SQL_BEGIN", tb[11312].FoldingEndMarker);

                tb.CollapseFoldingBlock(5);
                int firstVisibleAfterBegin = -1;
                for (int i = 6; i < tb.LinesCount; i++)
                {
                    if (tb.GetVisibleState(i) == VisibleState.Visible)
                    {
                        firstVisibleAfterBegin = i;
                        break;
                    }
                }
                Assert.Equal(11313, firstVisibleAfterBegin);
            }
            catch (Exception ex)
            {
                failure = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        if (failure is not null)
        {
            throw failure;
        }
    }
}
