using System.Threading;
using MySqlQueryBrowser.Forms;
using MySqlQueryBrowser.Services;
using Xunit;

namespace MySqlQueryBrowser.Tests;

public class TableAlterSqlBuilderTests
{
    private static EditableTableDefinition SampleTable() => new()
    {
        Database = "app",
        TableName = "orders",
        Columns =
        {
            new EditableColumn
            {
                OriginalName = "id",
                Name = "id",
                DataType = "INT",
                PrimaryKey = true,
                NotNull = true,
                Unsigned = true,
                AutoIncrement = true
            },
            new EditableColumn
            {
                OriginalName = "user_id",
                Name = "user_id",
                DataType = "INT",
                NotNull = true,
                Unsigned = true
            }
        },
        Indexes =
        {
            new EditableIndex
            {
                OriginalName = "idx_user",
                Name = "idx_user",
                Kind = "INDEX",
                Columns = "user_id",
                IndexType = "BTREE"
            }
        },
        ForeignKeys =
        {
            new EditableForeignKey
            {
                OriginalName = "fk_orders_user",
                Name = "fk_orders_user",
                Columns = "user_id",
                ReferencedTable = "users",
                ReferencedColumns = "id",
                OnUpdate = "CASCADE",
                OnDelete = "RESTRICT"
            }
        },
        Options = new EditableTableOptions
        {
            Engine = "InnoDB",
            Charset = "utf8mb4",
            Collation = "utf8mb4_unicode_ci",
            RowFormat = "DYNAMIC",
            Comment = "Customer orders"
        }
    };

    [Fact]
    public void ReturnsEmptyWhenNothingChanged()
    {
        EditableTableDefinition orig = SampleTable();
        EditableTableDefinition curr = orig.Clone();

        string sql = TableAlterSqlBuilder.Build(orig, curr);

        Assert.Equal(string.Empty, sql);
    }

    [Fact]
    public void GeneratesAddModifyRenameAndDropColumnClauses()
    {
        EditableTableDefinition orig = SampleTable();
        EditableTableDefinition curr = orig.Clone();

        // Rename + widen user_id -> customer_id
        curr.Columns[1].Name = "customer_id";
        curr.Columns[1].DataType = "BIGINT";

        // Add new column at the end
        curr.Columns.Add(new EditableColumn
        {
            Name = "total",
            DataType = "DECIMAL(10,2)",
            NotNull = true,
            DefaultValue = "0.00",
            Comment = "Order total"
        });

        string sql = TableAlterSqlBuilder.Build(orig, curr);

        Assert.Contains("ALTER TABLE `app`.`orders`", sql);
        Assert.Contains("CHANGE COLUMN `user_id` `customer_id` BIGINT UNSIGNED NOT NULL", sql);
        Assert.Contains("ADD COLUMN `total` DECIMAL(10,2) NOT NULL DEFAULT 0.00 COMMENT 'Order total' AFTER `customer_id`", sql);
    }

    [Fact]
    public void GeneratesDropColumnAndPrimaryKeyUpdate()
    {
        EditableTableDefinition orig = SampleTable();
        EditableTableDefinition curr = orig.Clone();

        curr.Columns.RemoveAt(1);
        curr.Columns[0].PrimaryKey = false;
        curr.Columns.Add(new EditableColumn
        {
            Name = "tenant_id",
            DataType = "INT",
            PrimaryKey = true,
            NotNull = true
        });

        string sql = TableAlterSqlBuilder.Build(orig, curr);

        Assert.Contains("DROP PRIMARY KEY", sql);
        Assert.Contains("DROP COLUMN `user_id`", sql);
        Assert.Contains("ADD PRIMARY KEY (`tenant_id`)", sql);
    }

    [Fact]
    public void GeneratesIndexAndForeignKeyChanges()
    {
        EditableTableDefinition orig = SampleTable();
        EditableTableDefinition curr = orig.Clone();

        curr.Indexes[0].Kind = "UNIQUE";
        curr.Indexes.Add(new EditableIndex
        {
            Name = "idx_extra",
            Kind = "INDEX",
            Columns = "id, user_id",
            IndexType = "BTREE"
        });

        curr.ForeignKeys.Clear();
        curr.ForeignKeys.Add(new EditableForeignKey
        {
            Name = "fk_orders_customer",
            Columns = "user_id",
            ReferencedTable = "customers",
            ReferencedColumns = "id",
            OnUpdate = "CASCADE",
            OnDelete = "SET NULL"
        });

        string sql = TableAlterSqlBuilder.Build(orig, curr);

        Assert.Contains("DROP FOREIGN KEY `fk_orders_user`", sql);
        Assert.Contains("DROP INDEX `idx_user`", sql);
        Assert.Contains("ADD UNIQUE INDEX `idx_user` (`user_id`) USING BTREE", sql);
        Assert.Contains("ADD INDEX `idx_extra` (`id`, `user_id`) USING BTREE", sql);
        Assert.Contains("ADD CONSTRAINT `fk_orders_customer` FOREIGN KEY (`user_id`) REFERENCES `app`.`customers` (`id`) ON DELETE SET NULL ON UPDATE CASCADE", sql);
    }

    [Fact]
    public void GeneratesTableOptionsAndRename()
    {
        EditableTableDefinition orig = SampleTable();
        EditableTableDefinition curr = orig.Clone();

        curr.TableName = "sales_orders";
        curr.Options.Engine = "MyISAM";
        curr.Options.AutoIncrement = "100";
        curr.Options.Comment = "Updated";

        string sql = TableAlterSqlBuilder.Build(orig, curr, defaultDatabase: "app");

        Assert.StartsWith("ALTER TABLE `orders`", sql);
        Assert.Contains("ENGINE=MyISAM", sql);
        Assert.Contains("AUTO_INCREMENT=100", sql);
        Assert.Contains("COMMENT='Updated'", sql);
        Assert.Contains("RENAME TO `sales_orders`", sql);
    }

    [Fact]
    public void EditTableFormLoadsDefinitionAndBuildsAlterSql()
    {
        Exception? caught = null;
        var thread = new Thread(() =>
        {
            try
            {
                using var form = new EditTableForm(new ConnectionService(), "app", "orders", "app");
                form.LoadDefinition(SampleTable());
                Assert.Equal(string.Empty, form.CurrentAlterSql);
            }
            catch (Exception ex)
            {
                caught = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        if (caught is not null)
        {
            throw new Exception("STA thread failed", caught);
        }
    }
}
