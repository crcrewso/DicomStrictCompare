using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using DSC.Library.Profiles;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace DSC.Library.Tests
{
    /// <summary>
    /// The profile metrics against FauxPID's own numbers (TS2, crcrewso 2026-12-04: "expand tests to spanning and deep
    /// arithmetic, you can borrow from fauxpid for sample profiles"). The profiles are fields drawn with pylinac's image
    /// generator as FauxPID's tests draw them, from 30 mm to 250 mm, off-axis, tilted, FFF and noisy; the expected values
    /// are FauxPID's metric classes run on the same rounded values (<c>resources/fauxpid-profiles/generate.py</c>).
    /// </summary>
    [TestClass]
    public class FauxPidProfileTests
    {
        private static readonly CultureInfo Ci = CultureInfo.InvariantCulture;

        private static string Folder =>
            Path.Combine(TestData.ResourcesDirectory ?? throw new AssertInconclusiveException("resources not found"), "fauxpid-profiles");

        private static JsonElement Expected => JsonDocument.Parse(File.ReadAllText(Path.Combine(Folder, "expected.json"))).RootElement;

        private static ProfileLine Load(string caseName, string axis)
        {
            var rows = File.ReadLines(Path.Combine(Folder, $"{caseName}-{axis}.csv")).Skip(1)
                .Select(l => l.Split(',')).Select(p => (double.Parse(p[0], Ci), double.Parse(p[1], Ci))).ToArray();
            return new ProfileLine(rows.Select(r => r.Item1).ToArray(), rows.Select(r => r.Item2).ToArray());
        }

        public static IEnumerable<object[]> Profiles()
        {
            var cases = TestData.ResourcesDirectory is null ? Array.Empty<string>()
                : Expected.GetProperty("cases").EnumerateObject().Select(c => c.Name).ToArray();
            foreach (string c in cases)
                foreach (string axis in new[] { "crossplane", "inplane" })
                    yield return new object[] { c, axis };
        }

        /// <summary>DSC's metric for FauxPID's key; IEC metrics in FauxPID's own (half-field) banding.</summary>
        private static readonly Dictionary<string, Func<ProfileLine, double>> Dsc = new()
        {
            ["field_size"] = l => ProfileMetrics.FieldSize(l),
            ["cax_offset"] = l => ProfileMetrics.CaxOffset(l),
            ["flatness_variance"] = l => ProfileMetrics.FlatnessByVariance(l),
            ["flatness_iec"] = l => ProfileMetrics.FlatnessByRatioIec(l, 0, IecBanding.HalfField),
            ["flatness_cax_variance"] = l => ProfileMetrics.FlatnessByCaxVariance(l),
            ["flatness_cax_ratio"] = l => ProfileMetrics.FlatnessByCaxRatio(l),
            ["symmetry_point"] = l => ProfileMetrics.SymmetryByCaxPointDifference(l),
            ["symmetry_iec"] = l => ProfileMetrics.SymmetryByPointRatioIec(l, 0, IecBanding.HalfField),
            ["symmetry_area"] = l => ProfileMetrics.SymmetryByArea(l),
        };

        [TestMethod]
        [DynamicData(nameof(Profiles))]
        public void EachMetricIsFauxPids(string caseName, string axis)
        {
            var line = Load(caseName, axis);
            var expected = Expected.GetProperty("cases").GetProperty(caseName).GetProperty(axis);
            var wrong = new List<string>();
            foreach (var (key, metric) in Dsc)
            {
                var e = expected.GetProperty(key);
                if (e.ValueKind == JsonValueKind.String)
                {
                    // FauxPID raised ValueError: DSC refuses too, rather than returning a number.
                    try { wrong.Add($"{key}: FauxPID refused ({e.GetString()}), DSC gave {metric(line)}"); }
                    catch (InvalidOperationException) { }
                    catch (ArgumentException) { }
                    continue;
                }
                double want = e.GetDouble(), got = metric(line);
                if (Math.Abs(got - want) > 1e-9 * Math.Max(1, Math.Abs(want))) wrong.Add($"{key}: FauxPID {want:R}, DSC {got:R}");
            }
            Assert.AreEqual(0, wrong.Count, $"{caseName} {axis}:{Environment.NewLine}{string.Join(Environment.NewLine, wrong)}");
        }

        [TestMethod]
        [DynamicData(nameof(Profiles))]
        public void AMirroredProfileFlipsSymmetryAndKeepsFlatness(string caseName, string axis)
        {
            var line = Load(caseName, axis);
            // Mirrored about the CAX: position -x takes the value at x.
            var mirror = new ProfileLine(line.Positions.Select(p => p).ToArray(), line.Values.Reverse().ToArray());
            Same(ProfileMetrics.FieldSize(line), ProfileMetrics.FieldSize(mirror), "field size");
            Same(-ProfileMetrics.CaxOffset(line), ProfileMetrics.CaxOffset(mirror), "CAX offset changes sign");
            Same(ProfileMetrics.FlatnessByVariance(line), ProfileMetrics.FlatnessByVariance(mirror), "flatness by variance");
            Same(ProfileMetrics.FlatnessByCaxRatio(line), ProfileMetrics.FlatnessByCaxRatio(mirror), "flatness by CAX ratio");
            Same(-ProfileMetrics.SymmetryByCaxPointDifference(line), ProfileMetrics.SymmetryByCaxPointDifference(mirror), "point symmetry changes sign");
            Same(-ProfileMetrics.SymmetryByArea(line), ProfileMetrics.SymmetryByArea(mirror), "area symmetry changes sign");
            Same(ProfileMetrics.SymmetryByPointRatioIec(line, 0, IecBanding.HalfField),
                ProfileMetrics.SymmetryByPointRatioIec(mirror, 0, IecBanding.HalfField), "the IEC ratio is higher over lower either way");
        }

        [TestMethod]
        [DynamicData(nameof(Profiles))]
        public void ScalingTheDoseChangesNoMetric(string caseName, string axis)
        {
            // Every metric is a ratio, or found from a fraction of the maximum: Gy, cGy or counts give the same numbers.
            var line = Load(caseName, axis);
            var scaled = new ProfileLine(line.Positions.ToArray(), line.Values.Select(v => v * 37.5).ToArray());
            foreach (var (key, metric) in Dsc)
            {
                double a, b;
                try { a = metric(line); } catch (InvalidOperationException) { continue; }
                b = metric(scaled);
                Same(a, b, key);
            }
            Same(ProfileMetrics.FieldWidth(line), ProfileMetrics.FieldWidth(scaled), "field width");
        }

        [TestMethod]
        [DynamicData(nameof(Profiles))]
        public void MovingTheAxisWithTheProfileChangesNothing(string caseName, string axis)
        {
            // A scan whose positions are offset by 12.34 mm, with the CAX given at 12.34: the same field.
            const double shift = 12.34;
            var line = Load(caseName, axis);
            var moved = new ProfileLine(line.Positions.Select(p => p + shift).ToArray(), line.Values.ToArray());
            Same(ProfileMetrics.FieldSize(line), ProfileMetrics.FieldSize(moved, shift), "field size");
            Same(ProfileMetrics.FieldWidth(line), ProfileMetrics.FieldWidth(moved, shift), "field width");
            Same(ProfileMetrics.CaxOffset(line), ProfileMetrics.CaxOffset(moved, shift), "CAX offset");
            Same(ProfileMetrics.FlatnessByVariance(line), ProfileMetrics.FlatnessByVariance(moved, shift), "flatness by variance");
            Same(ProfileMetrics.SymmetryByCaxPointDifference(line), ProfileMetrics.SymmetryByCaxPointDifference(moved, shift), "point symmetry");
            Same(ProfileMetrics.SymmetryByArea(line), ProfileMetrics.SymmetryByArea(moved, shift), "area symmetry");
        }

        [TestMethod]
        [DynamicData(nameof(Profiles))]
        public void TheInterpolatedWidthIsWithinASampleOfTheSampledSize(string caseName, string axis)
        {
            // Field width (interpolated) and field size (to the sample) measure the same edges: within one sample.
            var line = Load(caseName, axis);
            double spacing = line.Positions[1] - line.Positions[0];
            Assert.AreEqual(ProfileMetrics.FieldSize(line), ProfileMetrics.FieldWidth(line), spacing + 1e-9, $"{caseName} {axis}");
        }

        [TestMethod]
        public void TheCasesSpanTheIecBandsAndShapes()
        {
            // So a later edit to generate.py can't quietly drop the spread.
            var sizes = Profiles().Select(p => ProfileMetrics.FieldSize(Load((string)p[0], (string)p[1]))).ToArray();
            Assert.IsTrue(sizes.Any(s => s < 50), "a field under 5 cm");
            Assert.IsTrue(sizes.Any(s => s is > 90 and < 110), "a 10 cm field");
            Assert.IsTrue(sizes.Any(s => s > 200), "a field over 20 cm");
            var cases = Profiles().Select(p => (string)p[0]).ToHashSet();
            foreach (string needed in new[] { "fff-100", "filtered-100-offset", "filtered-100-slope", "filtered-100-noise" })
                Assert.IsTrue(cases.Contains(needed), needed);
        }

        private static void Same(double want, double got, string what) =>
            Assert.AreEqual(want, got, 1e-9 * Math.Max(1, Math.Abs(want)), what);
    }
}
