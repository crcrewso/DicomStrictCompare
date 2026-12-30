using System.Globalization;
using DSC.Library;
using DSC.Library.Maps;
using DSC.Library.Matching;
using ScottPlot;

namespace DSC.Shared.Graphs;

/// <summary>What a difference is drawn against: the run's reference dose, tolerance and threshold for the pair.</summary>
public sealed record SectionScale(double ReferenceDose, double TolerancePercent, double ThresholdPercent, bool Local)
{
    /// <summary>
    /// From a pair's rows: the widest tolerance and the lowest threshold among them, and a percentage of each point only
    /// when every criterion is local. Null when no row has a reference dose.
    /// </summary>
    public static SectionScale? From(IEnumerable<ResultRow> rows)
    {
        var usable = rows.Where(r => r.MaximumDose is > 0).ToArray();
        if (usable.Length == 0) return null;
        bool local = usable.All(r => !r.Criterion.Global);
        return new SectionScale(usable[0].MaximumDose!.Value, usable.Max(r => r.Criterion.DoseDifferencePercent),
            usable.Min(r => r.Criterion.ThresholdPercent), local);
    }
}

/// <summary>
/// A pair's doses on flat sections (<see cref="DoseSection"/>), a column each: the reference, the evaluated, and the
/// evaluated less the reference. It is how an arc is drawn, on screen and in an export.
/// </summary>
public sealed record SectionFigure(string Title, IReadOnlyList<SectionFigure.Panel> Panels, SectionScale Scale)
{
    /// <summary>One section's three pictures; the difference is NaN below the threshold or where a grid has no dose.</summary>
    public sealed record Panel(DoseSection Section, double[,] Reference, double[,] Evaluated, double[,] Difference);

    public const string ConventionNote =
        "In patient coordinates, about the plan's isocentre. The cylinder is as large as the diode layer of a Sun Nuclear ArcCHECK, and its angle is the gantry's at "
        + "couch 0, head first supine; it shows the calculated dose where it stands, not a measurement. The difference is a percentage of the global reference dose, or of "
        + "each point when every criterion is local, in full colour at the widest tolerance. Grey is below the lowest threshold, or outside a dose grid.";

    public const int CylinderWidth = 1600, CylinderHeight = 1300, PlanesWidth = 2800, PlanesHeight = 1500;
    public bool IsCylinder => Panels.Count == 1;

    /// <summary>One hue, light to dark, for dose; two about a neutral middle for the difference.</summary>
    private static readonly Color[] DoseColours = Hex("#f4f8fd", "#b7d3f6", "#6da7ec", "#2a78d6", "#184f95", "#0d2a52"),
        DifferenceColours = Hex("#1c5cab", "#86b6ef", "#f0efec", "#f0a08f", "#b3261e");
    private static readonly Color Blank = Color.FromHex("#d9d9d9");
    private static bool HasValues(double[,] values) => values.Cast<double>().Any(double.IsFinite);
    private static Color[] Hex(params string[] colours) => colours.Select(Color.FromHex).ToArray();

    /// <summary>
    /// The unwrapped cylinder, or the five planes, through the beam's isocentre; or why not. Everything is in patient
    /// coordinates, so any gantry, collimator or couch angle will do.
    /// </summary>
    public static (SectionFigure? Figure, string? Refusal) For(MatchedDosePair pair, DoseMatrixOptimal reference, DoseMatrixOptimal evaluated,
        SectionScale? scale, bool cylinder, string beam)
    {
        ArgumentNullException.ThrowIfNull(pair);
        if (pair.Source.Beam?.IsocenterPosition is not { Count: >= 3 } iso) return (null, "no isocentre in the plan");
        var centre = new Position3(iso[0], iso[1], iso[2]);
        scale ??= new SectionScale(reference.MaxPointDose.Dose, 3, 10, false);
        var panels = (cylinder ? new[] { DoseSection.Cylinder(centre) } : DoseSection.Planes(centre, reference)).Select(section =>
        {
            double[,] a = section.Sample(reference), b = section.Sample(evaluated, pair.DoseScale), d = new double[a.GetLength(0), a.GetLength(1)];
            for (int r = 0; r < d.GetLength(0); r++)
                for (int c = 0; c < d.GetLength(1); c++)
                    d[r, c] = a[r, c] > 0 && a[r, c] >= scale.ThresholdPercent / 100 * scale.ReferenceDose
                        ? 100 * (b[r, c] - a[r, c]) / (scale.Local ? a[r, c] : scale.ReferenceDose) : double.NaN;
            return new Panel(section, a, b, d);
        }).ToArray();
        if (!panels.Any(p => HasValues(p.Reference)))
            return (null, $"the reference dose grid doesn't reach the {(cylinder ? "cylinder" : "planes")} about the isocentre");
        return (new SectionFigure(beam, panels, scale), null);
    }

