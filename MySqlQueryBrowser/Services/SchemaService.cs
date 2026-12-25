using System.Data;
using MySqlConnector;

namespace MySqlQueryBrowser.Services;

public static class SchemaObjectKind
{
    public const string Table = "Table";
    public const string View = "View";
    public const string Procedure = "Procedure";
    public const string Function = "Function";
}

public sealed record SchemaObject(string Name, string Kind);

public sealed record ColumnInfo(
    string Name,
    string DataType,
    bool Nullable,
    string? DefaultValue,
    string Extra,
    string Key,
    string? Collation,
    long? CharacterMaxLength,
    string? Comment);

public sealed record IndexInfo(string Name, bool Unique, string Columns, string IndexType);

public sealed record ForeignKeyInfo(
    string Name,
    string Columns,
    string ReferencedTable,
    string ReferencedColumns,
    string UpdateRule,
    string DeleteRule);

public sealed record TriggerInfo(string Name, string Event, string Timing, string Statement);

public sealed record TableDataPage(
    DataTable Table,
    long TotalRows,
    int Offset,
    int PageSize);

public sealed class SchemaService
{
    public async Task<List<string>> GetDatabasesAsync(MySqlConnection connection, CancellationToken cancellationToken = default)
    {
        List<string> databases = new();

        await using var command = new MySqlCommand("SHOW DATABASES;", connection);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);

        while (await reader.ReadAsync(cancellationToken))
        {
            string name = reader.GetString(0);
            if (!string.Equals(name, "information_schema", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(name, "performance_schema", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(name, "mysql", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(name, "sys", StringComparison.OrdinalIgnoreCase))
            {
                databases.Add(name);
            }
        }

        return databases;
    }

    public async Task<List<SchemaObject>> GetTablesAsync(
        MySqlConnection connection,
        string database,
        CancellationToken cancellationToken = default)
    {
        const string sql = @"SELECT TABLE_NAME, TABLE_TYPE
                            FROM information_schema.TABLES
                            WHERE TABLE_SCHEMA = @db
                            ORDER BY TABLE_NAME;";

        List<SchemaObject> objects = new();

        await using var command = new MySqlCommand(sql, connection);
        command.Parameters.AddWithValue("@db", database);

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            string name = reader.GetString(0);
            string type = reader.IsDBNull(1) ? string.Empty : reader.GetString(1);
            objects.Add(new SchemaObject(name, type.Contains("VIEW", StringComparison.OrdinalIgnoreCase)
                ? SchemaObjectKind.View
                : SchemaObjectKind.Table));
        }

        return objects;
    }

    public async Task<List<SchemaObject>> GetRoutinesAsync(
        MySqlConnection connection,
        string database,
        CancellationToken cancellationToken = default)
    {
        const string sql = @"SELECT ROUTINE_NAME, ROUTINE_TYPE
                            FROM information_schema.ROUTINES
                            WHERE ROUTINE_SCHEMA = @db
                            ORDER BY ROUTINE_NAME;";

        List<SchemaObject> objects = new();

        await using var command = new MySqlCommand(sql, connection);
        command.Parameters.AddWithValue("@db", database);

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            string name = reader.GetString(0);
            string type = reader.IsDBNull(1) ? string.Empty : reader.GetString(1);
            objects.Add(new SchemaObject(name, type.Equals("FUNCTION", StringComparison.OrdinalIgnoreCase)
                ? SchemaObjectKind.Function
                : SchemaObjectKind.Procedure));
        }

        return objects;
    }

