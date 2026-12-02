using System.IO;
using System.Linq;
using DSC.Library.Mapping.PTW;
using DSC.Library.Profiles;
using DSC.Library.Results.PTW;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace DSC.Library.Tests
{
    /// <summary>
    /// UX7 (crcrewso, 2026-12-01: "flag if a pdd was scanned surface down vs depth up"): a depth dose's direction from its
    /// header, SCAN_DIRECTION along DEPTH_AXIS_DIR. The committed file's PDD is UP_DOWN and NEGATIVE: depth up.
    /// </summary>
    [TestClass]
    public class DepthScanDirectionTests
    {
        private static Profile[] Profiles(string[] lines) =>
            new MCCMeasurementMapper().Map(MCCParser.Parse(lines, TestData.PTWScan)).SelectMany(g => g.Profiles).ToArray();

        [TestMethod]
        public void TheCommittedDepthDoseWasScannedDepthUpAndProfilesSayNothing()
        {
            if (!File.Exists(TestData.PTWScan)) Assert.Inconclusive("ptw-scan.mcc not beside the tests");
            var profiles = Profiles(File.ReadAllLines(TestData.PTWScan));
            var pdd = profiles.Single(p => p.Scan.CurveType == CurveType.Pdd);
            Assert.AreEqual(DepthScanDirection.DepthUp, pdd.Conditions.Acquisition.DepthDirection);
            Assert.IsTrue(profiles.Where(p => p.Scan.CurveType != CurveType.Pdd)
                .All(p => p.Conditions.Acquisition.DepthDirection == DepthScanDirection.NotRecorded));
        }

        [TestMethod]
        public void PositiveTravelDownTheDepthAxisIsSurfaceDown()
        {
            if (!File.Exists(TestData.PTWScan)) Assert.Inconclusive("ptw-scan.mcc not beside the tests");
            var lines = File.ReadAllLines(TestData.PTWScan).Select(l => l.Replace("SCAN_DIRECTION=NEGATIVE", "SCAN_DIRECTION=POSITIVE")).ToArray();
            var pdd = Profiles(lines).Single(p => p.Scan.CurveType == CurveType.Pdd);
            Assert.AreEqual(DepthScanDirection.SurfaceDown, pdd.Conditions.Acquisition.DepthDirection);

            var flipped = File.ReadAllLines(TestData.PTWScan).Select(l => l.Replace("DEPTH_AXIS_DIR=UP_DOWN", "DEPTH_AXIS_DIR=DOWN_UP")).ToArray();
            Assert.AreEqual(DepthScanDirection.SurfaceDown, Profiles(flipped).Single(p => p.Scan.CurveType == CurveType.Pdd).Conditions.Acquisition.DepthDirection,
                "a depth axis that runs DOWN_UP turns negative travel into surface down");

            var silent = File.ReadAllLines(TestData.PTWScan).Where(l => !l.Contains("SCAN_DIRECTION=")).ToArray();
            Assert.AreEqual(DepthScanDirection.NotRecorded, Profiles(silent).Single(p => p.Scan.CurveType == CurveType.Pdd).Conditions.Acquisition.DepthDirection);
        }
    }
}
