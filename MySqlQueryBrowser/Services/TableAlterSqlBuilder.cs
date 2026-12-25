using System.Text;

namespace MySqlQueryBrowser.Services;

public sealed class EditableColumn
{
    public string? OriginalName { get; set; }

    public string Name { get; set; } = string.Empty;

    public string DataType { get; set; } = "VARCHAR(255)";

    public bool PrimaryKey { get; set; }

    public bool NotNull { get; set; }

    public bool Unsigned { get; set; }

    public bool Zerofill { get; set; }

    public bool AutoIncrement { get; set; }

    public string DefaultValue { get; set; } = string.Empty;

    public string Collation { get; set; } = string.Empty;

    public string Comment { get; set; } = string.Empty;

    public EditableColumn Clone() => new()
    {
        OriginalName = OriginalName,
        Name = Name,
        DataType = DataType,
        PrimaryKey = PrimaryKey,
        NotNull = NotNull,
        Unsigned = Unsigned,
        Zerofill = Zerofill,
        AutoIncrement = AutoIncrement,
        DefaultValue = DefaultValue,
        Collation = Collation,
        Comment = Comment
    };
}

public sealed class EditableIndex
{
    public string? OriginalName { get; set; }

    public string Name { get; set; } = string.Empty;

    public string Kind { get; set; } = "INDEX"; // INDEX, UNIQUE, FULLTEXT, SPATIAL

    public string Columns { get; set; } = string.Empty;

    public string IndexType { get; set; } = "BTREE"; // BTREE, HASH, RTREE

    public EditableIndex Clone() => new()
    {
        OriginalName = OriginalName,
        Name = Name,
        Kind = Kind,
        Columns = Columns,
        IndexType = IndexType
    };
}

public sealed class EditableForeignKey
{
    public string? OriginalName { get; set; }

    public string Name { get; set; } = string.Empty;

    public string Columns { get; set; } = string.Empty;

    public string ReferencedTable { get; set; } = string.Empty;

    public string ReferencedColumns { get; set; } = string.Empty;

    public string OnUpdate { get; set; } = "RESTRICT";

    public string OnDelete { get; set; } = "RESTRICT";

    public EditableForeignKey Clone() => new()
    {
        OriginalName = OriginalName,
        Name = Name,
        Columns = Columns,
        ReferencedTable = ReferencedTable,
        ReferencedColumns = ReferencedColumns,
        OnUpdate = OnUpdate,
        OnDelete = OnDelete
    };
}

public sealed class EditableTableOptions
{
    public string Engine { get; set; } = "InnoDB";

    public string Charset { get; set; } = string.Empty;

    public string Collation { get; set; } = string.Empty;

    public string AutoIncrement { get; set; } = string.Empty;

    public string RowFormat { get; set; } = "DEFAULT";

    public string Comment { get; set; } = string.Empty;

    public EditableTableOptions Clone() => new()
    {
        Engine = Engine,
        Charset = Charset,
        Collation = Collation,
        AutoIncrement = AutoIncrement,
        RowFormat = RowFormat,
        Comment = Comment
    };
}

public sealed class EditableTableDefinition
{
    public string Database { get; set; } = string.Empty;

    public string TableName { get; set; } = string.Empty;

    public List<EditableColumn> Columns { get; set; } = new();

    public List<EditableIndex> Indexes { get; set; } = new();

    public List<EditableForeignKey> ForeignKeys { get; set; } = new();

    public EditableTableOptions Options { get; set; } = new();

    public EditableTableDefinition Clone() => new()
    {
        Database = Database,
        TableName = TableName,
        Columns = Columns.Select(c => c.Clone()).ToList(),
        Indexes = Indexes.Select(i => i.Clone()).ToList(),
        ForeignKeys = ForeignKeys.Select(fk => fk.Clone()).ToList(),
        Options = Options.Clone()
    };
}

