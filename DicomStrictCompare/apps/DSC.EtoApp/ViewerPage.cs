using System.Globalization;
using DSC.Shared;
using DSC.Shared.ViewModels;
using Eto.Drawing;
using Eto.Forms;

namespace DSC.EtoApp;

/// <summary>
/// The difference viewer (crcrewso, 2026-11-18): two RT Dose files, their maps on the source grid, shown by
/// NiiVue in a WebView, in the beam frame (x and y along the collimator-0 jaws, z along the beam). The state and the
/// computing are the shared <see cref="ViewerViewModel"/>, as in the Avalonia window (crcrewso, 2026-11-30: Eto at
/// parity): the row's whole criterion and Max, the "Computing…" page, and rows viewable while a run goes on. Eto isn't
/// bound here, so the controls and the view model are kept in step by hand, on the UI thread.
/// </summary>
public sealed class ViewerPage : Panel
{
    private readonly ViewerViewModel _vm = new();
    private readonly TextBox _source = new() { ToolTip = DSC.Shared.HelpText.ViewerReference, PlaceholderText = "Reference RT Dose" };
    private readonly TextBox _target = new() { ToolTip = DSC.Shared.HelpText.ViewerEvaluated, PlaceholderText = "Evaluated RT Dose" };
    private readonly TextBox _dose = new() { Width = 50 };
    private readonly TextBox _distance = new() { Width = 50 };
    private readonly TextBox _cutoff = new() { Width = 50 };
    private readonly CheckBox _gamma = new() { Text = "Gamma" };
    private readonly ScopeDropDown _global = new(DSC.Shared.HelpText.ViewerGlobal, global: true);
    private readonly DropDown _maximum = new();
    private readonly Button _compute = new() { ToolTip = DSC.Shared.HelpText.ViewerCompute, Text = "Compute and view" };
    private readonly Button _browser = new() { ToolTip = DSC.Shared.HelpText.ViewerBrowser, Text = "Open in browser", Enabled = false };
    private readonly ProgressBar _busy = new() { Indeterminate = true, Visible = false, Width = 120 };
    private readonly Label _status = new() { Wrap = WrapMode.Word };
    private readonly WebView _web = new();

    public ViewerPage()
    {
        _dose.ToolTip = DSC.Shared.HelpText.ViewerDose;
        _distance.ToolTip = DSC.Shared.HelpText.ViewerDistance;
        _cutoff.ToolTip = DSC.Shared.HelpText.ViewerCutoff;
        _gamma.ToolTip = DSC.Shared.HelpText.ViewerGamma;
        _maximum.ToolTip = DSC.Shared.HelpText.ViewerMaximum;
        foreach (var m in _vm.MaximumChoices) _maximum.Items.Add(DSC.Shared.DisplayNames.Of(m));

        // Controls to view model, on edit; view model to controls, now and on every change.
        _source.TextChanged += (_, _) => _vm.SourcePath = _source.Text;
        _target.TextChanged += (_, _) => _vm.TargetPath = _target.Text;
        _dose.TextChanged += (_, _) => _vm.DoseText = _dose.Text;
        _distance.TextChanged += (_, _) => _vm.DistanceText = _distance.Text;
        _cutoff.TextChanged += (_, _) => _vm.ThresholdText = _cutoff.Text;
        _gamma.CheckedChanged += (_, _) => _vm.Gamma = _gamma.Checked == true;
        _global.SelectedIndexChanged += (_, _) => _vm.Global = _global.IsGlobal;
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
                new TableRow(Caption("Reference dose", _source), new TableCell(_source, true), Browse(_source)),
                new TableRow(Caption("Evaluated dose", _target), new TableCell(_target, true), Browse(_target)),
            },
        });
        layout.BeginVertical();
        // Wrapping, as Avalonia's: the criterion and the buttons don't fit one line at the 900 px minimum.
        layout.Add(new WrapRow(8, new Control[] { Caption("Dose difference %", _dose), _dose }, new Control[] { Caption("DTA mm", _distance), _distance },
            new Control[] { Caption("Threshold %", _cutoff), _cutoff }, new Control[] { _gamma }, new Control[] { Caption("% of", _global), _global },
            new Control[] { Caption("Global reference dose", _maximum), _maximum }, new Control[] { _compute, _busy, _browser }), xscale: true);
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
        Set(_dose, _vm.DoseText); Set(_distance, _vm.DistanceText); Set(_cutoff, _vm.ThresholdText);
        if (_gamma.Checked != _vm.Gamma) _gamma.Checked = _vm.Gamma;
        if (_global.IsGlobal != _vm.Global) _global.IsGlobal = _vm.Global;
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
        var button = new Button { Text = "Browse", ToolTip = into.ToolTip };
        button.Click += (_, _) =>
        {
            var dialog = new OpenFileDialog { Title = "RT Dose", Filters = { new FileFilter("DICOM", ".dcm", ".DCM"), new FileFilter("All files", "*") } };
            if (File.Exists(into.Text)) dialog.Directory = new Uri(Path.GetDirectoryName(into.Text)!);
            if (dialog.ShowDialog(this) == DialogResult.Ok) into.Text = dialog.FileName;
        };
        return button;
    }

    /// <summary>A caption that shows its control's hover text too (UX15 C14), as the Settings tab's labels do.</summary>
    private static Label Caption(string text, Control tipFrom)
    {
        var label = Caption(text);
        label.ToolTip = tipFrom.ToolTip;
        label.LoadComplete += (_, _) => label.ToolTip = tipFrom.ToolTip;   // a tip set after the layout still counts
        return label;
    }

    private static Label Caption(string text) => new() { Text = text, VerticalAlignment = VerticalAlignment.Center };

    protected override void Dispose(bool disposing)
    {
        if (disposing) _vm.Dispose();
        base.Dispose(disposing);
    }
}
