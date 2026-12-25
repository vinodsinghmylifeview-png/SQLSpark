using System.Data;
using System.Drawing;
using System.Windows.Forms;
using MySqlQueryBrowser.App;
using MySqlQueryBrowser.Services;

namespace MySqlQueryBrowser.Forms;

/// <summary>
/// The debugger of a stored procedure or function. It shows the flow of the execution
/// and the values of the variables while the routine runs.
/// </summary>
public sealed class RoutineDebuggerForm : Form
{
    private readonly ConnectionService _connectionService;
    private readonly SchemaService _schemaService;
    private readonly string _database;
    private readonly string _routine;
    private readonly bool _isProcedure;

    private readonly Label _title;
    private readonly Panel _parameters;
    private readonly Dictionary<string, TextBox> _inputs = new(StringComparer.OrdinalIgnoreCase);
    private readonly DataGridView _traceGrid;
    private readonly DataGridView _outputGrid;
    private readonly Label _status;
    private readonly Button _run;
    private readonly Button _stop;
    private readonly Button _toggleOutput;
    private readonly TextBox _inputSearch;

    private CancellationTokenSource? _cancellation;

    public RoutineDebuggerForm(
        ConnectionService connectionService,
        SchemaService schemaService,
        string database,
        string routine,
        bool isProcedure)
    {
        _connectionService = connectionService;
        _schemaService = schemaService;
        _database = database;
        _routine = routine;
        _isProcedure = isProcedure;

        Text = $"Routine debugger — {database}.{routine}";
        StartPosition = FormStartPosition.CenterParent;
        MinimumSize = new Size(720, 420);
        Size = new Size(960, 540);
        Font = Theme.UiFont(9f);

        _title = new Label
        {
            Dock = DockStyle.Top,
            Height = 30,
            Padding = new Padding(12, 6, 12, 6),
            Font = FontCache.Ui(9.5f, FontStyle.Bold),
            Text = $"{database}.{routine} ({(isProcedure ? "PROCEDURE" : "FUNCTION")})"
        };

        _parameters = new Panel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(12, 4, 12, 8) };

        _traceGrid = CreateGrid();
        _outputGrid = CreateGrid();
        _outputGrid.Visible = false;

