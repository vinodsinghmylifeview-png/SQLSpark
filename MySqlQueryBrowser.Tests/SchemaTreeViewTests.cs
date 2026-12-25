using System.Windows.Forms;
using MySqlQueryBrowser.Controls;
using Xunit;

namespace MySqlQueryBrowser.Tests;

public class SchemaTreeViewTests
{
    [Fact]
    public void TheFilterKeepsTheMatchingTable()
    {
        using SchemaTreeView tree = CreateTree(out _);

        tree.Filter = "orders";

        Assert.Contains(Names(tree), name => name == "orders");
        Assert.DoesNotContain(Names(tree), name => name == "customers");
    }

    [Fact]
    public void TheFilterFindsAProcedure()
    {
        using SchemaTreeView tree = CreateTree(out _);

        tree.Filter = "adjust";

        Assert.Contains(Names(tree), name => name == "adjust_values");
    }

    [Fact]
    public void TheFilterFindsAFunction()
    {
        using SchemaTreeView tree = CreateTree(out _);

        tree.Filter = "total_tax";

        Assert.Contains(Names(tree), name => name == "total_tax");
    }

    [Fact]
    public void TheFilterKeepsTheBranchesThatLeadToAMatch()
    {
        using SchemaTreeView tree = CreateTree(out _);

        tree.Filter = "adjust";

        List<string> names = Names(tree);

        Assert.Contains("sales", names);
        Assert.Contains("Stored Procedures", names);
    }

    [Fact]
    public void ClearingTheFilterBringsEveryNodeBack()
    {
        using SchemaTreeView tree = CreateTree(out _);

        tree.Filter = "orders";
        tree.Filter = "adjust";
        tree.Filter = string.Empty;

        List<string> names = Names(tree);

        Assert.Contains("orders", names);
        Assert.Contains("customers", names);
        Assert.Contains("adjust_values", names);
        Assert.Contains("total_tax", names);
    }

    [Fact]
    public void ANarrowerFilterKeepsTheTreeSmall()
    {
        using SchemaTreeView tree = CreateTree(out _);

        tree.Filter = "orders";
        int afterFirstFilter = tree.Nodes.Cast<TreeNode>().Sum(node => CountNodes(node));

        tree.Filter = "customer_support";

        int afterSecondFilter = tree.Nodes.Cast<TreeNode>().Sum(node => CountNodes(node));

        // The tree must not grow again when the filter is narrowed, otherwise the
        // scroll bar moves up and down while the user types.
        Assert.True(afterSecondFilter <= afterFirstFilter);
    }

    [Fact]
    public void AWiderFilterFindsTheNodeAgain()
    {
        using SchemaTreeView tree = CreateTree(out _);

        tree.Filter = "customer_support";
        Assert.DoesNotContain(Names(tree), name => name == "customers");

        tree.Filter = "customers";

        Assert.Contains(Names(tree), name => name == "customers");
    }

    [Fact]
    public void TheViewStaysWhereItIsWhileTheFilterChanges()
    {
        using SchemaTreeView tree = CreateTree(out _);
        using Form host = new() { Width = 400, Height = 300, ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new Point(-2000, -2000) };
        host.Controls.Add(tree);
        host.Show();
        Application.DoEvents();

        var database = new TreeNode("sales") { Tag = SchemaNodeTags.Database };
        var tables = new TreeNode("Tables") { Tag = SchemaNodeTags.Folder };

        for (int i = 0; i < 200; i++)
        {
            tables.Nodes.Add(new TreeNode($"orders_{i:D3}") { Tag = SchemaNodeTags.Table });
        }

        database.Nodes.Add(tables);
        tree.Nodes.Add(database);
        tree.ExpandAll();
        Application.DoEvents();

        TreeNode anchor = tables.Nodes[100];
        tree.TopNode = anchor;
        Application.DoEvents();

        tree.Filter = "orders_1";
        Application.DoEvents();

        // The node that was at the top is still visible, so the view stays there
        // instead of jumping.
        Assert.Equal(anchor, tree.TopNode);
    }

    private static SchemaTreeView CreateTree(out Form host)
    {
        SchemaTreeView tree = new() { Dock = DockStyle.Fill };
        host = new Form { Width = 400, Height = 300, ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new Point(-2000, -2000) };
        host.Controls.Add(tree);
        host.Show();
        Application.DoEvents();

        var database = new TreeNode("sales") { Tag = SchemaNodeTags.Database };
        var tables = new TreeNode("Tables") { Tag = SchemaNodeTags.Folder };
        var procedures = new TreeNode("Stored Procedures") { Tag = SchemaNodeTags.Folder };
        var functions = new TreeNode("Functions") { Tag = SchemaNodeTags.Folder };

        tables.Nodes.Add(new TreeNode("orders") { Tag = SchemaNodeTags.Table });
        tables.Nodes.Add(new TreeNode("customers") { Tag = SchemaNodeTags.Table });
        tables.Nodes.Add(new TreeNode("customer_support") { Tag = SchemaNodeTags.Table });
        procedures.Nodes.Add(new TreeNode("adjust_values") { Tag = SchemaNodeTags.Procedure });
        functions.Nodes.Add(new TreeNode("total_tax") { Tag = SchemaNodeTags.Function });

        database.Nodes.Add(tables);
        database.Nodes.Add(procedures);
        database.Nodes.Add(functions);

        tree.Nodes.Add(database);
        Application.DoEvents();

        return tree;
    }

    private static List<string> Names(TreeView tree)
    {
        List<string> names = new();

        foreach (TreeNode node in tree.Nodes)
        {
            AddNames(node, names);
        }

        return names;
    }

    private static void AddNames(TreeNode node, List<string> names)
    {
        names.Add(node.Text);

        foreach (TreeNode child in node.Nodes)
        {
            AddNames(child, names);
        }
    }

    private static int CountNodes(TreeNode node)
    {
        int count = 1;

        foreach (TreeNode child in node.Nodes)
        {
            count += CountNodes(child);
        }

        return count;
    }
}
