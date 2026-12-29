using DSC.Library.Comparing;
using DSC.Library.Matching;
using DSC.Library.Results.DICOM;
using DSC.Plots;
using DSC.Shared.Graphs;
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
