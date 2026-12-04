using DSC.Library.Comparing;
using DSC.Library.Matching;
using DSC.Shared.Graphs;
using DSC.Shared.ViewModels;

namespace DSC.Shared.Tests;

/// <summary>The words every tab shares (UX15 C10, C12, S3).</summary>
[TestClass]
public class WordingTests
{
    [TestMethod]
    public void EveryTableCountsTheSameWay()
    {
        Assert.AreEqual("12 of 78 rows listed", HelpText.Listed(12, 78, "row"));
        Assert.AreEqual("1 of 1 pair listed", HelpText.Listed(1, 1, "pair"));
        Assert.AreEqual("0 of 0 pairs listed", HelpText.Listed(0, 0, "pair"));
    }

    [TestMethod]
    public void TheEmptyFigureSaysWhyItIsEmpty()
    {
        Assert.AreEqual("Run, then choose a pair", ScanRows.EmptyFigure(hasResult: false, hasRows: false));
        Assert.AreEqual("No pairs: see Unpaired", ScanRows.EmptyFigure(hasResult: true, hasRows: false));
        Assert.AreEqual("No comparison for this row", ScanRows.EmptyFigure(hasResult: true, hasRows: true));
    }

    [TestMethod]
    public void ListsShowWordsNotCodeNames()
    {
        Assert.AreEqual("Central-axis maximum (3 × 3 mean)", DisplayNames.Of(MaximumKind.CaxMax));
        Assert.AreEqual("Depth dose", DisplayNames.Of((object)CurveKind.DepthDose));
        Assert.AreEqual("plan label and beam name", MatchModes.Label(DoseMatchStrategy.PlanLabelAndBeamName));
        Assert.AreEqual("All energies", PairCatalog.AnyEnergy);
    }
}
