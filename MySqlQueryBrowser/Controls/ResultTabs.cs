using System.Data;
using System.Drawing;
using System.Windows.Forms;
using MySqlQueryBrowser.App;

namespace MySqlQueryBrowser.Controls;

public sealed class ResultTabs : UserControl, IThemedControl
{
    private sealed class ResultEntry
    {
        public DataTable? Table;

        public ResultGridView? Grid;
    }

    private readonly ModernTabStrip _strip;
    private readonly Panel _body;
    private readonly Panel _content;
    private readonly Panel _emptyState;
    private readonly Label _emptyLabel;
    private readonly Panel _caption;
    private readonly Label _captionLeft;
    private readonly ThemedButton _loadMore;
    private readonly ThemedCombo _resultPicker;
    private readonly List<ResultEntry> _entries = new();
    private bool _suppressPickerEvents;

    /// <summary>
    /// Above this many result sets the strip becomes impractical to scroll, so a
    /// picker is shown instead.
    /// </summary>
    private const int PickerThreshold = 6;

    public ResultTabs()
    {
        Dock = DockStyle.Fill;
        BackColor = Color.Transparent;

        _caption = new Panel { Dock = DockStyle.Top, Height = 30, BackColor = Color.Transparent };
        _captionLeft = new Label { Dock = DockStyle.Fill, AutoSize = false, TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(12, 0, 0, 0) };

        _resultPicker = new ThemedCombo
        {
            Dock = DockStyle.Right,
            Width = 210,
            Height = 24,
            Visible = false,
            PlaceholderText = "Jump to result…"
        };

        _resultPicker.SelectedIndexChanged += (_, _) => OnPickerSelectionChanged();

        _loadMore = new ThemedButton
        {
            Dock = DockStyle.Right,
            Width = 108,
            Height = 24,
            Text = "Load more",
            Variant = ButtonVariant.Ghost,
            Visible = false
        };

        _loadMore.Click += (_, _) => LoadMoreRequested?.Invoke(this, EventArgs.Empty);

        _caption.Controls.Add(_loadMore);
        _caption.Controls.Add(_resultPicker);
        _caption.Controls.Add(_captionLeft);

        _strip = new ModernTabStrip { Dock = DockStyle.Top, Height = 32, Visible = false };
        _strip.SelectedIndexChanged += (_, _) =>
        {
            ShowSelectedGrid();
            SyncPickerSelection();
        };
        _strip.TabCloseRequested += (_, e) => CloseResult(e.Index);

        _content = new Panel { Dock = DockStyle.Fill, BackColor = Color.Transparent };

        _emptyState = new Panel { Dock = DockStyle.Fill, BackColor = Color.Transparent };
        _emptyLabel = new Label
        {
            Dock = DockStyle.Fill,
            Text = "No results yet.\r\nPress F5 to run the query in the active tab.",
            TextAlign = ContentAlignment.MiddleCenter,
            Font = FontCache.Ui(10f)
        };
        _emptyState.Controls.Add(_emptyLabel);

        _body = new Panel { Dock = DockStyle.Fill, BackColor = Color.Transparent };
        _body.Controls.Add(_content);
        _body.Controls.Add(_emptyState);
        _emptyState.BringToFront();

        Controls.Add(_body);
        Controls.Add(_caption);
        Controls.Add(_strip);

        ApplyTheme(ThemeManager.Current);
    }

    public event EventHandler? ExportRequested;

    public event EventHandler? LoadMoreRequested;

    public int ResultCount => _entries.Count;

    public ModernTabStrip Strip => _strip;

    /// <summary>Drop-down used to jump straight to a result set.</summary>
    public ThemedCombo ResultPicker => _resultPicker;

    public ResultGridView? ActiveGrid =>
        _strip.SelectedIndex >= 0 && _strip.SelectedIndex < _entries.Count
            ? _entries[_strip.SelectedIndex].Grid
            : null;

    public void ShowResults(DataSet dataSet, string? caption, bool truncated = false)
    {
        ClearGrids();

        int index = 1;
        foreach (DataTable table in dataSet.Tables)
        {
            // Grids are created on demand: a procedure can easily return hundreds of
            // result sets and materialising them all is very expensive.
            _entries.Add(new ResultEntry { Table = table });
            _strip.AddTab($"Result {index}");
            index++;
        }

        _strip.Visible = _entries.Count > 0;
        _emptyState.Visible = _entries.Count == 0;
        _content.Visible = _entries.Count > 0;

        if (_entries.Count > 0)
        {
            _strip.SelectedIndex = 0;
        }

        ShowSelectedGrid();
        RebuildPicker();
        SetCaption(caption ?? string.Empty, string.Empty);
        _loadMore.Visible = truncated;
    }