        _status = new Label
        {
            Dock = DockStyle.Bottom,
            Height = 26,
            Padding = new Padding(12, 4, 12, 4),
            Text = "Ready."
        };

        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            Height = 46,
            FlowDirection = FlowDirection.RightToLeft,
            Padding = new Padding(8)
        };

        var close = new Button { Text = "Close", DialogResult = DialogResult.Cancel, Size = new Size(84, 28) };
        close.Click += (_, _) => Close();

        _stop = new Button { Text = "Stop", Size = new Size(84, 28), Enabled = false };
        _stop.Click += (_, _) => _cancellation?.Cancel();

        _run = new Button { Text = "Run", Size = new Size(84, 28) };
        _run.Click += async (_, _) => await RunAsync();

        _toggleOutput = new Button { Text = "Output", Size = new Size(84, 28) };
        _toggleOutput.Click += (_, _) => ToggleOutput();

        _inputSearch = new TextBox
        {
            Location = new Point(650, 0),
            Width = 260,
            Font = Theme.MonoFont(9f),
            PlaceholderText = "Search..."
        };
        _inputSearch.TextChanged += (_, _) => FilterResultRows();

        buttons.Controls.Add(close);
        buttons.Controls.Add(_stop);
        buttons.Controls.Add(_run);
        buttons.Controls.Add(_toggleOutput);

        Controls.Add(_inputSearch);
        Controls.Add(_traceGrid);
        Controls.Add(_outputGrid);
        Controls.Add(_parameters);
        Controls.Add(_title);
        Controls.Add(_status);
        Controls.Add(buttons);

        ApplyTheme(ThemeManager.Current);
        Shown += async (_, _) => await PrepareAsync();
    }

    private static DataGridView CreateGrid()
    {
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
            EnableHeadersVisualStyles = false,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
            Font = Theme.MonoFont(9f)
        };

        grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "#", FillWeight = 8, ReadOnly = true });
        grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Line", FillWeight = 10, ReadOnly = true });
        grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Kind", FillWeight = 16, ReadOnly = true });
        grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Statement / variable", FillWeight = 66, ReadOnly = true });
        grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Value", FillWeight = 30, ReadOnly = true });

        ThemedGrid.Apply(grid, ThemeManager.Current);

        return grid;
    }

    private async Task PrepareAsync()
    {
        try
        {
            await using MySqlConnector.MySqlConnection connection = _connectionService.CreateConnection();
            await connection.OpenAsync();

            List<RoutineParameter> parameters = await _schemaService.GetRoutineParametersAsync(
                connection, _database, _routine, _isProcedure);

            BuildParameterInputs(parameters);
        }
        catch (Exception ex)
        {
            _status.Text = "The parameters could not be read: " + ex.Message;
        }
    }

    private void BuildParameterInputs(List<RoutineParameter> parameters)
    {
        _parameters.SuspendLayout();

        try
        {
            _parameters.Controls.Clear();


            if (parameters.Count == 0)
            {
                var note = new Label
                {
                    AutoSize = true,
                    Text = "The routine has no parameters.",
                    ForeColor = ThemeManager.Current.TextMuted,
                    Location = new Point(12, 8)
                };

                _parameters.Controls.Add(note);
                _parameters.Height = 34;
                return;
            }

            var header = new Label
            {
                AutoSize = true,
                Text = "Parameters",
                Font = FontCache.Ui(8.5f, FontStyle.Bold),
                ForeColor = ThemeManager.Current.TextMuted,
                Location = new Point(12, 6)
            };

            _parameters.Controls.Add(header);

            int y = 26;

            foreach (RoutineParameter parameter in parameters)
            {
                var label = new Label
                {
                    AutoSize = true,
                    Text = $"{parameter.Name} ({parameter.DataType})",
                    Font = Theme.MonoFont(9f),
                    ForeColor = ThemeManager.Current.Text,
                    Location = new Point(24, y + 3)
                };

                var input = new TextBox
                {
                    Location = new Point(300, y),
                    Width = 260,
                    Font = Theme.MonoFont(9f)
                };

                _inputs[parameter.Name] = input;

                _parameters.Controls.Add(label);
                _parameters.Controls.Add(input);

                y += 28;
            }
            _parameters.Height = y + 8;
        }
        finally
        {
            _parameters.ResumeLayout();
        }
    }

    private async Task RunAsync()
    {
        if (_run.Enabled == false)
        {
            return;
        }

        using (var dialog = new RunModeDialog())
        {
            if (dialog.ShowDialog(this) != DialogResult.OK)
            {
                return;
            }

            bool rollback = dialog.UseRollback;

            _traceGrid.Rows.Clear();
            _outputGrid.Rows.Clear();

            _cancellation = new CancellationTokenSource();
            _run.Enabled = false;
            _stop.Enabled = true;
            _status.Text = "Running…";

            var progress = new Progress<RoutineTraceRow>(AddTraceRow);

            try
            {
                var debugger = new RoutineDebugService(_connectionService, _schemaService);

                RoutineDebugResult result = await debugger.RunAsync(
                    _database,
                    _routine,
                    _isProcedure,
                    _inputs.ToDictionary(pair => pair.Key, pair => (string?)pair.Value.Text, StringComparer.OrdinalIgnoreCase),
                    rollback,
                    progress,
                    _cancellation.Token);

                ShowOutput(result.Output);

                if (result.Error is not null)
                {
                    _status.Text = $"The routine failed after {result.Trace.Count} step(s): {result.Error}";
                }
                else
                {
                    string outputs = result.OutputValues.Count > 0
                        ? " · " + string.Join(", ", result.OutputValues.Select(p => $"{p.Key} = {p.Value}"))
                        : string.Empty;

                    string returned = result.ReturnValue is not null
                        ? " · the function returned " + result.ReturnValue
                        : string.Empty;

                    _status.Text = $"{result.Trace.Count} step(s) · {result.Elapsed.TotalMilliseconds:F1} ms"
                                 + (result.Truncated ? " · the trace was cut off" : string.Empty)
                                 + outputs
                                 + returned;
                }
            }
            catch (OperationCanceledException)
            {
                _status.Text = "The run was stopped.";
            }
            catch (Exception ex)
            {
                _status.Text = "The run failed: " + ex.Message;
            }
            finally
            {
                _run.Enabled = true;
                _stop.Enabled = false;
                _cancellation?.Dispose();
                _cancellation = null;
            }
        }
    }

    private void AddTraceRow(RoutineTraceRow row)
    {
        _traceGrid.Rows.Add(
            row.Sequence.ToString(),
            row.Line > 0 ? row.Line.ToString() : string.Empty,
            row.Kind,
            row.Name,
            row.Value ?? string.Empty);

        _traceGrid.FirstDisplayedScrollingRowIndex = _traceGrid.Rows.Count - 1;
    }

    private void ShowOutput(List<DataTable> tables)
    {
        _outputGrid.Rows.Clear();

        foreach (DataTable table in tables)
        {
            foreach (DataRow row in table.Rows)
            {
                var values = new object[table.Columns.Count];

                for (int i = 0; i < table.Columns.Count; i++)
                {
                    values[i] = row[i] == DBNull.Value ? "NULL" : row[i]?.ToString() ?? string.Empty;
                }

                _outputGrid.Rows.Add(values);
            }
        }
    }

    private void FilterResultRows()
    {
        string searchText = _inputSearch.Text.Trim();

        _traceGrid.SuspendLayout();

        foreach (DataGridViewRow row in _traceGrid.Rows)
        {
            if (row.IsNewRow) continue; 

            if (string.IsNullOrEmpty(searchText))
            {
                row.Visible = true;
                continue;
            }

            bool matchFound = false;

            foreach (DataGridViewCell cell in row.Cells)
            {
                if (cell.Value != null &&
                    cell.Value.ToString().IndexOf(searchText, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    matchFound = true;
                    break;
                }
            }

            row.Visible = matchFound;
        }

        _traceGrid.ResumeLayout();
    }

    private void ToggleOutput()
    {
        bool showOutput = !_outputGrid.Visible;

        _outputGrid.Visible = showOutput;
        _traceGrid.Visible = !showOutput;
        _toggleOutput.Text = showOutput ? "Trace" : "Output";
    }

    public void ApplyTheme(ThemePalette palette)
    {
        BackColor = palette.Surface;
        ForeColor = palette.Text;

        _title.BackColor = palette.SurfaceAlt;
        _title.ForeColor = palette.Text;
        _parameters.BackColor = palette.Surface;
        _status.BackColor = palette.SurfaceAlt;
        _status.ForeColor = palette.TextMuted;

        ThemedGrid.Apply(_traceGrid, palette);
        ThemedGrid.Apply(_outputGrid, palette);

        Invalidate();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        _cancellation?.Cancel();
        base.OnFormClosing(e);
    }

    /// <summary>
    /// Asks how the data of the routine has to be treated. The rollback only protects
    /// the tables of a transactional engine.
    /// </summary>
    private sealed class RunModeDialog : Form
    {
        public RunModeDialog()
        {
            Text = "Data of the debug run";
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MinimizeBox = false;
            MaximizeBox = false;
            ShowInTaskbar = false;
            ClientSize = new Size(540, 206);
            Font = Theme.UiFont(9f);

            var question = new Label
            {
                AutoSize = false,
                Location = new Point(16, 14),
                Size = new Size(508, 46),
                Text = "The routine writes to the tables of the database while it runs. How should the data be treated?"
            };

            var rollback = new RadioButton
            {
                Text = "Rollback the run — the data stays as it is (only transactional tables are protected)",
                Location = new Point(20, 64),
                AutoSize = true,
                Checked = true
            };

            var real = new RadioButton
            {
                Text = "Run for real — the routine changes the data",
                Location = new Point(20, 94),
                AutoSize = true
            };

            var note = new Label
            {
                Location = new Point(20, 120),
                Size = new Size(500, 30),
                ForeColor = ThemeManager.Current.TextMuted,
                Text = "The debugger runs a temporary copy of the routine and removes it again."
            };

            var ok = new Button { Text = "Run", DialogResult = DialogResult.OK, Location = new Point(346, 166), Size = new Size(84, 28) };
            var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, Location = new Point(438, 166), Size = new Size(84, 28) };

            Controls.Add(question);
            Controls.Add(rollback);
            Controls.Add(real);
            Controls.Add(note);
            Controls.Add(ok);
            Controls.Add(cancel);

            AcceptButton = ok;
            CancelButton = cancel;
        }

        public bool UseRollback { get; private set; } = true;

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            UseRollback = Controls.OfType<RadioButton>().FirstOrDefault(r => r.Text.StartsWith("Rollback", StringComparison.Ordinal))?.Checked ?? true;
            base.OnFormClosing(e);
        }
    }
}
