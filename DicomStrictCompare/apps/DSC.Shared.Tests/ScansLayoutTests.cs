namespace DSC.Shared.Tests;

/// <summary>The scans tabs' table above, left, right or below the figure (crcrewso, 2026-12-21: "change from beside, above to
/// above, left, right, below").</summary>
[TestClass]
public class ScansLayoutTests
{
    [TestMethod]
    public void LeftIsTheDefaultWhereBesideWas()
    {
        Assert.AreEqual(ScansLayout.Left, new MachineSettings().ScansLayout);
        Assert.AreEqual(0, (int)ScansLayout.Left, "the old Beside's number");
        Assert.AreEqual(1, (int)ScansLayout.Above, "Above keeps its number");
    }

    [TestMethod]
    public void ASettingsFileThatSaysBesideOpensWithTheTableOnTheLeft()
    {
        string path = Path.Combine(Path.GetTempPath(), "dsc-layout-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            File.WriteAllText(path, "{ \"ScansLayout\": \"Beside\", \"Theme\": \"Dark\" }");
            var loaded = MachineSettings.Load(path, out var problem);
            Assert.IsNull(problem, "read, not refused");
            Assert.AreEqual(ScansLayout.Left, loaded.ScansLayout);
            Assert.AreEqual(AppTheme.Dark, loaded.Theme, "the rest of the file is kept");
        }
        finally { File.Delete(path); }
    }

    [TestMethod]
    public void EachPlaceIsSavedAndReadBack()
    {
        string path = Path.Combine(Path.GetTempPath(), "dsc-layout-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            foreach (var layout in new[] { ScansLayout.Above, ScansLayout.Left, ScansLayout.Right, ScansLayout.Below })
            {
                (new MachineSettings() with { ScansLayout = layout }).Save(path);
                Assert.AreEqual(layout, MachineSettings.Load(path, out _).ScansLayout);
            }
        }
        finally { File.Delete(path); }
    }
}

/// <summary>The Settings tab's depth offsets: kept with the settings and taken by the scans tabs' next run (crcrewso, 2026-12-21).</summary>
[TestClass]
public class DepthOffsetSettingsTests
{
    [TestMethod]
    public void TheOffsetsAreSavedAndReadBack()
    {
        string path = Path.Combine(Path.GetTempPath(), "dsc-offsets-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            (new MachineSettings() with { DepthOffsetChamberPhotonMm = -1.65, DepthOffsetDiodeElectronMm = 0.3 }).Save(path);
            var back = MachineSettings.Load(path, out _);
            Assert.AreEqual(-1.65, back.DepthOffsetChamberPhotonMm);
            Assert.AreEqual(0.3, back.DepthOffsetDiodeElectronMm);
            Assert.AreEqual(0, back.DepthOffsetChamberElectronMm);
        }
        finally { File.Delete(path); }
    }

    [TestMethod]
    public void TheScansTabsOptionsCarryThem()
    {
        var saved = DSC.Shared.Graphs.ScanRows.Offsets;
        try
        {
            DSC.Shared.Graphs.ScanRows.Offsets = new DSC.Library.Profiles.DepthOffsets(ChamberPhotonMm: -1.65);
            var options = DSC.Shared.Graphs.ScanRows.Options(1, 1, DSC.Library.Profiles.ProfileTest.Gamma, DSC.Library.Profiles.ProfileReference.Measured, false, 10, false);
            Assert.AreEqual(-1.65, options.DepthOffsets!.ChamberPhotonMm);
            DSC.Shared.Graphs.ScanRows.Offsets = DSC.Library.Profiles.DepthOffsets.None;
            Assert.IsNull(DSC.Shared.Graphs.ScanRows.Options(1, 1, DSC.Library.Profiles.ProfileTest.Gamma, DSC.Library.Profiles.ProfileReference.Measured, false, 10, false).DepthOffsets);
        }
        finally { DSC.Shared.Graphs.ScanRows.Offsets = saved; }
    }
}

/// <summary>A settings file saved before a setting existed: that setting keeps its default, not zero or false (the UX25
/// legend came up hidden for every existing file, 2026-12-21).</summary>
[TestClass]
public class SettingsFileMissingSettingsTests
{
    [TestMethod]
    public void ASettingTheFileDoesNotNameKeepsItsDefault()
    {
        string path = Path.Combine(Path.GetTempPath(), "dsc-legend-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            File.WriteAllText(path, "{\"Theme\": \"Dark\"}");
            var s = MachineSettings.Load(path, out _);
            Assert.AreEqual("True True 4 2 1", $"{s.ProfileLegend} {s.PartialTargetReads} {s.Readers} {s.PairsHeld} {s.Version}",
                "legend, partial reads, readers, held, version");
        }
        finally { File.Delete(path); }
    }
}
