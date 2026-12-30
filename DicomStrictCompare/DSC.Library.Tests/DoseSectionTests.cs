using System;
using System.Linq;
using DSC.Library.Maps;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace DSC.Library.Tests
{
    /// <summary>The unwrapped cylinder and the planes an arc is drawn on: each point lands where its labels say.</summary>
    [TestClass]
    public class DoseSectionTests
    {
        private static readonly Position3 Iso = new(3, -7, 11);

        /// <summary>A dose linear in position, which trilinear sampling gives back exactly: 1000 + x + 10 y + 100 z about the isocentre.</summary>
        private static DoseMatrixOptimal Grid(int half = 60, double res = 5)
        {
            int n = 2 * half + 1;
            var v = new double[n * n * n];
            for (int k = 0, i = 0; k < n; k++)
                for (int j = 0; j < n; j++)
                    for (int c = 0; c < n; c++, i++) v[i] = 1e5 + (c - half) * res + 10 * (j - half) * res + 100 * (k - half) * res;
            return new DoseMatrixOptimal(n, n, n, Iso.X - half * res, Iso.Y - half * res, Iso.Z - half * res, res, res, res, v);
        }

        [TestMethod]
        public void TheCylinderHasTheDiodesRadiusAndLengthAndReadsAsGantryAngles()
        {
            var s = DoseSection.Cylinder(Iso);
            Assert.AreEqual((-180.0, 180.0, -105.0, 105.0), (s.U[0], s.U[^1], s.V[0], s.V[^1]));
            Assert.IsTrue((s.U[1] - s.U[0]) * s.UScale is > 0.9 and <= 1, "no more than 1 mm apart around it");
            foreach (double gantry in new[] { 0.0, 45, 90, 180, -90, -135 })
            {
                var p = s.At(gantry, 20);
                var source = BeamFrame.AtGantry(gantry, Iso, "").Z;   // toward the source at that gantry angle
                Assert.AreEqual(Iso.X + 104 * source.X, p.X, 1e-9, $"{gantry}");
                Assert.AreEqual(Iso.Y + 104 * source.Y, p.Y, 1e-9, $"{gantry}");
                Assert.AreEqual(Iso.Z + 20, p.Z, 1e-9);
            }
        }

        [TestMethod]
        public void EachPictureIsTheDoseAtItsPointsWithTheTopRowFirst()
        {
            var g = Grid();
            foreach (var s in DoseSection.Planes(Iso, g, 7).Append(DoseSection.Cylinder(Iso, stepMm: 7)))
            {
                var picture = s.Sample(g, 2);
                Assert.AreEqual((s.V.Length, s.U.Length), (picture.GetLength(0), picture.GetLength(1)), s.Name);
                for (int r = 0; r < s.V.Length; r += 5)
                    for (int c = 0; c < s.U.Length; c += 5)
                    {
                        var p = s.At(s.U[c], s.V[^(r + 1)]);
                        Assert.AreEqual(2 * (1e5 + p.X - Iso.X + 10 * (p.Y - Iso.Y) + 100 * (p.Z - Iso.Z)), picture[r, c], 1e-6, $"{s.Name} {r},{c}");
                    }
            }
        }

        [TestMethod]
        public void ThePlanesAreTheThreeCardinalOnesAndTwoAtFortyFiveDegrees()
        {
            var planes = DoseSection.Planes(Iso, Grid());
            CollectionAssert.AreEqual(new[] { "Transverse", "Coronal", "Sagittal", "45° oblique", "135° oblique" }, planes.Select(p => p.Name).ToArray());
            Position3 At(int i, double u, double v) { var p = planes[i].At(u, v); return new Position3(p.X - Iso.X, p.Y - Iso.Y, p.Z - Iso.Z); }
            Assert.AreEqual(new Position3(10, -20, 0), At(0, 10, 20), "left across, anterior up");
            Assert.AreEqual(new Position3(10, 0, 20), At(1, 10, 20), "left across, head up");
            Assert.AreEqual(new Position3(0, 10, 20), At(2, 10, 20), "posterior across, head up");
            // The obliques run toward the source at gantry 45 and 135.
            foreach (var (i, gantry) in new[] { (3, 45.0), (4, 135.0) })
            {
                var (p, z) = (At(i, 10, 20), BeamFrame.AtGantry(gantry, Iso, "").Z);
                Assert.AreEqual(10 * z.X, p.X, 1e-9);
                Assert.AreEqual(10 * z.Y, p.Y, 1e-9);
                Assert.AreEqual(20, p.Z, 1e-9);
            }
            // As far as the grid goes: 300 mm each way across, so 300 √2 along a diagonal.
            Assert.AreEqual(300, planes[1].U[^1], 1e-9);
            Assert.AreEqual(300 * Math.Sqrt(2), planes[3].U[^1], 1e-9);
        }

        [TestMethod]
        public void PointsOutsideTheDoseGridAreBlank()
        {
            var small = Grid(half: 10);   // 50 mm each way: inside the cylinder
            Assert.IsTrue(DoseSection.Cylinder(Iso, stepMm: 5).Sample(small).Cast<double>().All(double.IsNaN));
            Assert.IsTrue(DoseSection.Planes(Iso, small).All(p => p.Sample(small).Cast<double>().All(double.IsFinite)));
        }
    }
}
