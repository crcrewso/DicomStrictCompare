using System;
using System.Linq;
using DSC.Library.Profiles;
using DSC.Library.Units;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace DSC.Library.Tests
{
    /// <summary>
    /// PM2 (crcrewso, 2026-12-04: "if we do it off the measured center all shifts must be the same for the datasets"):
    /// one field centre per measuring session and axis, so tank alignment comes out once and a field's own offset stays.
    /// </summary>
    [TestClass]
    public class SessionCentreTests
    {
        private static readonly BeamKey Beam = new(Modality.Photon, 6, false,
            Distance.FromMillimetres(100), Distance.FromMillimetres(100), Distance.FromMillimetres(1000));

        /// <summary>A 100 mm field with 5 mm linear penumbrae and horns (3% higher at 40 mm), centred at <paramref name="centre"/>.</summary>
        private static double Field(double p, double centre) =>
            Math.Clamp((52.5 - Math.Abs(p - centre)) / 5, 0, 1) * (1 + 2e-5 * (p - centre) * (p - centre)) * 0.98 + 0.02;

        private static ScanRef Scan(int n, CurveType curve, double centre, string file = "/scans/6x/set.mcc", double to = 70)
        {
            var conditions = MeasurementConditions.Empty with
            {
                MeasuredAt = new DateTime(2026, 12, 7, 9, 0, 0),
                Detector = new DetectorConditions(Name: "Semiflex"),
            };
            var points = Enumerable.Range(0, 141).Select(i => -70.0 + i).Where(p => p <= to)
                .Select(p => new ProfilePoint(Distance.FromMillimetres(p), Field(p, centre), null));
            var profile = new Profile(Beam, new ScanKey(curve, curve == CurveType.Pdd ? null : Distance.FromMillimetres(100)), points, conditions);
            return new ScanRef(file, "6x", n, profile);
        }

        [TestMethod]
        public void OneCentrePerSessionAndAxis()
        {
            // The tank sits 2 mm off in crossplane; one field is a further 1 mm off on its own. Inplane is aligned.
            var scans = new[]
            {
                Scan(1, CurveType.Crossplane, 2), Scan(2, CurveType.Crossplane, 2), Scan(3, CurveType.Crossplane, 3),
                Scan(4, CurveType.Inplane, 0), Scan(5, CurveType.Inplane, 0),
                Scan(6, CurveType.Crossplane, -4, "/scans/6x/other.mcc"),   // another file: its own session
                Scan(7, CurveType.Pdd, 0),
            };
            var c = ProfileBatch.SessionCentres(scans);
            Assert.AreEqual(2, c[scans[0]].CentreMm!.Value, 0.01, "the median, not the mean, of 2, 2 and 3");
            Assert.AreEqual(c[scans[0]].CentreMm, c[scans[2]].CentreMm, "the same shift for every profile of the session");
            Assert.AreEqual(0, c[scans[3]].CentreMm!.Value, 0.01, "inplane on its own");
            Assert.AreEqual(-4, c[scans[5]].CentreMm!.Value, 0.01, "another file, another setup");
            Assert.IsNull(c[scans[6]].CentreMm, "a depth dose has none");
        }

        [TestMethod]
        public void AScanThatEndsInsideItsFieldHasNoCentreToGive()
        {
            // FX72: half scans, whose end was taken for an edge, would have set the session's centre 25 mm off.
            var scans = new[] { Scan(1, CurveType.Crossplane, 2), Scan(2, CurveType.Crossplane, 2, to: 0), Scan(3, CurveType.Crossplane, 2, to: 0) };
            Assert.AreEqual(2, ProfileBatch.SessionCentres(scans)[scans[1]].CentreMm!.Value, 0.01);
            var (centre, why) = ProfileBatch.SessionCentres(scans[1..])[scans[1]];
            Assert.IsNull(centre);
            StringAssert.Contains(why, "no profile of the session has a field edge on each side");
        }

        [TestMethod]
        public void AFieldOffTheSessionCentreKeepsItsOwnOffset()
        {
            var scans = new[] { Scan(1, CurveType.Crossplane, 2), Scan(2, CurveType.Crossplane, 2), Scan(3, CurveType.Crossplane, 3) };
            double centre = ProfileBatch.SessionCentres(scans)[scans[2]].CentreMm!.Value;
            var notes = new System.Collections.Generic.List<string>();
            var nominal = ProfileComparison.Metrics(scans[2].Profile, "test", notes)!;
            var centred = ProfileComparison.Metrics(scans[2].Profile, "test", notes, centre)!;
            Assert.AreEqual(3, nominal.CaxOffsetMm, 0.6, "about the nominal axis: the tank's 2 mm and the field's 1 mm");
            Assert.AreEqual(1, centred.CaxOffsetMm, 0.6, "about the session centre: the field's own 1 mm");
        }

        [TestMethod]
        public void SymmetryAboutTheSessionCentreIsTheFieldsOwn()
        {
            // A symmetric horned field 2 mm off reads as asymmetric about the nominal axis, and symmetric about the session centre.
            var scans = new[] { Scan(1, CurveType.Crossplane, 2), Scan(2, CurveType.Crossplane, 2) };
            var notes = new System.Collections.Generic.List<string>();
            var nominal = ProfileComparison.Metrics(scans[0].Profile, "test", notes)!;
            var centred = ProfileComparison.Metrics(scans[0].Profile, "test", notes, 2)!;
            Assert.AreEqual(0, centred.SymmetryByCaxPointDifferencePercent, 0.01);
            Assert.AreEqual(0, centred.SymmetryByAreaIntegratedPercent, 0.01);
            Assert.IsTrue(Math.Abs(nominal.SymmetryByCaxPointDifferencePercent) > 0.5, nominal.ToString());
        }

        [TestMethod]
        public void TheChoicePicksTheReport()
        {
            var nominal = new ProfileMetricChoice(ProfileMetricChoice.DefaultSet, IecBanding.FullField);
            var centred = new ProfileMetricChoice(ProfileMetricChoice.DefaultSet, IecBanding.FullField, aboutSessionCentre: true);
            Assert.AreNotEqual(nominal, centred, "a change of axis is a change of choice, so the plots redraw");
            Assert.IsFalse(ProfileMetricChoice.Default.AboutSessionCentre, "off by default");
        }
    }
}
