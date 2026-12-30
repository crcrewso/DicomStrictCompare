using System.Collections.Generic;
using DSC.Library.Profiles;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace DSC.Library.Tests
{
    /// <summary>
    /// FX1: electron doses with a custom cutout don't pair with scans (crcrewso, 2026-12-01: "skip all custom/non cone
    /// sized cutouts"). The outlines are as Eclipse writes them in the Prep18 electron plans: APERTURE blocks at the
    /// isocentre plane, an 8 x 8 cm cutout from -40 to +40 mm.
    /// </summary>
    [TestClass]
    public class ElectronCutoutTests
    {
        private static (string? Type, IReadOnlyList<double> Outline) Rectangle(string? type, double x1, double x2, double y1, double y2) =>
            (type, new[] { x1, y1, x2, y1, x2, y2, x1, y2 });

        [TestMethod]
        public void AnOpenApplicatorHasNoCutout() =>
            Assert.IsNull(ScanDoseMatching.CustomCutout(new (string?, IReadOnlyList<double>)[0], "A10", 100, 100));

        [TestMethod]
        public void ACutoutSmallerThanTheConeIsSkippedWithItsSize()
        {
            string? why = ScanDoseMatching.CustomCutout(new[] { Rectangle("APERTURE", -40, 40, -40, 40) }, "A10", 100, 100);
            Assert.IsNotNull(why);
            StringAssert.StartsWith(why, ScanDoseMatching.CustomCutoutReason);
            StringAssert.Contains(why, "80 x 80 mm on A10");
        }

        [TestMethod]
        public void ARectangularCutoutNamesBothSides()
        {
            string? why = ScanDoseMatching.CustomCutout(new[] { Rectangle("APERTURE", -40, 40, -25, 25) }, "A10X6", 100, 60);
            StringAssert.Contains(why, "80 x 50 mm on A10X6");
        }

        [TestMethod]
        public void AnApertureTheConesOwnSizeIsTheOpenCone()
        {
            Assert.IsNull(ScanDoseMatching.CustomCutout(new[] { Rectangle("APERTURE", -50, 50, -50, 50) }, "A10", 100, 100));
            Assert.IsNull(ScanDoseMatching.CustomCutout(new[] { Rectangle("APERTURE", -50, 50, -30, 30) }, "A10X6", 100, 60));
        }

        [TestMethod]
        public void AConeSizedApertureOffCentreIsACustomCutout() =>
            Assert.IsNotNull(ScanDoseMatching.CustomCutout(new[] { Rectangle("APERTURE", -45, 55, -50, 50) }, "A10", 100, 100));

        [TestMethod]
        public void AShieldingBlockIsSkippedToo()
        {
            string? why = ScanDoseMatching.CustomCutout(new[] { Rectangle("SHIELDING", -10, 10, -10, 10) }, "A15", 150, 150);
            Assert.IsNotNull(why);
            StringAssert.StartsWith(why, ScanDoseMatching.CustomCutoutReason);
        }
    }
}
