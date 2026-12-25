using System.Drawing;
using System.Windows.Forms;
using MySqlQueryBrowser.App;

namespace MySqlQueryBrowser.Forms;

/// <summary>
/// Prompts for values for user variables referenced by a statement so they can be
/// bound as real MySQL parameters instead of being interpolated into the SQL.
/// </summary>
public sealed class ParameterPromptForm : Form
{
    private readonly Dictionary<string, TextBox> _inputs = new(StringComparer.OrdinalIgnoreCase);

    public ParameterPromptForm(IReadOnlyList<string> parameters)
    {
        Text = "Query parameters";
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MinimizeBox = false;
        MaximizeBox = false;
        ShowInTaskbar = false;
        ClientSize = new Size(460, 120 + (parameters.Count * 30));
        Font = Theme.UiFont(9f);

        int y = 16;

        foreach (string parameter in parameters)
        {
            var label = new Label
            {
                Text = parameter,
                Location = new Point(14, y + 3),
                AutoSize = true,
                Font = Theme.MonoFont(9.5f)
            };

            var input = new TextBox
            {
                Location = new Point(140, y),
                Width = 296,
                Font = Theme.MonoFont(9.5f)
            };

            _inputs[parameter] = input;

            Controls.Add(label);
            Controls.Add(input);
            y += 30;
        }

        var ok = new Button { Text = "Run", DialogResult = DialogResult.OK, Location = new Point(266, y + 10), Size = new Size(80, 28) };
        var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, Location = new Point(354, y + 10), Size = new Size(80, 28) };

        AcceptButton = ok;
        CancelButton = cancel;

        Controls.Add(ok);
        Controls.Add(cancel);

        Shown += (_, _) =>
        {
            foreach (TextBox input in _inputs.Values)
            {
                input.Focus();
                break;
            }
        };
    }

    public IReadOnlyDictionary<string, string> Values =>
        _inputs.ToDictionary(pair => pair.Key, pair => pair.Value.Text, StringComparer.OrdinalIgnoreCase);
}