/// <summary>
/// Builds MySQL <c>ALTER TABLE</c> statements by diffing an original
/// <see cref="EditableTableDefinition"/> against an edited copy.
/// </summary>
public static class TableAlterSqlBuilder
{
    public static string Build(
        EditableTableDefinition original,
        EditableTableDefinition current,
        string? defaultDatabase = null)
    {
        List<string> clauses = new();

        Dictionary<string, EditableColumn> origColsByOrigName = original.Columns
            .Where(c => !string.IsNullOrWhiteSpace(c.OriginalName ?? c.Name))
            .ToDictionary(c => c.OriginalName ?? c.Name, StringComparer.OrdinalIgnoreCase);

        Dictionary<string, int> origOrder = new(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < original.Columns.Count; i++)
        {
            string key = original.Columns[i].OriginalName ?? original.Columns[i].Name;
            if (!string.IsNullOrWhiteSpace(key))
            {
                origOrder[key] = i;
            }
        }

        // 1. Foreign keys to drop (before column/index changes)
        Dictionary<string, EditableForeignKey> origFks = original.ForeignKeys
            .Where(f => !string.IsNullOrWhiteSpace(f.OriginalName ?? f.Name))
            .ToDictionary(f => f.OriginalName ?? f.Name, StringComparer.OrdinalIgnoreCase);

        HashSet<string> keptFkOrigNames = new(StringComparer.OrdinalIgnoreCase);
        List<EditableForeignKey> fksToAdd = new();

        foreach (EditableForeignKey fk in current.ForeignKeys)
        {
            if (string.IsNullOrWhiteSpace(fk.Name) || string.IsNullOrWhiteSpace(fk.Columns) || string.IsNullOrWhiteSpace(fk.ReferencedTable))
            {
                continue;
            }

            if (!string.IsNullOrWhiteSpace(fk.OriginalName) && origFks.TryGetValue(fk.OriginalName, out EditableForeignKey? oldFk))
            {
                keptFkOrigNames.Add(fk.OriginalName);
                if (!ForeignKeyEquals(oldFk, fk))
                {
                    clauses.Add($"DROP FOREIGN KEY {QuoteId(oldFk.Name)}");
                    fksToAdd.Add(fk);
                }
            }
            else
            {
                fksToAdd.Add(fk);
            }
        }

        foreach (EditableForeignKey oldFk in original.ForeignKeys)
        {
            string key = oldFk.OriginalName ?? oldFk.Name;
            if (!string.IsNullOrWhiteSpace(key) && !keptFkOrigNames.Contains(key))
            {
                clauses.Add($"DROP FOREIGN KEY {QuoteId(oldFk.Name)}");
            }
        }

        // 2. Indexes to drop (non-PRIMARY; PRIMARY is handled via PK)
        Dictionary<string, EditableIndex> origIndexes = original.Indexes
            .Where(idx => !string.IsNullOrWhiteSpace(idx.OriginalName ?? idx.Name) &&
                          !string.Equals(idx.Name, "PRIMARY", StringComparison.OrdinalIgnoreCase))
            .ToDictionary(idx => idx.OriginalName ?? idx.Name, StringComparer.OrdinalIgnoreCase);

        HashSet<string> keptIdxOrigNames = new(StringComparer.OrdinalIgnoreCase);
        List<EditableIndex> indexesToAdd = new();

        foreach (EditableIndex idx in current.Indexes)
        {
            if (string.IsNullOrWhiteSpace(idx.Name) ||
                string.IsNullOrWhiteSpace(idx.Columns) ||
                string.Equals(idx.Name, "PRIMARY", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (!string.IsNullOrWhiteSpace(idx.OriginalName) && origIndexes.TryGetValue(idx.OriginalName, out EditableIndex? oldIdx))
            {
                keptIdxOrigNames.Add(idx.OriginalName);
                if (!IndexEquals(oldIdx, idx))
                {
                    clauses.Add($"DROP INDEX {QuoteId(oldIdx.Name)}");
                    indexesToAdd.Add(idx);
                }
            }
            else
            {
                indexesToAdd.Add(idx);
            }
        }

        foreach (EditableIndex oldIdx in original.Indexes)
        {
            if (string.Equals(oldIdx.Name, "PRIMARY", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            string key = oldIdx.OriginalName ?? oldIdx.Name;
            if (!string.IsNullOrWhiteSpace(key) && !keptIdxOrigNames.Contains(key))
            {
                clauses.Add($"DROP INDEX {QuoteId(oldIdx.Name)}");
            }
        }

        // 3. Primary key diff
        List<string> origPks = original.Columns.Where(c => c.PrimaryKey && !string.IsNullOrWhiteSpace(c.Name)).Select(c => c.Name).ToList();
        List<string> currPks = current.Columns.Where(c => c.PrimaryKey && !string.IsNullOrWhiteSpace(c.Name)).Select(c => c.Name).ToList();
        bool pkChanged = !origPks.SequenceEqual(currPks, StringComparer.OrdinalIgnoreCase);

        if (pkChanged && origPks.Count > 0)
        {
            clauses.Add("DROP PRIMARY KEY");
        }

        // 4. Dropped columns
        HashSet<string> keptColOrigNames = new(StringComparer.OrdinalIgnoreCase);
        foreach (EditableColumn col in current.Columns)
        {
            if (!string.IsNullOrWhiteSpace(col.OriginalName))
            {
                keptColOrigNames.Add(col.OriginalName);
            }
        }

        foreach (EditableColumn oldCol in original.Columns)
        {
            string key = oldCol.OriginalName ?? oldCol.Name;
            if (!string.IsNullOrWhiteSpace(key) && !keptColOrigNames.Contains(key))
            {
                clauses.Add($"DROP COLUMN {QuoteId(oldCol.Name)}");
            }
        }

        // 5. Added / modified / renamed / reordered columns
        for (int i = 0; i < current.Columns.Count; i++)
        {
            EditableColumn col = current.Columns[i];
            if (string.IsNullOrWhiteSpace(col.Name) || string.IsNullOrWhiteSpace(col.DataType))
            {
                continue;
            }

            string positionClause = i == 0
                ? " FIRST"
                : $" AFTER {QuoteId(current.Columns[i - 1].Name)}";

            if (!string.IsNullOrWhiteSpace(col.OriginalName) &&
                origColsByOrigName.TryGetValue(col.OriginalName, out EditableColumn? oldCol))
            {
                bool renamed = !string.Equals(oldCol.Name, col.Name, StringComparison.Ordinal);
                bool defChanged = !ColumnDefinitionEquals(oldCol, col);
                bool moved = origOrder.TryGetValue(col.OriginalName, out int oldIdx) && oldIdx != i;

                if (renamed)
                {
                    clauses.Add($"CHANGE COLUMN {QuoteId(oldCol.Name)} {BuildColumnDefinition(col)}{(moved ? positionClause : string.Empty)}");
                }
                else if (defChanged || moved)
                {
                    clauses.Add($"MODIFY COLUMN {BuildColumnDefinition(col)}{(moved ? positionClause : string.Empty)}");
                }
            }
            else
            {
                clauses.Add($"ADD COLUMN {BuildColumnDefinition(col)}{positionClause}");
            }
        }

        // 6. Add primary key if changed
        if (pkChanged && currPks.Count > 0)
        {
            clauses.Add($"ADD PRIMARY KEY ({string.Join(", ", currPks.Select(QuoteId))})");
        }

        // 7. Add indexes
        foreach (EditableIndex idx in indexesToAdd)
        {
            string kind = idx.Kind.ToUpperInvariant() switch
            {
                "UNIQUE" => "UNIQUE INDEX",
                "FULLTEXT" => "FULLTEXT INDEX",
                "SPATIAL" => "SPATIAL INDEX",
                _ => "INDEX"
            };

            string cols = FormatColumnList(idx.Columns);
            string usingClause = !string.IsNullOrWhiteSpace(idx.IndexType) &&
                                 !idx.Kind.Equals("FULLTEXT", StringComparison.OrdinalIgnoreCase) &&
                                 !idx.Kind.Equals("SPATIAL", StringComparison.OrdinalIgnoreCase)
                ? $" USING {idx.IndexType.Trim().ToUpperInvariant()}"
                : string.Empty;

            clauses.Add($"ADD {kind} {QuoteId(idx.Name)} ({cols}){usingClause}");
        }

        // 8. Add foreign keys
        foreach (EditableForeignKey fk in fksToAdd)
        {
            string cols = FormatColumnList(fk.Columns);
            string refCols = FormatColumnList(fk.ReferencedColumns);
            string refTable = QualifyReferenceTable(fk.ReferencedTable, current.Database);

            StringBuilder fkSql = new();
            fkSql.Append($"ADD CONSTRAINT {QuoteId(fk.Name)} FOREIGN KEY ({cols}) REFERENCES {refTable} ({refCols})");

            if (!string.IsNullOrWhiteSpace(fk.OnDelete))
            {
                fkSql.Append($" ON DELETE {fk.OnDelete.Trim().ToUpperInvariant()}");
            }

            if (!string.IsNullOrWhiteSpace(fk.OnUpdate))
            {
                fkSql.Append($" ON UPDATE {fk.OnUpdate.Trim().ToUpperInvariant()}");
            }

            clauses.Add(fkSql.ToString());
        }

        // 9. Table options
        EditableTableOptions o = original.Options;
        EditableTableOptions c = current.Options;

        if (!string.Equals(o.Engine, c.Engine, StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(c.Engine))
        {
            clauses.Add($"ENGINE={c.Engine.Trim()}");
        }

        if (!string.Equals(o.Charset, c.Charset, StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(c.Charset))
        {
            clauses.Add($"DEFAULT CHARACTER SET={c.Charset.Trim()}");
        }

        if (!string.Equals(o.Collation, c.Collation, StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(c.Collation))
        {
            clauses.Add($"COLLATE={c.Collation.Trim()}");
        }

        if (!string.Equals(o.AutoIncrement, c.AutoIncrement, StringComparison.OrdinalIgnoreCase) &&
            long.TryParse(c.AutoIncrement.Trim(), out long aiVal) && aiVal > 0)
        {
            clauses.Add($"AUTO_INCREMENT={aiVal}");
        }

        if (!string.Equals(o.RowFormat, c.RowFormat, StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(c.RowFormat))
        {
            clauses.Add($"ROW_FORMAT={c.RowFormat.Trim().ToUpperInvariant()}");
        }

        if (!string.Equals(o.Comment, c.Comment, StringComparison.Ordinal))
        {
            clauses.Add($"COMMENT='{EscapeSqlString(c.Comment)}'");
        }

        // 10. Table rename
        if (!string.Equals(original.TableName, current.TableName, StringComparison.Ordinal) &&
            !string.IsNullOrWhiteSpace(current.TableName))
        {
            clauses.Add($"RENAME TO {QualifyTable(current.Database, current.TableName, defaultDatabase)}");
        }

        if (clauses.Count == 0)
        {
            return string.Empty;
        }

        string targetTable = QualifyTable(original.Database, original.TableName, defaultDatabase);
        return $"ALTER TABLE {targetTable}\r\n  {string.Join(",\r\n  ", clauses)};";
    }

    internal static string BuildColumnDefinition(EditableColumn col)
    {
        StringBuilder sb = new();
        sb.Append(QuoteId(col.Name));
        sb.Append(' ');
        sb.Append(col.DataType.Trim());

        string upperType = col.DataType.ToUpperInvariant();
        if (col.Unsigned && !upperType.Contains("UNSIGNED", StringComparison.Ordinal))
        {
            sb.Append(" UNSIGNED");
        }

        if (col.Zerofill && !upperType.Contains("ZEROFILL", StringComparison.Ordinal))
        {
            sb.Append(" ZEROFILL");
        }

        if (!string.IsNullOrWhiteSpace(col.Collation) &&
            (upperType.Contains("CHAR", StringComparison.Ordinal) ||
             upperType.Contains("TEXT", StringComparison.Ordinal) ||
             upperType.Contains("ENUM", StringComparison.Ordinal) ||
             upperType.Contains("SET", StringComparison.Ordinal)))
        {
            sb.Append($" COLLATE {col.Collation.Trim()}");
        }

        sb.Append(col.NotNull ? " NOT NULL" : " NULL");

        if (col.AutoIncrement)
        {
            sb.Append(" AUTO_INCREMENT");
        }

        if (!string.IsNullOrWhiteSpace(col.DefaultValue))
        {
            sb.Append($" DEFAULT {FormatDefaultValue(col.DefaultValue)}");
        }

        if (!string.IsNullOrWhiteSpace(col.Comment))
        {
            sb.Append($" COMMENT '{EscapeSqlString(col.Comment)}'");
        }

        return sb.ToString();
    }

    private static string FormatDefaultValue(string raw)
    {
        string trimmed = raw.Trim();
        if (trimmed.Equals("NULL", StringComparison.OrdinalIgnoreCase) ||
            trimmed.Equals("CURRENT_TIMESTAMP", StringComparison.OrdinalIgnoreCase) ||
            trimmed.Equals("CURRENT_TIMESTAMP()", StringComparison.OrdinalIgnoreCase) ||
            trimmed.StartsWith("'", StringComparison.Ordinal) ||
            trimmed.StartsWith("(", StringComparison.Ordinal) ||
            double.TryParse(trimmed, out _))
        {
            return trimmed;
        }

        return $"'{EscapeSqlString(trimmed)}'";
    }

    private static bool ColumnDefinitionEquals(EditableColumn a, EditableColumn b) =>
        string.Equals(a.DataType.Trim(), b.DataType.Trim(), StringComparison.OrdinalIgnoreCase) &&
        a.NotNull == b.NotNull &&
        a.Unsigned == b.Unsigned &&
        a.Zerofill == b.Zerofill &&
        a.AutoIncrement == b.AutoIncrement &&
        string.Equals(a.DefaultValue.Trim(), b.DefaultValue.Trim(), StringComparison.Ordinal) &&
        string.Equals(a.Collation.Trim(), b.Collation.Trim(), StringComparison.OrdinalIgnoreCase) &&
        string.Equals(a.Comment, b.Comment, StringComparison.Ordinal);

    private static bool IndexEquals(EditableIndex a, EditableIndex b) =>
        string.Equals(a.Name.Trim(), b.Name.Trim(), StringComparison.OrdinalIgnoreCase) &&
        string.Equals(a.Kind.Trim(), b.Kind.Trim(), StringComparison.OrdinalIgnoreCase) &&
        string.Equals(NormalizeColumnList(a.Columns), NormalizeColumnList(b.Columns), StringComparison.OrdinalIgnoreCase) &&
        string.Equals(a.IndexType.Trim(), b.IndexType.Trim(), StringComparison.OrdinalIgnoreCase);

    private static bool ForeignKeyEquals(EditableForeignKey a, EditableForeignKey b) =>
        string.Equals(a.Name.Trim(), b.Name.Trim(), StringComparison.OrdinalIgnoreCase) &&
        string.Equals(NormalizeColumnList(a.Columns), NormalizeColumnList(b.Columns), StringComparison.OrdinalIgnoreCase) &&
        string.Equals(a.ReferencedTable.Trim(), b.ReferencedTable.Trim(), StringComparison.OrdinalIgnoreCase) &&
        string.Equals(NormalizeColumnList(a.ReferencedColumns), NormalizeColumnList(b.ReferencedColumns), StringComparison.OrdinalIgnoreCase) &&
        string.Equals(a.OnUpdate.Trim(), b.OnUpdate.Trim(), StringComparison.OrdinalIgnoreCase) &&
        string.Equals(a.OnDelete.Trim(), b.OnDelete.Trim(), StringComparison.OrdinalIgnoreCase);

    private static string NormalizeColumnList(string columns) =>
        string.Join(",", columns.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(c => c.Trim().Trim('`')));

    private static string FormatColumnList(string columns) =>
        string.Join(", ", columns.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(c => QuoteId(c.Trim().Trim('`'))));

    private static string QualifyReferenceTable(string tableRef, string currentDatabase)
    {
        string trimmed = tableRef.Trim().Trim('`');
        if (trimmed.Contains('.', StringComparison.Ordinal))
        {
            string[] parts = trimmed.Split('.', 2);
            return $"{QuoteId(parts[0].Trim('`'))}.{QuoteId(parts[1].Trim('`'))}";
        }

        return string.IsNullOrWhiteSpace(currentDatabase)
            ? QuoteId(trimmed)
            : $"{QuoteId(currentDatabase)}.{QuoteId(trimmed)}";
    }

    private static string QualifyTable(string database, string table, string? defaultDatabase)
    {
        if (string.IsNullOrWhiteSpace(database) || SqlNaming.IsDefaultDatabase(database, defaultDatabase))
        {
            return QuoteId(table);
        }

        return $"{QuoteId(database)}.{QuoteId(table)}";
    }

    private static string QuoteId(string identifier) => $"`{identifier.Replace("`", "``")}`";

    private static string EscapeSqlString(string value) => value.Replace("\\", "\\\\").Replace("'", "''");
}
