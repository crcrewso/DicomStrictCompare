using System;
using System.IO;
using System.Linq;
using DSC.Library.Checks;
using DSC.Library.Results.DICOM;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace DSC.Library.Tests
{
    /// <summary>Grid mismatch grading: synthetic headers for each level, then the committed 2 mm and 5 mm doses.</summary>
    [TestClass]
    public class GridMismatchTests
    {
        private static readonly double[] Hfs = { 1, 0, 0, 0, 1, 0 };

        private static GridGeometry Grid(double sx, double sy, double sz, double x0 = -100, double y0 = -100, double z0 = -100,
            int nx = 101, int ny = 101, int nz = 101, double[]? iop = null) =>
            new(new double?[] { sx, sy, sz }, new[] { x0, y0, z0 }, new[] { nx, ny, nz }, iop ?? Hfs);

        [TestMethod]
        public void TheSameGridIsNone()
        {
            var m = GridMismatch.Of(Grid(2, 2, 2), Grid(2, 2, 2));
            Assert.AreEqual(GridMismatchLevel.None, m.Level);
            Assert.IsFalse(m.Significant);
            Assert.AreEqual("same", m.Description);
        }

        [TestMethod]
        public void OneVoxelMoreEachSideIsExtentOnly()
        {
            // OpenDlgAXB, E15V15 against E18V15: 201 rows from y -100 against 203 from y -102, both 2 mm.
            var m = GridMismatch.Of(Grid(2, 2, 2, y0: -100, ny: 201), Grid(2, 2, 2, y0: -102, ny: 203));
            Assert.AreEqual(GridMismatchLevel.Extent, m.Level);
            Assert.IsFalse(m.Significant);
            StringAssert.Contains(m.Description, "y -100 to 300 vs -102 to 302 mm");
        }

        [TestMethod]
        public void OffsetVoxelCentresAreMisaligned()
        {
            var m = GridMismatch.Of(Grid(2, 2, 2), Grid(2, 2, 2, x0: -99));
            Assert.AreEqual(GridMismatchLevel.Misaligned, m.Level);
            Assert.IsFalse(m.Significant);
            StringAssert.Contains(m.Description, "x 1 mm");
        }

        [TestMethod]
        public void ADifferentOrientationIsMisaligned()
        {
            var m = GridMismatch.Of(Grid(2, 2, 2), Grid(2, 2, 2, iop: new double[] { -1, 0, 0, 0, 1, 0 }));
            Assert.AreEqual(GridMismatchLevel.Misaligned, m.Level);
            StringAssert.Contains(m.Description, "orientation");
        }

        [TestMethod]
        public void ASmallSpacingChangeIsDescribedNotFlagged()
        {
            var m = GridMismatch.Of(Grid(2, 2, 2), Grid(2.5, 2.5, 2.5));
            Assert.AreEqual(GridMismatchLevel.Resolution, m.Level);
            Assert.AreEqual(1.25, m.SpacingRatio, 1e-9);
            Assert.IsFalse(m.Significant);
        }

        [TestMethod]
        public void ARatioOfOnePointFiveIsSignificant()
        {
            var m = GridMismatch.Of(Grid(2, 2, 2), Grid(2, 2, 3));
            Assert.AreEqual(1.5, m.SpacingRatio, 1e-9);
            Assert.IsTrue(m.Significant);
        }

        [TestMethod]
        public void TheWorstAxisSetsTheRatioEitherWayRound()
        {
            // OpenEpidAAASm: 1 x 1 x 1 mm against 2.5 x 2.5 x 3 mm.
            var fine = Grid(1, 1, 1);
            var coarse = Grid(2.5, 2.5, 3);
            foreach (var m in new[] { GridMismatch.Of(fine, coarse), GridMismatch.Of(coarse, fine) })
            {
                Assert.AreEqual(3, m.SpacingRatio, 1e-9);
                Assert.IsTrue(m.Significant);
                StringAssert.Contains(m.Description, "coarser grid");
            }
            StringAssert.StartsWith(GridMismatch.Of(fine, coarse).Description, "1 x 1 x 1 mm vs 2.5 x 2.5 x 3 mm (3x)");
        }

        [TestMethod]
        public void TheCommittedTwoAndFiveMillimetreDosesAreSignificant()
        {
            var doses = RTFolderReader.Read(TestData.ResourcesDirectory!).Doses;
            RTDoseResult File(string fragment) =>
                doses.Single(d => Path.GetFileName(d.Dose.SourcePath).Contains(fragment, StringComparison.Ordinal)).Dose;
            var m = GridMismatch.Of(File("P1 2 mm.X-100A"), File("P1 5 mm.X-100A"));
            Assert.AreEqual(GridMismatchLevel.Resolution, m.Level);
            Assert.IsTrue(m.Significant, m.Description);
            Assert.AreEqual(GridMismatchLevel.None, GridMismatch.Of(File("P1Ref.X-100A"), File("P1Ref.X-100A")).Level);
        }
    }
}
