using System.Drawing;
using System.Windows.Forms;
using MySqlQueryBrowser.App;

namespace MySqlQueryBrowser.Controls;

/// <summary>
/// Hosts query tabs: a themed strip on top and the active tab's content below.
/// </summary>
public sealed class QueryTabHost : Panel
{
    private readonly ModernTabStrip _strip;
    private readonly Panel _content;
    private readonly List<Panel> _pages = new();

    public QueryTabHost()
    {
        Dock = DockStyle.Fill;
        BackColor = Color.Transparent;

        _strip = new ModernTabStrip { Dock = DockStyle.Top, Height = 34 };
        _content = new Panel { Dock = DockStyle.Fill, BackColor = Color.Transparent };

        _strip.SelectedIndexChanged += (_, _) => ShowSelected();
        _strip.TabCloseRequested += (_, e) => TabCloseRequested?.Invoke(this, e);

        Controls.Add(_content);
        Controls.Add(_strip);
    }

    public event EventHandler<TabStripEventArgs>? TabCloseRequested;

    public ModernTabStrip Strip => _strip;

    public int Count => _pages.Count;

    public IReadOnlyList<Panel> Pages => _pages;

    public int SelectedIndex => _strip.SelectedIndex;

    public Panel? SelectedPage =>
        _strip.SelectedIndex >= 0 && _strip.SelectedIndex < _pages.Count ? _pages[_strip.SelectedIndex] : null;

    public Panel AddTab(string title)
    {
        var page = new Panel { Dock = DockStyle.Fill, BackColor = ThemeManager.Current.Surface };
        _pages.Add(page);
        _strip.AddTab(title);
        _strip.SelectedIndex = _pages.Count - 1;
        ShowSelected();
        return page;
    }

    public void RemoveAt(int index)
    {
        if (index < 0 || index >= _pages.Count)
        {
            return;
        }

        Panel page = _pages[index];
        _pages.RemoveAt(index);
        _strip.RemoveAt(index);

        if (page.Parent is not null)
        {
            page.Parent.Controls.Remove(page);
        }

        page.Dispose();
        ShowSelected();
    }

    public void Clear()
    {
        foreach (Panel page in _pages)
        {
            if (page.Parent is not null)
            {
                page.Parent.Controls.Remove(page);
            }

            page.Dispose();
        }

        _pages.Clear();
        _strip.Clear();
    }

    public void SetTitle(int index, string title)
    {
        if (index < 0 || index >= _pages.Count)
        {
            return;
        }

        _pages[index].Tag = title;
        _strip.SetTitle(index, title);
    }

    public string GetTitle(int index)
    {
        if (index < 0 || index >= _pages.Count)
        {
            return string.Empty;
        }

        return _pages[index].Tag?.ToString() ?? _strip.GetTitle(index);
    }

    public void SetDirty(int index, bool dirty) => _strip.SetDirty(index, dirty);

    public int IndexOf(Panel page) => _pages.IndexOf(page);

    public Panel? PageAt(int index) => index >= 0 && index < _pages.Count ? _pages[index] : null;

    private void ShowSelected()
    {
        foreach (Panel page in _pages)
        {
            if (page.Parent is not null)
            {
                page.Parent.Controls.Remove(page);
            }
        }

        Panel? selected = SelectedPage;

        if (selected is not null)
        {
            selected.BackColor = ThemeManager.Current.Surface;
            _content.Controls.Add(selected);
            selected.BringToFront();
        }
    }

    public void ApplyTheme(ThemePalette palette)
    {
        BackColor = palette.Surface;
        _content.BackColor = palette.Surface;
        _strip.ApplyTheme(palette);

        foreach (Panel page in _pages)
        {
            page.BackColor = palette.Surface;

            foreach (SqlEditor editor in page.Controls.OfType<SqlEditor>())
            {
                editor.ApplyTheme(palette);
            }
        }
    }
}
