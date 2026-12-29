using System;
using System.IO;
using System.Linq;
using DSC.Library;
using DSC.Library.Profiles;
using DSC.Library.Units;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace DSC.Library.Tests
{
    /// <summary>
    /// <see cref="ScanHeaderFixes"/>: a person's corrections to scan headers (2026-11-17), kept in a JSON file beside the
    /// scans. The TrueBeamA case: a wedged 20 x 20 scan whose header says open 10 x 10.
    /// </summary>
    [TestClass]
    public class ScanHeaderFixesTests
    {
        private string _dir = "";

        [TestInitialize]
        public void Make() => Directory.CreateDirectory(_dir = Path.Combine(Path.GetTempPath(), "dsc-fixes-" + Guid.NewGuid().ToString("N")));

        [TestCleanup]
        public void Clean() { try { Directory.Delete(_dir, true); } catch (IOException) { } }

        private static Profile OpenTenByTen(Func<double, double> dose) => new(
            new BeamKey(Modality.Photon, 10, false, Distance.FromMillimetres(100), Distance.FromMillimetres(100), Distance.FromMillimetres(1000),
                wedgeAngleDegrees: 0),
            new ScanKey(CurveType.Inplane, Distance.FromMillimetres(100)),
            Enumerable.Range(-300, 601).Select(p => new ProfilePoint(Distance.FromMillimetres(p), dose(p), null)));

        /// <summary>20 x 20 at 100 mm depth (220 mm wide), sloping 20% across, S-shaped penumbrae.</summary>
        private static double WedgedTwenty(double p) => 0.98 / (1 + Math.Exp(-(110 - Math.Abs(p)) / 1.5)) * (1 - 0.2 * p / 220) + 0.02;

        [TestMethod]
        public void AFixGivesTheScanAsIfItsHeaderHadSaidSo()
        {
            var scan = OpenTenByTen(WedgedTwenty);
            var before = ScanHeaderCheck.Check(scan);
            Assert.IsFalse(before.Agrees, "the header says open 10 x 10; the curve is a wedged 20 x 20");

            var fix = new ScanHeaderFix("10x/low res wedges/X10 OPEN 20X20.mcc", FieldInplaneMm: 200, FieldCrossplaneMm: 200, WedgeAngle: 15, WedgeDirection: "OUT");
            var fixedScan = ScanHeaderFixes.Apply(scan, fix);
            Assert.AreEqual(200, fixedScan.Beam.FieldInplane!.Value.Millimetres, 1e-9);
            Assert.AreEqual(15, fixedScan.Beam.WedgeAngleDegrees);
            Assert.AreEqual(10, fixedScan.Beam.Energy, "what the fix leaves out stays the file's");
            Assert.AreEqual("15 out", fixedScan.Conditions.RawHeaders["WEDGE"]);
            var setup = ScanDoseMatching.FromScan(fixedScan).Setup!;
            Assert.AreEqual((15.0, "OUT"), (setup.WedgeAngleDegrees!.Value, setup.WedgeDirection), "pairing reads the fixed wedge");
            Assert.AreEqual(200, setup.InplaneMm, 1e-9);
            Assert.IsTrue(ScanHeaderCheck.Check(fixedScan).Agrees, "a right fix clears the header check's flag");
            CollectionAssert.AreEqual(scan.Points.ToArray(), fixedScan.Points.ToArray(), "the curve is the file's");
        }

        [TestMethod]
        public void FixesAreSavedAndReadBackAndAScansOwnFixWinsOverItsFiles()
        {
            var fixes = new ScanHeaderFixes();
            fixes.Set(new ScanHeaderFix(@"10x\a.mcc", null, FieldInplaneMm: 200, FieldCrossplaneMm: 200, Note: "whole file"));
            fixes.Set(new ScanHeaderFix("10x/a.mcc", 3, WedgeAngle: 60, WedgeDirection: "IN"));
            string path = ScanHeaderFixes.DefaultPath(_dir);
            fixes.Save(path);

            var again = ScanHeaderFixes.Load(path);
            Assert.AreEqual(path, again.SourcePath);
            Assert.AreEqual(2, again.Fixes.Count);
            Assert.AreEqual("whole file", again.For("10x/a.mcc", 1)!.Note, "backslashes are stored as forward slashes");
            Assert.AreEqual(60, again.For("10X/A.MCC", 3)!.WedgeAngle, "the scan's own fix wins; names ignore case");
            Assert.IsNull(again.For("10x/b.mcc", 1));

            Assert.IsTrue(again.Remove("10x/a.mcc", 3));
            Assert.AreEqual("whole file", again.For("10x/a.mcc", 3)!.Note, "with its own fix gone, scan 3 takes its file's");
            Assert.AreEqual(0, ScanHeaderFixes.Load(Path.Combine(_dir, "none.json")).Fixes.Count, "a missing file is no fixes");
        }

        [TestMethod]
        public void AFixThatCantBeUsedIsRefused()
        {
            var fixes = new ScanHeaderFixes();
            Assert.ThrowsExactly<ArgumentException>(() => fixes.Set(new ScanHeaderFix("a.mcc", FieldInplaneMm: 0)));
            Assert.ThrowsExactly<ArgumentException>(() => fixes.Set(new ScanHeaderFix("a.mcc", WedgeAngle: 15, WedgeDirection: "UP")));
            Assert.ThrowsExactly<ArgumentException>(() => fixes.Set(new ScanHeaderFix("a.mcc", Scan: 0)));
            string path = Path.Combine(_dir, "bad.json");
            File.WriteAllText(path, "{\"fixes\":[{\"file\":\"a.mcc\",\"energy\":-6}]}");
            Assert.ThrowsExactly<InvalidDataException>(() => ScanHeaderFixes.Load(path));
        }

        [TestMethod]
        public void AProfileCanBeMarkedDiagonalButADepthDoseKeepsItsCurve()
        {
            // crcrewso, 2026-11-30: a scan that is "actually a diagonal scan", which its header calls inplane.
            var scan = OpenTenByTen(WedgedTwenty);
            Assert.IsFalse(ScanHeaderCheck.Check(scan).Agrees, "checked as an inplane profile, its width disagrees");
            var fix = new ScanHeaderFix("a.mcc", Curve: CurveType.PositiveDiagonal);
            var diagonal = ScanHeaderFixes.Apply(scan, fix);
            Assert.AreEqual(CurveType.PositiveDiagonal, diagonal.Scan.CurveType);
            Assert.AreEqual(100, diagonal.Scan.Depth!.Value.Millimetres, 1e-9, "the rest of the curve's address is the file's");
            Assert.AreEqual("DIAGONAL_PROFILE", diagonal.Conditions.RawHeaders["SCAN_CURVETYPE"]);
            Assert.IsTrue(ScanHeaderCheck.Check(diagonal).Agrees, "a diagonal's width isn't checked against the field");
            Assert.AreEqual("diagonal profile", fix.Describe());

            var pdd = new Profile(scan.Beam, new ScanKey(CurveType.Pdd), scan.Points);
            Assert.AreEqual(CurveType.Pdd, ScanHeaderFixes.Apply(pdd, fix).Scan.CurveType, "a depth dose keeps its curve");
            Assert.IsNotNull(new ScanHeaderFix("a.mcc", Curve: CurveType.Pdd).Refusal(), "only a profile's direction can be set");

            var fixes = new ScanHeaderFixes();
            fixes.Set(fix);
            string path = ScanHeaderFixes.DefaultPath(_dir);
            fixes.Save(path);
            StringAssert.Contains(File.ReadAllText(path), "\"curve\": \"PositiveDiagonal\"", "saved by name, so the file reads plainly");
            Assert.AreEqual(CurveType.PositiveDiagonal, ScanHeaderFixes.Load(path).For("a.mcc", 1)!.Curve);
        }

        [TestMethod]
        public void AFolderOfScansIsReadWithItsFixesAndSaysWhatTheFileSaid()
        {
            Assert.IsTrue(TestData.Found, "resources folder not found");
            string folder = Path.Combine(TestData.ResourcesDirectory!, "ptw scans");
            string file = Directory.GetFiles(folder, "*.mcc").Single();
            var fixes = new ScanHeaderFixes();
            fixes.Set(new ScanHeaderFix(ScanHeaderFixes.KeyOf(folder, file), 2, Energy: 10, Note: "test"));

            var (scans, _, _) = ProfileBatch.ReadScans(folder, fixes: fixes);
            var two = scans.Single(s => s.ScanNumber == 2);
            Assert.AreEqual(10, two.Profile.Beam.Energy);
            Assert.AreEqual(6, two.OriginalBeam!.Energy);
            StringAssert.StartsWith(two.HeaderFixNote, "header fixed by hand: energy 10 (the file says ");
            StringAssert.EndsWith(two.HeaderFixNote, "; test");
            Assert.IsTrue(scans.Where(s => s.ScanNumber != 2).All(s => s.HeaderFix is null && s.Profile.Beam.Energy == 6), "only scan 2 is fixed");
        }

        [TestMethod]
        public void AMirrorTurnsTheLineAndNegatesItsAxissOffsets()
        {
            // crcrewso, 2026-12-01: whole EDW sessions taken with the tank, or its software, the other way round.
            var file = OpenTenByTen(WedgedTwenty);
            var headers = new System.Collections.Generic.Dictionary<string, string>
            {
                ["COLL_OFFSET_INPLANE"] = "50.00", ["COLL_OFFSET_CROSSPLANE"] = "-20.00", ["SCAN_OFFAXIS_CROSSPLANE"] = "0.00",
            };
            var scan = new Profile(file.Beam, new ScanKey(CurveType.Inplane, Distance.FromMillimetres(100), Distance.FromMillimetres(5), null),
                file.Points, file.Conditions with { RawHeaders = headers });

            var inplane = ScanHeaderFixes.Apply(scan, new ScanHeaderFix("a.mcc", MirrorInplane: true));
            foreach (double p in new[] { -100.0, -30, 0, 45, 90 })
                Assert.AreEqual(WedgedTwenty(-p), inplane.Points.Single(q => q.Position.Millimetres == p).Value, 1e-12, "the line is turned");
            Assert.AreEqual(-5, inplane.Scan.OffAxisInplane!.Value.Millimetres, 1e-9);
            Assert.AreEqual("-50.00", inplane.Conditions.RawHeaders["COLL_OFFSET_INPLANE"]);
            Assert.AreEqual("-20.00", inplane.Conditions.RawHeaders["COLL_OFFSET_CROSSPLANE"], "the other axis is the file's");
            Assert.AreEqual(-50, ScanDoseMatching.FromScan(inplane).Setup!.CentreInplaneMm, 1e-9, "pairing reads the turned offset");

            var crossplane = ScanHeaderFixes.Apply(scan, new ScanHeaderFix("a.mcc", MirrorCrossplane: true));
            CollectionAssert.AreEqual(scan.Points.ToArray(), crossplane.Points.ToArray(), "an inplane line isn't turned by a crossplane mirror");
            Assert.AreEqual("20.00", crossplane.Conditions.RawHeaders["COLL_OFFSET_CROSSPLANE"]);
            Assert.AreEqual("0.00", crossplane.Conditions.RawHeaders["SCAN_OFFAXIS_CROSSPLANE"], "a zero offset is left as written");

            var fixes = new ScanHeaderFixes();
            fixes.Set(new ScanHeaderFix("a.mcc", MirrorInplane: true));
            string path = Path.Combine(_dir, ScanHeaderFixes.DefaultFileName);
            fixes.Save(path);
            StringAssert.Contains(File.ReadAllText(path), "\"mirrorInplane\": true");
            var back = ScanHeaderFixes.Load(path).For("a.mcc", 1)!;
            Assert.AreEqual(true, back.MirrorInplane);
            Assert.AreEqual("mirrored inplane", back.Describe());
        }
    
        [TestMethod]
        public void DepthSsdAndFieldCentreCanBeSet()
        {
            // crcrewso, 2026-12-29: 200 mm scans marked 100, an SSD of 1000 marked 950, half fields with no offset.
            var scan = OpenTenByTen(WedgedTwenty);
            var fix = new ScanHeaderFix("a.mcc", FieldInplaneMm: 150, SsdMm: 950, DepthMm: 200, FieldCentreInplaneMm: -75);
            Assert.AreEqual("field inplane 150 mm, field centre inplane -75 mm, SSD 950 mm, depth 200 mm", fix.Describe());
            var now = ScanHeaderFixes.Apply(scan, fix);
            Assert.AreEqual(200, now.Scan.Depth!.Value.Millimetres, 1e-9);
            Assert.AreEqual(950, now.Beam.Ssd!.Value.Millimetres, 1e-9);
            Assert.AreEqual(("200.00", "950.00", "-75.00"), (now.Conditions.RawHeaders["SCAN_DEPTH"], now.Conditions.RawHeaders["SSD"],
                now.Conditions.RawHeaders["COLL_OFFSET_INPLANE"]));
            var setup = ScanDoseMatching.FromScan(now).Setup!;
            Assert.AreEqual((-75.0, 0.0, 950.0), (setup.CentreInplaneMm, setup.CentreCrossplaneMm, setup.SsdMm!.Value), "pairing reads them");
            CollectionAssert.AreEqual(scan.Points.ToArray(), now.Points.ToArray(), "the curve is the file's");

            var turned = ScanHeaderFixes.Apply(scan, fix with { MirrorInplane = true });
            Assert.AreEqual(75, ScanDoseMatching.FromScan(turned).Setup!.CentreInplaneMm, 1e-9, "a mirror turns the centre given");

            var pdd = ScanHeaderFixes.Apply(new Profile(scan.Beam, new ScanKey(CurveType.Pdd), scan.Points), fix);
            Assert.IsNull(pdd.Scan.Depth, "a depth dose has no depth to set");
            Assert.AreEqual(950, pdd.Beam.Ssd!.Value.Millimetres, 1e-9);

            var said = ScanHeaderFixes.Fixed("/s/a.mcc", "", 1, scan, fix).HeaderFixNote!;
            StringAssert.Contains(said, "field centre inplane 0 mm, SSD 1000 mm, depth 100 mm)", "what the file said of each");
        }

        [TestMethod]
        public void DepthSsdAndFieldCentreAreSavedAndBadOnesRefused()
        {
            var fixes = new ScanHeaderFixes();
            var fix = new ScanHeaderFix("a.mcc", SsdMm: 950, DepthMm: 0, FieldCentreInplaneMm: -75, FieldCentreCrossplaneMm: 0);
            fixes.Set(fix);
            string path = ScanHeaderFixes.DefaultPath(_dir);
            fixes.Save(path);
            StringAssert.Contains(File.ReadAllText(path), "\"fieldCentreInplaneMm\": -75");
            Assert.AreEqual(fix, ScanHeaderFixes.Load(path).For("a.mcc", 1), "read back as set, zeros too");
            Assert.IsNotNull(new ScanHeaderFix("a.mcc", SsdMm: 0).Refusal());
            Assert.IsNotNull(new ScanHeaderFix("a.mcc", DepthMm: -1).Refusal());
            Assert.IsNotNull(new ScanHeaderFix("a.mcc", FieldCentreCrossplaneMm: double.NaN).Refusal());
        }

        [TestMethod]
        public void MirroringADiagonalOnOneAxisGivesTheOtherDiagonal()
        {
            // P runs toward (+cross, +in), N toward (-cross, +in). Mirror crossplane: P becomes N, positions kept.
            // Mirror inplane: P becomes -N, so N with positions turned.
            var beam = new BeamKey(Modality.Photon, 6, false, Distance.FromMillimetres(400), Distance.FromMillimetres(400), Distance.FromMillimetres(1000));
            var p = new Profile(beam, new ScanKey(CurveType.PositiveDiagonal, Distance.FromMillimetres(50)),
                new[] { new ProfilePoint(Distance.FromMillimetres(-10), 1, null), new ProfilePoint(Distance.FromMillimetres(20), 2, null) },
                MeasurementConditions.Empty, new Provenance("a.mcc", "PTW", "test", 1), NormalizationType.AsMeasured,
                DetectorGeometryCorrection.Unknown, null, ValueScale.ArbitraryUnits);
            var cross = ScanHeaderFixes.Apply(p, new ScanHeaderFix("a.mcc", MirrorCrossplane: true));
            Assert.AreEqual(CurveType.NegativeDiagonal, cross.Scan.CurveType);
            CollectionAssert.AreEqual(new[] { -10.0, 20.0 }, cross.Points.Select(x => x.Position.Millimetres).ToArray());
            var inplane = ScanHeaderFixes.Apply(p, new ScanHeaderFix("a.mcc", MirrorInplane: true));
            Assert.AreEqual(CurveType.NegativeDiagonal, inplane.Scan.CurveType);
            CollectionAssert.AreEqual(new[] { -20.0, 10.0 }, inplane.Points.Select(x => x.Position.Millimetres).OrderBy(x => x).ToArray());
            var both = ScanHeaderFixes.Apply(p, new ScanHeaderFix("a.mcc", MirrorInplane: true, MirrorCrossplane: true));
            Assert.AreEqual(CurveType.PositiveDiagonal, both.Scan.CurveType);
        }
    }
}
