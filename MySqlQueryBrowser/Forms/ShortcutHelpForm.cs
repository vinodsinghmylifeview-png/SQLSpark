using System.Drawing;
using System.Windows.Forms;
using MySqlQueryBrowser.App;

namespace MySqlQueryBrowser.Forms;

public sealed class ShortcutHelpForm : Form
{
    private static readonly (string Keys, string Description)[] Shortcuts =
    {
        ("F5", "Run all statements in the active tab"),
        ("Ctrl+Enter", "Run the statement under the caret"),
        ("Ctrl+Shift+K", "Cancel the running query"),
        ("Ctrl+Q", "Open a new query tab"),
        ("Ctrl+W", "Close the current tab"),
        ("Ctrl+Shift+F", "Format the SQL in the active tab"),
        ("Ctrl+F", "Find in the editor"),
        ("F3", "Find the next occurrence"),
        ("Shift+F3", "Find the previous occurrence"),
        ("Ctrl+H", "Replace in the editor"),
        ("Ctrl+/", "Toggle a line comment"),
        ("Ctrl+O", "Open a .sql file"),
        ("Ctrl+S", "Save the active tab as a .sql file"),
        ("Ctrl+Shift+P", "Open the command palette"),
        ("Ctrl+Alt+H", "Open query history"),
        ("Ctrl+Alt+S", "Manage snippets"),
        ("Ctrl+D", "Connect or disconnect"),
        ("F1", "Show this help")
    };

    public ShortcutHelpForm()
    {
        Text = "Keyboard shortcuts";
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        ClientSize = new Size(460, 520);
        Font = Theme.UiFont(9.5f);

        var grid = new DataGridView
        {
            Dock = DockStyle.Fill,
            ReadOnly = true,
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            AllowUserToResizeRows = false,
            RowHeadersVisible = false,
            BackgroundColor = ThemeManager.Current.Surface,
            BorderStyle = BorderStyle.None,
            ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing,
            EnableHeadersVisualStyles = false
        };

        grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Shortcut", Width = 150 });
        grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Action", AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill });

        foreach ((string keys, string description) in Shortcuts)
        {
            grid.Rows.Add(keys, description);
        }

        ThemedGrid.Apply(grid, ThemeManager.Current);

        var close = new Button
        {
            Text = "Close",
            DialogResult = DialogResult.OK,
            Dock = DockStyle.Bottom,
            Height = 36,
            Width = 100
        };

        Controls.Add(grid);
        Controls.Add(close);
        AcceptButton = close;
        CancelButton = close;
    }
}
