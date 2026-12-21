using DSC.Plots;
using DSC.Shared;
using DSC.Shared.ViewModels;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace DSC.Shared.Tests;

/// <summary>UX25 (crcrewso, 2026-12-21): "file name and colour legend for profile plots should be an option".</summary>
[TestClass]
[DoNotParallelize]   // ProfilePlot.LegendShown is one setting for the whole process
public class ProfileLegendTests
{
    [TestCleanup]
    public void ShowItAgain() => ProfilePlot.LegendShown = true;

    [TestMethod]
    public void TheLegendIsShownUnlessChosenOtherwise()
    {
        Assert.IsTrue(new MachineSettings().ProfileLegend);
        Assert.IsTrue(MachineSettings.Defaults.ProfileLegend);
    }

    [TestMethod]
    public void TheChoiceIsKeptWithTheSettings()
    {
        string path = Path.Combine(Path.GetTempPath(), "dsc-ux25-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            (new MachineSettings() with { ProfileLegend = false }).Save(path);
            var loaded = MachineSettings.Load(path, out var problem);
            Assert.IsNull(problem);
            Assert.IsFalse(loaded.ProfileLegend);
        }
        finally { File.Delete(path); }
    }

    [TestMethod]
    public void TheSettingsTabsTickHidesItEverywhereAndSaysSoOnce()
    {
        var vm = new MainViewModel((_, _) => Task.FromResult<string?>(null));
        int changes = 0;
        void Count() => changes++;
        ProfilePlot.LegendShownChanged += Count;
        try
        {
            vm.ProfileLegend = false;
            Assert.IsFalse(ProfilePlot.LegendShown, "the figures and saved images read it");
            Assert.IsFalse(vm.MachineSettings.ProfileLegend, "saved with the settings");
            vm.ProfileLegend = false;
            Assert.AreEqual(1, changes, "an unchanged value redraws nothing");
            vm.ProfileLegend = true;
            Assert.IsTrue(ProfilePlot.LegendShown);
        }
        finally { ProfilePlot.LegendShownChanged -= Count; }
    }
}
