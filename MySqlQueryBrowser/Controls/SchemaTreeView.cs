using System.Drawing;
using System.Windows.Forms;
using MySqlQueryBrowser.App;

namespace MySqlQueryBrowser.Controls;

public static class SchemaNodeTags
{
    public const string Database = "Database";
    public const string Folder = "Folder";
    public const string Table = "Table";
    public const string View = "View";
    public const string Procedure = "Procedure";
    public const string Function = "Function";
    public const string Column = "Column";
    public const string Index = "Index";
    public const string ForeignKey = "ForeignKey";
    public const string Trigger = "Trigger";
}

public sealed class SchemaTreeView : TreeView, IThemedControl
{
    private readonly List<(TreeNode Parent, TreeNode Node, int Index)> _stash = new();
    private readonly Dictionary<TreeNode, bool> _expansionBeforeFilter = new();
    private string _filter = string.Empty;
    private bool _filterActive;


    public SchemaTreeView()
    {
        DrawMode = TreeViewDrawMode.OwnerDrawText;
        BorderStyle = BorderStyle.None;
        HideSelection = true;
        ShowLines = true;
        ShowRootLines = true;
        ShowPlusMinus = false;
        ItemHeight = 24;
        Indent = 18;
        Font = Theme.UiFont(9.25f);
    }

    public string Filter
    {
        get => _filter;
        set
        {
            _filter = value ?? string.Empty;
            ApplyFilter();
        }
    }

    public void ApplyTheme(ThemePalette palette)
    {
        BackColor = palette.SurfaceAlt;
        ForeColor = palette.Text;

        foreach (TreeNode node in AllNodes(this.Nodes))
        {
            node.BackColor = palette.SurfaceAlt;
        }

        Invalidate();
    }

    private static IEnumerable<TreeNode> AllNodes(TreeNodeCollection nodes)
    {
        foreach (TreeNode node in nodes)
        {
            yield return node;

            foreach (TreeNode child in AllNodes(node.Nodes))
            {
                yield return child;
            }
        }
    }

