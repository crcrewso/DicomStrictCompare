using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Layout;
using Avalonia.Media;
using DSC.Shared;
using DSC.Shared.ViewModels;

namespace DSC.AvaloniaApp.Views;

/// <summary>
/// The beam-parameter pop-up (DM2, crcrewso 2026-12-04): each parameter in the fixed order with Use, Must match and its
/// tolerance, and many to one or many to many. Returns true on OK; the editor then holds the choice.
/// </summary>
internal sealed class BeamMatchWindow : Window
{
    public BeamMatchWindow(BeamMatchEditor editor)
    {
        Title = "Match by beam parameters";
        Width = 760;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        DataContext = editor;

        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("50,190,90,130,*"), RowSpacing = 4, ColumnSpacing = 8 };
        void Add(Control c, int row, int column)
        {
            while (grid.RowDefinitions.Count <= row) grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            Grid.SetRow(c, row);
            Grid.SetColumn(c, column);
            grid.Children.Add(c);
        }
        string[] headers = { "Use", "Parameter", "Must match", "Tolerance", "" };
        for (int c = 0; c < headers.Length; c++) Add(new TextBlock { Text = headers[c], FontWeight = FontWeight.SemiBold }, 0, c);
        int r = 1;
        foreach (var row in editor.Rows)
        {
            var use = new CheckBox { DataContext = row, [!ToggleButton.IsCheckedProperty] = new Binding(nameof(row.Use)), [ToolTip.TipProperty] = row.Tip };
            Add(use, r, 0);
            Add(new TextBlock { Text = row.Name, VerticalAlignment = VerticalAlignment.Center, [ToolTip.TipProperty] = row.Tip }, r, 1);
            var must = new CheckBox
            {
                DataContext = row, [!ToggleButton.IsCheckedProperty] = new Binding(nameof(row.MustMatch)),
                [!IsEnabledProperty] = new Binding(nameof(row.Use)), [ToolTip.TipProperty] = HelpText.BeamMustMatch,
            };
            Add(must, r, 2);
            if (row.HasTolerance)
            {
                var tolerance = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
                tolerance.Children.Add(new TextBlock { Text = "±", VerticalAlignment = VerticalAlignment.Center });
                tolerance.Children.Add(new TextBox
                {
                    DataContext = row, Width = 70, [!TextBox.TextProperty] = new Binding(nameof(row.ToleranceText)),
                    [!IsEnabledProperty] = new Binding(nameof(row.Use)), [ToolTip.TipProperty] = row.Tip,
                });
                tolerance.Children.Add(new TextBlock { Text = row.Unit, VerticalAlignment = VerticalAlignment.Center });
                Add(tolerance, r, 3);
            }
            else Add(new TextBlock { Text = row.Exact, Opacity = 0.7, VerticalAlignment = VerticalAlignment.Center }, r, 3);
            if (row.HasLoose)
                Add(new CheckBox
                {
                    DataContext = row, Content = row.LooseLabel, [!ToggleButton.IsCheckedProperty] = new Binding(nameof(row.Loose)),
                    [!IsEnabledProperty] = new Binding(nameof(row.Use)), [ToolTip.TipProperty] = row.Tip,
                }, r, 4);
            r++;
        }

        var pairing = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 16 };
        pairing.Children.Add(new TextBlock { Text = "Pairing", VerticalAlignment = VerticalAlignment.Center, FontWeight = FontWeight.SemiBold });
        pairing.Children.Add(new RadioButton
        {
            Content = "many to one", GroupName = "pairing", [!ToggleButton.IsCheckedProperty] = new Binding(nameof(editor.ManyToOne)),
            [ToolTip.TipProperty] = HelpText.BeamManyToOne,
        });
        pairing.Children.Add(new RadioButton
        {
            Content = "many to many", GroupName = "pairing", [!ToggleButton.IsCheckedProperty] = new Binding(nameof(editor.ManyToMany)),
            [ToolTip.TipProperty] = HelpText.BeamManyToMany,
        });

        var scaleByMu = new CheckBox
        {
            Content = HelpText.BeamScaleByMuLabel, [!ToggleButton.IsCheckedProperty] = new Binding(nameof(editor.ScaleByMu)),
            [ToolTip.TipProperty] = HelpText.BeamScaleByMu,
        };

        var problem = new TextBlock { Foreground = new SolidColorBrush(Color.Parse("#C0392B")), TextWrapping = TextWrapping.Wrap };
        var ok = new Button { Content = "OK", IsDefault = true, MinWidth = 80 };
        var cancel = new Button { Content = "Cancel", IsCancel = true, MinWidth = 80 };
        var defaults = new Button { Content = "Defaults", [ToolTip.TipProperty] = "Every parameter and the pairing back to the defaults." };
        ok.Click += (_, _) =>
        {
            if (!editor.IsValid) { problem.Text = editor.Problem; return; }
            Close(true);
        };
        cancel.Click += (_, _) => Close(false);
        defaults.Click += (_, _) => { editor.Reset(); problem.Text = ""; };
        var buttons = new DockPanel { LastChildFill = false };
        DockPanel.SetDock(defaults, Dock.Left);
        buttons.Children.Add(defaults);
        var right = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        right.Children.Add(cancel);
        right.Children.Add(ok);
        DockPanel.SetDock(right, Dock.Right);
        buttons.Children.Add(right);

        var body = new StackPanel { Margin = new Thickness(16), Spacing = 12 };
        body.Children.Add(new TextBlock { Text = HelpText.BeamMatchIntro, TextWrapping = TextWrapping.Wrap });
        body.Children.Add(grid);
        body.Children.Add(pairing);
        body.Children.Add(scaleByMu);
        body.Children.Add(problem);
        body.Children.Add(buttons);
        Content = body;
    }
}
