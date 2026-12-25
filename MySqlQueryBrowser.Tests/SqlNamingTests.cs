using MySqlQueryBrowser.Services;
using Xunit;

namespace MySqlQueryBrowser.Tests;

public class SqlNamingTests
{
    [Fact]
    public void ObjectInTheDefaultDatabaseIsNotQualified()
    {
        Assert.Equal("`ais_detail`", SqlNaming.QualifyName("comp1", "ais_detail", "comp1"));
    }

    [Fact]
    public void ObjectInAnotherDatabaseIsQualified()
    {
        Assert.Equal("`comp2`.`ais_detail`", SqlNaming.QualifyName("comp2", "ais_detail", "comp1"));
    }

    [Fact]
    public void WithoutADefaultDatabaseEverythingIsQualified()
    {
        Assert.Equal("`comp1`.`ais_detail`", SqlNaming.QualifyName("comp1", "ais_detail", null));
    }

    [Fact]
    public void DatabaseMatchingIsCaseInsensitive()
    {
        Assert.Equal("`ais_detail`", SqlNaming.QualifyName("COMP1", "ais_detail", "comp1"));
    }

    [Fact]
    public void BackticksInNamesAreEscaped()
    {
        Assert.Equal("`we``ird`", SqlNaming.QualifyName("comp1", "we`ird", "comp1"));
        Assert.Equal("`d``b`.`t`", SqlNaming.QualifyName("d`b", "t", "comp1"));
    }

    [Fact]
    public void UseStatementIsOmittedForTheDefaultDatabase()
    {
        Assert.Equal(string.Empty, SqlNaming.UseStatement("comp1", "comp1"));
    }

    [Fact]
    public void UseStatementIsIncludedForAnotherDatabase()
    {
        Assert.Equal("USE `comp2`;\r\n\r\n", SqlNaming.UseStatement("comp2", "comp1"));
    }

    [Fact]
    public void UseStatementIsIncludedWithoutADefaultDatabase()
    {
        Assert.Equal("USE `comp1`;\r\n\r\n", SqlNaming.UseStatement("comp1", null));
    }
}
