using DSC.Library.Comparing;
using DSC.Shared.ViewModels;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace DSC.Shared.Tests;

/// <summary>The Settings tab's engine list (2026-11-17): plain names over the settings' code names.</summary>
[TestClass]
public class EngineChoiceTests
{
    [TestMethod]
    public void EveryEngineHasOnePlainNameInTheEnumsOrder()
    {
        // A list's index maps to the engine, so the order must be the enum's.
        CollectionAssert.AreEqual(Enum.GetValues<ComparerKind>(), EngineChoice.All.Select(e => e.Kind).ToArray());
        Assert.IsTrue(EngineChoice.All.All(e => e.Label.Length > 0 && e.Description.Length > 40), "every engine is named and described");
        Assert.AreEqual(EngineChoice.All.Count, EngineChoice.All.Select(e => e.Label).Distinct().Count());
        Assert.IsTrue(EngineChoice.For(ComparerKind.OpenCl).Label.Contains("Graphics card"));
        Assert.IsTrue(EngineChoice.For(ComparerKind.HandWritten).Label.StartsWith("Hand-written original"));
    }

    [TestMethod]
    public void ARunNamesItsEngineAsTheListDoes()
    {
        Assert.AreEqual("Hand-written original (slow, for checking)", EngineChoice.Line(ComparerKind.HandWritten, new HandWrittenComparer()));
        Assert.AreEqual("Processor, one thread per pair", EngineChoice.Line(ComparerKind.SingleThread, new SingleThreadComparer()));
        Assert.AreEqual("Processor, several threads per pair: 4 threads", EngineChoice.Line(ComparerKind.MultiThread, new MultiThreadComparer { Threads = 4 }));
    }

    [TestMethod]
    public void ChoosingAnEngineByNameSetsTheSettingAndItsDescription()
    {
        var vm = new MainViewModel((_, _) => Task.FromResult<string?>(null));
        Assert.AreEqual(ComparerKind.HandWritten, vm.SelectedEngine.Kind);
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        vm.SelectedEngine = EngineChoice.For(ComparerKind.OpenCl);
        Assert.AreEqual(ComparerKind.OpenCl, vm.Engine, "the saved setting keeps its code name");
        Assert.AreEqual(EngineChoice.For(ComparerKind.OpenCl).Description, vm.EngineDescription);
        CollectionAssert.IsSubsetOf(new[] { nameof(MainViewModel.SelectedEngine), nameof(MainViewModel.EngineDescription) }, changed);
    }
}
