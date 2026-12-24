using DSC.Library.Comparing;
using DSC.Library.Matching;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace DSC.Shared.Tests;

/// <summary>DC4: when every criterion applies to one modality, the other modality's doses are not paired at all.</summary>
[TestClass]
public class ModalityFilterTests
{
    private static MatchPreview Preview(params BeamsCompared[] appliesTo)
    {
        string resources = ComparisonRunnerTests.Resources();
        var dtas = appliesTo.Select((a, i) => new DtaSpec(2 + i, 2, 95, true, AppliesTo: a)).ToArray();
        return ComparisonRunner.Preview(new ComparisonRequest(resources, resources, "Ref", "Tgt", dtas, DoseMatchStrategy.PlanUidAndBeamNumber));
    }

    [TestMethod]
    public void BothKeepsEveryPair()
    {
        var p = Preview(BeamsCompared.Both);
        Assert.AreEqual(26, p.Match.Pairs.Count);
        Assert.IsNull(p.LeftOutByModality);
        Assert.IsFalse(p.Summary.Contains("left out"));
    }

    [TestMethod]
    public void MixedCriteriaKeepEveryPair()
    {
        var p = Preview(BeamsCompared.Photon, BeamsCompared.Electron);
        Assert.AreEqual(26, p.Match.Pairs.Count);
        Assert.IsNull(p.LeftOutByModality);
    }

    [TestMethod]
    public void TheStartingCriteriaRunOneStrictTestPerModalityAndGammaOnBoth()
    {
        // crcrewso, 2026-12-24. The resources hold 18 photon and 8 electron pairs.
        string resources = ComparisonRunnerTests.Resources();
        var p = ComparisonRunner.Preview(new ComparisonRequest(resources, resources, "Ref", "Tgt", DtaSpec.Defaults, DoseMatchStrategy.PlanUidAndBeamNumber));
        CollectionAssert.AreEqual(new[] { 18, 8, 26 }, p.RowsPerCriterion.ToArray());
        Assert.IsNull(p.LeftOutByModality);
    }

    [TestMethod]
    public void PhotonOnlyLeavesTheElectronsOut()
    {
        var p = Preview(BeamsCompared.Photon, BeamsCompared.Photon);
        Assert.AreEqual(18, p.Match.Pairs.Count);
        Assert.AreEqual(16, p.LeftOutByModality!.Total, "8 electron pairs, a reference and an evaluated dose each");
        Assert.AreEqual(0, p.Match.UnmatchedReference.Count + p.Match.UnmatchedEvaluated.Count, "left out, not unpaired");
        StringAssert.Contains(p.Summary, "16 electron dose(s) left out (8 reference, 8 evaluated)");
    }

    [TestMethod]
    public void ElectronOnlyLeavesThePhotonsOut()
    {
        var p = Preview(BeamsCompared.Electron);
        Assert.AreEqual(8, p.Match.Pairs.Count);
        Assert.AreEqual(36, p.LeftOutByModality!.Total);
        StringAssert.Contains(p.Summary, "photon dose(s) left out");
    }

    [TestMethod]
    public void ARunRecordsWhatWasLeftOut()
    {
        string resources = ComparisonRunnerTests.Resources();
        var session = ComparisonRunner.Run(new ComparisonRequest(resources, resources, "Ref", "Tgt",
            new[] { new DtaSpec(2, 2, 95, true, AppliesTo: BeamsCompared.Electron) }, DoseMatchStrategy.PlanUidAndBeamNumber));
        Assert.AreEqual(8, session.Match.Pairs.Count);
        Assert.AreEqual(8, session.Rows.Count);
        StringAssert.Contains(session.Summary, "photon dose(s) left out");
    }
}
