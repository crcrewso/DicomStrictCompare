using DSClibrary.Checks;
using DSClibrary.Matching;
using DSCprototypes.Shared;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace DSCprototypes.Shared.Tests;

/// <summary>The Checks column: header checks once per pair, marked and counted only when one flags.</summary>
[TestClass]
public class CheckRowsTests
{
    private static ResultRow Row(HeaderCheckResult? checks) =>
        new("k", "RD.1.dcm", "RD.2.dcm", DtaSpec.Defaults[0], 0, 0, 0, null, null, null, 0, null, Checks: checks);

    private static HeaderCheckResult Graded(GridMismatch grid) => new(
        grid.Level == GridMismatchLevel.None ? Array.Empty<HeaderFinding>()
            : new[] { new HeaderFinding("grid", grid.Significant ? CheckLevel.Flag : CheckLevel.Note, "grid " + grid.Description) },
        grid);

    [TestMethod]
    public void ASelfComparisonAgreesEverywhereAndIsNotCounted()
    {
        string resources = ComparisonRunnerTests.Resources();
        var session = ComparisonRunner.Run(new ComparisonRequest(resources, resources, "Ref", "Tgt",
            new[] { new DtaSpec(2, 2, 95, true) }, DoseMatchStrategy.PlanAndBeamUid));
        Assert.IsTrue(session.Rows.All(r => r.Grid is { Level: GridMismatchLevel.None } && r.Checks!.Findings.Count == 0),
            string.Join("; ", session.Rows.Select(r => r.ChecksText).Distinct()));
        // Each dose against itself: byte identical, so every voxel is compared and no engine runs.
        Assert.IsTrue(session.Rows.All(r => r.Identical && r.ChecksText == ResultRow.IdenticalText && r.Compared == r.TotalVoxels));
        Assert.AreEqual(session.Match.Pairs.Count, session.IdenticalPairs);
        Assert.AreEqual(0, session.FlaggedPairs);
        Assert.IsFalse(session.Summary.Contains("header checks", StringComparison.Ordinal), session.Summary);
    }

    [TestMethod]
    public void OnlyASignificantRatioIsMarked()
    {
        var fine = new GridGeometry(new double?[] { 1, 1, 1 }, new double[] { 0, 0, 0 }, new[] { 10, 10, 10 }, new double[] { 1, 0, 0, 0, 1, 0 });
        var coarse = fine with { Spacing = new double?[] { 2.5, 2.5, 3 } };
        var shifted = fine with { Origin = new double[] { 0, -1, 0 }, Count = new[] { 10, 12, 10 } };

        var flagged = Row(Graded(GridMismatch.Of(fine, coarse)));
        Assert.IsTrue(flagged.Flagged);
        Assert.IsTrue(flagged.GridFlagged);
        StringAssert.StartsWith(flagged.ChecksDisplay, "⚠ grid 1 x 1 x 1 mm vs 2.5 x 2.5 x 3 mm");

        var extent = Row(Graded(GridMismatch.Of(fine, shifted)));
        Assert.AreEqual(GridMismatchLevel.Extent, extent.Grid!.Level);
        Assert.IsFalse(extent.Flagged);
        Assert.AreEqual(extent.ChecksText, extent.ChecksDisplay, "extent gets text only");

        Assert.IsFalse(Row(null).Flagged);
        Assert.AreEqual("", Row(null).ChecksDisplay);
    }

    [TestMethod]
    public void TheMatchKeyCanBeChosenOnTheCommandLine()
    {
        Assert.AreEqual(DoseMatchStrategy.PlanLabelAndBeamName, LaunchOptions.Parse(new[] { "--match", "label" }).Match);
        Assert.AreEqual(DoseMatchStrategy.Identifier, LaunchOptions.Parse(new[] { "--match", "PATIENT" }).Match);
        Assert.AreEqual(DoseMatchStrategy.PlanUidAndBeamName, LaunchOptions.Parse(new[] { "--match", "uid" }).Match);
        Assert.IsNull(LaunchOptions.Parse(new[] { "--match", "nonsense" }).Match);
        Assert.IsNull(LaunchOptions.Parse(new[] { "--run" }).Match);
    }
}
