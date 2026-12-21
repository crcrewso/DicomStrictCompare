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