    /// <summary>
    /// Rebuilds the "jump to result" list. Each entry shows the row count so the
    /// interesting result can be found without scrolling the strip.
    /// </summary>
    private void RebuildPicker()
    {
        _suppressPickerEvents = true;

        try
        {
            _resultPicker.Items.Clear();

            for (int i = 0; i < _entries.Count; i++)
            {
                _resultPicker.Items.Add(DescribeResult(i));
            }

            _resultPicker.Visible = _entries.Count > PickerThreshold;

            if (_strip.SelectedIndex >= 0 && _strip.SelectedIndex < _resultPicker.Items.Count)
            {
                _resultPicker.SelectedIndex = _strip.SelectedIndex;
            }
        }
        finally
        {
            _suppressPickerEvents = false;
        }
    }

    private string DescribeResult(int index)
    {
        ResultEntry entry = _entries[index];
        int rows = entry.Table?.Rows.Count ?? 0;
        int columns = entry.Table?.Columns.Count ?? 0;

        return $"Result {index + 1}  ·  {rows} row{(rows == 1 ? string.Empty : "s")}  ·  {columns} col{(columns == 1 ? string.Empty : "s")}";
    }

    private void SyncPickerSelection()
    {
        if (_suppressPickerEvents)
        {
            return;
        }

        _suppressPickerEvents = true;

        try
        {
            if (_strip.SelectedIndex >= 0 && _strip.SelectedIndex < _resultPicker.Items.Count)
            {
                _resultPicker.SelectedIndex = _strip.SelectedIndex;
            }
        }
        finally
        {
            _suppressPickerEvents = false;
        }
    }

    private void OnPickerSelectionChanged()
    {
        if (_suppressPickerEvents)
        {
            return;
        }

        int index = _resultPicker.SelectedIndex;

        if (index >= 0 && index < _entries.Count)
        {
            _strip.SelectedIndex = index;
        }
    }

    public void SetCaption(string left, string right)
    {
        _captionLeft.Text = right.Length > 0 ? $"{left}   ·   {right}" : left;
    }

    public void Clear()
    {
        ClearGrids();
        _strip.Visible = false;
        _emptyState.Visible = true;
        _content.Visible = false;
        _loadMore.Visible = false;
        _resultPicker.Visible = false;
        SetCaption(string.Empty, string.Empty);
    }

    private void ClearGrids()
    {
        foreach (ResultEntry entry in _entries)
        {
            if (entry.Grid is not null)
            {
                if (entry.Grid.Parent is not null)
                {
                    entry.Grid.Parent.Controls.Remove(entry.Grid);
                }

                entry.Grid.Dispose();
            }
        }

        _entries.Clear();
        _strip.Clear();

        _suppressPickerEvents = true;
        try
        {
            _resultPicker.Items.Clear();
        }
        finally
        {
            _suppressPickerEvents = false;
        }
    }

    private void CloseResult(int index)
    {
        if (index < 0 || index >= _entries.Count)
        {
            return;
        }

        ResultEntry entry = _entries[index];

        if (entry.Grid is not null)
        {
            if (entry.Grid.Parent is not null)
            {
                entry.Grid.Parent.Controls.Remove(entry.Grid);
            }

            entry.Grid.Dispose();
        }

        _entries.RemoveAt(index);
        _strip.RemoveAt(index);
        ShowSelectedGrid();
        RebuildPicker();
    }

    private void ShowSelectedGrid()
    {
        foreach (ResultEntry entry in _entries)
        {
            if (entry.Grid is not null && entry.Grid.Parent is not null)
            {
                entry.Grid.Parent.Controls.Remove(entry.Grid);
            }
        }

        if (_strip.SelectedIndex < 0 || _strip.SelectedIndex >= _entries.Count)
        {
            return;
        }

        ResultEntry selected = _entries[_strip.SelectedIndex];

        if (selected.Grid is null)
        {
            selected.Grid = new ResultGridView { Dock = DockStyle.Fill };
            selected.Grid.SetData(selected.Table);
            selected.Grid.ExportRequested += (_, _) => ExportRequested?.Invoke(this, EventArgs.Empty);
            selected.Grid.ApplyTheme(ThemeManager.Current);
        }

        _content.Controls.Add(selected.Grid);
        selected.Grid.BringToFront();
    }

    public void ApplyTheme(ThemePalette palette)
    {
        _captionLeft.ForeColor = palette.Text;
        _emptyLabel.ForeColor = palette.TextMuted;
        _content.BackColor = palette.Surface;
        _body.BackColor = palette.Surface;
        _strip.ApplyTheme(palette);
        _resultPicker.ApplyTheme(palette);

        foreach (ResultEntry entry in _entries)
        {
            entry.Grid?.ApplyTheme(palette);
        }
    }
}
