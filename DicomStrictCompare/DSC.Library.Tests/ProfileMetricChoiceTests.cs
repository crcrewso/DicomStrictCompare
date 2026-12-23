using System;
using System.Linq;
using DSC.Library.Profiles;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace DSC.Library.Tests
{
    /// <summary>The Settings tab's choice of profile metrics, and the interpolated field width (crcrewso, 2026-12-03).</summary>
    [TestClass]
    public class ProfileMetricChoiceTests
    {
        /// <summary>Flat 100 to |x| 45 mm, falling linearly to 0 at 55 mm: half the CAX dose at exactly 50 mm.</summary>
        private static ProfileLine Ramped(double spacing, double offset)
        {
            var xs = Enumerable.Range(0, (int)(200 / spacing)).Select(i => -100 + offset + i * spacing).ToArray();
            var ys = xs.Select(x => Math.Abs(x) <= 45 ? 100.0 : Math.Abs(x) >= 55 ? 0.0 : 100 * (55 - Math.Abs(x)) / 10).ToArray();
            return new ProfileLine(xs, ys);
        }

        [TestMethod]
        public void TheFieldWidthIsInterpolatedWhereTheFieldSizeSnapsToSamples()
        {
            foreach (var (spacing, offset) in new[] { (0.7, 0.13), (1.0, 0.5), (2.5, 0.9) })
            {
                var line = Ramped(spacing, offset);
                Assert.AreEqual(100.0, ProfileMetrics.FieldWidth(line), 1e-9, $"spacing {spacing}");
                var report = ProfileMetrics.All(line);
                Assert.AreEqual(100.0, report.FieldWidthMm, 1e-9);
                Assert.IsTrue(Math.Abs(report.FieldSizeMm - 100) <= spacing, $"FauxPID's size within a sample: {report.FieldSizeMm}");
            }
        }

        [TestMethod]
        public void TheDefaultSetAndTheIecMetricsFollowTheBanding()
        {
            CollectionAssert.AreEqual(new[] { ProfileMetric.FieldWidth, ProfileMetric.CaxOffset, ProfileMetric.FlatnessVariance, ProfileMetric.SymmetryCaxPoint, ProfileMetric.WedgeAngle },
                ProfileMetricChoice.Default.Shown.ToArray());
            var report = ProfileMetrics.All(Ramped(1.0, 0.5));
            var half = new ProfileMetricChoice(new[] { ProfileMetric.FlatnessIec }, IecBanding.HalfField);
            Assert.AreEqual(report.FlatnessByRatioIecHalfFieldPercent, half.Value(report, ProfileMetric.FlatnessIec));
            Assert.AreEqual(report.FlatnessByRatioIecPercent, ProfileMetricChoice.Default.Value(report, ProfileMetric.FlatnessIec));
            Assert.IsNull(ProfileMetricChoice.Default.Value(null, ProfileMetric.FieldWidth));
            CollectionAssert.AreEqual(new[] { ProfileMetric.FieldSize, ProfileMetric.SymmetryArea },
                new ProfileMetricChoice(new[] { ProfileMetric.SymmetryArea, ProfileMetric.FieldSize, ProfileMetric.FieldSize }, IecBanding.FullField).Shown.ToArray(),
                "the Settings tab's order, each once");
        }

        [TestMethod]
        public void TheCommandLineNamesMetricsByEnumOrColumn()
        {
            CollectionAssert.AreEqual(ProfileMetricChoice.DefaultSet.ToArray(), ProfileMetricChoice.Parse("Default").ToArray());
            Assert.AreEqual(12, ProfileMetricChoice.Parse("all").Count);
            CollectionAssert.AreEqual(new[] { ProfileMetric.FieldWidth, ProfileMetric.SymmetryIec }, ProfileMetricChoice.Parse("field_width, SymmetryIec").ToArray());
            Assert.ThrowsExactly<FormatException>(() => ProfileMetricChoice.Parse("flatness_nope"));
        }

        [TestMethod]
        public void ChangingTheCurrentChoiceTellsTheWindows()
        {
            var before = ProfileMetricChoice.Current;
            int told = 0;
            void Count() => told++;
            ProfileMetricChoice.Changed += Count;
            try
            {
                ProfileMetricChoice.Current = ProfileMetricChoice.All;
                ProfileMetricChoice.Current = new ProfileMetricChoice(ProfileMetricChoice.All.Shown, IecBanding.FullField);
                Assert.AreEqual(1, told, "an equal choice is no change");
            }
            finally
            {
                ProfileMetricChoice.Changed -= Count;
                ProfileMetricChoice.Current = before;
            }
        }
    }
}
