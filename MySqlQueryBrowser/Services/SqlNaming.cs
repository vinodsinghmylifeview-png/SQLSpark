namespace MySqlQueryBrowser.Services;

/// <summary>
/// Naming rules for generated SQL. When a database is selected as the default,
/// objects in that database are referenced without a schema prefix.
/// </summary>
public static class SqlNaming
{
    public static bool IsDefaultDatabase(string database, string? defaultDatabase) =>
        !string.IsNullOrEmpty(defaultDatabase) &&
        string.Equals(database, defaultDatabase, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Returns <c>`name`</c> when the object is in the default database and
    /// <c>`database`.`name`</c> otherwise.
    /// </summary>
    public static string QualifyName(string database, string name, string? defaultDatabase)
    {
        string quotedName = $"`{name.Replace("`", "``")}`";

        return IsDefaultDatabase(database, defaultDatabase)
            ? quotedName
            : $"`{database.Replace("`", "``")}`.{quotedName}";
    }

    /// <summary>
    /// A USE statement is only required when the object lives in another database.
    /// </summary>
    public static string UseStatement(string database, string? defaultDatabase) =>
        IsDefaultDatabase(database, defaultDatabase)
            ? string.Empty
            : $"USE `{database.Replace("`", "``")}`;\r\n\r\n";
}