    public async Task<List<ColumnInfo>> GetColumnsAsync(
        MySqlConnection connection,
        string database,
        string table,
        CancellationToken cancellationToken = default)
    {
        const string sql = @"SELECT COLUMN_NAME, DATA_TYPE, IS_NULLABLE, COLUMN_DEFAULT, EXTRA,
                                   COLUMN_KEY, COLLATION_NAME, CHARACTER_MAXIMUM_LENGTH, COLUMN_COMMENT
                            FROM information_schema.COLUMNS
                            WHERE TABLE_SCHEMA = @db AND TABLE_NAME = @table
                            ORDER BY ORDINAL_POSITION;";

        List<ColumnInfo> columns = new();

        await using var command = new MySqlCommand(sql, connection);
        command.Parameters.AddWithValue("@db", database);
        command.Parameters.AddWithValue("@table", table);

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            columns.Add(new ColumnInfo(
                reader.GetString(0),
                reader.GetString(1),
                reader.IsDBNull(2) || reader.GetString(2).Equals("YES", StringComparison.OrdinalIgnoreCase),
                reader.IsDBNull(3) ? null : reader.GetValue(3).ToString(),
                reader.IsDBNull(4) ? string.Empty : reader.GetString(4),
                reader.IsDBNull(5) ? string.Empty : reader.GetString(5),
                reader.IsDBNull(6) ? null : reader.GetString(6),
                reader.IsDBNull(7) ? null : Convert.ToInt64(reader.GetValue(7)),
                reader.IsDBNull(8) ? null : reader.GetString(8)));
        }

