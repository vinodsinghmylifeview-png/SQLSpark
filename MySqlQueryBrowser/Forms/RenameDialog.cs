using System.Drawing;
using System.Windows.Forms;
using MySqlQueryBrowser.App;

namespace MySqlQueryBrowser.Forms;

public sealed class RenameDialog : Form
{
    private readonly TextBox _input;

    public RenameDialog(string currentValue)
    {
        Text = "Rename tab";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MinimizeBox = false;
        MaximizeBox = false;
        ShowInTaskbar = false;
        ClientSize = new Size(360, 54);
        Font = Theme.UiFont(9f);

        var label = new Label
        {
            Text = "Tab name:",
            Location = new Point(12, 16),
            AutoSize = true
        };

        _input = new TextBox
        {
            Location = new Point(80, 12),
            Width = 264,
            Text = currentValue
        };

        var ok = new Button
        {
            Text = "OK",
            DialogResult = DialogResult.OK,
            Location = new Point(200, 270),
            Size = new Size(80, 28)
        };

        var cancel = new Button
        {
            Text = "Cancel",
            DialogResult = DialogResult.Cancel,
            Location = new Point(288, 270),
            Size = new Size(80, 28)
        };

        AcceptButton = ok;
        CancelButton = cancel;

        Controls.Add(label);
        Controls.Add(_input);
        Controls.Add(ok);
        Controls.Add(cancel);

        Shown += (_, _) =>
        {
            _input.SelectAll();
            _input.Focus();
        };
    }

    public string Value => _input.Text.Trim();
}
