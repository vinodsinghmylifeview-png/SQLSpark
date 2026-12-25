using System.Drawing;
using System.Windows.Forms;
using MySqlQueryBrowser.App;
using MySqlQueryBrowser.Services;

namespace MySqlQueryBrowser.Forms;

public sealed class HistoryForm : Form
{
    private readonly HistoryService _history;
    private readonly ListBox _list;
    private readonly TextBox _filter;
    private readonly Label _detail;

    public HistoryForm(HistoryService history)
    {
        _history = history;

        Text = "Query history";
        StartPosition = FormStartPosition.CenterParent;
        MinimumSize = new Size(720, 460);
        Size = new Size(860, 560);
        Font = Theme.UiFont(9f);

        _filter = new TextBox { Dock = DockStyle.Top, Height = 28, Font = Theme.UiFont(9.5f) };
        _filter.TextChanged += (_, _) => RefreshList();

        _detail = new Label
        {
            Dock = DockStyle.Bottom,
            Height = 90,
            Font = Theme.MonoFont(9f),
            Padding = new Padding(8, 6, 8, 6)
        };

        _list = new ListBox { Dock = DockStyle.Fill, Font = Theme.MonoFont(9f) };
        _list.SelectedIndexChanged += (_, _) => UpdateDetail();
        _list.DoubleClick += (_, _) =>
        {
            if (_list.SelectedItem is HistoryItem item)
            {
                SelectedSql = item.Entry.Sql;
                DialogResult = DialogResult.OK;
                Close();
            }
        };

        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            Height = 44,
            FlowDirection = FlowDirection.RightToLeft,
            Padding = new Padding(8)
        };

        var close = new Button { Text = "Close", DialogResult = DialogResult.Cancel, Size = new Size(84, 28) };
        var load = new Button { Text = "Load", Size = new Size(84, 28) };
        load.Click += (_, _) =>
        {
            if (_list.SelectedItem is HistoryItem item)
            {
                SelectedSql = item.Entry.Sql;
                DialogResult = DialogResult.OK;
                Close();
            }
        };

        var clear = new Button { Text = "Clear all", Size = new Size(84, 28) };
        clear.Click += (_, _) =>
        {
            if (MessageBox.Show(this, "Clear the entire query history?", "History", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
            {
                _history.Clear();
                _history.Save();
                RefreshList();
            }
        };

        var remove = new Button { Text = "Remove", Size = new Size(84, 28) };
        remove.Click += (_, _) =>
        {
            if (_list.SelectedItem is HistoryItem item)
            {
                _history.Remove(item.Entry);
                _history.Save();
                RefreshList();
            }
        };

        buttons.Controls.Add(close);
        buttons.Controls.Add(load);
        buttons.Controls.Add(remove);
        buttons.Controls.Add(clear);

        Controls.Add(_list);
        Controls.Add(_detail);
        Controls.Add(buttons);
        Controls.Add(_filter);

        RefreshList();
    }

    public string? SelectedSql { get; private set; }

    private void RefreshList()
    {
        string filter = _filter.Text.Trim();

        _list.BeginUpdate();
        try
        {
            _list.Items.Clear();

            foreach (HistoryEntry entry in _history.Entries)
            {
                if (filter.Length > 0 && !entry.Sql.Contains(filter, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                _list.Items.Add(new HistoryItem(entry));
            }
        }
        finally
        {
            _list.EndUpdate();
        }

        UpdateDetail();
    }

    private void UpdateDetail()
    {
        if (_list.SelectedItem is HistoryItem item)
        {
            _detail.Text = item.Entry.Sql;
        }
        else
        {
            _detail.Text = string.Empty;
        }
    }

    private sealed class HistoryItem
    {
        public HistoryItem(HistoryEntry entry)
        {
            Entry = entry;
        }

        public HistoryEntry Entry { get; }

        public override string ToString()
        {
            string firstLine = Entry.Sql.Split('\n')[0].Trim();
            if (firstLine.Length > 90)
            {
                firstLine = firstLine[..90] + "…";
            }

            string marker = Entry.Failed ? "✖" : "✓";
            return $"{Entry.Timestamp:yyyy-MM-dd HH:mm:ss}  {marker}  {firstLine}";
        }
    }
}