        return columns;
    }

    public async Task<List<IndexInfo>> GetIndexesAsync(
        MySqlConnection connection,
        string database,
        string table,
        CancellationToken cancellationToken = default)
    {
        const string sql = @"SELECT INDEX_NAME, NON_UNIQUE, SEQ_IN_INDEX, COLUMN_NAME, INDEX_TYPE
                            FROM information_schema.STATISTICS
                            WHERE TABLE_SCHEMA = @db AND TABLE_NAME = @table
                            ORDER BY INDEX_NAME, SEQ_IN_INDEX;";

        Dictionary<string, (bool Unique, string Type, List<string> Columns)> grouped = new(StringComparer.OrdinalIgnoreCase);

        await using var command = new MySqlCommand(sql, connection);
        command.Parameters.AddWithValue("@db", database);
        command.Parameters.AddWithValue("@table", table);

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            string name = reader.GetString(0);
            bool unique = reader.GetInt32(1) == 0;
            string column = reader.IsDBNull(3) ? string.Empty : reader.GetString(3);
            string type = reader.IsDBNull(4) ? string.Empty : reader.GetString(4);

            if (!grouped.TryGetValue(name, out (bool Unique, string Type, List<string> Columns) entry))
            {
                entry = (unique, type, new List<string>());
                grouped[name] = entry;
            }

            entry.Columns.Add(column);
            grouped[name] = entry;
        }

        List<IndexInfo> indexes = new();
        foreach (KeyValuePair<string, (bool Unique, string Type, List<string> Columns)> pair in grouped)
        {
            indexes.Add(new IndexInfo(pair.Key, pair.Value.Unique, string.Join(", ", pair.Value.Columns), pair.Value.Type));
        }

        return indexes;
    }

    /// <summary>
    /// Returns the parameters of a stored routine. The
    /// <c>information_schema.PARAMETERS</c> view only exists from MySQL 5.5, so on
    /// older servers the parameter list is parsed from <c>SHOW CREATE</c> instead.
    /// </summary>
    public async Task<List<RoutineParameter>> GetRoutineParametersAsync(
        MySqlConnection connection,
        string database,
        string routine,
        bool isProcedure,
        CancellationToken cancellationToken = default)
    {
        const string sql = @"SELECT PARAMETER_NAME, DATA_TYPE, PARAMETER_MODE
                            FROM information_schema.PARAMETERS
                            WHERE SPECIFIC_SCHEMA = @db
                              AND SPECIFIC_NAME = @routine
                              AND PARAMETER_NAME IS NOT NULL
                            ORDER BY ORDINAL_POSITION;";

        try
        {
            List<RoutineParameter> parameters = new();

            await using var command = new MySqlCommand(sql, connection);
            command.Parameters.AddWithValue("@db", database);
            command.Parameters.AddWithValue("@routine", routine);

            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                string name = reader.GetString(0);
                string dataType = reader.IsDBNull(1) ? "varchar" : reader.GetString(1).ToLowerInvariant();
                string mode = reader.IsDBNull(2) ? "IN" : reader.GetString(2).ToUpperInvariant();

                parameters.Add(new RoutineParameter(name, dataType, mode));
            }

            return parameters;
        }
        catch (MySqlException)
        {
            // The view does not exist on this server - fall back to SHOW CREATE.
        }

        string createSql = await GetRoutineCreateSqlAsync(connection, database, routine, isProcedure, cancellationToken);

        return RoutineParameterParser.Parse(createSql, routine);
    }

    /// <summary>
    /// Runs <c>SHOW CREATE PROCEDURE/FUNCTION</c> and returns the DDL. The column
    /// holding the DDL differs between server versions, so it is located by name.
    /// </summary>
    public async Task<string> GetRoutineCreateSqlAsync(
        MySqlConnection connection,
        string database,
        string routine,
        bool isProcedure,
        CancellationToken cancellationToken = default)
    {
        string qualified = $"`{Escape(database)}`.`{Escape(routine)}`";
        string commandText = isProcedure
            ? $"SHOW CREATE PROCEDURE {qualified};"
            : $"SHOW CREATE FUNCTION {qualified};";

        await using var command = new MySqlCommand(commandText, connection);

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);

        if (!await reader.ReadAsync(cancellationToken))
        {
            return string.Empty;
        }

        int column = -1;

        for (int i = 0; i < reader.FieldCount; i++)
        {
            string name = reader.GetName(i);

            if (name.StartsWith("Create ", StringComparison.OrdinalIgnoreCase))
            {
                column = i;
                break;
            }
        }

        if (column < 0)
        {
            column = Math.Min(1, reader.FieldCount - 1);
        }

        return reader.IsDBNull(column) ? string.Empty : reader.GetString(column);
    }

    public async Task<List<ForeignKeyInfo>> GetForeignKeysAsync(
        MySqlConnection connection,
        string database,
        string table,
        CancellationToken cancellationToken = default)
    {
        // Built only from KEY_COLUMN_USAGE: REFERENTIAL_CONSTRAINTS does not exist on
        // MySQL 5.0, and UPDATE_RULE / DELETE_RULE are not available there either.
        const string sql = @"SELECT kcu.CONSTRAINT_NAME,
                                   GROUP_CONCAT(kcu.COLUMN_NAME ORDER BY kcu.ORDINAL_POSITION SEPARATOR ', '),
                                   kcu.REFERENCED_TABLE_NAME,
                                   GROUP_CONCAT(kcu.REFERENCED_COLUMN_NAME ORDER BY kcu.ORDINAL_POSITION SEPARATOR ', ')
                            FROM information_schema.KEY_COLUMN_USAGE kcu
                            WHERE kcu.TABLE_SCHEMA = @db
                              AND kcu.TABLE_NAME = @table
                              AND kcu.REFERENCED_TABLE_NAME IS NOT NULL
                            GROUP BY kcu.CONSTRAINT_NAME, kcu.REFERENCED_TABLE_NAME
                            ORDER BY kcu.CONSTRAINT_NAME;";

        List<(string Name, string Columns, string ReferencedTable, string ReferencedColumns)> raw = new();

        await using (var command = new MySqlCommand(sql, connection))
        {
            command.Parameters.AddWithValue("@db", database);
            command.Parameters.AddWithValue("@table", table);

            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                raw.Add((
                    reader.GetString(0),
                    reader.IsDBNull(1) ? string.Empty : reader.GetString(1),
                    reader.IsDBNull(2) ? string.Empty : reader.GetString(2),
                    reader.IsDBNull(3) ? string.Empty : reader.GetString(3)));
            }
        }

        Dictionary<string, (string Update, string Delete)> rules = await TryLoadForeignKeyRulesAsync(connection, database, cancellationToken);

        List<ForeignKeyInfo> keys = new();

        foreach ((string name, string columns, string referencedTable, string referencedColumns) in raw)
        {
            rules.TryGetValue(name, out (string Update, string Delete) rule);
            keys.Add(new ForeignKeyInfo(name, columns, referencedTable, referencedColumns, rule.Update, rule.Delete));
        }

        return keys;
    }

    /// <summary>
    /// Reads ON UPDATE / ON DELETE rules when the server exposes them. MySQL 5.0 has no
    /// REFERENTIAL_CONSTRAINTS view, so this is best effort and never fatal.
    /// </summary>
    private static async Task<Dictionary<string, (string Update, string Delete)>> TryLoadForeignKeyRulesAsync(
        MySqlConnection connection,
        string database,
        CancellationToken cancellationToken)
    {
        Dictionary<string, (string Update, string Delete)> rules = new(StringComparer.OrdinalIgnoreCase);

        try
        {
            const string sql = @"SELECT CONSTRAINT_NAME, UPDATE_RULE, DELETE_RULE
                                FROM information_schema.REFERENTIAL_CONSTRAINTS
                                WHERE CONSTRAINT_SCHEMA = @db;";

            await using var command = new MySqlCommand(sql, connection);
            command.Parameters.AddWithValue("@db", database);

            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                string name = reader.GetString(0);
                string update = reader.IsDBNull(1) ? string.Empty : reader.GetString(1);
                string delete = reader.IsDBNull(2) ? string.Empty : reader.GetString(2);
                rules[name] = (update, delete);
            }
        }
        catch (MySqlException)
        {
            // The view is unavailable on this server version; rules are simply omitted.
        }
        catch (InvalidOperationException)
        {
            // The connection can only serve one command at a time.
        }

        return rules;
    }

    public async Task<List<TriggerInfo>> GetTriggersAsync(
        MySqlConnection connection,
        string database,
        string table,
        CancellationToken cancellationToken = default)
    {
        const string sql = @"SELECT TRIGGER_NAME, EVENT_MANIPULATION, ACTION_TIMING, ACTION_STATEMENT
                            FROM information_schema.TRIGGERS
                            WHERE TRIGGER_SCHEMA = @db AND EVENT_OBJECT_TABLE = @table
                            ORDER BY TRIGGER_NAME;";

        List<TriggerInfo> triggers = new();

        await using var command = new MySqlCommand(sql, connection);
        command.Parameters.AddWithValue("@db", database);
        command.Parameters.AddWithValue("@table", table);

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            triggers.Add(new TriggerInfo(
                reader.GetString(0),
                reader.IsDBNull(1) ? string.Empty : reader.GetString(1),
                reader.IsDBNull(2) ? string.Empty : reader.GetString(2),
                reader.IsDBNull(3) ? string.Empty : reader.GetString(3)));
        }

        return triggers;
    }

    public async Task<long> CountRowsAsync(
        MySqlConnection connection,
        string database,
        string table,
        CancellationToken cancellationToken = default)
    {
        await using var command = new MySqlCommand(
            $"SELECT COUNT(*) FROM `{Escape(database)}`.`{Escape(table)}`;", connection);
        object? result = await command.ExecuteScalarAsync(cancellationToken);
        return result is null or DBNull ? 0 : Convert.ToInt64(result);
    }

    public async Task<TableDataPage> GetTableDataAsync(
        MySqlConnection connection,
        string database,
        string table,
        int offset,
        int pageSize,
        string? orderBy = null,
        string? whereClause = null,
        CancellationToken cancellationToken = default)
    {
        long total = await CountRowsAsync(connection, database, table, cancellationToken);

        string sql = $"SELECT * FROM `{Escape(database)}`.`{Escape(table)}`";
        if (!string.IsNullOrWhiteSpace(whereClause))
        {
            sql += $" WHERE {whereClause}";
        }

        if (!string.IsNullOrWhiteSpace(orderBy))
        {
            sql += $" ORDER BY {orderBy}";
        }

        sql += $" LIMIT {pageSize} OFFSET {offset};";

        DataTable dataTable = new();
        await using var command = new MySqlCommand(sql, connection);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        dataTable.Load(reader);

        return new TableDataPage(dataTable, total, offset, pageSize);
    }

    public async Task<int> UpdateRowAsync(
        MySqlConnection connection,
        string database,
        string table,
        IReadOnlyDictionary<string, object?> primaryKeyValues,
        IReadOnlyDictionary<string, object?> changedValues,
        CancellationToken cancellationToken = default)
    {
        if (changedValues.Count == 0)
        {
            return 0;
        }

        List<string> assignments = new();
        using MySqlCommand command = connection.CreateCommand();

        foreach (KeyValuePair<string, object?> pair in changedValues)
        {
            string parameter = "@v_" + pair.Key;
            assignments.Add($"`{Escape(pair.Key)}` = {parameter}");
            command.Parameters.AddWithValue(parameter, pair.Value ?? DBNull.Value);
        }

        List<string> predicates = new();
        foreach (KeyValuePair<string, object?> pair in primaryKeyValues)
        {
            string parameter = "@k_" + pair.Key;
            predicates.Add($"`{Escape(pair.Key)}` = {parameter}");
            command.Parameters.AddWithValue(parameter, pair.Value ?? DBNull.Value);
        }

        command.CommandText = $"UPDATE `{Escape(database)}`.`{Escape(table)}` SET {string.Join(", ", assignments)} WHERE {string.Join(" AND ", predicates)};";
        command.CommandTimeout = 60;

        try
        {
            return await command.ExecuteNonQueryAsync(cancellationToken);
        }
        finally
        {
            await command.DisposeAsync();
        }
    }

    public async Task<int> DeleteRowAsync(
        MySqlConnection connection,
        string database,
        string table,
        IReadOnlyDictionary<string, object?> primaryKeyValues,
        CancellationToken cancellationToken = default)
    {
        if (primaryKeyValues.Count == 0)
        {
            return 0;
        }

        List<string> predicates = new();
        using MySqlCommand command = connection.CreateCommand();

        foreach (KeyValuePair<string, object?> pair in primaryKeyValues)
        {
            string parameter = "@k_" + pair.Key;
            predicates.Add($"`{Escape(pair.Key)}` = {parameter}");
            command.Parameters.AddWithValue(parameter, pair.Value ?? DBNull.Value);
        }

        command.CommandText = $"DELETE FROM `{Escape(database)}`.`{Escape(table)}` WHERE {string.Join(" AND ", predicates)};";
        command.CommandTimeout = 60;

        try
        {
            return await command.ExecuteNonQueryAsync(cancellationToken);
        }
        finally
        {
            await command.DisposeAsync();
        }
    }

    public async Task<int> InsertRowAsync(
        MySqlConnection connection,
        string database,
        string table,
        IReadOnlyDictionary<string, object?> values,
        CancellationToken cancellationToken = default)
    {
        List<string> columns = new();
        List<string> parameters = new();
        using MySqlCommand command = connection.CreateCommand();

        foreach (KeyValuePair<string, object?> pair in values)
        {
            string parameter = "@v_" + pair.Key;
            columns.Add($"`{Escape(pair.Key)}`");
            parameters.Add(parameter);
            command.Parameters.AddWithValue(parameter, pair.Value ?? DBNull.Value);
        }

        command.CommandText = $"INSERT INTO `{Escape(database)}`.`{Escape(table)}` ({string.Join(", ", columns)}) VALUES ({string.Join(", ", parameters)});";
        command.CommandTimeout = 60;

        try
        {
            return await command.ExecuteNonQueryAsync(cancellationToken);
        }
        finally
        {
            await command.DisposeAsync();
        }
    }

    public async Task<EditableTableDefinition> GetTableDefinitionAsync(
        MySqlConnection connection,
        string database,
        string table,
        CancellationToken cancellationToken = default)
    {
        var definition = new EditableTableDefinition
        {
            Database = database,
            TableName = table
        };

        const string tableSql = @"SELECT ENGINE, TABLE_COLLATION, AUTO_INCREMENT, ROW_FORMAT, TABLE_COMMENT
                                  FROM information_schema.TABLES
                                  WHERE TABLE_SCHEMA = @db AND TABLE_NAME = @table;";

        await using (var command = new MySqlCommand(tableSql, connection))
        {
            command.Parameters.AddWithValue("@db", database);
            command.Parameters.AddWithValue("@table", table);

            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            if (await reader.ReadAsync(cancellationToken))
            {
                string collation = reader.IsDBNull(1) ? string.Empty : reader.GetString(1);
                int underscore = collation.IndexOf('_', StringComparison.Ordinal);
                string charset = underscore > 0 ? collation[..underscore] : collation;

                definition.Options = new EditableTableOptions
                {
                    Engine = reader.IsDBNull(0) ? "InnoDB" : reader.GetString(0),
                    Charset = charset,
                    Collation = collation,
                    AutoIncrement = reader.IsDBNull(2) ? string.Empty : reader.GetValue(2).ToString() ?? string.Empty,
                    RowFormat = reader.IsDBNull(3) ? "DEFAULT" : reader.GetString(3).ToUpperInvariant(),
                    Comment = reader.IsDBNull(4) ? string.Empty : reader.GetString(4)
                };
            }
        }

        const string colSql = @"SELECT COLUMN_NAME, COLUMN_TYPE, IS_NULLABLE, COLUMN_DEFAULT,
                                       EXTRA, COLUMN_KEY, COLLATION_NAME, COLUMN_COMMENT
                                FROM information_schema.COLUMNS
                                WHERE TABLE_SCHEMA = @db AND TABLE_NAME = @table
                                ORDER BY ORDINAL_POSITION;";

        await using (var command = new MySqlCommand(colSql, connection))
        {
            command.Parameters.AddWithValue("@db", database);
            command.Parameters.AddWithValue("@table", table);

            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                string name = reader.GetString(0);
                string columnType = reader.IsDBNull(1) ? "VARCHAR(255)" : reader.GetString(1);
                bool notNull = !reader.IsDBNull(2) && reader.GetString(2).Equals("NO", StringComparison.OrdinalIgnoreCase);
                string defaultVal = reader.IsDBNull(3) ? string.Empty : reader.GetValue(3).ToString() ?? string.Empty;
                string extra = reader.IsDBNull(4) ? string.Empty : reader.GetString(4);
                string key = reader.IsDBNull(5) ? string.Empty : reader.GetString(5);
                string collation = reader.IsDBNull(6) ? string.Empty : reader.GetString(6);
                string comment = reader.IsDBNull(7) ? string.Empty : reader.GetString(7);

                bool unsigned = columnType.Contains("unsigned", StringComparison.OrdinalIgnoreCase);
                bool zerofill = columnType.Contains("zerofill", StringComparison.OrdinalIgnoreCase);

                string cleanType = columnType
                    .Replace(" unsigned", string.Empty, StringComparison.OrdinalIgnoreCase)
                    .Replace(" zerofill", string.Empty, StringComparison.OrdinalIgnoreCase)
                    .Trim();

                definition.Columns.Add(new EditableColumn
                {
                    OriginalName = name,
                    Name = name,
                    DataType = cleanType,
                    PrimaryKey = key.Equals("PRI", StringComparison.OrdinalIgnoreCase),
                    NotNull = notNull,
                    Unsigned = unsigned,
                    Zerofill = zerofill,
                    AutoIncrement = extra.Contains("auto_increment", StringComparison.OrdinalIgnoreCase),
                    DefaultValue = defaultVal,
                    Collation = collation,
                    Comment = comment
                });
            }
        }

        List<IndexInfo> indexes = await GetIndexesAsync(connection, database, table, cancellationToken);
        foreach (IndexInfo idx in indexes)
        {
            if (string.Equals(idx.Name, "PRIMARY", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            string kind = idx.IndexType.Equals("FULLTEXT", StringComparison.OrdinalIgnoreCase)
                ? "FULLTEXT"
                : idx.IndexType.Equals("SPATIAL", StringComparison.OrdinalIgnoreCase)
                    ? "SPATIAL"
                    : idx.Unique ? "UNIQUE" : "INDEX";

            definition.Indexes.Add(new EditableIndex
            {
                OriginalName = idx.Name,
                Name = idx.Name,
                Kind = kind,
                Columns = idx.Columns,
                IndexType = idx.IndexType
            });
        }

        List<ForeignKeyInfo> fks = await GetForeignKeysAsync(connection, database, table, cancellationToken);
        foreach (ForeignKeyInfo fk in fks)
        {
            definition.ForeignKeys.Add(new EditableForeignKey
            {
                OriginalName = fk.Name,
                Name = fk.Name,
                Columns = fk.Columns,
                ReferencedTable = fk.ReferencedTable,
                ReferencedColumns = fk.ReferencedColumns,
                OnUpdate = fk.UpdateRule,
                OnDelete = fk.DeleteRule
            });
        }

        return definition;
    }

    public static string Escape(string identifier) => identifier.Replace("`", "``");

    public static string PlaceholderFor(string dataType) => dataType.ToLowerInvariant() switch
    {
        "int" or "tinyint" or "smallint" or "mediumint" or "bigint" or "bit" or "year" => "0",
        "decimal" or "float" or "double" or "numeric" => "0.00",
        "date" => "CURDATE()",
        "datetime" or "timestamp" => "NOW()",
        "binary" or "varbinary" or "blob" or "longblob" or "mediumblob" or "tinyblob" => "NULL",
        _ => "''"
    };
}
