using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DSC.Library.Profiles;
using DSC.Library.Results.DICOM;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace DSC.Library.Tests
{
    /// <summary>
    /// Doses vs scans compared again at another criterion from the dose voxels each pair kept, without reading a dose file
    /// (crcrewso, 2026-12-07: rescore "without having to reopen all of the dose files"). The committed scan file, relabelled
    /// 10 MV 10 x 10 cm so it pairs with the reference doses: a depth dose and ten profiles of one session.
    /// </summary>
    [TestClass]
    public class RescoreTests
    {
        private static string? _scans;
        private static readonly ProfileComparisonOptions Base = new(1, 1, PassRatePercent: 95);
        private static readonly Dictionary<ProfileComparisonOptions, ProfileBatchResult> Runs = new();

        [ClassInitialize]
        public static void MakeScans(TestContext _)
        {
            if (!TestData.Found) return;
            string template = Directory.GetFiles(Path.Combine(TestData.ResourcesDirectory!, "ptw scans"), "*.mcc").Single();
            _scans = Path.Combine(Path.GetTempPath(), "dsc-rescore-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_scans);
            File.WriteAllText(Path.Combine(_scans, "10MV-10x10.mcc"), File.ReadAllText(template)
                .Replace("ENERGY=6.00", "ENERGY=10.00")
                .Replace("FIELD_INPLANE=300.00", "FIELD_INPLANE=100.00")
                .Replace("FIELD_CROSSPLANE=300.00", "FIELD_CROSSPLANE=100.00"));
        }

        [ClassCleanup]
        public static void RemoveScans()
        {
            if (_scans is not null && Directory.Exists(_scans)) Directory.Delete(_scans, true);
        }

        private static ProfileBatchResult Run(ProfileComparisonOptions options)
        {
            if (!TestData.Found) Assert.Inconclusive("resources/ not found");
            lock (Runs)
            {
                if (!Runs.TryGetValue(options, out var result))
                    Runs[options] = result = ProfileBatch.Run(_scans!, TestData.ResourcesDirectory!, new ProfileBatchOptions(options));
                return result;
            }
        }

        public static IEnumerable<object[]> Criteria => new[]
        {
            new object[] { "strict 3%/2 mm, calculated reference, local, thresholds 20/5%, pass rate 90%",
                new ProfileComparisonOptions(3, 2, ProfileTest.Strict, ProfileReference.Calculated, 20, 5, Local: true, PassRatePercent: 90) },
            new object[] { "depth shift", Base with { DepthShift = new DepthShiftSearch() } },
            new object[] { "scaled by the session PDD", Base with { ScaleBySession = true } },
            new object[] { "session PDD and depth shift, 2%/2 mm, calculated reference",
                Base with { ScaleBySession = true, DepthShift = new DepthShiftSearch(), Reference = ProfileReference.Calculated, DosePercent = 2, DistanceMm = 2 } },
        };

        [TestMethod]
        public void TheRelabelledScansPairAndCompare()
        {
            var run = Run(Base);
            Assert.IsTrue(run.Rows.Count >= 11, $"{run.Rows.Count} rows; unpaired: {string.Join("; ", run.Unmatched.Select(u => u.Reason))}");
            Assert.IsTrue(run.Rows.Count(r => r.Result is not null) >= 11, string.Join("; ", run.Rows.Select(r => r.Failure)));
            Assert.IsTrue(run.Rows.All(r => r.Reading is not null), "every pair kept its voxels");
        }

        [TestMethod]
        [DynamicData(nameof(Criteria))]
        public void ARescoreGivesWhatANewRunGives(string what, ProfileComparisonOptions options)
        {
            var rescored = ProfileBatch.Rescore(Run(Base), options);
            AssertSame(Run(options), rescored, what);
            AssertSame(Run(Base), ProfileBatch.Rescore(rescored, Base), what + ", and back");
        }

        /// <summary>A pair read through its kept voxels gives the whole grid's numbers, to the last bit: the depth shifts,
        /// the session's dmax dose and the gamma's evaluation nodes included.</summary>
        [TestMethod]
        public void TheKeptVoxelsGiveTheWholeGridsNumbers()
        {
            var options = Base with { ScaleBySession = true, DepthShift = new DepthShiftSearch() };
            var run = Run(options);
            var grids = new Dictionary<string, DoseMatrixOptimal>();
            int compared = 0;
            foreach (var row in run.Rows.Where(r => r.Result is not null))
            {
                string path = row.Dose.Dose.SourcePath;
                if (!grids.TryGetValue(path, out var grid)) grids[path] = grid = DoseGridReader.Read(path);
                var whole = ProfileComparison.Compare(row.Scan.Profile, grid, row.Frame!, options, path, session: row.Inputs!.Session);
                AssertSameResult(whole, row.Result!, $"{Path.GetFileName(path)} scan {row.Scan.ScanNumber}", centred: false);
                compared++;
                Assert.IsTrue(row.Reading!.VoxelCount < grid.Count / 10, $"{row.Reading.VoxelCount} of {grid.Count} voxels kept");
            }
            Assert.IsTrue(compared >= 11);
            Assert.IsTrue(run.Rows.Any(r => r.Result?.Normalization == NormalizationType.SessionDepthDose), "some pair was scaled by its session");
        }

        [TestMethod]
        public void AReadOutsideTheKeptVoxelsThrowsAndAWiderSearchNeedsANewRun()
        {
            var run = Run(Base);
            var pdd = run.Rows.First(r => r.Scan.Profile.Scan.CurveType == CurveType.Pdd && r.Reading is not null);
            var frame = pdd.Frame!;
            var far = DoseLineSampler.PointFor(frame, new ScanKey(CurveType.Crossplane, Library.Units.Distance.FromMillimetres(100)), 80);
            Assert.ThrowsExactly<InvalidOperationException>(() => pdd.Reading!.ValueAt(far.X, far.Y, far.Z));

            Assert.IsTrue(ProfileBatch.CanRescore(run, Base with { DepthShift = new DepthShiftSearch(RangeMm: 3) }));
            Assert.IsFalse(ProfileBatch.CanRescore(run, Base with { DepthShift = new DepthShiftSearch(RangeMm: 5) }), "a profile's band is 3 mm deep");
            Assert.ThrowsExactly<InvalidOperationException>(() => ProfileBatch.Rescore(run, Base with { DepthShift = new DepthShiftSearch(RangeMm: 5) }));
        }

        private static void AssertSame(ProfileBatchResult expected, ProfileBatchResult actual, string what)
        {
            Assert.AreEqual(expected.Rows.Count, actual.Rows.Count, what);
            for (int i = 0; i < expected.Rows.Count; i++)
            {
                var (e, a) = (expected.Rows[i], actual.Rows[i]);
                string at = $"{what}: row {i}, scan {e.Scan.ScanNumber}, {Path.GetFileName(e.Dose.Dose.SourcePath)}";
                Assert.AreEqual(e.Scan.ScanNumber, a.Scan.ScanNumber, at);
                Assert.AreEqual(e.Dose.Dose.SourcePath, a.Dose.Dose.SourcePath, at);
                Assert.AreEqual(e.Failure, a.Failure, at);
                CollectionAssert.AreEqual(e.PairingNotes.ToArray(), a.PairingNotes.ToArray(), at);
                Assert.AreEqual(e.HeaderCheck.Agrees, a.HeaderCheck.Agrees, at);
                Assert.AreEqual(string.Join("|", e.HeaderCheck.Disagreements), string.Join("|", a.HeaderCheck.Disagreements), at);
                Assert.AreEqual(e.Result is null, a.Result is null, at);
                if (e.Result is not null) AssertSameResult(e.Result, a.Result!, at, centred: true);
            }
        }

        private static void AssertSameResult(ProfileComparisonResult e, ProfileComparisonResult a, string at, bool centred)
        {
            Assert.AreEqual(e.Options, a.Options, at);
            Assert.AreEqual(e.Analyzed, a.Analyzed, at);
            Assert.AreEqual(e.Passed, a.Passed, at);
            Assert.AreEqual(e.Passes, a.Passes, at);
            CollectionAssert.AreEqual(e.PointPositionsMm, a.PointPositionsMm, at);
            CollectionAssert.AreEqual(e.PointValues, a.PointValues, at + ": point values");
            CollectionAssert.AreEqual(e.Measured.Points.Select(p => p.Value).ToArray(), a.Measured.Points.Select(p => p.Value).ToArray(), at);
            CollectionAssert.AreEqual(e.Calculated.Points.Select(p => p.Value).ToArray(), a.Calculated.Points.Select(p => p.Value).ToArray(), at + ": calculated");
            Assert.AreEqual(e.Normalization, a.Normalization, at);
            Assert.AreEqual(e.NormalizationNote, a.NormalizationNote, at);
            Assert.AreEqual(e.SessionFactor, a.SessionFactor, at);
            Assert.AreEqual(e.DepthShiftMm, a.DepthShiftMm, at);
            Assert.AreEqual(e.ConstancyPercent, a.ConstancyPercent, at);
            Assert.AreEqual(e.MeanGamma, a.MeanGamma, at);
            Assert.AreEqual(e.MaxGammaFound, a.MaxGammaFound, at);
            CollectionAssert.AreEqual(e.Notes.ToArray(), a.Notes.ToArray(), at);
            Assert.AreEqual(e.MeasuredMetrics, a.MeasuredMetrics, at);
            Assert.AreEqual(e.CalculatedMetrics, a.CalculatedMetrics, at);
            Assert.AreEqual(e.MeasuredDepthDose, a.MeasuredDepthDose, at);
            Assert.AreEqual(e.CalculatedDepthDose, a.CalculatedDepthDose, at);
            if (centred)
            {
                Assert.AreEqual(e.MeasuredMetricsCentred, a.MeasuredMetricsCentred, at);
                Assert.AreEqual(e.MeasuredCentreMm, a.MeasuredCentreMm, at);
            }
        }
    }
}
