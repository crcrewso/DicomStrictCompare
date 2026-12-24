using DSC.Library.Comparing;
using DSC.Library.Results.DICOM;
using DSC.Shared.Viewer;

namespace DSC.Shared.Tests;

/// <summary>What the viewer keeps between pairs, and its maps with and without a graphics card (2026-12-24).</summary>
[TestClass]
public class ViewerMemoryTests
{
    private static string Dose(string name) =>
        Directory.EnumerateFiles(ComparisonRunnerTests.Resources(), name, SearchOption.AllDirectories).First();

    private static string Folder() => Path.Combine(Path.GetTempPath(), "dsc-viewer-test-" + Guid.NewGuid().ToString("N"));

    private static Criterion Gamma(double percent, double mm) => new DtaSpec(percent, mm, 10, true, true).ToCriterion();

    [TestMethod]
    public void TheMapsAreTheSameWithTheMemoryAndWithout()
    {
        string source = Dose("RD.UnitTest.P1 5 mm.X-100A-10.0-5.dcm"), target = Dose("RD.UnitTest.P1Ref.X-100A-10.0-1.dcm"), root = Folder();
        try
        {
            using var card = new ViewerMemory { Patience = TimeSpan.FromMinutes(1) };
            using var cpu = new ViewerMemory(useCard: false);
            foreach (var criterion in new[] { Gamma(3, 2), new DtaSpec(3, 2, 10, false).ToCriterion() })
            {
                var plain = DifferenceViewer.Prepare(source, target, criterion, MaximumKind.CaxMax, Path.Combine(root, "plain" + criterion.Global));
                foreach (var (memory, name) in new[] { (card, "card"), (cpu, "cpu") })
                {
                    var maps = DifferenceViewer.Prepare(source, target, criterion, MaximumKind.CaxMax, Path.Combine(root, name + criterion.Global), memory: memory);
                    Assert.AreEqual((plain.Evaluated, plain.Failed, plain.Criterion, plain.Test), (maps.Evaluated, maps.Failed, maps.Criterion, maps.Test), name);
                    CollectionAssert.AreEqual(plain.Volumes, maps.Volumes);
                    foreach (string v in plain.Volumes)
                    {
                        byte[] a = File.ReadAllBytes(Path.Combine(plain.Folder, v)), b = File.ReadAllBytes(Path.Combine(maps.Folder, v));
                        Assert.AreEqual(a.Length, b.Length, v);
                        if (v != DifferenceViewer.GammaFile || name == "cpu") CollectionAssert.AreEqual(a, b, $"{name}: {v}");
                    }
                }
            }
            Assert.IsTrue(cpu.GammaBy.StartsWith("the CPU", StringComparison.Ordinal), cpu.GammaBy);
            Assert.AreEqual(2, card.Reads, "two criteria, one read of each dose");
        }
        finally { Directory.Delete(root, true); }
    }

    [TestMethod]
    public void AFinishedPairComesBackUnlessAnInputChanged()
    {
        string root = Folder();
        Directory.CreateDirectory(root);
        try
        {
            // A folder of their own, so a dose can be changed; without its plan, the frame comes from the dose.
            string doses = Directory.CreateDirectory(Path.Combine(root, "doses")).FullName;   // its parent is searched for a plan
            string source = Path.Combine(doses, "source.dcm"), target = Path.Combine(doses, "target.dcm");
            File.Copy(Dose("RD.UnitTest.P1 5 mm.X-100A-10.0-5.dcm"), source);
            File.Copy(Dose("RD.UnitTest.P5 Varied MU.X-101A-10.0-1.dcm"), target);
            using var memory = new ViewerMemory(useCard: false);
            int n = 0;
            ViewerMaps Show(double percent = 3, MaximumKind maximum = MaximumKind.GlobalMax, double scale = 1) =>
                DifferenceViewer.Prepare(source, target, Gamma(percent, 2), maximum, Path.Combine(root, "maps" + n++), memory: memory, targetScale: scale);

            var first = Show();
            Assert.AreEqual(first.Folder, Show().Folder, "the same pair and criterion");
            var other = Show(percent: 2);
            Assert.AreNotEqual(first.Folder, other.Folder, "another criterion");
            Assert.AreNotEqual(first.Folder, Show(scale: 1.1).Folder, "another scale");
            Assert.AreEqual(3, memory.Reads, "the two doses, and the evaluated one at its new scale");
            Assert.AreEqual(first.Folder, Show().Folder, "still kept");

            File.Delete(Path.Combine(other.Folder, DifferenceViewer.GammaFile));
            Assert.AreNotEqual(other.Folder, Show(percent: 2).Folder, "its files are gone");

            File.SetLastWriteTimeUtc(target, File.GetLastWriteTimeUtc(target).AddMinutes(1));
            int reads = memory.Reads;
            Assert.AreNotEqual(first.Folder, Show().Folder, "the evaluated dose was exported again");
            Assert.AreEqual(reads + 1, memory.Reads, "and was read again");
        }
        finally { Directory.Delete(root, true); }
    }

