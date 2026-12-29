using DSC.Library;
using DSC.Library.Profiles;
using DSC.Shared.Graphs;

namespace DSC.Shared.Tests;

/// <summary>
/// Header fixes read from the scans folder are said (crcrewso, 2026-12-29: "when loading previous fixes how is it listed that
/// a header has been adjusted"): a mark in the Header column, a Show choice, a count in the status line, and any fix that
/// named no scan.
/// </summary>
[TestClass]
public class HeaderFixMarkTests
{
    private string _root = "", _a = "", _b = "";

    [TestInitialize]
    public void Make()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "resources", "ptw scans"))) dir = dir.Parent;
        if (dir is null) Assert.Inconclusive("resources/ptw scans not found above " + AppContext.BaseDirectory);
        string scan = Directory.GetFiles(Path.Combine(dir!.FullName, "resources", "ptw scans"), "*.mcc").Single();
        _root = Path.Combine(Path.GetTempPath(), "dsc-fix-mark-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_a = Path.Combine(_root, "A"));
        Directory.CreateDirectory(_b = Path.Combine(_root, "B"));
        File.Copy(scan, Path.Combine(_a, "scan.mcc"));
        File.Copy(scan, Path.Combine(_b, "scan.mcc"));
    }

    [TestCleanup]
    public void Clean() { if (_root.Length > 0) Directory.Delete(_root, true); }

    private static ScanHeaderFixes Fixes(params ScanHeaderFix[] fixes)
    {
        var all = new ScanHeaderFixes();
        foreach (var f in fixes) all.Set(f);
        return all;
    }

    [TestMethod]
    public void AFixedScanIsMarkedCountedAndListedAndAnUnusedFixIsSaid()
    {
        var options = new ProfileComparisonOptions(1, 1);
        int number = ProfileBatch.ReadScans(_a).Scans.First(s => s.Profile.Scan.CurveType == CurveType.Crossplane).ScanNumber;
        // A direction for a scan that is open: its curve and pairing are as they were.
        var a = Fixes(new ScanHeaderFix("scan.mcc", number, WedgeAngle: 0, Note: "checked"), new ScanHeaderFix("scan.mcc", 999, Energy: 6),
            new ScanHeaderFix("sub/gone.mcc", null, Energy: 6));
        var result = ScanSetBatch.Run(_a, _b, new ScanSetOptions(options, FixesA: a));
        var rows = ScanSetRows.Build(result, _a, _b);

        var marked = rows.Where(r => r.IsHeaderFixed).ToArray();
        Assert.IsTrue(marked.Length > 0 && marked.All(r => r.Pair.A.ScanNumber == number), "only the fixed scan's rows");
        StringAssert.StartsWith(marked[0].HeaderFlag, "fixed reference");
        StringAssert.Contains(marked[0].HeaderHover, "Reference: header fixed by hand: ");
        StringAssert.Contains(marked[0].HeaderHover, "checked", "the fix's note too");
        Assert.IsTrue(rows.Except(marked).All(r => !r.HeaderFlag.Contains("fixed", StringComparison.Ordinal)));
        CollectionAssert.AreEqual(marked, ScanSetRows.Filter(rows, null, null, null, ScanRows.HeaderFixed, null).ToArray());
        Assert.AreEqual(rows.Count(r => r.HeaderDisagrees), ScanSetRows.Filter(rows, null, null, null, ScanRows.HeaderDisagrees, null).Count,
            "a fixed scan isn't one that disagrees");

        string said = ScanSetRows.Summary(result, rows, options, ScanSetRows.Sides("Reference", "Evaluated"));
        StringAssert.Contains(said, "1 scan(s) with a fixed header; 2 header fix(es) not used, see Unpaired; ");
        var unpaired = ScanSetRows.Unpaired(result, _a, _b, "Reference", "Evaluated");
        CollectionAssert.Contains(unpaired.ToArray(), "Reference: scan.mcc scan 999: header fix not used: no scan 999 could be read from the file");
        CollectionAssert.Contains(unpaired.ToArray(), "Reference: sub/gone.mcc: header fix not used: the file isn't in the scans folder");

        var plain = ScanSetBatch.Run(_a, _b, new ScanSetOptions(options));
        Assert.IsFalse(ScanSetRows.Summary(plain, ScanSetRows.Build(plain, _a, _b), options, ScanSetRows.Sides("Reference", "Evaluated"))
            .Contains("header fix", StringComparison.Ordinal), "nothing said when nothing was fixed");
    }

    [TestMethod]
    public void DosesVsScansSaysItToo()
    {
        // No dose here, so every scan is unpaired: the count and the unused fixes don't need a pair. A fix's own re-run
        // reads only its scan, and the merged result still knows every unused fix.
        string doses = Path.Combine(_root, "doses");
        Directory.CreateDirectory(doses);
        var options = new ProfileComparisonOptions(1, 1);
        int number = ProfileBatch.ReadScans(_a).Scans[0].ScanNumber;
        var fixes = Fixes(new ScanHeaderFix("scan.mcc", number, Energy: 99), new ScanHeaderFix("gone.mcc", null, Energy: 6));
        var whole = ProfileBatch.Run(_a, doses, new ProfileBatchOptions(options, HeaderFixes: fixes));
        Assert.AreEqual((1, 1), (whole.FixedScans, whole.UnusedFixes.Count));
        StringAssert.Contains(ScanRows.Summary(whole, ScanRows.Build(whole, _a), options),
            "1 scan(s) with a fixed header; 1 header fix(es) not used, see Unpaired; ");
        CollectionAssert.Contains(ScanRows.Unpaired(whole, _a).ToArray(), "gone.mcc: header fix not used: the file isn't in the scans folder");

        bool Affected(ScanRef s) => s.ScanNumber == number;
        var part = ProfileBatch.Run(_a, doses, new ProfileBatchOptions(options, HeaderFixes: fixes, OnlyScans: Affected));
        var merged = ProfileBatch.Merge(whole, part, Affected);
        Assert.AreEqual((1, 1), (merged.FixedScans, merged.UnusedFixes.Count), "a fix on another scan in the file isn't called unused");

        ProfileBatchReport.Write(Path.Combine(_root, "out"), "x", _a, doses, options, null, null, whole, false, new Dictionary<int, string>());
        StringAssert.Contains(File.ReadAllText(Path.Combine(_root, "out", "x-settings.txt")),
            "header fixes: 1 scan(s) fixed; 1 fix(es) named no scan: gone.mcc (the file isn't in the scans folder)");
        StringAssert.Contains(File.ReadAllText(Path.Combine(_root, "out", "x-unpaired.csv")), "header fix not used: the file isn't in the scans folder");
    }
}
