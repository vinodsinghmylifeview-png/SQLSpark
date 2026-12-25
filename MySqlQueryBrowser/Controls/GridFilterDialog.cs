using System.Drawing;
using System.Windows.Forms;
using MySqlQueryBrowser.App;

namespace MySqlQueryBrowser.Controls;

public sealed class GridFilterDialog : Form
{
    private readonly string _columnName;
    private readonly ComboBox _operator;
    private readonly TextBox _value;
    private readonly ComboBox _existing;

    public GridFilterDialog(string columnName, string? existingFilter)
    {
        _columnName = columnName;

        Text = $"Filter '{columnName}'";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MinimizeBox = false;
        MaximizeBox = false;
        ShowInTaskbar = false;
        ClientSize = new Size(430, 168);
        Font = Theme.UiFont(9f);

        var operatorLabel = new Label { Text = "Condition", Location = new Point(14, 20), AutoSize = true };

        _operator = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList,
            Location = new Point(110, 16),
            Width = 290
        };

        _operator.Items.AddRange(new object[]
        {
            "contains", "equals", "does not equal", "starts with", "ends with",
            "greater than", "less than", "is null", "is not null"
        });
        _operator.SelectedIndex = 0;

        var valueLabel = new Label { Text = "Value", Location = new Point(14, 56), AutoSize = true };

        _value = new TextBox { Location = new Point(110, 52), Width = 290 };

        var existingLabel = new Label { Text = "Current filter", Location = new Point(14, 92), AutoSize = true };

        _existing = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList,
            Location = new Point(110, 88),
            Width = 290
        };

        _existing.Items.Add(string.Empty);
        _existing.Items.Add(FilterExpressionBuilder.Contains(columnName, string.Empty));

        if (!string.IsNullOrEmpty(existingFilter))
        {
            _existing.Items.Add(existingFilter);
            _existing.SelectedIndex = _existing.Items.Count - 1;
        }

        var ok = new Button { Text = "Apply", DialogResult = DialogResult.OK, Location = new Point(232, 126), Size = new Size(80, 28) };
        var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, Location = new Point(320, 126), Size = new Size(80, 28) };
        var clear = new Button { Text = "Clear", Location = new Point(140, 126), Size = new Size(80, 28) };
        clear.Click += (_, _) =>
        {
            DialogResult = DialogResult.Cancel;
            _cleared = true;
            Close();
        };

        AcceptButton = ok;
        CancelButton = cancel;

        Controls.Add(operatorLabel);
        Controls.Add(_operator);
        Controls.Add(valueLabel);
        Controls.Add(_value);
        Controls.Add(existingLabel);
        Controls.Add(_existing);
        Controls.Add(ok);
        Controls.Add(cancel);
        Controls.Add(clear);

        Shown += (_, _) => _value.Focus();
    }

    private bool _cleared;

    public bool WasCleared => _cleared;

    public string? BuildExpression()
    {
        if (_cleared)
        {
            return null;
        }

        string condition = _operator.SelectedItem?.ToString() ?? "contains";
        string value = _value.Text;

        return condition switch
        {
            "equals" => FilterExpressionBuilder.Equals(_columnName, value),
            "does not equal" => FilterExpressionBuilder.NotEquals(_columnName, value),
            "starts with" => FilterExpressionBuilder.StartsWith(_columnName, value),
            "ends with" => FilterExpressionBuilder.EndsWith(_columnName, value),
            "greater than" => FilterExpressionBuilder.Comparison(_columnName, ">", value),
            "less than" => FilterExpressionBuilder.Comparison(_columnName, "<", value),
            "is null" => FilterExpressionBuilder.IsNull(_columnName, false),
            "is not null" => FilterExpressionBuilder.IsNull(_columnName, true),
            _ => FilterExpressionBuilder.Contains(_columnName, value)
        };
    }
}

public static class FilterExpressionBuilder
{
    public static string Quote(string column) => $"[{column.Replace("]", "]]")}]";

    public static string Escape(string value) => value.Replace("'", "''");

    public static string Contains(string column, string value) =>
        $"{Quote(column)} LIKE '%{Escape(value)}%'";

    public static string Equals(string column, string value) =>
        $"{Quote(column)} = '{Escape(value)}'";

    public static string NotEquals(string column, string value) =>
        $"{Quote(column)} <> '{Escape(value)}'";

    public static string StartsWith(string column, string value) =>
        $"{Quote(column)} LIKE '{Escape(value)}%'";

    public static string EndsWith(string column, string value) =>
        $"{Quote(column)} LIKE '%{Escape(value)}'";

    public static string Comparison(string column, string op, string value)
    {
        if (double.TryParse(value, out double number))
        {
            return $"{Quote(column)} {op} {number.ToString(System.Globalization.CultureInfo.InvariantCulture)}";
        }

        return $"{Quote(column)} {op} '{Escape(value)}'";
    }

    public static string IsNull(string column, bool negated) =>
        $"{Quote(column)} IS {(negated ? "NOT " : string.Empty)}NULL";
}
