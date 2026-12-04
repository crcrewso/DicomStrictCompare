using DSC.Shared.ViewModels;
using Eto.Drawing;
using Eto.Forms;

namespace DSC.EtoApp;

/// <summary>
/// The header-fix form in Eto's idiom, the controls written into the shared <see cref="HeaderFixViewModel"/> on Save;
/// the same fields and wording as the Avalonia window's (crcrewso, 2026-11-17: "fix the metadata per profile").
/// </summary>
internal sealed class HeaderFixDialog : Dialog<HeaderFixOutcome>
{
    public HeaderFixDialog(HeaderFixViewModel form)
    {
        Title = "Fix a scan's header";
        Resizable = true;   // a person can still give it room if a platform measures it short
        Result = HeaderFixOutcome.Cancel;

        var energy = new TextBox { ToolTip = DSC.Shared.HelpText.FixEnergy, Text = form.Energy, Width = 80 };
        var fff = new CheckBox { ToolTip = DSC.Shared.HelpText.FixFff, Text = "FFF", Checked = form.Fff, Visible = !form.IsElectron };
        var cross = new TextBox { Text = form.FieldCrossplaneMm, Width = 80, ToolTip = DSC.Shared.HelpText.FixFieldCrossplane };
        var inplane = new TextBox { ToolTip = DSC.Shared.HelpText.FixFieldInplane, Text = form.FieldInplaneMm, Width = 80 };
        var wedge = new DropDown { ToolTip = DSC.Shared.HelpText.FixWedge, DataStore = HeaderFixViewModel.WedgeAngles, SelectedValue = form.WedgeAngle };
        var direction = new DropDown { DataStore = HeaderFixViewModel.Directions, ToolTip = DSC.Shared.HelpText.FixWedgeDirection };
        // IN/OUT greyed out and empty for an open field (crcrewso, 2026-12-01); the view model keeps the last direction.
        void ShowDirection()
        {
            direction.Enabled = form.IsWedged;
            if (form.WedgeDirection is { } d) direction.SelectedValue = d; else direction.SelectedIndex = -1;
        }
        ShowDirection();
        wedge.SelectedValueChanged += (_, _) => { form.WedgeAngle = wedge.SelectedValue as string ?? "open"; ShowDirection(); };
        direction.SelectedValueChanged += (_, _) => { if (direction.SelectedValue is string d) form.WedgeDirection = d; };
        var curve = new DropDown { DataStore = HeaderFixViewModel.Curves, SelectedValue = form.Curve,
            ToolTip = DSC.Shared.HelpText.FixCurve };
        var mirrorIn = new CheckBox { Text = "Inplane", Checked = form.MirrorInplane, ToolTip = DSC.Shared.HelpText.FixMirror };
        var mirrorCross = new CheckBox { Text = "Crossplane", Checked = form.MirrorCrossplane, ToolTip = DSC.Shared.HelpText.FixMirror };
        var note = new TextArea { ToolTip = DSC.Shared.HelpText.FixWhy, Text = form.Note, Height = 54, Wrap = true };
        var wholeFile = new CheckBox { ToolTip = DSC.Shared.HelpText.FixWholeFile, Text = $"Every scan in this file ({form.ScansInFile})", Checked = form.WholeFile, Visible = form.CanFixWholeFile };
        var problem = new Label { TextColor = Color.FromArgb(0xC0, 0x39, 0x2B), Wrap = WrapMode.Word };

        var save = new Button { Text = "Save" };
        save.Click += (_, _) =>
        {
            form.Energy = energy.Text;
            form.Fff = fff.Checked == true;
            form.FieldCrossplaneMm = cross.Text;
            form.FieldInplaneMm = inplane.Text;
            form.WedgeAngle = wedge.SelectedValue as string ?? "open";
            form.WedgeDirection = form.IsWedged ? direction.SelectedValue as string ?? "IN" : null;
            form.Curve = curve.SelectedValue as string ?? HeaderFixViewModel.CurveAsFile;
            form.MirrorInplane = mirrorIn.Checked == true;
            form.MirrorCrossplane = mirrorCross.Checked == true;
            form.Note = note.Text;
            form.WholeFile = wholeFile.Checked == true;
            if (form.ToFix() is null) { problem.Text = form.Problem; return; }
            Close(HeaderFixOutcome.Save);
        };
        var cancel = new Button { Text = "Cancel" };
        cancel.Click += (_, _) => Close(HeaderFixOutcome.Cancel);
        var remove = new Button { Text = "Remove fix", Visible = form.HasFix, ToolTip = DSC.Shared.HelpText.FixRemove };
        remove.Click += (_, _) => Close(HeaderFixOutcome.Remove);
        DefaultButton = save;
        AbortButton = cancel;
        // The dialog's own button bar, which each platform lays out: as the content's last row, WPF sized the dialog before
        // the wrapped lines grew and left the three buttons off screen (RL23, FX14).
        if (form.HasFix) NegativeButtons.Add(remove);
        NegativeButtons.Add(cancel);
        PositiveButtons.Add(save);

        Label L(string text) => new() { Text = text, VerticalAlignment = VerticalAlignment.Center, Width = 170 };
        var layout = new DynamicLayout { Padding = new Padding(16), DefaultSpacing = new Size(8, 10), Width = 560 };
        layout.AddRow(new Label { Text = $"{form.File}, scan {form.ScanNumber}", Font = SystemFonts.Bold(), Wrap = WrapMode.Word });
        layout.AddRow(new Label { Text = form.FileSays, Wrap = WrapMode.Word });
        if (form.HasCheck) layout.AddRow(new Label { Text = form.CheckSays, Wrap = WrapMode.Word, TextColor = Color.FromArgb(0xC0, 0x39, 0x2B) });
        // The rows go in at construction: a TableLayout built from rows didn't show rows added to it later.
        var rows = new List<TableRow>
        {
            new(L("Energy (MV or MeV)"), new TableLayout(new TableRow(energy, fff, null)) { Spacing = new Size(12, 0) }),
            new(L("Field crossplane (mm, as in the scan file)"), new TableLayout(new TableRow(cross, null))),
            new(L("Field inplane (mm, as in the scan file)"), new TableLayout(new TableRow(inplane, null))),
            new(L("Wedge"), new TableLayout(new TableRow(wedge, direction, null)) { Spacing = new Size(8, 0) }),
        };
        if (form.CanSetCurve) rows.Add(new TableRow(L("Profile direction"), new TableLayout(new TableRow(curve, null))));
        rows.Add(new TableRow(L("Mirrored"), new TableLayout(new TableRow(mirrorIn, mirrorCross, null)) { Spacing = new Size(12, 0) }));
        rows.Add(new TableRow(L("Why (kept with the fix)"), note));
        rows.Add(new TableRow(null, wholeFile));
        layout.AddRow(new TableLayout(rows.ToArray()) { Spacing = new Size(8, 8) });
        layout.AddRow(problem);
        layout.AddRow(new Label { Text = $"Saved in {form.FixesPath}. The scan file isn't changed. Saving recalculates the scans it touches.", Wrap = WrapMode.Word, TextColor = Colors.Gray });
        Content = layout;
        // WPF sized the dialog before its wrapped lines grew, cutting the "Saved in" line (RL30 at ecc2061): once
        // loaded, it's made as tall as the content wants, plus the button bar.
        LoadComplete += (_, _) =>
        {
            var wanted = layout.GetPreferredSize(new SizeF(560, float.PositiveInfinity));
            if (ClientSize.Height < wanted.Height + 56) ClientSize = new Size(ClientSize.Width, (int)Math.Ceiling(wanted.Height) + 56);
        };
    }
}
