namespace MySqlQueryBrowser.Services;

/// <summary>
/// Holds schema metadata discovered while browsing the server. Used to power
/// table/column autocomplete and script generation.
/// </summary>
public sealed class SchemaCache
{
    private readonly Dictionary<string, List<string>> _tables = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, List<string>> _columns = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _routines = new(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyDictionary<string, List<string>> Tables => _tables;

    public IReadOnlyDictionary<string, List<string>> Columns => _columns;

    public IReadOnlyDictionary<string, string> Routines => _routines;

    public void Clear()
    {
        _tables.Clear();
        _columns.Clear();
        _routines.Clear();
    }

    public void AddRoutine(string database, string name, string kind)
    {
        string key = $"{database}.{name}";
        _routines[key] = kind;
    }

    public void RemoveRoutine(string database, string name)
    {
        string key = $"{database}.{name}";
        _routines.Remove(key);
    }

    public void AddTable(string database, string table)
    {
        string key = $"{database}.{table}";
        if (!_tables.ContainsKey(key))
        {
            _tables[key] = new List<string>();
        }
    }

    public void AddColumns(string database, string table, IEnumerable<string> columns)
    {
        string key = $"{database}.{table}";
        _tables.TryAdd(key, new List<string>());
        _columns[key] = columns.ToList();
    }

    public IReadOnlyList<string> GetColumns(string database, string table)
    {
        string key = $"{database}.{table}";
        return _columns.TryGetValue(key, out List<string>? columns) ? columns : Array.Empty<string>();
    }

    public void RemoveTable(string database, string table)
    {
        string key = $"{database}.{table}";
        _tables.Remove(key);
        _columns.Remove(key);
    }
}

public static class SqlKeywords
{
    public static readonly string[] All =
    {
        "SELECT", "FROM", "WHERE", "GROUP BY", "HAVING", "ORDER BY", "LIMIT", "OFFSET",
        "INSERT INTO", "VALUES", "UPDATE", "SET", "DELETE FROM", "REPLACE INTO",
        "CREATE TABLE", "CREATE INDEX", "CREATE DATABASE", "CREATE VIEW", "CREATE PROCEDURE", "CREATE FUNCTION",
        "ALTER TABLE", "DROP TABLE", "DROP DATABASE", "DROP VIEW", "DROP PROCEDURE", "DROP FUNCTION",
        "TRUNCATE TABLE", "RENAME TABLE", "SHOW TABLES", "SHOW DATABASES", "SHOW COLUMNS",
        "SHOW CREATE TABLE", "SHOW INDEX", "SHOW VARIABLES", "SHOW STATUS", "SHOW PROCESSLIST",
        "SHOW FULL PROCESSLIST", "SHOW ENGINES", "SHOW GRANTS", "SHOW TRIGGERS", "SHOW EVENTS",
        "DESCRIBE", "EXPLAIN", "EXPLAIN ANALYZE", "USE", "JOIN", "INNER JOIN", "LEFT JOIN",
        "LEFT OUTER JOIN", "RIGHT JOIN", "RIGHT OUTER JOIN", "CROSS JOIN", "STRAIGHT_JOIN",
        "ON", "USING", "UNION", "UNION ALL", "DISTINCT", "AS", "AND", "OR", "NOT", "IN",
        "EXISTS", "BETWEEN", "LIKE", "ILIKE", "IS NULL", "IS NOT NULL", "CASE", "WHEN", "THEN",
        "ELSE", "END", "WITH", "RECURSIVE", "OVER", "PARTITION BY", "ORDER", "ASC", "DESC",
        "COUNT", "SUM", "AVG", "MIN", "MAX", "COALESCE", "IFNULL", "NULLIF", "CONCAT",
        "CONCAT_WS", "SUBSTRING", "TRIM", "UPPER", "LOWER", "LENGTH", "CHAR_LENGTH",
        "NOW", "CURDATE", "CURTIME", "DATE_ADD", "DATE_SUB", "DATEDIFF", "UNIX_TIMESTAMP",
        "FROM_UNIXTIME", "IF", "CASE WHEN", "CAST", "CONVERT", "JSON_EXTRACT", "GROUP_CONCAT",
        "INSERT", "REPLACE", "LOAD DATA INFILE", "START TRANSACTION", "COMMIT", "ROLLBACK",
        "SAVEPOINT", "LOCK TABLES", "UNLOCK TABLES", "ANALYZE TABLE", "OPTIMIZE TABLE",
        "CHECK TABLE", "REPAIR TABLE", "KILL", "FLUSH TABLES", "USE INDEX", "FORCE INDEX"
    };

    public static readonly string[] Functions =
    {
        "ABS", "AVG", "CEIL", "CEILING", "CHAR_LENGTH", "COALESCE", "CONCAT", "CONCAT_WS",
        "COUNT", "CURDATE", "CURRENT_DATE", "CURRENT_TIME", "CURRENT_TIMESTAMP", "CURTIME",
        "DATE", "DATE_ADD", "DATE_DIFF", "DATEDIFF", "DATE_FORMAT", "DATE_SUB", "DAY",
        "DATEDIFF", "FLOOR", "GREATEST", "GROUP_CONCAT", "HOUR", "IF", "IFNULL", "INSTR",
        "JSON_EXTRACT", "JSON_VALUE", "LEAST", "LEFT", "LENGTH", "LOWER", "LPAD", "LTRIM",
        "MAX", "MD5", "MID", "MIN", "MINUTE", "MONTH", "NOW", "NULLIF", "POSITION", "QUARTER",
        "RAND", "REPEAT", "REPLACE", "RIGHT", "ROUND", "RPAD", "RTRIM", "SECOND", "SHA1",
        "SHA2", "SIGN", "SQRT", "SUBSTRING", "SUBSTR", "SUM", "TRIM", "TRUNCATE", "UPPER",
        "UNIX_TIMESTAMP", "YEAR"
    };
}
