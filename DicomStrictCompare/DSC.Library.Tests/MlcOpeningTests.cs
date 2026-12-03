using System.Collections.Generic;
using System.Linq;
using DSC.Library.Results.DICOM;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace DSC.Library.Tests
{
    /// <summary>
    /// FX12: an MLC beam's field size is its leaves' opening inside the jaws (crcrewso, 2026-12-02: "why aren't the mlc
    /// defined fields visible"). The beam is TrueBeamA's 06x10cmMLC in the TrueBeam set A plan: a Millennium 120 (60 pairs, 10 mm
    /// outer and 5 mm inner leaves), leaves at +-50 mm, X jaws at +-60 and Y jaws at +-50.
    /// </summary>
    [TestClass]
    public class MlcOpeningTests
    {
        private static readonly double[] Millennium120 =
            Enumerable.Range(0, 11).Select(i => -200.0 + 10 * i)
            .Concat(Enumerable.Range(1, 40).Select(i => -100.0 + 5 * i))
            .Concat(Enumerable.Range(1, 10).Select(i => 100.0 + 10 * i)).ToArray();

        private static Dictionary<string, IReadOnlyList<double>> Beam(double leafHalf, double xJaw, double yJaw, double openFromMm, double openToMm)
        {
            var a = new double[60];
            var b = new double[60];
            for (int i = 0; i < 60; i++)
            {
                double mid = (Millennium120[i] + Millennium120[i + 1]) / 2;
                bool open = mid > openFromMm && mid < openToMm;
                a[i] = open ? -leafHalf : -1;
                b[i] = open ? leafHalf : -1;   // a closed pair meets at -1 mm
            }
            return new Dictionary<string, IReadOnlyList<double>>
            {
                ["ASYMX"] = new[] { -xJaw, xJaw },
                ["ASYMY"] = new[] { -yJaw, yJaw },
                ["MLCX"] = a.Concat(b).ToArray(),
            };
        }

        [TestMethod]
        public void TheLeavesOpeningInsideTheJawsIsTheField()
        {
            Assert.AreEqual(61, Millennium120.Length);
            // Leaves open over 12 cm inplane, Y jaws at +-50: the jaws cut it to 10 cm; X from the leaf tips, not the jaws.
            Assert.AreEqual((100.0, 100.0), RTPlanBeam.MlcOpening(Beam(50, 60, 50, -60, 60), Millennium120));
            // A 5 x 20 field: leaves at +-25, jaws 1 cm back.
            Assert.AreEqual((50.0, 200.0), RTPlanBeam.MlcOpening(Beam(25, 35, 100, -100, 100), Millennium120));
            // Leaves wider than the jaws: the jaws win.
            Assert.AreEqual((80.0, 100.0), RTPlanBeam.MlcOpening(Beam(50, 40, 50, -60, 60), Millennium120));
        }

        [TestMethod]
        public void NoMlcOrNoBoundariesIsNoOpening()
        {
            var jawsOnly = new Dictionary<string, IReadOnlyList<double>> { ["X"] = new[] { -50.0, 50 }, ["Y"] = new[] { -50.0, 50 } };
            Assert.IsNull(RTPlanBeam.MlcOpening(jawsOnly, Millennium120));
            Assert.IsNull(RTPlanBeam.MlcOpening(Beam(50, 60, 50, -60, 60), null));
            Assert.IsNull(RTPlanBeam.MlcOpening(Beam(50, 60, 50, -60, 60), Millennium120.Take(10).ToArray()), "the wrong number of boundaries");
        }
    }
}
