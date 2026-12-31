using DSC.Library.Comparing;
using DSC.Library.Matching;
using DSC.Library.Profiles;
using DSC.Library.Results.DICOM;
using DSC.Plots;
using DSC.Shared.Graphs;
using DSC.Shared.ViewModels;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace DSC.Shared.Tests;

/// <summary>UX34: each export in a folder of its own, with a depth-dose plot per pair filed by plan.</summary>
[TestClass]
public class DoseExportTests
{
    private static ComparisonSession SelfRun()
    {
        string resources = ComparisonRunnerTests.Resources();
        return ComparisonRunner.Run(new ComparisonRequest(resources, resources, "Ref", "Tgt",
            new[] { new DtaSpec(2, 2, 95, true), new DtaSpec(1, 1, 95, true) }, DoseMatchStrategy.PlanUidAndBeamNumber));
    }

    [TestMethod]
    public void EachExportHasItsOwnFolderWithPlotsFiledByPlan()
    {
        var session = SelfRun();
        string root = Directory.CreateTempSubdirectory("dsc-export-").FullName;
        try
        {
            var all = DoseExport.Write(session, root);
            Assert.AreEqual(session.Match.Pairs.Count, all.Plots + all.NotDrawn.Sum(n => n.Pairs), "a pair is drawn once, or counted with a reason");
            Assert.IsTrue(all.Plots > 0, all.ToString());
            Assert.AreEqual(root, Path.GetDirectoryName(all.Folder));
            CollectionAssert.AreEquivalent(new[] { all.Files[0] }, Directory.GetFiles(all.Folder), "the CSV alone beside plots/");
            var images = Directory.GetFiles(Path.Combine(all.Folder, "plots"), "*", SearchOption.AllDirectories);
            Assert.AreEqual(all.Plots, images.Length);
            foreach (string image in images)
            {
                Assert.AreEqual(3, Path.GetRelativePath(all.Folder, image).Split(Path.DirectorySeparatorChar).Length, "plots/plan/beam.png: " + image);
                CollectionAssert.AreEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47 }, File.ReadAllBytes(image).Take(4).ToArray(), image);
            }

            // Every plot named in the CSV is there, and each is named.
            int column = Array.IndexOf(CsvReport.ResultColumns, "Plot");
            var named = File.ReadAllLines(all.Files[0]).Skip(1).Select(l => l.Split(',')[column + l.Split(',').Length - CsvReport.ResultColumns.Length].Trim('"')).Where(n => n.Length > 0).ToHashSet();
            CollectionAssert.AreEquivalent(images.Select(i => Path.GetRelativePath(all.Folder, i)).ToArray(), named.ToArray());