    protected override void OnDrawNode(DrawTreeNodeEventArgs e)
    {
        ThemePalette palette = ThemeManager.Current;
        Graphics graphics = e.Graphics;
        GraphicsUtil.SetQuality(graphics);

        e.DrawDefault = false;

        TreeNode node = e.Node!;
        bool selected = node.IsSelected && Focused;

        //if (selected)
        //{
        //    using SolidBrush selection = new(palette.AccentSoft);
        //    graphics.FillRectangle(selection, new Rectangle(0, e.Bounds.Top, Width, e.Bounds.Height));
        //}
        using (SolidBrush rowBg = new(selected ? (Focused ? palette.AccentSoft : GraphicsUtil.Mix(palette.SurfaceAlt, palette.AccentSoft, 0.6))
        : palette.SurfaceAlt))
        {
            graphics.FillRectangle(rowBg, new Rectangle(0, e.Bounds.Top, Width, e.Bounds.Height));
        }
        int x = 4 + (node.Level * Indent);

        if (node.Nodes.Count > 0)
        {
            string chevron = node.IsExpanded ? "\u2304" : "\u203a";
            TextRenderer.DrawText(
                graphics,
                chevron,
                Theme.UiFont(10f),
                new Rectangle(x, e.Bounds.Top, 14, e.Bounds.Height),
                palette.TextMuted,
                TextFormatFlags.NoPadding | TextFormatFlags.VerticalCenter);

            x += 14;
        }

        char glyph = GlyphFor(node);
        if (glyph != '\0')
        {
            TextRenderer.DrawText(
                graphics,
                glyph.ToString(),
                Theme.UiFont(10f),
                new Rectangle(x, e.Bounds.Top, 16, e.Bounds.Height),
                GlyphColor(node, palette),
                TextFormatFlags.NoPadding | TextFormatFlags.VerticalCenter);

            x += 18;
        }

        Color textColor = selected
            ? palette.Accent
            : node.Tag?.ToString() == SchemaNodeTags.Folder ? palette.TextMuted : palette.Text;

        TextRenderer.DrawText(
            graphics,
            node.Text,
            Font,
            new Rectangle(x, e.Bounds.Top, Math.Max(10, Width - x - 6), e.Bounds.Height),
            textColor,
            TextFormatFlags.NoPadding | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
    }

    private static char GlyphFor(TreeNode node)
    {
        return node.Tag?.ToString() switch
        {
            SchemaNodeTags.Database => Glyphs.Database,
            SchemaNodeTags.Table => Glyphs.Table,
            SchemaNodeTags.View => Glyphs.View,
            SchemaNodeTags.Procedure => Glyphs.Routine,
            SchemaNodeTags.Function => Glyphs.Function,
            SchemaNodeTags.Column => Glyphs.Column,
            SchemaNodeTags.Index => Glyphs.Index,
            SchemaNodeTags.ForeignKey => Glyphs.ForeignKey,
            SchemaNodeTags.Trigger => Glyphs.Trigger,
            _ => '\0'
        };
    }

    private static Color GlyphColor(TreeNode node, ThemePalette palette)
    {
        return node.Tag?.ToString() switch
        {
            SchemaNodeTags.Database => palette.Accent,
            SchemaNodeTags.Table => palette.TextMuted,
            SchemaNodeTags.View => palette.Success,
            SchemaNodeTags.Procedure => palette.Warning,
            SchemaNodeTags.Function => palette.Warning,
            _ => palette.TextMuted
        };
    }

    public void ApplyFilter()
    {
        bool filtering = _filter.Length > 0;

        if (filtering && !_filterActive)
        {
            RememberExpansion();
        }
        else if (!filtering && _filterActive)
        {
            RestoreExpansion();
        }

        _filterActive = filtering;

        // The node at the top of the view is restored afterwards, so that the tree
        // does not jump while the filter changes.
        TreeNode? anchor = IsHandleCreated ? TopNode : null;

        BeginUpdate();
        try
        {
            if (filtering)
            {
                // Only the nodes that match again are put back. Restoring all of them
                // on every keystroke made the tree grow and shrink, which moved the
                // scroll bar up and down while the user was typing.
                RestoreStashed(ContainsMatch);

                HashSet<TreeNode> keep = new();
                ComputeKeep(this.Nodes, _filter, keep, false);
                ExpandMatches(this.Nodes, keep);
                RemoveUnkept(this.Nodes, keep);
            }
            else
            {
                RestoreStashed(null);
            }
        }
        finally
        {
            EndUpdate();
        }

        if (IsHandleCreated)
        {
            if (anchor is not null && IsVisible(anchor))
            {
                // The node that was at the top is still there, so the view stays where
                // the user left it.
                TopNode = anchor;
            }
            else
            {
                // The node is gone, the view moves to the first result instead of
                // jumping to the end of the shortened list.
                TreeNode? first = this.Nodes.Cast<TreeNode>().FirstOrDefault(node => IsVisible(node));

                if (first is not null)
                {
                    TopNode = first;
                }
            }
        }
    }

    /// <summary>Tells whether a node is shown, which requires expanded parents.</summary>
    private static bool IsVisible(TreeNode node)
    {
        TreeNode? parent = node.Parent;

        while (parent is not null)
        {
            if (!parent.IsExpanded)
            {
                return false;
            }

            parent = parent.Parent;
        }

        return true;
    }

    private static bool ComputeKeep(TreeNodeCollection nodes, string filter, HashSet<TreeNode> keep, bool forceKeep)
    {
        bool any = false;

        foreach (TreeNode node in nodes)
        {
            bool self = forceKeep || node.Text.Contains(filter, StringComparison.OrdinalIgnoreCase);
            bool child = ComputeKeep(node.Nodes, filter, keep, self);

            if (self || child)
            {
                keep.Add(node);
                any = true;
            }
        }

        return any;
    }

    private void RemoveUnkept(TreeNodeCollection nodes, HashSet<TreeNode> keep)
    {
        List<(TreeNode Node, TreeNode? Parent, int Index)> removed = new();

        foreach (TreeNode node in nodes.Cast<TreeNode>().ToList())
        {
            if (!keep.Contains(node))
            {
                removed.Add((node, node.Parent, node.Parent is null ? 0 : node.Index));
            }
            else
            {
                RemoveUnkept(node.Nodes, keep);
            }
        }

        // The nodes are removed after the whole level has been inspected, so that the
        // recorded index is the position the node had before the filter was applied.
        foreach ((TreeNode node, TreeNode? parent, int index) in removed)
        {
            if (parent is null)
            {
                // The databases are the roots of the tree and always stay visible.
                continue;
            }

            _stash.Add((parent, node, index));
            parent.Nodes.Remove(node);
        }
    }

    /// <summary>
    /// Puts the hidden nodes back. When a predicate is given, only the nodes it accepts
    /// are restored, which keeps the tree from growing and shrinking on every
    /// keystroke.
    /// </summary>
    private void RestoreStashed(Func<TreeNode, bool>? predicate)
    {
        bool progress = true;

        while (progress)
        {
            progress = false;

            foreach ((TreeNode parent, TreeNode node, int index) in _stash.ToList())
            {
                if (parent is null)
                {
                    continue;
                }

                if (parent.TreeView is null)
                {
                    // The parent is hidden as well, it is restored in a later pass.
                    continue;
                }

                if (predicate is not null && !predicate(node))
                {
                    continue;
                }

                int target = Math.Min(index, parent.Nodes.Count);
                parent.Nodes.Insert(target, node);
                _stash.RemoveAll(entry => ReferenceEquals(entry.Node, node));
                progress = true;
            }
        }

        if (predicate is null)
        {
            _stash.Clear();
        }
    }

    /// <summary>
    /// Tells whether the node matches the filter itself or contains a node that does.
    /// </summary>
    private bool ContainsMatch(TreeNode node)
    {
        if (node.Text.Contains(_filter, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        foreach (TreeNode child in node.Nodes)
        {
            if (ContainsMatch(child))
            {
                return true;
            }
        }

        return false;
    }


    /// <summary>Expands the branches that lead to a match so that it can be seen.</summary>
    private static void ExpandMatches(TreeNodeCollection nodes, HashSet<TreeNode> keep)
    {
        foreach (TreeNode node in nodes)
        {
            if (keep.Contains(node) && node.Nodes.Count > 0)
            {
                node.Expand();
            }

            ExpandMatches(node.Nodes, keep);
        }
    }

    private void RememberExpansion()
    {
        _expansionBeforeFilter.Clear();

        foreach (TreeNode node in AllNodes(this.Nodes))
        {
            _expansionBeforeFilter[node] = node.IsExpanded;
        }
    }

    private void RestoreExpansion()
    {
        foreach ((TreeNode node, bool expanded) in _expansionBeforeFilter.ToList())
        {
            if (expanded)
            {
                node.Expand();
            }
            else
            {
                node.Collapse();
            }
        }

        _expansionBeforeFilter.Clear();
    }
    public int CountNodes()
    {
        int count = 0;
        CountNodes(this.Nodes, ref count);
        return count;
    }

    private static void CountNodes(TreeNodeCollection nodes, ref int count)
    {
        foreach (TreeNode node in nodes)
        {
            count++;
            CountNodes(node.Nodes, ref count);
        }
    }
}

