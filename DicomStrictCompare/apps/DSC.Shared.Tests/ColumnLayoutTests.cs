namespace DSC.Shared.Tests;

/// <summary>The results tables' column choosers and order (crcrewso, 2026-12-02, 2026-12-03).</summary>
[TestClass]
public class ColumnLayoutTests
{
    [TestMethod]
    public void ASavedOrderComesFirstAndNewColumnsFollowInTheirDefaultOrder()
    {
        var order = ColumnLayout.Results.Order(new[] { "Failure", "Key", "Gone" });
        Assert.AreEqual("Failure", order[0]);
        Assert.AreEqual("Key", order[1]);
        CollectionAssert.AreEqual(ColumnLayout.Results.Default.Where(c => c is not ("Failure" or "Key")).ToArray(), order.Skip(2).ToArray());
        Assert.AreEqual(ColumnLayout.Results.Default.Count, order.Count, "an unknown name is dropped");
        CollectionAssert.AreEqual(ColumnLayout.Results.Default.ToArray(), ColumnLayout.Results.Order(null).ToArray());
    }

    [TestMethod]
    public void TheDefaultOrderAndNoHiddenColumnsAreSavedAsNothing()
    {
        Assert.IsNull(ColumnLayout.Results.OrderToSave(ColumnLayout.Results.Default));
        Assert.IsNull(ColumnLayout.Results.HiddenToSave(Array.Empty<string>()));
        Assert.IsNull(ColumnLayout.Results.HiddenToSave(new[] { "Key" }), "Key can't be hidden");
        CollectionAssert.AreEqual(new[] { "Checks", "Failure" }, ColumnLayout.Results.HiddenToSave(new[] { "Failure", "Checks", "Failure" }));
        Assert.IsTrue(ColumnLayout.Results.Shown("Key", new[] { "Key" }));
        Assert.IsFalse(ColumnLayout.Results.Shown("Checks", new[] { "Checks" }));
    }

    [TestMethod]
    public void TheLayoutIsKeptWithTheSettings()
    {
        string path = Path.Combine(Path.GetTempPath(), $"dsc-columns-{Guid.NewGuid():N}.json");
        try
        {
            var order = ColumnLayout.Results.OrderToSave(new[] { "Failure", "Key" });
            new MachineSettings { ResultsColumnOrder = order, ResultsHiddenColumns = new[] { "s" } }.Save(path);
            var back = MachineSettings.Load(path, out string? problem);
            Assert.IsNull(problem);
            CollectionAssert.AreEqual(order, back.ResultsColumnOrder);
            CollectionAssert.AreEqual(new[] { "s" }, back.ResultsHiddenColumns);
            Assert.IsNull(MachineSettings.Defaults.ResultsColumnOrder);
        }
        finally { File.Delete(path); }
    }

    [TestMethod]
    public void EachScansTableKeepsItsRowColumnAndItsOwnLayout()
    {
        foreach (var table in new[] { ColumnLayout.ScanPairs, ColumnLayout.ScanSetPairs })
        {
            Assert.AreEqual("Row", table.AlwaysShown);
            Assert.AreEqual("Row", table.Default[0]);
            Assert.IsNull(table.Toggle(new[] { "Header" }, "Header", shown: true));
            Assert.IsNull(table.Toggle(null, "Row", shown: false), "Row can't be hidden");
        }
        CollectionAssert.AreEqual(new[] { "Dose" }, ColumnLayout.ScanPairs.Toggle(null, "Dose", shown: false));
        Assert.IsNull(ColumnLayout.ScanSetPairs.Toggle(null, "Dose", shown: false), "Scans vs scans has no Dose column");

        string path = Path.Combine(Path.GetTempPath(), $"dsc-columns-{Guid.NewGuid():N}.json");
        try
        {
            new MachineSettings
            {
                ScanPairsColumnOrder = new[] { "Scan", "Row" }, ScanPairsHiddenColumns = new[] { "Dose" },
                ScanSetPairsColumnOrder = new[] { "Scan B", "Row" }, ScanSetPairsHiddenColumns = new[] { "Scan A" },
            }.Save(path);
            var back = MachineSettings.Load(path, out string? problem);
            Assert.IsNull(problem);
            CollectionAssert.AreEqual(new[] { "Scan", "Row" }, back.ScanPairsColumnOrder);
            CollectionAssert.AreEqual(new[] { "Dose" }, back.ScanPairsHiddenColumns);
            CollectionAssert.AreEqual(new[] { "Scan B", "Row" }, back.ScanSetPairsColumnOrder);
            CollectionAssert.AreEqual(new[] { "Scan A" }, back.ScanSetPairsHiddenColumns);
        }
        finally { File.Delete(path); }
    }

    [TestMethod]
    public void TheProfileMetricsAreKeptWithTheSettings()
    {
        Assert.IsNull(MachineSettings.MetricsToSave(DSC.Library.Profiles.ProfileMetricChoice.AapmDefault), "the default saves as nothing");
        var before = DSC.Library.Profiles.ProfileMetricChoice.Current;   // a view model sets it for the whole process
        string path = Path.Combine(Path.GetTempPath(), $"dsc-metrics-{Guid.NewGuid():N}.json");
        try
        {
            var chosen = new[] { DSC.Library.Profiles.ProfileMetric.FlatnessIec, DSC.Library.Profiles.ProfileMetric.SymmetryIec };
            new MachineSettings { ProfileMetrics = MachineSettings.MetricsToSave(chosen), IecBanding = DSC.Library.Profiles.IecBanding.HalfField }.Save(path);
            var back = MachineSettings.Load(path, out string? problem);
            Assert.IsNull(problem);
            var choice = back.MetricChoice();
            CollectionAssert.AreEqual(chosen, choice.Shown.ToArray());
            Assert.AreEqual(DSC.Library.Profiles.IecBanding.HalfField, choice.Banding);
            Assert.AreEqual(DSC.Library.Profiles.ProfileMetricChoice.Default, MachineSettings.Defaults.MetricChoice());
            var vm = new DSC.Shared.ViewModels.MainViewModel((_, _) => Task.FromResult<string?>(null), path);
            Assert.AreEqual(choice, vm.MetricChoice, "the Settings tab shows what was saved");
            Assert.IsTrue(vm.IecHalfField);
        }
        finally
        {
            File.Delete(path);
            DSC.Library.Profiles.ProfileMetricChoice.Current = before;
        }
    }
}
