using DSC.Shared.Graphs;

namespace DSC.Shared.Tests;

/// <summary>The Doses vs doses Results filters (crcrewso, 2026-12-03).</summary>
[TestClass]
public class DoseRowsTests
{
    private static ResultRow Row(string key, string? plan, int criterion = 0, long failed = 0, string? failure = null) =>
        new(key, "RD.1.dcm", "RD.2.dcm", DtaSpec.Defaults[criterion], 100, 100, failed, null, null, null, 0, failure,
            ReferencePlan: plan, EvaluatedPlan: plan);

    private static readonly string[] None = Array.Empty<string>();

    [TestMethod]
    public void PlansAreListedInNaturalOrderAndCriteriaInRunOrder()
    {
        var rows = new[] { Row("a", "Square10"), Row("b", "Square9", 1), Row("c", null, 2), Row("d", "Square9") };
        CollectionAssert.AreEqual(new[] { "plan unknown", "Square9", "Square10" }, DoseRows.Plans(rows).ToArray());
        CollectionAssert.AreEqual(new[] { DtaSpec.Defaults[0].Label, DtaSpec.Defaults[1].Label, DtaSpec.Defaults[2].Label },
            DoseRows.Criteria(rows).ToArray());
    }

    [TestMethod]
    public void ShowSplitsRowsByTheirOutcome()
    {
        var clean = Row("a", "P"); var failing = Row("b", "P", failed: 3); var error = Row("c", "P", failure: "grid mismatch");
        foreach (var (show, keeps) in new[]
        {
            (DoseRows.AllRows, new[] { true, true, true }),
            (DoseRows.WithFailures, new[] { false, true, false }),
            (DoseRows.NoFailures, new[] { true, false, false }),
            (DoseRows.Errors, new[] { false, false, true }),
        })
            CollectionAssert.AreEqual(keeps, new[] { clean, failing, error }.Select(r => DoseRows.Keeps(r, null, null, show, None)).ToArray(), show);
    }

    [TestMethod]
    public void PlanAndCriterionSetsKeepOnlyWhatIsTicked()
    {
        var row = Row("a", "OpenJawAAA", 1);
        Assert.IsTrue(DoseRows.Keeps(row, null, null, null, None));
        Assert.IsTrue(DoseRows.Keeps(row, new HashSet<string> { "OpenJawAAA" }, new HashSet<string> { DtaSpec.Defaults[1].Label }, null, None));
        Assert.IsFalse(DoseRows.Keeps(row, new HashSet<string> { "OpenMlcAAA" }, null, null, None));
        Assert.IsFalse(DoseRows.Keeps(row, null, new HashSet<string> { DtaSpec.Defaults[0].Label }, null, None));
        Assert.IsFalse(DoseRows.Keeps(row, new HashSet<string>(), null, null, None), "nothing ticked shows nothing");
    }

    [TestMethod]
    public void FindNeedsEveryWordAndKeepsNumbersWhole()
    {
        var row = Row("OpenJawAAA / 06x16x16", "OpenJawAAA");
        Assert.IsTrue(DoseRows.Keeps(row, null, null, null, ScanRows.Words("openjaw 16x16")));
        Assert.IsFalse(DoseRows.Keeps(row, null, null, null, ScanRows.Words("openjaw 6x6")), "6x6 isn't found in 16x16");
        Assert.IsFalse(DoseRows.Keeps(row, null, null, null, ScanRows.Words("openmlc")));
    }

    [TestMethod]
    public void OnlyFlaggedStillApplies()
    {
        Assert.IsFalse(DoseRows.Keeps(Row("a", "P"), null, null, null, None, onlyFlagged: true));
    }
}
