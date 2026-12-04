using DSC.Library.Matching;
using DSC.Shared;
using DSC.Shared.ViewModels;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace DSC.Shared.Tests;

/// <summary>The beam-parameter pop-up's editor, the command line and the settings file (DM2, crcrewso 2026-12-04).</summary>
[TestClass]
public class BeamMatchEditorTests
{
    [TestMethod]
    public void TheEditorReadsAndWritesTheSettings()
    {
        var editor = new BeamMatchEditor(BeamMatchSettings.Parse("many; mu!=2, plan~")!);
        Assert.IsTrue(editor.ManyToMany);
        var mu = editor.Rows.Single(r => r.Parameter == BeamParameter.MonitorUnits);
        Assert.AreEqual("2", mu.ToleranceText);
        Assert.AreEqual("MU", mu.Unit);
        mu.ToleranceText = "x";
        Assert.IsFalse(editor.IsValid);
        StringAssert.Contains(editor.Problem, "MU");
        mu.ToleranceText = "1.5";
        editor.ManyToOne = true;
        var s = editor.ToSettings();
        Assert.AreEqual(BeamPairing.ManyToOne, s.Pairing);
        Assert.AreEqual(1.5, s[BeamParameter.MonitorUnits].Tolerance);
        Assert.IsTrue(s[BeamParameter.PlanLabel].Loose);
        Assert.AreEqual("exact", editor.Rows.Single(r => r.Parameter == BeamParameter.Energy).Exact);
        editor.Reset();
        Assert.AreEqual(BeamMatchSettings.Default.Format(), editor.ToSettings().Format());
    }

    [TestMethod]
    public void BeamMatchOnTheCommandLineChoosesBeamParameters()
    {
        var o = LaunchOptions.Parse(new[] { "--beam-match", "many; mu=2" });
        Assert.AreEqual(DoseMatchStrategy.BeamParameters, o.Match);
        Assert.AreEqual("many; mu=2", o.BeamMatch);
    }

    [TestMethod]
    public void TheSettingsFileKeepsTheBeamMatch()
    {
        string path = Path.Combine(Path.GetTempPath(), $"dsc-beam-{Guid.NewGuid():N}.json");
        try
        {
            new MachineSettings { BeamMatch = "many; mu=2", MachineNames = "TrueBeamA = TrueBeamB", EnergyNames = "15X = 16X" }.Save(path);
            Assert.AreEqual("many; mu=2", MachineSettings.Load(path, out _).BeamMatch);
            Assert.AreEqual("TrueBeamA = TrueBeamB", MachineSettings.Load(path, out _).MachineNames);
            Assert.AreEqual("15X = 16X", MachineSettings.Load(path, out _).EnergyNames);
            Assert.IsNull(MachineSettings.Defaults.BeamMatch);
        }
        finally { File.Delete(path); }
    }
}
