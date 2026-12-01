using System.Globalization;
using DSCprototypes.Shared;
using DSCprototypes.Shared.ViewModels;
using Eto.Drawing;
using Eto.Forms;

namespace DSCproto.EtoApp;

/// <summary>
/// The difference viewer (prototype, crcrewso 2026-11-18): two RT Dose files, their maps on the source grid, shown by
/// NiiVue in a WebView, in the beam frame (x and y along the collimator-0 jaws, z along the beam). The state and the
/// computing are the shared <see cref="ViewerViewModel"/>, as in the Avalonia window (crcrewso, 2026-11-30: Eto at
/// parity): the row's whole criterion and Max, the "Computing…" page, and rows viewable while a run goes on. Eto isn't
/// bound here, so the controls and the view model are kept in step by hand, on the UI thread.
/// </summary>
public sealed class ViewerPage : Panel
{
    private readonly ViewerViewModel _vm = new();
    private readonly TextBox _source = new() { PlaceholderText = "Source (reference) RT Dose" };
    private readonly TextBox _target = new() { PlaceholderText = "Target RT Dose" };
    private readonly TextBox _dose = new() { Width = 50 };
    private readonly TextBox _distance = new() { Width = 50 };
    private readonly TextBox _cutoff = new() { Width = 50 };
    private readonly CheckBox _gamma = new() { Text = "Gamma" };
    private readonly CheckBox _global = new() { Text = "Global" };
    private readonly DropDown _maximum = new();
    private readonly Button _compute = new() { Text = "Compute and view" };
    private readonly Button _browser = new() { Text = "Open in browser", Enabled = false };
    private readonly ProgressBar _busy = new() { Indeterminate = true, Visible = false, Width = 120 };
    private readonly Label _status = new() { Wrap = WrapMode.Word };
    private readonly WebView _web = new();

    public ViewerPage()
    {
        _dose.ToolTip = "Dose tolerance, % of the maximum (global) or of each point (local)";
        _distance.ToolTip = "Distance to agreement, mm; 0 with the strict test: dose difference only";
        _cutoff.ToolTip = "Points below this % of the maximum are not evaluated";
        _gamma.ToolTip = "Gamma; unticked, the strict test (the Doses vs doses tab's default)";
        _global.ToolTip = "The tolerance is a % of the maximum; unticked, of each point (local)";
        _maximum.ToolTip = "The maximum the threshold and a global tolerance are fractions of, as on the Doses vs doses tab";
        foreach (var m in _vm.MaximumChoices) _maximum.Items.Add(m.ToString());

        // Controls to view model, on edit; view model to controls, now and on every change.
        _source.TextChanged += (_, _) => _vm.SourcePath = _source.Text;
        _target.TextChanged += (_, _) => _vm.TargetPath = _target.Text;
        _dose.TextChanged += (_, _) => _vm.DoseText = _dose.Text;
        _distance.TextChanged += (_, _) => _vm.DistanceText = _distance.Text;
        _cutoff.TextChanged += (_, _) => _vm.CutoffText = _cutoff.Text;
        _gamma.CheckedChanged += (_, _) => _vm.Gamma = _gamma.Checked == true;
        _global.CheckedChanged += (_, _) => _vm.Global = _global.Checked == true;
        _maximum.SelectedIndexChanged += (_, _) => { if (_maximum.SelectedIndex >= 0) _vm.Maximum = _vm.MaximumChoices[_maximum.SelectedIndex]; };
        _vm.PropertyChanged += (_, _) => Application.Instance.AsyncInvoke(Refresh);
        Refresh();

        _compute.Click += (_, _) => _vm.ComputeCommand.Execute(null);
        _browser.Click += (_, _) => { if (_vm.Url is { } url) Application.Instance.Open(url.AbsoluteUri); };

        var layout = new DynamicLayout { DefaultSpacing = new Size(8, 6), Padding = new Padding(6) };
        // A TableLayout, so the path boxes take the width and the browse buttons keep theirs.
        layout.Add(new TableLayout
        {
            Spacing = new Size(8, 6),
            Rows =
            {
                new TableRow(Caption("Source"), new TableCell(_source, true), Browse(_source)),
                new TableRow(Caption("Target"), new TableCell(_target, true), Browse(_target)),
            },
        });
        layout.BeginVertical();
        layout.AddRow(Caption("Tolerance"), _dose, Caption("% /"), _distance, Caption("mm, threshold"), _cutoff, Caption("%"),
            _gamma, _global, Caption("Max"), _maximum, _compute, _busy, _browser, null);
        layout.EndVertical();
        layout.BeginVertical(yscale: true);
        layout.Add(_web, xscale: true, yscale: true);
        layout.EndVertical();
        layout.Add(_status);
        Content = layout;
    }

    /// <summary>Fills in a pair and computes it with the current criterion: for a command line.</summary>
    public Task ShowAsync(string source, string target) => _vm.ShowAsync(source, target);

    /// <summary>A result row's pair with every parameter the comparison used, so the maps count what the row counted.</summary>
    public Task ShowAsync(ResultRow row) => _vm.ShowAsync(row);

    private Uri? _shown;

    /// <summary>Puts the view model's state in the controls; a control already showing the value, or being typed in, is left alone.</summary>
    private void Refresh()
    {
        Set(_source, _vm.SourcePath); Set(_target, _vm.TargetPath);
        Set(_dose, _vm.DoseText); Set(_distance, _vm.DistanceText); Set(_cutoff, _vm.CutoffText);
        if (_gamma.Checked != _vm.Gamma) _gamma.Checked = _vm.Gamma;
        if (_global.Checked != _vm.Global) _global.Checked = _vm.Global;
        int max = Array.IndexOf(_vm.MaximumChoices.ToArray(), _vm.Maximum);
        if (_maximum.SelectedIndex != max) _maximum.SelectedIndex = max;
        _status.Text = _vm.Status;
        _busy.Visible = _vm.IsBusy;
        _compute.Enabled = !_vm.IsBusy;
        _browser.Enabled = _vm.Url is not null;
        if (_vm.Url is { } url && url != _shown) { _shown = url; _web.Url = url; }

        // Never into a box being typed in: setting its text moves the caret (GTK) and scrambled typed paths.
        static void Set(TextBox box, string text) { if (!box.HasFocus && box.Text != text) box.Text = text; }
    }

    private Button Browse(TextBox into)
    {
        var button = new Button { Text = "…", Width = 32 };
        button.Click += (_, _) =>
        {
            var dialog = new OpenFileDialog { Title = "RT Dose", Filters = { new FileFilter("DICOM", ".dcm", ".DCM"), new FileFilter("All files", "*") } };
            if (File.Exists(into.Text)) dialog.Directory = new Uri(Path.GetDirectoryName(into.Text)!);
            if (dialog.ShowDialog(this) == DialogResult.Ok) into.Text = dialog.FileName;
        };
        return button;
    }

    private static Label Caption(string text) => new() { Text = text, VerticalAlignment = VerticalAlignment.Center };

    protected override void Dispose(bool disposing)
    {
        if (disposing) _vm.Dispose();
        base.Dispose(disposing);
    }
}
