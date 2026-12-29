using System;
using System.Linq;
using System.Threading;
using DSC.Library;
using DSC.Library.Gamma;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace DSC.Library.Tests.Gamma
{
    /// <summary>The viewer's gamma on a graphics card against <see cref="GammaShell"/>'s, point by point (2026-12-24).</summary>
    [TestClass]
    public class OpenClGammaTests
    {
        private static DoseMatrixOptimal Grid(int nx, int ny, int nz, double res, double x0, double y0, double z0, double scale = 1, double shift = 0, double noise = 0)
        {
            var random = new Random(7);
            var v = new double[nx * ny * nz];
            for (int k = 0, i = 0; k < nz; k++)
                for (int j = 0; j < ny; j++)
                    for (int h = 0; h < nx; h++, i++)
                    {
                        // A field with a steep edge at 15 mm, falling off with depth.
                        double x = x0 + h * res + shift, y = y0 + j * res, z = z0 + k * res;
                        v[i] = scale * 2 * Math.Exp(-(y + 20) / 60) / (1 + Math.Exp((Math.Abs(x) - 15) / 1.5)) / (1 + Math.Exp((Math.Abs(z) - 15) / 1.5))
                            * (1 + noise * (random.NextDouble() - 0.5));
                    }
            return new DoseMatrixOptimal(nx, ny, nz, x0, y0, z0, res, res, res, v);
        }

        private static DoseMatrixOptimal Reference() => Grid(25, 21, 25, 2, -24, -20, -24);

        private static OpenClGamma Card(long limit = OpenClGamma.DefaultLimit)
        {
            var card = OpenClGamma.TryCreate(out string reason, limit);
            if (card is null) Assert.Inconclusive("Not run here, so not checked: " + reason);
            return card!;
        }

        private static void Same(OpenClGamma card, DoseMatrixOptimal reference, DoseMatrixOptimal evaluation, GammaOptions options, string what)
        {
            var fast = card.Compute(reference, null, evaluation, null, options);
            Assert.IsNotNull(fast, what);
            var exact = GammaShell.Compare(reference, evaluation, options);
            Assert.AreEqual(exact.Analyzed, fast.Analyzed, what + ": analyzed");
            Assert.AreEqual(exact.Analyzed - exact.Passed, fast.Failed, what + ": failed");
            double allowed = Math.Max(1e-4, 4e-6 / (options.DoseDifferencePercent / 100));
            for (int i = 0; i < exact.Gamma.Length; i++)
            {
                Assert.AreEqual(double.IsNaN(exact.Gamma[i]), float.IsNaN(fast.Gamma[i]), $"{what}: point {i} analyzed");
                if (!double.IsNaN(exact.Gamma[i])) Assert.AreEqual(exact.Gamma[i], fast.Gamma[i], allowed, $"{what}: point {i}");
            }
        }

        [TestMethod]
        public void TheCardGivesTheCpusGammaAtEveryPoint()
        {
            using var card = Card();
            var reference = Reference();
            var wide = new GammaOptions(3, 2, LowDoseThresholdPercent: 10, MaxGamma: 3);
            var near = Grid(25, 21, 25, 2, -24, -20, -24, 1.02, 0.7, 0.03);
            Same(card, reference, reference, wide, "itself");
            Same(card, reference, near, wide, "shifted");
            Same(card, reference, near, wide with { DoseDifferencePercent = 1, DistanceToAgreementMm = 1 }, "1%/1 mm");
            Same(card, reference, near, wide with { DoseDifferencePercent = 0.1, DistanceToAgreementMm = 1 }, "0.1%/1 mm");
            Same(card, reference, near, wide with { LocalGamma = true }, "local");
            Same(card, reference, near, wide with { GlobalNormalization = 1.7, LowDoseThresholdPercent = 50 }, "its own normalization");
            Same(card, reference, near, wide with { MaxGamma = 1.1, SkipOncePassed = false }, "capped at 1.1");
            Same(card, reference, near, wide with { LowDoseThresholdPercent = 0 }, "every point");
        }

        [TestMethod]
        public void GridsThatDifferOrOnlyPartlyMeetGiveTheCpusGammaToo()
        {
            using var card = Card();
            var reference = Reference();
            var options = new GammaOptions(3, 2, LowDoseThresholdPercent: 5, MaxGamma: 3);
            Same(card, reference, Grid(31, 27, 33, 1.5, -22.3, -19.6, -24.1, 1.01), options, "another spacing and origin");
            Same(card, reference, Grid(8, 21, 25, 2, 0, -20, -24), options, "half the field: the rest is out of reach");
            Same(card, reference, Grid(25, 21, 25, 2, -24, 21.5, -24), options, "grids 1.5 mm apart");
            Same(card, reference, Grid(25, 21, 25, 2, -24, 200, -24), options, "grids that never meet");
            Same(card, reference, Grid(2, 2, 2, 40, -20, -20, -20), options, "two planes each way");
        }

        /// <summary>Acuros grids start half a voxel from AAA's, so samples land on the evaluated grid's edge, in or out by rounding alone (2026-12-29).</summary>
        [TestMethod]
        public void SamplesOnTheGridsEdgeAreCountedAsTheCpuCountsThem()
        {
            using var card = Card();
            foreach (double off in new[] { 0.5, 1.0 })
                foreach (var options in Several(2, false).Take(3))
                {
                    Same(card, Grid(31, 15, 31, 1, -20, -20, -20), Grid(31, 15, 31, 1, -20 + off, -20 + off, -20, 1.03, 0.4, 0.06), options, $"{off} mm in, {options.DoseDifferencePercent}%/{options.DistanceToAgreementMm} mm");
                    Same(card, Grid(31, 15, 31, 1, -20, -20, -20, 1, 0, 0.06), Grid(31, 15, 31, 1, -20, -20 + off, -20, 1.03, 0, 0.05), options with { MaxGamma = 1.1 }, $"{off} mm down, {options.DoseDifferencePercent}%");
                }
        }

        /// <summary>A uniform 3% error puts most points within rounding of gamma 1: the case that single precision alone gets wrong.</summary>
        [TestMethod]
        public void PointsOnTheLimitAreCountedAsTheCpuCountsThem()
        {
            using var card = Card();
            DoseMatrixOptimal Flat(double dose) => new(12, 12, 12, 0, 0, 0, 2, 2, 2, Enumerable.Repeat(dose, 1728).ToArray());
            var options = new GammaOptions(3, 2, LowDoseThresholdPercent: 10, MaxGamma: 3);
            Same(card, Flat(2), Flat(2 * 1.03), options, "exactly on the limit");
            Same(card, Flat(2), Flat(2 * 1.0300000001), options, "just over");
            Same(card, Flat(2), Flat(2 * 1.0299999999), options, "just under");
            Assert.AreEqual(1728, card.Compute(Flat(2), null, Flat(2 * 1.03), null, options)!.Rechecked);
        }

        /// <summary>A run's criteria: two distances, a low threshold, local and global, stopping once passed.</summary>
        internal static GammaOptions[] Several(double cap = 1.1, bool brief = true) =>
            new[] { (3, 2, 10, false), (2, 2, 10, false), (2, 2, 1, true), (1, 1, 10, false), (3, 2, 5, true), (0.5, 2, 1, false) }
                .Select(c => new GammaOptions(c.Item1, c.Item2, c.Item3, MaxGamma: cap, LocalGamma: c.Item4, SkipOncePassed: brief)).ToArray();

        /// <summary>Criteria that share a search, on the CPU or the card, each get what they get alone (2026-12-29).</summary>
        [TestMethod]
        public void SeveralCriteriaTogetherOnTheCardAreTheSameAsEachAlone()
        {
            using var card = Card();
            var reference = Reference();
            foreach (var (evaluation, what) in new[] { (Grid(25, 21, 25, 2, -24, -20, -24, 1.02, 0.7, 0.03), "shifted"), (Grid(31, 27, 33, 1.5, -22.3, -19.6, -24.1, 1.01), "another grid"), (Grid(8, 21, 25, 2, 0, -20, -24), "half the field") })
                foreach (var options in what == "shifted" ? new[] { Several(), Several(2, false) } : new[] { Several() })
                {
                    var together = card.ComputeMany(reference, "a", evaluation, what, options, true)!;
                    for (int c = 0; c < options.Length; c++)
                    {
                        var exact = GammaShell.Compare(reference, evaluation, options[c]);
                        string name = $"{what}, {options[c]}";
                        Assert.AreEqual(exact.Analyzed, together[c].Analyzed, name + ": analyzed");
                        Assert.AreEqual(exact.Analyzed - exact.Passed, together[c].Failed, name + ": failed");
                        Assert.AreEqual(exact.NotReached, together[c].NotReached, name + ": not reached");
                        Assert.AreEqual(exact.OutsideEvaluationGrid, together[c].Outside, name + ": outside");
                        Assert.AreEqual(exact.MaxGammaFound, together[c].Most, 1e-4, name + ": maximum");
                        Assert.AreEqual(together[c].Failed, card.ComputeMany(reference, "a", evaluation, what, options, false)![c].Failed, name + ": without values");
                    }
                }
        }

        [TestMethod]
        public void WhatOnlyTheCpuDoesIsLeftToIt()
        {
            using var card = Card();
            var r = Reference();
            var options = new GammaOptions(3, 2, LowDoseThresholdPercent: 10, MaxGamma: 3);
            Assert.IsNull(card.Compute(r, null, r, null, options with { MaxGamma = double.PositiveInfinity }));
            Assert.IsNull(card.Compute(r, null, r, null, options with { RandomSubset = 5 }));
            Assert.IsNull(card.Compute(r, null, new DoseMatrixOptimal(25, 21, 1, -24, -20, 0, 2, 2, 2, new double[525]), null, options), "one plane");
            var broken = Grid(25, 21, 25, 2, -24, -20, -24);
            broken.DoseValues[700] = double.NaN;
            Assert.IsNull(card.Compute(r, null, broken, null, options), "the CPU refuses it, with its own message");
            using var stop = new CancellationTokenSource();
            stop.Cancel();
            Assert.ThrowsExactly<OperationCanceledException>(() => card.Compute(r, null, r, null, options, stop.Token));
        }

        [TestMethod]
        public void DosesStayOnTheCardUpToTheLimitAndTheOldestGoesFirst()
        {
            long one = Reference().DoseValues.LongLength * sizeof(float);
            using var card = Card(3 * one);
            var options = new GammaOptions(3, 2, LowDoseThresholdPercent: 10, MaxGamma: 3);
            var dose = "abcd".ToDictionary(c => c, c => Grid(25, 21, 25, 2, -24, -20, -24, 1 + 0.01 * (c - 'a')));
            int Sent(char a, char b)
            {
                int before = card.Uploads;
                var kept = card.Compute(dose[a], a.ToString(), dose[b], b.ToString(), options)!;
                CollectionAssert.AreEqual(card.Compute(dose[a], null, dose[b], null, options)!.Gamma, kept.Gamma, $"{a} and {b}, kept or sent anew");
                Assert.IsTrue(card.KeptBytes <= 3 * one, "within the limit");
                return card.Uploads - before - 2;   // less the two the unkept call sends
            }
            Assert.AreEqual(2, Sent('a', 'b'));
            Assert.AreEqual(0, Sent('a', 'b'), "the same pair again");
            Assert.AreEqual(1, Sent('a', 'c'), "a new evaluated dose for the same reference");
            Assert.AreEqual(1, Sent('a', 'd'), "b, used longest ago, makes room");
            Assert.AreEqual(0, Sent('a', 'c'));
            Assert.AreEqual(1, Sent('a', 'b'), "b was dropped");
            Assert.AreEqual(3, card.KeptDoses);
        }

        [TestMethod]
        public void BuffersAndArraysUsedAgainChangeNoResultAndDroppedDosesGo()
        {
            var options = new[] { new GammaOptions(3, 2, LowDoseThresholdPercent: 10, MaxGamma: 3), new GammaOptions(1, 2, LowDoseThresholdPercent: 10, MaxGamma: 3, LocalGamma: true) };
            using var card = OpenClGamma.TryCreate(out string reason, keepArrays: true);
            if (card is null) Assert.Inconclusive(reason);
            // A large pair, a smaller one, then the large one again, so that each finds the other's leftovers.
            foreach (int n in new[] { 25, 15, 21, 25 })
            {
                DoseMatrixOptimal r = Grid(n, 21, n, 2, -24, -20, -24), e = Grid(n, 21, n, 2, -24, -20, -24, 1.013);
                using var fresh = Card();
                var one = fresh.ComputeMany(r, null, e, null, options, true)!;
                var two = card.ComputeMany(r, "r", e, "e", options, true)!;
                for (int c = 0; c < options.Length; c++)
                {
                    Assert.AreEqual((one[c].Analyzed, one[c].Failed, one[c].NotReached, one[c].Most), (two[c].Analyzed, two[c].Failed, two[c].NotReached, two[c].Most), $"{n}, criterion {c}");
                    CollectionAssert.AreEqual(one[c].Values!.Gamma, two[c].Values!.Gamma, $"{n}, criterion {c}");
                }
                Assert.AreEqual(2, card.KeptDoses);
                card.Drop("r", "e");
                Assert.AreEqual(0, card.KeptDoses);
                Assert.IsTrue(card.HeldBytes <= card.Limit);
            }
        }
    }
}