    [TestMethod]
    public void MapsStayWithinTheLimitAndAreDeletedAtTheEnd()
    {
        string root = Folder(), elsewhere = Path.Combine(root, "elsewhere");
        string source = Dose("RD.UnitTest.P1 5 mm.X-100A-10.0-5.dcm"), target = Dose("RD.UnitTest.P5 Varied MU.X-101A-10.0-1.dcm");
        try
        {
            var memory = new ViewerMemory(1, useCard: false, mapRoot: root);   // one byte: only the last two maps stay
            ViewerMaps Show(double percent, string? folder = null) =>
                DifferenceViewer.Prepare(source, target, Gamma(percent, 2), MaximumKind.CaxMax, folder ?? memory.NewFolder(), memory: memory);
            var chosen = Show(5, elsewhere);
            var maps = new[] { 4.0, 3, 2 }.Select(p => Show(p)).ToArray();
            CollectionAssert.AreEqual(new[] { false, true, true }, maps.Select(m => Directory.Exists(m.Folder)).ToArray(), "the oldest was deleted");
            Assert.AreEqual(maps[2].Folder, Show(2).Folder, "a kept one comes back");
            Assert.AreNotEqual(maps[0].Folder, Show(4).Folder, "a deleted one is made again");
            memory.Dispose();
            CollectionAssert.AreEqual(new[] { elsewhere }, Directory.GetFileSystemEntries(root), "only the folder a caller chose is left");
            Assert.IsTrue(File.Exists(Path.Combine(chosen.Folder, DifferenceViewer.GammaFile)));
            memory.Dispose();
        }
        finally { Directory.Delete(root, true); }
    }

    [TestMethod]
    public void WhatACrashedSessionLeftIsDeletedButNotAnothersStillRunning()
    {
        string root = Folder();
        try
        {
            using var running = new MapFolders(root);
            string inUse = running.New();
            Directory.CreateDirectory(inUse);
            string crashed = Path.Combine(root, "session-crashed"), other = Path.Combine(root, "notes");
            foreach (string f in new[] { crashed, other }) { Directory.CreateDirectory(f); File.WriteAllText(Path.Combine(f, "dose.nii"), "x"); }
            File.WriteAllText(crashed + ".lock", "");

            using (var next = new MapFolders(root))
            {
                Assert.IsTrue(Directory.Exists(crashed), "nothing happens before the first map");
                Assert.AreNotEqual(next.New(), next.New());
                Assert.IsFalse(Directory.Exists(crashed) || File.Exists(crashed + ".lock"), "the crashed session's maps");
                Assert.IsTrue(Directory.Exists(inUse), "a running session's maps");
                Assert.IsTrue(File.Exists(Path.Combine(other, "dose.nii")), "a folder that isn't a session's");
                Assert.IsFalse(next.Delete(inUse), "not its own");
            }
            Assert.IsTrue(Directory.Exists(inUse));
        }
        finally { Directory.Delete(root, true); }
    }

    [TestMethod]
    public void DosesAreKeptUpToTheLimitAndTheOldestGoesFirst()
    {
        string a = Dose("RD.UnitTest.P1 5 mm.X-100A-10.0-5.dcm"), b = Dose("RD.UnitTest.P1 5 mm.F-100A-10.0-5.dcm"), c = Dose("RD.UnitTest.P1 5 mm.e-100A-10.0-5-13.dcm");
        long most = new[] { a, b, c }.Max(p => DoseGridReader.Read(p).DoseValues.LongLength) * sizeof(double);
        using var memory = new ViewerMemory(2 * most, useCard: false);
        var first = memory.Read(a).Dose;
        memory.Read(b);
        Assert.AreSame(first, memory.Read(a).Dose);
        memory.Read(c);                                   // b, used longest ago, makes room
        Assert.AreEqual((3, 2), (memory.Reads, memory.KeptDoses));
        Assert.AreSame(first, memory.Read(a).Dose);
        memory.Read(b);
        Assert.AreEqual(4, memory.Reads);
        using var none = new ViewerMemory(1, useCard: false);
        none.Read(a);
        Assert.AreEqual(0, none.KeptDoses, "a dose over the limit is used and not kept");
    }
}
