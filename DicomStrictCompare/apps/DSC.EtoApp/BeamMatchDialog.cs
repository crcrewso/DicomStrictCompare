using DSC.Shared;
using DSC.Shared.ViewModels;
using Eto.Drawing;
using Eto.Forms;

namespace DSC.EtoApp;

/// <summary>
/// The beam-parameter pop-up in Eto's idiom (DM2, crcrewso 2026-12-04): the same rows and wording as the Avalonia
/// window's, the controls writing into the shared <see cref="BeamMatchEditor"/>. True on OK.
/// </summary>
internal sealed class BeamMatchDialog : Dialog<bool>
{
    public BeamMatchDialog(BeamMatchEditor editor)
    {
        Title = "Match by beam parameters";
        Resizable = true;
        Result = false;

        var refreshers = new List<Action>();
        var table = new TableLayout { Spacing = new Size(10, 4) };
        static Label Header(string text) => new() { Text = text, Font = SystemFonts.Bold() };
        table.Rows.Add(new TableRow(Header("Use"), Header("Parameter"), Header("Must match"), Header("Tolerance"), Header("")));
        foreach (var row in editor.Rows)
        {
            var use = new CheckBox { ToolTip = row.Tip };
            var must = new CheckBox { ToolTip = HelpText.BeamMustMatch };
            var tolerance = new TextBox { Width = 70, ToolTip = row.Tip };
            var loose = new CheckBox { Text = row.LooseLabel, ToolTip = row.Tip, Visible = row.HasLoose };
            void Show()
            {
                use.Checked = row.Use;
                must.Checked = row.MustMatch;
                tolerance.Text = row.ToleranceText;
                loose.Checked = row.Loose;
                must.Enabled = tolerance.Enabled = loose.Enabled = row.Use;
            }
            Show();
            refreshers.Add(Show);
            use.CheckedChanged += (_, _) => { row.Use = use.Checked == true; must.Enabled = tolerance.Enabled = loose.Enabled = row.Use; };
            must.CheckedChanged += (_, _) => row.MustMatch = must.Checked == true;
            tolerance.TextChanged += (_, _) => row.ToleranceText = tolerance.Text;
            loose.CheckedChanged += (_, _) => row.Loose = loose.Checked == true;
            Control toleranceCell = row.HasTolerance
                ? new StackLayout(new Label { Text = "±", VerticalAlignment = VerticalAlignment.Center }, tolerance,
                    new Label { Text = row.Unit, VerticalAlignment = VerticalAlignment.Center }) { Orientation = Orientation.Horizontal, Spacing = 6, VerticalContentAlignment = VerticalAlignment.Center }
                : new Label { Text = row.Exact, TextColor = Colors.Gray, VerticalAlignment = VerticalAlignment.Center };
            table.Rows.Add(new TableRow(use, new Label { Text = row.Name, ToolTip = row.Tip, VerticalAlignment = VerticalAlignment.Center },
                must, toleranceCell, loose));
        }

        var pairing = new RadioButtonList { Orientation = Orientation.Horizontal, ToolTip = HelpText.BeamManyToOne + "\n" + HelpText.BeamManyToMany };
        pairing.Items.Add("many to one");
        pairing.Items.Add("many to many");
        void ShowPairing() => pairing.SelectedIndex = editor.ManyToMany ? 1 : 0;
        ShowPairing();
        refreshers.Add(ShowPairing);
        pairing.SelectedIndexChanged += (_, _) => editor.ManyToMany = pairing.SelectedIndex == 1;

        var problem = new Label { TextColor = Color.FromArgb(0xC0, 0x39, 0x2B), Wrap = WrapMode.Word };
        var ok = new Button { Text = "OK" };
        ok.Click += (_, _) =>
        {
            if (!editor.IsValid) { problem.Text = editor.Problem; return; }
            Close(true);
        };
        var cancel = new Button { Text = "Cancel" };
        cancel.Click += (_, _) => Close(false);
        var defaults = new Button { Text = "Defaults", ToolTip = "Every parameter and the pairing back to the defaults." };
        defaults.Click += (_, _) => { editor.Reset(); foreach (var r in refreshers) r(); problem.Text = ""; };
        DefaultButton = ok;
        AbortButton = cancel;

        Content = new StackLayout(
            new Label { Text = HelpText.BeamMatchIntro, Wrap = WrapMode.Word, Width = 720 },
            table,
            new StackLayout(new Label { Text = "Pairing", Font = SystemFonts.Bold(), VerticalAlignment = VerticalAlignment.Center }, pairing)
                { Orientation = Orientation.Horizontal, Spacing = 16 },
            problem,
            new TableLayout(new TableRow(defaults, null, cancel, ok)) { Spacing = new Size(8, 0) })
        {
            Padding = 16, Spacing = 12, HorizontalContentAlignment = HorizontalAlignment.Stretch,
        };
    }
}