    /// <summary>Draws the figure, making the multiplot three rows with a column for each section.</summary>
    public void Fill(IMultiplot multiplot, string? reference, string? evaluated, bool small = false)
    {
        ArgumentNullException.ThrowIfNull(multiplot);
        int columns = Panels.Count;
        while (multiplot.Count() < 3 * columns) multiplot.AddPlot();
        while (multiplot.Count() > 3 * columns) multiplot.RemovePlot(multiplot.GetPlot(multiplot.Count() - 1));
        var layout = new ScottPlot.MultiplotLayouts.CustomGrid();
        double top = Panels.SelectMany(p => p.Reference.Cast<double>().Concat(p.Evaluated.Cast<double>())).Where(double.IsFinite).DefaultIfEmpty(0).Max();
        if (!(top > 0)) top = 1;
        string N(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);
        string percent = Scale.Local ? "% of each point" : $"% of {N(Scale.ReferenceDose)} Gy";
        // A row's scale stands beside its last picture that has values.
        int[] scaleAt = new[] { Panels.Select(p => p.Reference), Panels.Select(p => p.Evaluated), Panels.Select(p => p.Difference) }
            .Select(row => row.ToList().FindLastIndex(HasValues)).ToArray();
        for (int c = 0; c < columns; c++)
        {
            var (section, a, b, d) = Panels[c];
            foreach (var (row, values, name, label) in new[]
            {
                (0, a, reference ?? "Reference", "Gy"), (1, b, evaluated ?? "Evaluated", "Gy"),
                (2, d, $"{evaluated ?? "Evaluated"} less {reference ?? "Reference"}", percent)
            })
            {
                var plot = multiplot.GetPlot(3 * c + row);
                Reset(plot);
                layout.Set(plot, new GridCell(row, c, 3, columns));
                double hu = Half(section.U), hv = Half(section.V);
                var place = new CoordinateRect(section.U[0] - hu, section.U[^1] + hu, section.V[0] - hv, section.V[^1] + hv);
                if (HasValues(values))
                {
                    var map = plot.Add.Heatmap(values);
                    map.Colormap = new ScottPlot.Colormaps.CustomInterpolated(row == 2 ? DifferenceColours : DoseColours);
                    map.ManualRange = row == 2 ? new ScottPlot.Range(-Scale.TolerancePercent, Scale.TolerancePercent) : new ScottPlot.Range(0, top);
                    map.NaNCellColor = Blank;
                    map.Position = place;
                    if (c == scaleAt[row]) plot.Add.ColorBar(map).Label = label;
                }
                else
                {
                    // ScottPlot can't range a map with no numbers in it: nothing here reaches the threshold, or a dose grid.
                    var blank = plot.Add.Rectangle(place);
                    (blank.FillColor, blank.LineWidth) = (Blank, 0);
                }
                string what = columns == 1 ? $"{section.Name}: {name}" : row == 0 ? $"{section.Name}\n{name}" : name;
                plot.Title(row == 0 && c == 0 ? $"{Title}\n{what}" : what, small ? 11 : 15);
                plot.XLabel(row == 2 || columns > 1 ? section.ULabel : "", small ? 10 : 13);
                plot.YLabel(section.VLabel, small ? 10 : 13);
                if (IsCylinder)
                {
                    plot.Axes.Bottom.TickGenerator = new ScottPlot.TickGenerators.NumericFixedInterval(45);
                    plot.Axes.SetLimits(-180, 180, section.V[0], section.V[^1]);
                }
                else
                {
                    plot.Axes.SetLimits(section.U[0], section.U[^1], section.V[0], section.V[^1]);
                    plot.Axes.SquareUnits();
                }
            }
        }
        multiplot.Layout = layout;
        static double Half(double[] at) => at.Length > 1 ? (at[1] - at[0]) / 2 : 0.5;
    }

    /// <summary>Back to one empty plot, as the curves are drawn on.</summary>
    public static Plot One(IMultiplot multiplot)
    {
        ArgumentNullException.ThrowIfNull(multiplot);
        while (multiplot.Count() > 1) multiplot.RemovePlot(multiplot.GetPlot(multiplot.Count() - 1));
        var plot = multiplot.GetPlot(0);
        Reset(plot);
        var layout = new ScottPlot.MultiplotLayouts.CustomGrid();
        layout.Set(plot, new GridCell(0, 0, 1, 1));
        multiplot.Layout = layout;
        return plot;
    }

    private static void Reset(Plot plot)
    {
        plot.Clear();
        plot.Axes.Rules.Clear();
        foreach (var bar in plot.Axes.GetPanels().OfType<ScottPlot.Panels.ColorBar>().ToArray()) plot.Axes.Remove(bar);
        plot.Axes.Bottom.TickGenerator = new ScottPlot.TickGenerators.NumericAutomatic();
        plot.Legend.IsVisible = false;
    }

    public void SavePng(string path, string? reference, string? evaluated)
    {
        var multiplot = new Multiplot();
        Fill(multiplot, reference, evaluated);
        DSC.Plots.PlotSaver.Save(path, IsCylinder ? CylinderWidth : PlanesWidth, IsCylinder ? CylinderHeight : PlanesHeight, multiplot.Render);
    }
}
