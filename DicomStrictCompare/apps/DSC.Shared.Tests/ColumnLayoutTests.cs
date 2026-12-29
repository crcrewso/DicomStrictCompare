namespace DSC.Shared.Tests;

/// <summary>The results tables' column choosers and order (crcrewso, 2026-12-02, 2026-12-03).</summary>
[TestClass]
public class ColumnLayoutTests
{
    [TestMethod]
    public void ASavedOrderComesFirstAndNewColumnsFollowInTheirDefaultOrder()
    {
        var order = ColumnLayout.Results.Order(new[] { "Error", "Key", "Gone" });
        Assert.AreEqual("Error", order[0]);
        Assert.AreEqual("Key", order[1]);
        CollectionAssert.AreEqual(ColumnLayout.Results.Default.Where(c => c is not ("Error" or "Key")).ToArray(), order.Skip(2).ToArray());
        Assert.AreEqual(ColumnLayout.Results.Default.Count, order.Count, "an unknown name is dropped");
        CollectionAssert.AreEqual(ColumnLayout.Results.Default.ToArray(), ColumnLayout.Results.Order(null).ToArray());
    }

    [TestMethod]
    public void TheDefaultOrderAndNoHiddenColumnsAreSavedAsNothing()
    {
        Assert.IsNull(ColumnLayout.Results.OrderToSave(ColumnLayout.Results.Default));
        Assert.IsNull(ColumnLayout.Results.HiddenToSave(Array.Empty<string>()));
        Assert.IsNull(ColumnLayout.Results.HiddenToSave(new[] { "Key" }), "Key can't be hidden");
        CollectionAssert.AreEqual(new[] { "Checks", "Error" }, ColumnLayout.Results.HiddenToSave(new[] { "Error", "Checks", "Error" }));
        Assert.IsTrue(ColumnLayout.Results.Shown("Key", new[] { "Key" }));
        Assert.IsFalse(ColumnLayout.Results.Shown("Checks", new[] { "Checks" }));
    }

    [TestMethod]
    public void TheLayoutIsKeptWithTheSettings()
    {
        string path = Path.Combine(Path.GetTempPath(), $"dsc-columns-{Guid.NewGuid():N}.json");
        try
        {
            var order = ColumnLayout.Results.OrderToSave(new[] { "Error", "Key" });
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
                ScanSetPairsColumnOrder = new[] { "Evaluated scan", "Row" }, ScanSetPairsHiddenColumns = new[] { "Reference scan" },
            }.Save(path);
            var back = MachineSettings.Load(path, out string? problem);
            Assert.IsNull(problem);
            CollectionAssert.AreEqual(new[] { "Scan", "Row" }, back.ScanPairsColumnOrder);
            CollectionAssert.AreEqual(new[] { "Dose" }, back.ScanPairsHiddenColumns);
            CollectionAssert.AreEqual(new[] { "Evaluated scan", "Row" }, back.ScanSetPairsColumnOrder);
            CollectionAssert.AreEqual(new[] { "Reference scan" }, back.ScanSetPairsHiddenColumns);
        }
        finally { File.Delete(path); }
    }

    [TestMethod]
    public void TheProfileMetricsAreKeptWithTheSettings()
    {
        Assert.IsNull(MachineSettings.MetricsToSave(DSC.Library.Profiles.ProfileMetricChoice.DefaultSet), "the default saves as nothing");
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

    /// <summary>The Columns… pop-up's list (UX21, crcrewso 2026-12-04).</summary>
    [TestMethod]
    public void AColumnDraggedDownTheListMovesAndIsSaved()
    {
        var list = new ColumnChooserList(ColumnLayout.Results, null, null);
        int changes = 0;
        list.Changed += () => changes++;
        Assert.IsNull(list.OrderToSave, "the default order saves as null");
        Assert.IsTrue(list.Move("Criterion", 3));
        Assert.AreEqual("Criterion", list.Order[3]);
        CollectionAssert.AreEqual(list.Order.ToArray(), list.OrderToSave);
        Assert.IsFalse(list.Move("Criterion", 3), "no move, no change");
        Assert.IsTrue(list.Move("Error", -5));
        Assert.AreEqual("Error", list.Order[0], "clamped to the top");
        list.SetShown("s", false);
        CollectionAssert.AreEqual(new[] { "s" }, list.HiddenToSave);
        list.SetShown("Key", false);
        Assert.IsTrue(list.Shown("Key"), "Key is always shown");
        list.Reset();
        Assert.IsNull(list.OrderToSave);
        Assert.IsNull(list.HiddenToSave);
        Assert.AreEqual(4, changes, "hiding Key changes nothing");
    }
}
