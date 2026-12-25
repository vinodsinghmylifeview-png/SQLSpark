using System.Drawing;
using System.Windows.Forms;
using MySqlQueryBrowser.App;
using MySqlQueryBrowser.Services;

namespace MySqlQueryBrowser.Forms;

public sealed class SnippetsForm : Form
{
    private readonly SnippetService _snippets;
    private readonly ListBox _list;
    private readonly TextBox _name;
    private readonly TextBox _description;
    private readonly TextBox _sql;

    public SnippetsForm(SnippetService snippets)
    {
        _snippets = snippets;

        Text = "Snippets";
        StartPosition = FormStartPosition.CenterParent;
        MinimumSize = new Size(760, 520);
        Size = new Size(880, 620);
        Font = Theme.UiFont(9f);

        _list = new ListBox { Dock = DockStyle.Fill, Font = Theme.UiFont(9.5f) };
        _list.SelectedIndexChanged += (_, _) => LoadSelected();

        var nameLabel = new Label { Text = "Name", Location = new Point(12, 16), AutoSize = true };
        _name = new TextBox { Location = new Point(60, 12), Width = 760 };

        var descLabel = new Label { Text = "Description", Location = new Point(12, 46), AutoSize = true };
        _description = new TextBox { Location = new Point(80, 42), Width = 740 };

        var sqlLabel = new Label { Text = "SQL", Location = new Point(12, 76), AutoSize = true };
        _sql = new TextBox
        {
            Location = new Point(60, 72),
            Width = 760,
            Height = 140,
            Multiline = true,
            ScrollBars = ScrollBars.Vertical,
            Font = Theme.MonoFont(9.5f)
        };

        var editorPanel = new Panel { Dock = DockStyle.Top, Height = 226, Padding = new Padding(0) };
        editorPanel.Controls.Add(_sql);
        editorPanel.Controls.Add(_description);
        editorPanel.Controls.Add(_name);
        editorPanel.Controls.Add(sqlLabel);
        editorPanel.Controls.Add(descLabel);
        editorPanel.Controls.Add(nameLabel);

        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            Height = 44,
            FlowDirection = FlowDirection.RightToLeft,
            Padding = new Padding(8)
        };

        var close = new Button { Text = "Close", DialogResult = DialogResult.Cancel, Size = new Size(84, 28) };
        var insert = new Button { Text = "Insert", Size = new Size(84, 28) };
        insert.Click += (_, _) =>
        {
            if (_list.SelectedItem is Snippet snippet)
            {
                SelectedSnippet = snippet;
                DialogResult = DialogResult.OK;
                Close();
            }
        };

        var delete = new Button { Text = "Delete", Size = new Size(84, 28) };
        delete.Click += (_, _) =>
        {
            if (_list.SelectedItem is Snippet snippet)
            {
                _snippets.Remove(snippet);
                RefreshList();
            }
        };

        var save = new Button { Text = "Save as new", Size = new Size(100, 28) };
        save.Click += (_, _) =>
        {
            if (_name.Text.Trim().Length == 0)
            {
                MessageBox.Show(this, "Give the snippet a name.", "Snippets", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            _snippets.Add(new Snippet
            {
                Name = _name.Text.Trim(),
                Description = _description.Text.Trim(),
                Sql = _sql.Text
            });

            RefreshList();
        };

        buttons.Controls.Add(close);
        buttons.Controls.Add(insert);
        buttons.Controls.Add(delete);
        buttons.Controls.Add(save);

        Controls.Add(_list);
        Controls.Add(editorPanel);
        Controls.Add(buttons);

        RefreshList();
    }

    public Snippet? SelectedSnippet { get; private set; }

    private void RefreshList()
    {
        _list.Items.Clear();

        foreach (Snippet snippet in _snippets.Snippets)
        {
            _list.Items.Add(snippet);
        }

        if (_list.Items.Count > 0)
        {
            _list.SelectedIndex = 0;
        }
    }

    private void LoadSelected()
    {
        if (_list.SelectedItem is Snippet snippet)
        {
            _name.Text = snippet.Name;
            _description.Text = snippet.Description;
            _sql.Text = snippet.Sql;
        }
    }
}