            // The same run again leaves the first export alone; a dose against itself has nothing failing.
            var failing = DoseExport.Write(session, root, PlotSelection.Failing);
            Assert.AreNotEqual(all.Folder, failing.Folder);
            Assert.AreEqual(0, failing.Plots);
            Assert.IsFalse(Directory.Exists(Path.Combine(failing.Folder, "plots")));
            Assert.AreEqual(2, Directory.GetFileSystemEntries(root).Length, "nothing loose in the chosen folder");
        }
        finally { Directory.Delete(root, true); }
    }

    /// <summary>The planes read for a plot give the depth dose and the surface a whole read gives.</summary>
    [TestMethod]
    public void ThePlanesBesideTheAxisGiveTheWholeGridsDepthDose()
    {
        foreach (var pair in SelfRun().Match.Pairs)
        {
            var whole = BeamLines.Load(pair, DoseGridReader.Read);
            var axis = DoseExport.LoadAxis(pair);
            Assert.AreEqual(whole.FrameNote, axis.FrameNote);
            var (a, b) = (BeamLines.DepthDose(whole), BeamLines.DepthDose(axis));
            CollectionAssert.AreEqual(a.Positions, b.Positions);
            CollectionAssert.AreEqual(a.Source, b.Source);
            CollectionAssert.AreEqual(a.Target, b.Target);
        }
    }

    /// <summary>The rows read for the profiles give what a whole read gives, at dmax and at every depth asked for.</summary>
    [TestMethod]
    public void TheRowsBesideEachDepthGiveTheWholeGridsProfiles()
    {
        var depths = DepthSettings.Parse("dmax, 0, 33.3, 100, 5000");
        int compared = 0;
        foreach (var pair in SelfRun().Match.Pairs)
        {
            var whole = BeamLines.Load(pair, DoseGridReader.Read);
            if (whole.Frame is null) continue;
            var part = DoseExport.LoadFor(pair, depths);
            foreach (var kind in new[] { CurveKind.Crossplane, CurveKind.Inplane })
                foreach (var (a, b) in BeamLines.ProfilesAtAllDepths(whole, kind, BeamLines.DepthList(depths)).Zip(BeamLines.ProfilesAtAllDepths(part, kind, BeamLines.DepthList(depths))))
                {
                    Assert.AreEqual(a.Tag, b.Tag);
                    CollectionAssert.AreEqual(a.Source, b.Source, a.Title);
                    CollectionAssert.AreEqual(a.Target, b.Target, a.Title);
                    compared += a.Overlap().Positions.Length;
                }
        }
        Assert.IsTrue(compared > 1000, $"{compared} points");
    }

    /// <summary>Profiles are images of their own beside the depth dose, and the CSV names each.</summary>
    [TestMethod]
    public void ProfilesAreDrawnWhenAskedFor()
    {
        var session = SelfRun();
        string root = Directory.CreateTempSubdirectory("dsc-export-").FullName;
        try
        {
            var both = DoseExport.Write(session, root, curves: new DosePlots(true, DepthSettings.Default));
            var images = Directory.GetFiles(Path.Combine(both.Folder, "plots"), "*", SearchOption.AllDirectories);
            Assert.AreEqual(both.Plots, images.Length);
            int across = images.Count(i => i.EndsWith(" crossplane.png")), along = images.Count(i => i.EndsWith(" inplane.png"));
            Assert.IsTrue(across > 0 && across == along && images.Length == 3 * across, $"{images.Length} images, {across} crossplane, {along} inplane");
            string csv = File.ReadAllText(both.Files[0]);
            foreach (string image in images) StringAssert.Contains(csv, Path.GetRelativePath(both.Folder, image));

            var profiles = DoseExport.Write(session, root, curves: new DosePlots(false, new DepthSettings(new[] { 50.0 }, includeDmax: false)));
            Assert.AreEqual(2 * across, profiles.Plots);
            // A depth no grid reaches leaves no image, and the status says why.
            var deep = DoseExport.Write(session, root, curves: new DosePlots(false, new DepthSettings(new[] { 5000.0 }, includeDmax: false)));
            Assert.AreEqual(0, deep.Plots);
            StringAssert.Contains(deep.ToString(), "no crossplane depth is inside both dose grids");
        }
        finally { Directory.Delete(root, true); }
    }

    /// <summary>The reference phantom's doses with their static beams called arcs in the plan, which is all that makes one.</summary>
    private static string ArcFolder()
    {
        string folder = Directory.CreateTempSubdirectory("dsc-arcs-").FullName;
        int patched = 0;
        foreach (string file in Directory.GetFiles(ComparisonRunnerTests.Resources(), "R*.dcm"))
        {
            byte[] bytes = File.ReadAllBytes(file);
            if (Path.GetFileName(file).StartsWith("RP", StringComparison.Ordinal))
                // GantryRotationDirection (300A,011F), CS, 4 bytes: NONE becomes CW and two spaces, in explicit or implicit VR.
                foreach (byte[] tag in new[] { new byte[] { 0x0A, 0x30, 0x1F, 0x01, 0x43, 0x53, 4, 0 }, new byte[] { 0x0A, 0x30, 0x1F, 0x01, 4, 0, 0, 0 } })
                    for (int at = 0; (at = bytes.AsSpan(at).IndexOf(tag) is var i and >= 0 ? at + i + tag.Length : -1) > 0;)
                    {
                        "CW  "u8.CopyTo(bytes.AsSpan(at));
                        patched++;
                    }
            File.WriteAllBytes(Path.Combine(folder, Path.GetFileName(file)), bytes);
        }
        Assert.IsTrue(patched > 0, "no gantry direction found to change");
        return folder;
    }

    /// <summary>An arc gets its cylinder and planes (crcrewso, 2026-12-30), in the export and on the Graphs tab, and no curves.</summary>
    [TestMethod]
    public async Task AnArcIsDrawnOnACylinderAndPlanes()
    {
        string arcs = ArcFolder(), root = Directory.CreateTempSubdirectory("dsc-export-").FullName;
        try
        {
            var session = ComparisonRunner.Run(new ComparisonRequest(arcs, arcs, "Ref", "Tgt",
                new[] { new DtaSpec(2, 2, 95, true), new DtaSpec(1, 1, 10, true) }, DoseMatchStrategy.PlanUidAndBeamNumber));
            Assert.IsTrue(session.Match.Pairs.Count > 0 && session.Match.Pairs.All(p => p.Source.Beam!.IsArc));
            var drawn = DoseExport.Write(session, root);
            Assert.IsTrue(drawn.Plots > 0, drawn.ToString());
            var images = Directory.GetFiles(Path.Combine(drawn.Folder, "plots"), "*", SearchOption.AllDirectories).Select(Path.GetFileName).Order().ToArray();
            Assert.AreEqual(2 * session.Match.Pairs.Count, images.Length, drawn.ToString());
            Assert.AreEqual(session.Match.Pairs.Count, images.Count(i => i!.EndsWith(" cylinder.png", StringComparison.Ordinal)));
            Assert.AreEqual(session.Match.Pairs.Count, images.Count(i => i!.EndsWith(" planes.png", StringComparison.Ordinal)));
            var none = DoseExport.Write(session, root, curves: DosePlots.DepthDoseOnly with { Arcs = false });
            Assert.AreEqual(0, none.Plots);
            StringAssert.Contains(none.ToString(), "an arc, whose plots weren't chosen");

            var vm = new GraphViewModel(DoseGridReader.Read) { Kind = CurveKind.Cylinder };
            vm.SetSession(session);
            for (int i = 0; i < 200 && vm.Sections is null; i++) await Task.Delay(50);
            Assert.IsNotNull(vm.Sections, vm.Status);
            Assert.IsNull(vm.Curves);
            Assert.IsFalse(vm.DepthEnabled);
            Assert.AreEqual((2.0, 10.0, false), (vm.Sections!.Scale.TolerancePercent, vm.Sections.Scale.ThresholdPercent, vm.Sections.Scale.Local));
            // The same dose twice: no difference wherever there is one, and the figure goes back to one plot for a curve.
            Assert.IsTrue(vm.Sections.Panels[0].Difference.Cast<double>().All(d => double.IsNaN(d) || d == 0));
            ScottPlot.IMultiplot multiplot = new ScottPlot.Multiplot();
            vm.Sections.Fill(multiplot, "Ref", "Tgt");
            Assert.AreEqual(3, multiplot.Subplots.Count);
            vm.Kind = CurveKind.Planes;
            vm.Sections!.Fill(multiplot, "Ref", "Tgt");
            Assert.AreEqual(15, multiplot.Subplots.Count);
            // Equal pictures at every size, each with its whole section, however often the window was resized (UX64).
            foreach (var (width, height) in new[] { (1300, 700), (300, 200), (1080, 490), (1300, 700) })
            {
                using var surface = SkiaSharp.SKSurface.Create(new SkiaSharp.SKImageInfo(width, height));
                multiplot.Render(surface.Canvas, new ScottPlot.PixelRect(0, width, height, 0));
                if (width < 1000) continue;
                var areas = multiplot.Subplots.GetPlots().Select(p => p.LastRender.DataRect).ToArray();
                Assert.IsTrue(areas.Max(a => a.Width) - areas.Min(a => a.Width) < 12, string.Join(", ", areas.Select(a => a.Width)));
                for (int i = 0; i < 15; i++)
                {
                    var (section, limits, area) = (vm.Sections.Panels[i / 3].Section, multiplot.Subplots.GetPlot(i).Axes.GetLimits(), areas[i]);
                    double across = limits.HorizontalSpan / area.Width, up = limits.VerticalSpan / area.Height;
                    Assert.AreEqual(1, across / up, 0.02, $"picture {i} at {width}: one scale both ways");
                    Assert.IsTrue(limits.Left <= section.U[0] + 0.01 && limits.Right >= section.U[^1] - 0.01 && limits.Bottom <= section.V[0] + 0.01 && limits.Top >= section.V[^1] - 0.01, $"picture {i} at {width} is cut off: {limits}");
                    Assert.IsTrue(Math.Min(limits.HorizontalSpan / (section.U[^1] - section.U[0]), limits.VerticalSpan / (section.V[^1] - section.V[0])) < 1.1, $"picture {i} at {width} is too small: {limits}");
                }
            }
            SectionFigure.One(multiplot);
            Assert.AreEqual(1, multiplot.Subplots.Count);
            vm.Kind = CurveKind.DepthDose;
            Assert.IsNull(vm.Sections);
            Assert.IsNotNull(vm.Curves);
        }
        finally { Directory.Delete(arcs, true); Directory.Delete(root, true); }
    }

    /// <summary>The export's question: depth doses alone at first, and any mix of the Graphs tab's depths and others, once each.</summary>
    [TestMethod]
    public void TheExportsQuestionGivesTheDepthsChosen()
    {
        var form = new ExportPlotsViewModel();
        form.Open(PlotSelection.All, DepthSettings.Default);
        StringAssert.Contains(form.GraphDepthsLabel, "dmax, 50, 100, 200 mm");
        Assert.AreEqual(DosePlots.DepthDoseOnly, form.Choice());
        form.OtherText = "15, 100 mm";
        Assert.IsTrue(form.OtherDepths, "typing ticks the box");
        Assert.AreEqual("15, 100 mm", form.Choice()!.Profiles!.ToString());
        form.GraphDepths = true;
        Assert.AreEqual("dmax, 15, 50, 100, 200 mm", form.Choice()!.Profiles!.ToString());
        form.OtherText = "deep";
        Assert.IsNull(form.Choice());
        StringAssert.Contains(form.Problem, "deep");
        (form.OtherText, form.GraphDepths, form.DepthDose) = ("", false, false);
        Assert.AreEqual(new DosePlots(false, null), form.Choice(), "the arcs' plots alone");
        form.Arcs = false;
        Assert.IsNull(form.Choice());
        StringAssert.Contains(form.Problem, "at least one");
        form.Open(PlotSelection.Failing, DepthSettings.Default);
        StringAssert.Contains(form.Intro, "failed point");
    }

    /// <summary>Two curves that agree still look like two (crane, 2026-12-29); each depth of several keeps a colour of its own.</summary>
    [TestMethod]
    public void TheTwoSidesOfAPlotDifferInColour()
    {
        var pair = BeamLines.Load(SelfRun().Match.Pairs[0], DoseGridReader.Read);
        var curve = BeamLines.DepthDose(pair);
        ScottPlot.Color[] Colours(params ProfileCurve[] curves)
        {
            using var plot = new ScottPlot.Plot();
            Assert.IsTrue(CurvePlot.Fill(plot, curves, "Ref", "Tgt"));
            return plot.GetPlottables<ScottPlot.Plottables.Scatter>().Select(l => l.Color).ToArray();
        }
        Assert.AreEqual(2, Colours(curve).Distinct().Count());
        Assert.AreEqual(4, Colours(curve, curve).Distinct().Count());
    }

    /// <summary>A run that asked for the card and used the processor says so, and why (crane, 2026-12-29).</summary>
    [TestMethod]
    public void GammaThatLeavesTheCardIsReported()
    {
        Assert.IsNull(ComparisonRunner.GammaOnProcessor(null, null, 0));
        StringAssert.Contains(ComparisonRunner.GammaOnProcessor("No OpenCL graphics card.", null, 3), "ran on the processor, with the same counts: No OpenCL graphics card");
        StringAssert.Contains(ComparisonRunner.GammaOnProcessor(null, "out of resources", 2), "2 pair(s)' gamma ran on the processor");
        StringAssert.Contains(ComparisonRunner.GammaOnProcessor(null, null, 1), "couldn't take");
        var session = SelfRun();
        Assert.IsNull(session.GammaNote, "only the graphics-card engine's runs");
    }

    /// <summary>Paired without MU, the evaluated curve is scaled as the comparison scales the dose.</summary>
    [TestMethod]
    public void AScaledPairIsDrawnAsItWasCompared()
    {
        var pair = SelfRun().Match.Pairs[0];
        var scaled = BeamLines.DepthDose(DoseExport.LoadAxis(new MatchedDosePair(pair.Key, pair.Source, pair.Target) { DoseScale = 2 }));
        CollectionAssert.AreEqual(scaled.Source.Select(v => 2 * v).ToArray(), scaled.Target);
        StringAssert.Contains(scaled.TargetName, "for MU");
    }

    [TestMethod]
    public void NamesSuitWindowsToo()
    {
        Assert.AreEqual("A_B_ 10x10", ExportFolder.Safe(" A/B: 10x10. "));
        Assert.AreEqual("unnamed", ExportFolder.Safe(" . "));
        Assert.AreEqual(80, ExportFolder.Safe(new string('x', 200)).Length);
    }

    [TestMethod]
    public void TheCommandLineChoosesThePlotsAndAliases()
    {
        Assert.AreEqual(PlotSelection.Failing, LaunchOptions.Parse(new[] { "--export-plots", "failing" }).ExportPlots);
        Assert.IsNull(LaunchOptions.Parse(new[] { "--run" }).ExportPlots);
        var aliases = LaunchOptions.Parse(new[] { "--doses-alias", "AAA 18", "--scans-alias", "Unit A" });
        Assert.AreEqual(("AAA 18", "Unit A"), (aliases.DosesAlias, aliases.ScansAlias));
    }
}
