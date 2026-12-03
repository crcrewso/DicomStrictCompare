using System;
using System.Collections.Generic;
using System.Linq;
using DSC.Library.Profiles;
using DSC.Library.Units;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace DSC.Library.Tests
{
    /// <summary>
    /// MP5: a wedged scan whose header gives no direction takes it from its comment ("Y1 IN", as the golden 6 MV EDW
    /// scans write it), else from its slope, IN falling toward +inplane (crcrewso, 2026-12-01 and 2026-12-02).
    /// </summary>
    [TestClass]
    public class WedgeDirectionTests
    {
        /// <summary>A 10 x 10 field at 100 mm depth with a slope across it, sloping by <paramref name="perMm"/> per mm.</summary>
        private static Profile Wedged(double perMm, CurveType curve = CurveType.Inplane, string? comment = null, string? wedgeText = null,
            double collimator = 0)
        {
            var headers = new Dictionary<string, string>();
            if (comment is not null) headers["COMMENT"] = comment;
            if (wedgeText is not null) headers["WEDGE"] = wedgeText;
            var beam = new BeamKey(Modality.Photon, 6, false, Distance.FromMillimetres(100), Distance.FromMillimetres(100),
                Distance.FromMillimetres(1000), 0, collimator, 30);
            var points = Enumerable.Range(-100, 201).Select(p =>
                new ProfilePoint(Distance.FromMillimetres(p), (0.98 / (1 + Math.Exp(-(55 - Math.Abs(p)) / 1.5)) + 0.02) * (1 + perMm * p), null));
            return new Profile(beam, new ScanKey(curve, Distance.FromMillimetres(100)), points,
                MeasurementConditions.Empty with { RawHeaders = headers });
        }

        [TestMethod]
        public void TheCommentGivesTheDirection()
        {
            Assert.AreEqual(("IN", "the scan's comment"), ScanDoseMatching.InferredWedgeDirection(Wedged(0.004, comment: "Y1 IN")));
            Assert.AreEqual(("OUT", "the scan's comment"), ScanDoseMatching.InferredWedgeDirection(Wedged(-0.004, comment: " Y2 OUT  ")));
        }

        [TestMethod]
        public void WithoutACommentTheSlopeGivesIt()
        {
            Assert.AreEqual(("IN", "the measured slope"), ScanDoseMatching.InferredWedgeDirection(Wedged(-0.004)));
            Assert.AreEqual(("OUT", "the measured slope"), ScanDoseMatching.InferredWedgeDirection(Wedged(0.004)));
            Assert.AreEqual(((string?)null, (string?)null), ScanDoseMatching.InferredWedgeDirection(Wedged(0.0002)), "too level to say");
            Assert.AreEqual(((string?)null, (string?)null), ScanDoseMatching.InferredWedgeDirection(Wedged(0.004, CurveType.Crossplane)),
                "a crossplane profile doesn't cross an EDW at collimator 0");
            Assert.AreEqual(((string?)null, (string?)null), ScanDoseMatching.InferredWedgeDirection(Wedged(0.004, collimator: 90)));
        }

        [TestMethod]
        public void TheHeadersOwnDirectionWinsAndAnInferredOneIsNoted()
        {
            var stated = ScanDoseMatching.FromScan(Wedged(0.004, comment: "Y1 IN", wedgeText: "30 out")).Setup!;
            Assert.AreEqual("OUT", stated.WedgeDirection);
            Assert.IsNull(stated.WedgeDirectionSource);

            var inferred = ScanDoseMatching.FromScan(Wedged(-0.004)).Setup!;
            Assert.AreEqual(("IN", "the measured slope"), (inferred.WedgeDirection, inferred.WedgeDirectionSource));
            var plan = inferred with { WedgeDirectionSource = null, SsdMm = null };
            var (same, _, notes) = ScanDoseMatching.Compare(inferred, plan);
            Assert.IsTrue(same);
            CollectionAssert.Contains(notes.ToArray(), "wedge direction IN from the measured slope; the header gives none");
        }
    }
}
