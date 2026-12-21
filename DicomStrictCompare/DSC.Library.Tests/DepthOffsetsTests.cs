using System;
using System.IO;
using System.Linq;
using DSC.Library.Profiles;
using DSC.Library.Units;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace DSC.Library.Tests
{
    /// <summary>Fixed depth offsets by detector and modality, negative toward the surface (crcrewso, 2026-12-21: "support
    /// electron/photon diode/ion chamber having negative depth for depth correction").</summary>
    [TestClass]
    public class DepthOffsetsTests
    {
        private static readonly DepthOffsets Tg51Semiflex = new(ChamberPhotonMm: -1.65, ChamberElectronMm: -1.38, DiodePhotonMm: -0.5, DiodeElectronMm: 0.3);

        private static Profile Scan(string detector, Modality modality, CurveType curve, double? depthMm = null) =>
            new(new BeamKey(modality, 6),
                new ScanKey(curve, depthMm is { } d ? Distance.FromMillimetres(d) : null),
                new[] { 0.0, 10, 20 }.Select(p => new ProfilePoint(Distance.FromMillimetres(p), 100 - p, null)),
                MeasurementConditions.Empty with { Detector = new DetectorConditions(Kind: detector) });

        [TestMethod]
        public void AChambersPhotonDepthDoseMovesTowardTheSurface()
        {
            var (moved, note) = Tg51Semiflex.Apply(Scan("THIMBLE_CHAMBER", Modality.Photon, CurveType.Pdd));
            CollectionAssert.AreEqual(new[] { -1.65, 8.35, 18.35 }, moved.Points.Select(p => Math.Round(p.Position.Millimetres, 6)).ToArray());
            CollectionAssert.AreEqual(new[] { 100.0, 90, 80 }, moved.Points.Select(p => p.Value).ToArray(), "the values stay");
            Assert.AreEqual("depth offset -1.65 mm (cylindrical chamber, photons)", note);
        }

        [TestMethod]
        public void EachDetectorAndBeamTakesItsOwnOffset()
        {
            Assert.AreEqual(-1.38, Tg51Semiflex.For(Scan("THIMBLE_CHAMBER", Modality.Electron, CurveType.Pdd)).Mm);
            Assert.AreEqual(-0.5, Tg51Semiflex.For(Scan("DOSIMETRY_DIODE", Modality.Photon, CurveType.Pdd)).Mm);
            Assert.AreEqual(0.3, Tg51Semiflex.For(Scan("DOSIMETRY_DIODE", Modality.Electron, CurveType.Pdd)).Mm, "positive is allowed too");
            Assert.IsNull(Tg51Semiflex.For(Scan("CLASSIC_MARKUS", Modality.Electron, CurveType.Pdd)).What, "plane-parallel: measured at its window");
            Assert.IsNull(Tg51Semiflex.For(Scan("LA", Modality.Photon, CurveType.Pdd)).What, "an array");
            Assert.IsNull(Tg51Semiflex.For(Scan("", Modality.Photon, CurveType.Pdd)).What, "unknown");
        }

        [TestMethod]
        public void AProfilesDepthMovesInDosesVsScansButNotInScansVsScans()
        {
            var profile = Scan("THIMBLE_CHAMBER", Modality.Photon, CurveType.Crossplane, 100);
            var (moved, note) = Tg51Semiflex.Apply(profile);
            Assert.AreEqual(100, moved.Scan.Depth!.Value.Millimetres, "listed at its nominal depth");
            Assert.AreEqual(-1.65, moved.Scan.DepthOffsetMm, "read 1.65 mm shallower, not rounded");
            var frame = new PhantomFrame(0, 0, 0, ScanGeometry.HeadFirstSupineGantryZero, SurfaceSource.MeasuredSsd, null, 2);
            Assert.AreEqual(98.35, Math.Abs(DoseLineSampler.PointFor(frame, moved.Scan, 0).Y), 1e-9, "the dose line sits at 98.35 mm");
            CollectionAssert.AreEqual(profile.Points.ToArray(), moved.Points.ToArray(), "the off-axis positions stay");
            Assert.IsNotNull(note);
            var (kept, none) = Tg51Semiflex.Apply(profile, profiles: false);
            Assert.AreSame(profile, kept);
            Assert.IsNull(none);
        }

        [TestMethod]
        public void ZeroChangesNothingAndSaysNothing()
        {
            var scan = Scan("THIMBLE_CHAMBER", Modality.Photon, CurveType.Pdd);
            var (same, note) = (Tg51Semiflex with { ChamberPhotonMm = 0 }).Apply(scan);
            Assert.AreSame(scan, same);
            Assert.IsNull(note);
            Assert.IsTrue(DepthOffsets.None.IsNone);
            Assert.AreEqual("none", DepthOffsets.None.Describe());
        }

        [TestMethod]
        public void MoreThanTenMillimetresIsRefused()
        {
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new DepthOffsets(ChamberPhotonMm: -10.5).Validate());
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new ProfileComparisonOptions(1, 1, DepthOffsets: new(DiodeElectronMm: double.NaN)).Validate());
            new DepthOffsets(-10, 10, 0, 0).Validate();
        }

        [TestMethod]
        public void TheCriterionLineNamesThem()
        {
            string line = new ProfileComparisonOptions(1, 1, DepthOffsets: new(ChamberPhotonMm: -1.65, ChamberElectronMm: -1.38)).ToString();
            StringAssert.Contains(line, "depth offsets: cylindrical chamber photons -1.65, electrons -1.38 mm; diode none");
            Assert.IsFalse(new ProfileComparisonOptions(1, 1, DepthOffsets: DepthOffsets.None).ToString().Contains("offset"));
        }

        [TestMethod]
        public void ARunMovesTheChambersDepthDoseAndSaysSoOnTheRow()
        {
            if (!TestData.Found) Assert.Inconclusive("resources/ not found");
            string scans = Path.Combine(TestData.ResourcesDirectory!, "ptw scans");
            var (plain, _, _) = ProfileBatch.ReadScans(scans);
            var (read, _, _) = ProfileBatch.ReadScans(scans, offsets: Tg51Semiflex);
            var before = plain.Single(s => s.Profile.Scan.CurveType == CurveType.Pdd);
            var after = read.Single(s => s.Profile.Scan.CurveType == CurveType.Pdd);
            Assert.AreEqual(before.Profile.Points[0].Position.Millimetres - 1.65, after.Profile.Points[0].Position.Millimetres, 1e-9);
            Assert.AreEqual("depth offset -1.65 mm (cylindrical chamber, photons)", after.ReadNotes);
            Assert.IsNull(before.ReadNotes);

            var result = ProfileBatch.Run(scans, TestData.ResourcesDirectory!,
                new ProfileBatchOptions(new ProfileComparisonOptions(1, 1, PassRatePercent: 95, DepthOffsets: Tg51Semiflex)));
            var listed = result.Rows.Select(r => string.Join("; ", r.PairingNotes)).Concat(result.Unmatched.Select(u => u.Reason)).ToArray();
            Assert.IsTrue(listed.Length > 0);
            Assert.IsTrue(listed.All(n => n.Contains("depth offset -1.65 mm (cylindrical chamber, photons)")), string.Join(" | ", listed));
        }
    }
}
