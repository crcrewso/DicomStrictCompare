using DSC.Library.Comparing;
using DSC.Library.Matching;
using DSC.Shared;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace DSC.Shared.Tests;

/// <summary>
/// The workflow the three front ends share, run headless against the repository's resources folder.
/// This is what each GUI's Run button does, so a green run here means the UIs differ only in how
/// they present it.
/// </summary>
[TestClass]
public class ComparisonRunnerTests
{
    internal static string Resources()
    {
        // Walk up from the test assembly to the repository's resources/ folder.
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "resources");
            if (Directory.Exists(candidate) && Directory.EnumerateFiles(candidate, "RP.*.dcm").Any())
                return candidate;
            dir = dir.Parent;
        }
        Assert.Inconclusive("resources/ with RP.*.dcm not found above " + AppContext.BaseDirectory);
        return "";
    }

    [TestMethod]
    public void SelfComparisonByUidMatchesEveryDoseAndFailsNothing()
    {
        string resources = Resources();
        var request = new ComparisonRequest(
            resources, resources, "Ref", "Tgt",
            // A threshold near the maximum so few voxels are evaluated and the run stays quick.
            new[] { new DtaSpec(DoseDifferencePercent: 2, DistanceMm: 2, ThresholdPercent: 95, Global: true) },
            DoseMatchStrategy.PlanUidAndBeamNumber);

        var log = new List<string>();
        var session = ComparisonRunner.Run(request, new SynchronousProgress(log));

        Assert.AreEqual(26, session.Source.Doses.Count, "the resources folder holds 26 doses");
        Assert.AreEqual(9, session.Source.PlansByUid.Count, "and 9 plans");
        Assert.AreEqual(26, session.Match.Pairs.Count, "every dose pairs with itself by UID");
        Assert.AreEqual(0, session.Unmatched.Count());
        Assert.AreEqual(26, session.Rows.Count);
        Assert.IsTrue(session.Rows.All(r => r.Succeeded), string.Join("; ", session.Rows.Where(r => !r.Succeeded).Select(r => r.Failure)));
        Assert.IsTrue(session.Rows.All(r => r.Failed == 0), "a file compared with itself fails nowhere");
        Assert.IsTrue(session.Rows.All(r => r.Compared > 0));
        Assert.IsTrue(log.Count >= 5, "the runner reports progress");
    }

    /// <summary>FX27: the log names what a folder held that couldn't be read.</summary>
    [TestMethod]
    public void TheLogNamesWhatCouldNotBeRead()
    {
        string root = Directory.CreateTempSubdirectory("dsc-unread-").FullName;
        try
        {
            string dose = Directory.GetFiles(Resources(), "RD*.dcm").OrderBy(f => f, StringComparer.Ordinal).First();
            File.Copy(dose, Path.Combine(root, "RD.dcm"));
            string shut = Path.Combine(root, "shut");
            using var closed = new DSC.Library.Tests.ClosedFolder(shut);
            var log = new List<string>();
            ComparisonRunner.Run(new ComparisonRequest(root, root, "Ref", "Tgt", new[] { new DtaSpec(2, 2, 95, true) },
                DoseMatchStrategy.PlanUidAndBeamNumber), new SynchronousProgress(log));
            Assert.AreEqual(2, log.Count(l => l.StartsWith("Not read: " + shut, StringComparison.Ordinal)), "once for each side\n" + string.Join("\n", log));
        }
        finally { Directory.Delete(root, true); }
    }

    [TestMethod]
    public void TheSpreadsheetHasOneRowPerComparisonAndOpensAsCsv()
    {
        string resources = Resources();
        var request = new ComparisonRequest(resources, resources, "Ref", "Tgt",
            new[] { new DtaSpec(3, 3, 95, true) });
        var session = ComparisonRunner.Run(request);

        string outDir = Path.Combine(Path.GetTempPath(), "dsc-proto-" + Guid.NewGuid().ToString("N"));
        try
        {
            var written = CsvReport.Write(session, outDir);
            Assert.AreEqual(1, written.Count, "nothing unmatched, so one file");
            var lines = File.ReadAllLines(written[0]);
            Assert.AreEqual(1 + 26, lines.Length, "header plus one row per comparison");
            Assert.AreEqual(string.Join(",", CsvReport.ResultColumns), lines[0]);
            Assert.IsTrue(lines.Skip(1).All(l => l.Split(',').Length >= CsvReport.ResultColumns.Length));
            // Every row names the build that wrote it, version and commit (release to-do PK7).
            Assert.IsTrue(lines.Skip(1).All(l => l.EndsWith("," + DSC.Library.BuildInfo.Full)), lines[1]);
            StringAssert.StartsWith(DSC.Library.BuildInfo.Full, "2.0.0");
        }
        finally
        {
            if (Directory.Exists(outDir)) Directory.Delete(outDir, recursive: true);
        }
    }

    [TestMethod]
    public async Task CancelFromTheGuiStopsTheRunWithinASecond()
    {
        // What the Cancel button does: three criteria on all 26 self-pairs would take about
        // 50 s; cancel two seconds in, once comparisons are under way, and time the stop.
        string resources = Resources();
        // The engines must be running to be cancelled, and a folder against itself is byte identical throughout.
        var criteria = DtaSpec.Defaults.Select(d => d with { AppliesTo = BeamsCompared.Both }).ToArray();
        var request = new ComparisonRequest(resources, resources, "Ref", "Tgt", criteria, SkipIdenticalPairs: false);
        using var cts = new CancellationTokenSource();
        var log = new List<string>();

        var run = ComparisonRunner.RunAsync(request, new SynchronousProgress(log), cts.Token);
        await Task.Delay(2000);
        var fromCancel = System.Diagnostics.Stopwatch.StartNew();
        cts.Cancel();

        await Assert.ThrowsExactlyAsync<OperationCanceledException>(async () => await run);
        fromCancel.Stop();
        Assert.IsTrue(fromCancel.ElapsedMilliseconds < 1000, $"stopped {fromCancel.ElapsedMilliseconds} ms after the cancel");
        Assert.IsTrue(log.Any(l => l.StartsWith("Comparing ")), "the cancel landed while comparisons were running, not during the read");
    }

    private sealed class SynchronousProgress : IProgress<string>
    {
        private readonly List<string> _sink;
        public SynchronousProgress(List<string> sink) => _sink = sink;
        public void Report(string value) { lock (_sink) _sink.Add(value); }
    }
}
