using System;
using System.IO;
using System.Linq;
using DSC.Library.Profiles;
using DSC.Library.Regions;
using DSC.Library.Units;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace DSC.Library.Tests.Regions
{
    /// <summary>
    /// Results by region (D54, stage 1), on curves made by hand so every expected number can be worked on paper.
    /// <para>
    /// The field used throughout is a trapezoid: 100 for |x| up to 45 mm, falling in a straight line to 0 at 55 mm
    /// (10 per mm), over a floor of 2. So its 50% edges are at 50 mm, its 80% points at 47, its 20% points at 53, and
    /// the central 80% of its width is |x| up to 40.
    /// </para>
    /// </summary>
    [TestClass]
    public class RegionTests
    {
        private static double Trapezoid(double x) => Math.Max(2, 100 * Math.Clamp((55 - Math.Abs(x)) / 10, 0, 1));

        private static ProfileLine Curve(Func<double, double> f, double spacing = 1.0, double from = -150, double to = 150)
        {
            int n = (int)Math.Round((to - from) / spacing) + 1;
            var xs = Enumerable.Range(0, n).Select(i => from + i * spacing).ToArray();
            return new ProfileLine(xs, xs.Select(f).ToArray());
        }

        private static RegionPreset Preset => RegionPreset.Mppg5b;

        // ---- the presets ----

        [TestMethod]
        public void ThePresetsCarryTheReportsNumbers()
        {
            // MPPG 5.b Table 6: high dose 2% (5% with several parameters changed), penumbra 2 mm, tail 3% of maximum up
            // to 5 cm from the field edge. MPPG 5.a Table 5: the same with the penumbra at 3 mm.
            var b = RegionPreset.Mppg5b;
            Assert.AreEqual("MPPG 5.b", b.Name);
            Assert.AreEqual(2, b.HighDoseLocalPercent.Recommended);
            Assert.AreEqual(5, b.HighDoseLocalPercent.Hard);
            Assert.AreEqual(2, b.PenumbraDistanceMm.Recommended);
            Assert.AreEqual(3, b.TailPercentOfMaximum.Recommended);
            Assert.AreEqual(50, b.TailBeyondEdgeMm);
            Assert.IsNull(b.BuildupDistanceMm, "MPPG gives the build-up no tolerance");
            Assert.AreEqual(0.8, b.InnerFieldFraction);
            Assert.AreEqual(5, b.PenumbraInsideMm, "TG-53's 0.5 cm inside the edge");
            // From measured scans (crcrewso, 2026-12-30: "Yes, all four").
            Assert.AreEqual(8, b.PenumbraOutsideMm);
            Assert.AreEqual(5, b.HighDoseInsideEdgeMm);
            Assert.AreEqual(5, b.DepthDoseEndMm);

            var a = RegionPreset.Mppg5a;
            Assert.AreEqual("MPPG 5.a", a.Name);
            Assert.AreEqual(3, a.PenumbraDistanceMm.Recommended);
            Assert.AreEqual(b.HighDoseLocalPercent, a.HighDoseLocalPercent);
            Assert.AreEqual(b.TailPercentOfMaximum, a.TailPercentOfMaximum);

            CollectionAssert.AreEqual(new[] { "mppg-5a", "mppg-5b" }, RegionPreset.Names.ToArray());
        }

        [TestMethod]
        public void AnUnknownOrBrokenPresetIsRefusedByName()
        {
            var unknown = Assert.ThrowsExactly<ArgumentException>(() => RegionPreset.Load("trs-430"));
            StringAssert.Contains(unknown.Message, "mppg-5b");
            Assert.ThrowsExactly<InvalidDataException>(() => RegionPreset.Parse("{ not json"));
            // A preset with no tolerances can't judge anything.
            Assert.ThrowsExactly<InvalidDataException>(() => RegionPreset.Parse(
                "{\"name\":\"x\",\"version\":1,\"source\":\"\",\"boundaries\":\"\",\"innerFieldFraction\":0.8,\"highDoseInsideEdgeMm\":5,\"penumbraInsideMm\":5,\"penumbraOutsideMm\":8,\"tailBeyondEdgeMm\":50,\"depthDoseEndMm\":5}"));
        }

        [TestMethod]
        public void ASiteToleranceMayTightenAndNeverLoosen()
        {
            // crcrewso, 2026-11-20: the site's tolerance "may be stricter than the standard's, never laxer".
            var limit = Preset.HighDoseLocalPercent;
            Assert.AreEqual(2, limit.Judged);
            Assert.AreEqual(1, limit.WithSite(1).Judged);
            Assert.AreEqual(2, limit.WithSite(2).Judged, "as tight as the report is allowed");
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => limit.WithSite(2.5));
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => limit.WithSite(0));
        }

        // ---- sorting a profile's points ----

        [TestMethod]
        public void ATrapezoidIsSortedIntoItsRegions()
        {
            var map = CurveRegions.OfProfile(Curve(Trapezoid), Preset);
            Assert.AreEqual(0, map.Centre, 1e-9);
            Assert.AreEqual(100, map.Level, 1e-9, "the central-axis value");
            Assert.AreEqual(-50, map.Left.Edge, 1e-9);
            Assert.AreEqual(50, map.Right.Edge, 1e-9);
            Assert.AreEqual(40, map.Right.Inner, 1e-9, "the central 80% of a 100 mm field");
            Assert.AreEqual(47, map.Right.High!.Value, 1e-9, "80% of 100 on a 10 per mm slope from 45");
            Assert.AreEqual(53, map.Right.Low!.Value, 1e-9);
            Assert.AreEqual(-47, map.Left.High!.Value, 1e-9);
            Assert.AreEqual(-53, map.Left.Low!.Value, 1e-9);
            Assert.AreEqual(6, map.Right.Width8020!.Value, 1e-9);
            Assert.AreEqual(100, map.Right.TailEnd, 1e-9, "5 cm past the edge");

            CurveRegion At(double x) => map.Regions[(int)Math.Round(x + 150)];
            foreach (double side in new[] { -1.0, 1.0 })
            {
                Assert.AreEqual(CurveRegion.HighDose, At(0));
                Assert.AreEqual(CurveRegion.HighDose, At(side * 40), "the boundary belongs to the central part");
                Assert.AreEqual(CurveRegion.Shoulder, At(side * 41));
                Assert.AreEqual(CurveRegion.Shoulder, At(side * 46));
                Assert.AreEqual(CurveRegion.Penumbra, At(side * 47), "the 80% point is in the penumbra");
                Assert.AreEqual(CurveRegion.Penumbra, At(side * 58), "to 8 mm past the edge");
                Assert.AreEqual(CurveRegion.LowDoseTail, At(side * 59));
                Assert.AreEqual(CurveRegion.LowDoseTail, At(side * 100));
                Assert.AreEqual(CurveRegion.BeyondTail, At(side * 101));
            }
            // Every point has exactly one region: 81 + 12 + 24 + 84 + 100 = 301.
            Assert.AreEqual(81, map.Count(CurveRegion.HighDose));
            Assert.AreEqual(12, map.Count(CurveRegion.Shoulder));
            Assert.AreEqual(24, map.Count(CurveRegion.Penumbra));
            Assert.AreEqual(84, map.Count(CurveRegion.LowDoseTail));
            Assert.AreEqual(100, map.Count(CurveRegion.BeyondTail));
            Assert.AreEqual(0, map.Count(CurveRegion.Unclassified));
            Assert.AreEqual(0, map.Notes.Count);
        }

        [TestMethod]
        public void AnOffAxisFieldIsSortedAboutItsOwnCentre()
        {
            // The same trapezoid centred at 80 mm: the axis is outside it, so the levels are of its maximum.
            var map = CurveRegions.OfProfile(Curve(x => Trapezoid(x - 80), from: -100, to: 250), Preset);
            Assert.AreEqual(80, map.Centre, 1e-9);
            Assert.AreEqual(30, map.Left.Edge, 1e-9);
            Assert.AreEqual(130, map.Right.Edge, 1e-9);
            Assert.AreEqual(40, map.Left.Inner, 1e-9);
            Assert.AreEqual(1, map.Notes.Count(n => n.Contains("outside the field")));
        }

        [TestMethod]
        public void AFieldWithNoFlatPartKeepsItsPenumbraAtTheEdge()
        {
            // An FFF-like peak: 100 on the axis falling 0.8 per mm to 64 at 45 mm, then straight to 0 at 55. It is under
            // 80% (at 25 mm) well inside the central 80% of its width, so the 80% point can't start the penumbra: the cap
            // does, 5 mm inside the edge, and what lies between is shoulder.
            static double Peak(double x) => Math.Abs(x) <= 45 ? 100 - 0.8 * Math.Abs(x) : Math.Max(0, 64 * (55 - Math.Abs(x)) / 10);
            var map = CurveRegions.OfProfile(Curve(Peak), Preset);
            // 50% of 100 on a 6.4 per mm slope from 64 at 45: 45 + 14 / 6.4.
            Assert.AreEqual(45 + 14 / 6.4, map.Right.Edge, 1e-9);
            Assert.AreEqual(25, map.Right.High!.Value, 1e-9);
            Assert.IsTrue(map.Right.High < map.Right.Inner);
            double edge = 45 + 14 / 6.4;                      // 47.19
            Assert.AreEqual(0.8 * edge, map.Right.Inner, 1e-9);   // 37.75
            Assert.AreEqual(edge - 5, map.Right.PenumbraStart, 1e-9, "the cap, not the 80% point");   // 42.19
            Assert.AreEqual(edge + 8, map.Right.PenumbraEnd, 1e-9);   // 55.19
            Assert.AreEqual(CurveRegion.HighDose, map.Regions[150 + 37]);
            Assert.AreEqual(CurveRegion.Shoulder, map.Regions[150 + 38]);
            Assert.AreEqual(CurveRegion.Shoulder, map.Regions[150 + 42]);
            Assert.AreEqual(CurveRegion.Penumbra, map.Regions[150 + 43]);
            Assert.AreEqual(CurveRegion.Penumbra, map.Regions[150 + 55]);
            Assert.AreEqual(CurveRegion.LowDoseTail, map.Regions[150 + 56]);
            Assert.AreEqual(10, map.Count(CurveRegion.Shoulder), "38 to 42 mm on each side");
        }

        [TestMethod]
        public void ALongSlopeIsNotAllPenumbra()
        {
            // As a large field looks at depth, where scatter carries the 20% point far out: flat to 90 mm, then falling
            // only 2.5 per mm to 0 at 130. Its 50% edge is at 110, its 80% point at 98 and its 20% point at 122: 24 mm
            // apart. The penumbra is held to 105 to 118, and the rest goes where it belongs.
            static double Slope(double x) => 100 * Math.Clamp((130 - Math.Abs(x)) / 40, 0, 1);
            var reference = Curve(Slope, from: -200, to: 200);
            var map = CurveRegions.OfProfile(reference, Preset);
            Assert.AreEqual(110, map.Right.Edge, 1e-9);
            Assert.AreEqual(98, map.Right.High!.Value, 1e-9);
            Assert.AreEqual(122, map.Right.Low!.Value, 1e-9);
            Assert.AreEqual(24, map.Right.Width8020!.Value, 1e-9, "the width is still reported as it is");
            Assert.AreEqual(88, map.Right.Inner, 1e-9, "the central 80% of a 220 mm field");
            Assert.AreEqual(105, map.Right.PenumbraStart, 1e-9);
            Assert.AreEqual(118, map.Right.PenumbraEnd, 1e-9);
            CurveRegion At(double x) => map.Regions[(int)Math.Round(x + 200)];
            foreach (double side in new[] { -1.0, 1.0 })
            {
                Assert.AreEqual(CurveRegion.HighDose, At(side * 88));
                Assert.AreEqual(CurveRegion.Shoulder, At(side * 89));
                Assert.AreEqual(CurveRegion.Shoulder, At(side * 104));
                Assert.AreEqual(CurveRegion.Penumbra, At(side * 105));
                Assert.AreEqual(CurveRegion.Penumbra, At(side * 118));
                Assert.AreEqual(CurveRegion.LowDoseTail, At(side * 119));
                Assert.AreEqual(CurveRegion.LowDoseTail, At(side * 160));
                Assert.AreEqual(CurveRegion.BeyondTail, At(side * 161));
            }
            Assert.AreEqual(28, map.Count(CurveRegion.Penumbra), "14 on each side, not the 25 between 80% and 20%");

            // Shifted 1 mm: nothing in the flat part (both curves are flat to 89 mm), 1 mm in the penumbra, and in the tail 2.5 per mm is 2.5% of the
            // maximum, inside its 3%.
            var report = RegionJudge.Profile(reference, Curve(x => Slope(x - 1), from: -200, to: 200), Preset);
            Assert.AreEqual(0, report[CurveRegion.HighDose]!.Worst!.Value, 1e-12);
            Assert.AreEqual(1.0, report[CurveRegion.Penumbra]!.Worst!.Value, 1e-9);
            Assert.AreEqual(2.5, Math.Abs(report[CurveRegion.LowDoseTail]!.Worst!.Value), 1e-9);
            Assert.AreEqual(RegionVerdict.Pass, report.Verdict);
        }

        [TestMethod]
        public void AScanThatEndsInThePenumbraSaysSo()
        {
            // The scan stops at 51 mm, before the curve has fallen to 20%.
            var map = CurveRegions.OfProfile(Curve(Trapezoid, from: -150, to: 51), Preset);
            Assert.IsNull(map.Right.Low);
            Assert.AreEqual(CurveRegion.Penumbra, map.Regions[^1]);
            Assert.AreEqual(1, map.Notes.Count(n => n.Contains("ends before")));
            Assert.AreEqual(-53, map.Left.Low!.Value, 1e-9, "the other side is unaffected");
        }

        [TestMethod]
        public void AnEdgeThatWasNeverScannedIsNotJudged()
        {
            // crane, 2026-12-30: a scan cut off inside its edge read "pass" with a shift of 0.00 mm. The scan stops at 47 mm.
            var cut = Curve(Trapezoid, to: 47);
            var map = CurveRegions.OfProfile(cut, Preset);
            Assert.IsFalse(map.Right.EdgeReached);
            Assert.IsTrue(map.Left.EdgeReached);
            Assert.AreEqual(CurveRegion.Shoulder, map.Regions[^1]);
            Assert.AreEqual(1, map.Notes.Count(n => n.Contains("the reference curve ends before the field edge on the high-position side")));

            foreach (var report in new[] { RegionJudge.Profile(cut, cut, Preset), RegionJudge.Profile(cut, Curve(Trapezoid), Preset), RegionJudge.Profile(Curve(Trapezoid), cut, Preset) })
            {
                Assert.IsNull(report.Edges[1].ShiftMm, "no edge there to compare");
                Assert.AreEqual(0, report.Edges[0].ShiftMm!.Value, 1e-9);
                // FX54: "pass" for half a profile says so in the table, the box and the details line.
                Assert.AreEqual("pass, one edge not judged", RegionColumns.Summary(report));
                Assert.AreEqual("  high-position edge not judged", RegionColumns.BoxLines(report)[1]);
                StringAssert.Contains(RegionColumns.Notes(report)!, "before");
            }
            var both = Curve(Trapezoid, from: -47, to: 47);
            Assert.AreEqual("pass, neither edge judged", RegionColumns.Summary(RegionJudge.Profile(both, both, Preset)));
            Assert.AreEqual("pass", RegionColumns.Summary(RegionJudge.Profile(Curve(Trapezoid), Curve(Trapezoid), Preset)));
            Assert.AreEqual(12, RegionJudge.Profile(cut, cut, Preset)[CurveRegion.Penumbra]!.Points, "-47 to -58 mm, the other side only");
        }

        [TestMethod]
        public void TheNoteNamesTheScanThatEnded()
        {
            // FX72 (crane, RW8): both curves are cut to their overlap before the regions see them, so the note has to go by the
            // scans as they were. The field's edge is at 50 mm and its penumbra ends at 58.
            static string Notes(double referenceEnd, double evaluatedEnd, ProfileReference side = ProfileReference.Measured)
            {
                Profile r = Scan(CurveType.Crossplane, Trapezoid, -150, referenceEnd), e = Scan(CurveType.Crossplane, Trapezoid, -150, evaluatedEnd);
                var (a, b) = side == ProfileReference.Measured ? (r, e) : (e, r);
                var result = ProfileComparison.Compare(a, b, new ProfileComparisonOptions(2, 2, Reference: side));
                return RegionColumns.Notes(result.Regions(Preset, out _)) ?? "";
            }
            foreach (var side in new[] { ProfileReference.Measured, ProfileReference.Calculated })
            {
                StringAssert.Contains(Notes(47, 150, side), "the reference curve ends before the field edge on the high-position side");
                StringAssert.Contains(Notes(150, 47, side), "the evaluated curve ends before the field edge on the high-position side");
                StringAssert.Contains(Notes(47, 45, side), "both curves end before the field edge on the high-position side");
                StringAssert.Contains(Notes(52, 150, side), "the reference curve ends before the penumbra does on the high-position side");
                StringAssert.Contains(Notes(150, 52, side), "the evaluated curve ends before the penumbra does on the high-position side");
                Assert.IsFalse(Notes(150, 150, side).Contains("before"));
            }
        }

        // ---- judging a profile ----

        [TestMethod]
        public void IdenticalCurvesAgreeEverywhere()
        {
            var line = Curve(Trapezoid);
            var report = RegionJudge.Profile(line, line, Preset);
            Assert.AreEqual(RegionVerdict.Pass, report.Verdict);
            foreach (var region in report.Regions) Assert.AreEqual(0, region.Worst!.Value, 1e-12, region.Region.ToString());
            Assert.AreEqual(RegionVerdict.NotJudged, report[CurveRegion.Shoulder]!.Verdict, "the shoulder is reported, never judged");
            Assert.AreEqual(RegionVerdict.NotJudged, report[CurveRegion.BeyondTail]!.Verdict);
            Assert.AreEqual(0, report.NotCompared);
            foreach (var edge in report.Edges) Assert.AreEqual(0, edge.ShiftMm!.Value, 1e-12);
        }

        [TestMethod]
        public void AOneMillimetreShiftIsOneMillimetreInThePenumbraAndNothingInTheFlatPart()
        {
            var report = RegionJudge.Profile(Curve(Trapezoid), Curve(x => Trapezoid(x - 1)), Preset);

            var high = report[CurveRegion.HighDose]!;
            Assert.AreEqual(81, high.Points);
            Assert.AreEqual(0, high.Worst!.Value, 1e-12, "both curves are flat to 44 mm");
            Assert.AreEqual(RegionVerdict.Pass, high.Verdict);

            var penumbra = report[CurveRegion.Penumbra]!;
            Assert.AreEqual(24, penumbra.Points);
            Assert.AreEqual(1.0, penumbra.Worst!.Value, 1e-9, "each point on the slope finds its dose 1 mm toward higher positions");
            Assert.AreEqual(0, penumbra.OverRecommended);
            Assert.AreEqual(RegionVerdict.Pass, penumbra.Verdict, "1 mm against MPPG 5.b's 2 mm");

            foreach (var edge in report.Edges)
            {
                Assert.AreEqual(1.0, edge.ShiftMm!.Value, 1e-9, edge.Side);
                Assert.AreEqual(6.0, edge.ReferenceWidth8020Mm!.Value, 1e-9);
                Assert.AreEqual(6.0, edge.EvaluatedWidth8020Mm!.Value, 1e-9, "a shift doesn't change the width");
            }

            // The shoulder is reported: at +46 mm the reference is 90 and the shifted curve still 100, and at -46 mm it is
            // already 80. The two are the same size; the first met, at -46, is the one kept.
            var shoulder = report[CurveRegion.Shoulder]!;
            Assert.AreEqual(-100.0 * 10 / 90, shoulder.Worst!.Value, 1e-9);
            Assert.AreEqual(-46, shoulder.WorstAtMm!.Value, 1e-9);
            // Of its 12 points only three differ: +11.11 at 46, -10 at -45 (100 against 90) and -11.11 at -46.
            Assert.AreEqual(-10.0 / 12, shoulder.Mean!.Value, 1e-9);
            Assert.AreEqual(RegionVerdict.NotJudged, shoulder.Verdict);
        }

        [TestMethod]
        public void TheFootOfTheEdgeIsPenumbra_SoAShiftInsideItsLimitDoesNotFailTheTail()
        {
            // Shifted 1 mm, the reference's 10 at 54 mm meets the other curve's 20: 10% of the maximum. Judged as tail it
            // failed the 3%, on a shift the penumbra's 2 mm allows (crcrewso, 2026-12-30).
            var report = RegionJudge.Profile(Curve(Trapezoid), Curve(x => Trapezoid(x - 1)), Preset);
            Assert.AreEqual(0, report[CurveRegion.LowDoseTail]!.Worst!.Value, 1e-12);
            Assert.AreEqual(RegionVerdict.Pass, report.Verdict);
        }

        [TestMethod]
        public void TheHighDoseRegionStaysFiveMillimetresInsideTheEdge()
        {
            // The same slope on a 40 mm field: edges at 20, 80% points at 17. 80% of the half width is 16; the rule stops at 15.
            static double Small(double x) => Math.Max(2, 100 * Math.Clamp((25 - Math.Abs(x)) / 10, 0, 1));
            var map = CurveRegions.OfProfile(Curve(Small), Preset);
            Assert.AreEqual(15, map.Right.Inner, 1e-9);
            Assert.AreEqual(-15, map.Left.Inner, 1e-9);
            Assert.AreEqual(31, map.Count(CurveRegion.HighDose));
            Assert.AreEqual(CurveRegion.Shoulder, map.Regions[150 + 16]);
            Assert.AreEqual(CurveRegion.Penumbra, map.Regions[150 + 17]);
        }

        [TestMethod]
        public void AFieldTooSmallForAHighDoseRegionSaysSo()
        {
            // Edges at 4 mm: 5 mm inside them is past the centre. The penumbra and the tail are still judged.
            static double Tiny(double x) => 100 * Math.Clamp((6 - Math.Abs(x)) / 4, 0, 1);
            var line = Curve(Tiny, 0.5);
            var report = RegionJudge.Profile(line, line, Preset);
            Assert.AreEqual(0, report[CurveRegion.HighDose]!.Points);
            Assert.AreEqual(RegionVerdict.NotJudged, report[CurveRegion.HighDose]!.Verdict);
            Assert.AreEqual(1, report.Notes.Count(n => n.Contains("too small")));
            Assert.AreEqual("  no high-dose region: field too small", RegionColumns.BoxLines(report)[1]);
            // FX55: the point at the centre, where the two shoulders meet, was counted as penumbra (crane, 2026-12-30).
            var map = CurveRegions.OfProfile(line, Preset);
            Assert.AreEqual(CurveRegion.Shoulder, map.Regions[Array.IndexOf(line.Positions.ToArray(), 0.0)]);
            Assert.AreEqual(map.Count(CurveRegion.Shoulder), report[CurveRegion.Shoulder]!.Points);
            Assert.IsTrue(report[CurveRegion.Penumbra]!.Points > 0);
            Assert.AreEqual(RegionVerdict.Pass, report.Verdict);
        }

        [TestMethod]
        public void APenumbraShiftIsJudgedAgainstThePresetsDistance()
        {
            // 2.5 mm: over MPPG 5.b's 2 mm, inside MPPG 5.a's 3 mm. Sampled every 0.5 mm so the shift lands on samples.
            var reference = Curve(Trapezoid, 0.5);
            var shifted = Curve(x => Trapezoid(x - 2.5), 0.5);
            var b = RegionJudge.Profile(reference, shifted, RegionPreset.Mppg5b)[CurveRegion.Penumbra]!;
            Assert.AreEqual(2.5, b.Worst!.Value, 1e-9);
            Assert.AreEqual(RegionVerdict.Fail, b.Verdict);
            Assert.AreEqual(33, b.OverRecommended, "every point on the slopes is 2.5 mm out: 47 to 55 on the right, -47 to -54.5 on the left");
            var a = RegionJudge.Profile(reference, shifted, RegionPreset.Mppg5a)[CurveRegion.Penumbra]!;
            Assert.AreEqual(2.5, a.Worst!.Value, 1e-9);
            Assert.AreEqual(RegionVerdict.Pass, a.Verdict);
            // Toward lower positions the sign follows.
            var back = RegionJudge.Profile(reference, Curve(x => Trapezoid(x + 2.5), 0.5), RegionPreset.Mppg5a)[CurveRegion.Penumbra]!;
            Assert.AreEqual(-2.5, back.Worst!.Value, 1e-9);
        }

        [TestMethod]
        public void AScaledCurveIsAPercentageInTheFlatPartAndNoEdgeShift()
        {
            // Everything 1.5% high: +1.5% of local dose at every point, and each curve's own 50% edge where it was.
            var report = RegionJudge.Profile(Curve(Trapezoid), Curve(x => 1.015 * Trapezoid(x)), Preset);
            var high = report[CurveRegion.HighDose]!;
            Assert.AreEqual(1.5, high.Worst!.Value, 1e-9);
            Assert.AreEqual(1.5, high.Mean!.Value, 1e-9);
            Assert.AreEqual(RegionVerdict.Pass, high.Verdict);
            foreach (var edge in report.Edges) Assert.AreEqual(0, edge.ShiftMm!.Value, 1e-9);
            // In the penumbra a 1.5% scale is a small distance: at the 80% point, 1.5% of 80 over 10.15 per mm.
            var penumbra = report[CurveRegion.Penumbra]!;
            Assert.AreEqual(80 * 0.015 / 10.15, Math.Abs(penumbra.Worst!.Value), 1e-9);
            Assert.AreEqual(RegionVerdict.Pass, penumbra.Verdict);
            Assert.AreEqual(RegionVerdict.Pass, report.Verdict);
        }

        [TestMethod]
        public void TheFlatPartIsJudgedAtTwoPercentAndCountsThoseOverFive()
        {
            var reference = Curve(Trapezoid);
            RegionResult High(double scale) => RegionJudge.Profile(reference, Curve(x => scale * Trapezoid(x)), Preset)[CurveRegion.HighDose]!;

            var onTheLimit = High(1.02);
            Assert.AreEqual(2.0, onTheLimit.Worst!.Value, 1e-9);
            Assert.AreEqual(RegionVerdict.Pass, onTheLimit.Verdict, "exactly on the limit passes");

            var over = High(1.03);
            Assert.AreEqual(RegionVerdict.Fail, over.Verdict);
            Assert.AreEqual(81, over.OverRecommended);
            Assert.AreEqual(0, over.OverHard, "3% is over the 2% and inside the 5%");

            var wellOver = High(0.94);
            Assert.AreEqual(-6.0, wellOver.Worst!.Value, 1e-9, "the sign is kept: the evaluated curve is low");
            Assert.AreEqual(81, wellOver.OverHard);

            // A site that works to 1% fails what the report would pass.
            var site = Preset with { HighDoseLocalPercent = Preset.HighDoseLocalPercent.WithSite(1) };
            var strict = RegionJudge.Profile(reference, Curve(x => 1.015 * Trapezoid(x)), site)[CurveRegion.HighDose]!;
            Assert.AreEqual(RegionVerdict.Fail, strict.Verdict);
            Assert.AreEqual(1, strict.Limit!.Judged);
        }

        [TestMethod]
        public void TheTailIsAPercentageOfTheFieldsMaximum()
        {
            // The evaluated curve 1.5 higher from 56 mm out: 1.5% of the maximum of 100, where the local dose is only 2.
            var reference = Curve(Trapezoid);
            RegionReport Raised(double by) => RegionJudge.Profile(reference, Curve(x => Trapezoid(x) + (Math.Abs(x) > 55 ? by : 0)), Preset);

            var tail = Raised(1.5)[CurveRegion.LowDoseTail]!;
            Assert.AreEqual(1.5, tail.Worst!.Value, 1e-9);
            Assert.AreEqual(RegionVerdict.Pass, tail.Verdict);
            Assert.AreEqual(1.5, tail.Mean!.Value, 1e-9);

            Assert.AreEqual(RegionVerdict.Fail, Raised(3.5)[CurveRegion.LowDoseTail]!.Verdict, "over 3% of the maximum");
            // Past 5 cm from the edge the same difference is reported and not judged.
            var beyond = Raised(3.5)[CurveRegion.BeyondTail]!;
            Assert.AreEqual(3.5, beyond.Worst!.Value, 1e-9);
            Assert.AreEqual(RegionVerdict.NotJudged, beyond.Verdict);
        }

        [TestMethod]
        public void PointsTheEvaluatedCurveDoesNotCoverAreCountedNotJudged()
        {
            // The evaluated curve stops at +-60 mm: the reference's 180 points beyond have nothing to be compared with.
            var report = RegionJudge.Profile(Curve(Trapezoid), Curve(Trapezoid, from: -60, to: 60), Preset);
            Assert.AreEqual(180, report.NotCompared);
            Assert.AreEqual(2 * 2, report[CurveRegion.LowDoseTail]!.Points, "59 and 60 mm on each side");
            Assert.AreEqual(0, report[CurveRegion.BeyondTail]!.Points);
            Assert.AreEqual(RegionVerdict.Pass, report.Verdict);
        }

        [TestMethod]
        public void APenumbraDoseTheOtherCurveNeverReachesIsNotCounted()
        {
            // The evaluated curve peaks at 70: the reference's 80% point has no match on it.
            var report = RegionJudge.Profile(Curve(Trapezoid), Curve(x => 0.7 * Trapezoid(x)), Preset);
            var penumbra = report[CurveRegion.Penumbra]!;
            Assert.AreEqual(22, penumbra.Points, "the two 80-dose points are left out");
            Assert.AreEqual(1, report.Notes.Count(n => n.Contains("never takes")));
            Assert.AreEqual(RegionVerdict.Fail, report[CurveRegion.HighDose]!.Verdict, "30% low is caught where it belongs");
        }

        // ---- a compared pair, as a comparison holds it ----

        private static Profile Scan(CurveType type, Func<double, double> f, double from, double to, Modality modality = Modality.Photon) =>
            new(new BeamKey(modality, 6), new ScanKey(type, type == CurveType.Pdd ? null : Distance.FromMillimetres(100)),
                Enumerable.Range(0, (int)Math.Round(to - from) + 1).Select(i => new ProfilePoint(Distance.FromMillimetres(from + i), f(from + i), null)));

        [TestMethod]
        public void AComparedPairIsJudgedFromWhicheverSideIsTheReference()
        {
            var measured = Scan(CurveType.Crossplane, Trapezoid, -150, 150);
            var calculated = Scan(CurveType.Crossplane, x => Trapezoid(x - 1), -150, 150);

            var fromMeasured = RegionJudge.Of(measured, calculated, ProfileReference.Measured, Preset, out string? why)!;
            Assert.IsNull(why);
            Assert.AreEqual(1.0, fromMeasured[CurveRegion.Penumbra]!.Worst!.Value, 1e-9, "the calculation's edge is 1 mm on");
            // With the calculation as the reference, the measurement's edge is 1 mm back.
            var fromCalculated = RegionJudge.Of(measured, calculated, ProfileReference.Calculated, Preset, out _)!;
            Assert.AreEqual(-1.0, fromCalculated[CurveRegion.Penumbra]!.Worst!.Value, 1e-9);

            // A depth dose goes to the depth-dose rules.
            var pdd = Scan(CurveType.Pdd, DepthDose, 0, 300);
            var report = RegionJudge.Of(pdd, pdd, ProfileReference.Measured, Preset, out _)!;
            Assert.IsNotNull(report[CurveRegion.Buildup]);
            Assert.IsNull(report[CurveRegion.Penumbra]);
        }

        [TestMethod]
        public void ElectronsAndCurvesWithNoFieldAreLeftOnThePassRateAndSayWhy()
        {
            var electrons = Scan(CurveType.Crossplane, Trapezoid, -150, 150, Modality.Electron);
            Assert.IsNull(RegionJudge.Of(electrons, electrons, ProfileReference.Measured, Preset, out string? why));
            StringAssert.Contains(why, "electron");

            var unknown = Scan(CurveType.Unknown, Trapezoid, -150, 150);
            Assert.IsNull(RegionJudge.Of(unknown, unknown, ProfileReference.Measured, Preset, out why));
            StringAssert.Contains(why, "unknown");

            // Two points can't be a curve: passed by with the reason, not thrown.
            var stub = Scan(CurveType.Crossplane, Trapezoid, 0, 1);
            Assert.IsNull(RegionJudge.Of(stub, stub, ProfileReference.Measured, Preset, out why));
            Assert.IsNotNull(why);
        }

        // ---- through a comparison, and into the export ----

        [TestMethod]
        public void AComparisonCarriesItsRegionsAndLeavesItsPassRateAlone()
        {
            // Two scans of the trapezoid, the second 1 mm on: compared as the Scans vs scans tab compares them.
            var a = Scan(CurveType.Crossplane, Trapezoid, -150, 150);
            var b = Scan(CurveType.Crossplane, x => Trapezoid(x - 1), -150, 150);
            var options = new ProfileComparisonOptions(1, 1);
            var result = ProfileComparison.Compare(a, b, options);
            int analyzed = result.Analyzed, passed = result.Passed;

            var report = result.Regions(null, out string? why)!;
            Assert.IsNull(why);
            Assert.AreEqual("MPPG 5.b", report.Preset.Name, "the default preset");
            // The comparison normalizes both curves to the axis, 100 to 1: the regions and the distance are unchanged.
            Assert.AreEqual(1.0, report[CurveRegion.Penumbra]!.Worst!.Value, 1e-9);
            Assert.AreEqual(0, report[CurveRegion.HighDose]!.Worst!.Value, 1e-12);
            Assert.AreEqual(1.0, report.Edges[0].ShiftMm!.Value, 1e-9);
            Assert.AreEqual((analyzed, passed), (result.Analyzed, result.Passed), "asking for the regions changes no count");
            Assert.AreEqual(3, result.Regions(RegionPreset.Mppg5a, out _)!.Preset.PenumbraDistanceMm.Recommended);
        }

        [TestMethod]
        public void TheExportsColumnsSayTheSameInBothFiles()
        {
            Assert.AreEqual(RegionColumns.Snake.Count, RegionColumns.Words.Count);
            Assert.AreEqual("region_preset", RegionColumns.Snake[0]);
            Assert.AreEqual("region_notes", RegionColumns.Snake[^1]);
            Assert.IsTrue(RegionColumns.Snake.All(n => n == n.ToLowerInvariant() && !n.Contains(' ')), "snake case for the Doses vs scans file");

            // 1 mm on, and 10 higher in the tail.
            var report = RegionJudge.Profile(Curve(Trapezoid), Curve(x => Trapezoid(x - 1) + (Math.Abs(x) > 58 ? 10 : 0)), Preset);
            var cells = RegionColumns.Cells(report, null);
            Assert.AreEqual(RegionColumns.Snake.Count, cells.Count);
            string Cell(string name) => cells[RegionColumns.Snake.ToList().IndexOf(name)];
            Assert.AreEqual("MPPG 5.b", Cell("region_preset"));
            Assert.AreEqual("fail", Cell("region_verdict"), "the worst judged region's");
            Assert.AreEqual("0.00", Cell("high_dose_max_percent"));
            Assert.AreEqual("pass", Cell("high_dose_verdict"));
            Assert.AreEqual("1.00", Cell("penumbra_max_mm"));
            Assert.AreEqual("pass", Cell("penumbra_verdict"));
            Assert.AreEqual("1.00", Cell("edge_shift_low_side_mm"));
            Assert.AreEqual("1.00", Cell("edge_shift_high_side_mm"));
            Assert.AreEqual("10.00", Cell("tail_max_percent_of_max"));
            Assert.AreEqual("fail", Cell("tail_verdict"));
            Assert.AreEqual("-11.11", Cell("shoulder_max_percent"));
            Assert.AreEqual("", Cell("buildup_max_mm"), "a profile has no build-up");

            // The same pair in a table cell and in a figure's box.
            Assert.AreEqual("fail: tail +10.00% of max", RegionColumns.Summary(report));
            Assert.AreEqual("pass", RegionColumns.Summary(RegionJudge.Profile(Curve(Trapezoid), Curve(Trapezoid), Preset)));
            Assert.AreEqual("", RegionColumns.Summary(null), "blank where the regions leave the pair alone");
            CollectionAssert.AreEqual(new[]
            {
                "by region (MPPG 5.b): fail",
                "  high dose 0.00% (limit 2)",
                "  shoulder -11.11% (not judged)",
                "  penumbra +1.00 mm (limit 2)",
                "  tail +10.00% of max (limit 3: fail)",
            }, RegionColumns.BoxLines(report).ToArray());
            Assert.AreEqual(0, RegionColumns.BoxLines(null).Count);

            // A pair the regions leave alone: every cell empty but the reason.
            var none = RegionColumns.Cells(null, "electron beam: the report gives no regions for it");
            Assert.AreEqual(RegionColumns.Snake.Count, none.Count);
            Assert.AreEqual(1, none.Count(c => c.Length > 0));
            StringAssert.Contains(none[^1], "electron");
        }

        // ---- the distance itself ----

        [TestMethod]
        public void TheDistanceIsToTheNearestPlaceWithThatDoseOnTheSideAsked()
        {
            var line = Curve(Trapezoid);
            // 60 is taken at +-49. From 47 on the right half: 2 mm on. From -47 on the left half: 2 mm back.
            Assert.AreEqual(2.0, RegionJudge.SignedDistance(line, 47, 60, 0, double.PositiveInfinity)!.Value, 1e-9);
            Assert.AreEqual(-2.0, RegionJudge.SignedDistance(line, -47, 60, double.NegativeInfinity, 0)!.Value, 1e-9);
            // Confined to the left half, the right edge is never offered, however near.
            Assert.AreEqual(-96.0, RegionJudge.SignedDistance(line, 47, 60, double.NegativeInfinity, 0)!.Value, 1e-9);
            // On a flat stretch at the level, the distance is 0 inside it and to its nearest end outside.
            Assert.AreEqual(0.0, RegionJudge.SignedDistance(line, 10, 100, 0, double.PositiveInfinity)!.Value, 1e-12);
            Assert.AreEqual(-3.0, RegionJudge.SignedDistance(line, 48, 100, 0, double.PositiveInfinity)!.Value, 1e-9);
            // A dose the curve never has.
            Assert.IsNull(RegionJudge.SignedDistance(line, 0, 120, double.NegativeInfinity, double.PositiveInfinity));
        }

        // ---- depth doses ----

        /// <summary>A smooth depth dose: rising as 1 - exp(-0.3 d), falling as exp(-0.005 d). Its maximum is near 13.7 mm.</summary>
        private static double DepthDose(double d) => 100 * (1 - Math.Exp(-0.3 * d)) * Math.Exp(-0.005 * d);

        [TestMethod]
        public void ADepthDoseIsBuildUpToItsMaximumAndHighDoseBeyond()
        {
            var map = CurveRegions.OfDepthDose(Curve(DepthDose, from: 0, to: 300));
            // d/dd of (1 - exp(-0.3 d)) exp(-0.005 d) = 0 at d = ln(61) / 0.3 = 13.70; the nearest sample is 14.
            Assert.AreEqual(14, map.DmaxMm, 1e-9);
            Assert.AreEqual(14, map.Regions.Count(r => r == CurveRegion.Buildup), "0 to 13 mm");
            Assert.AreEqual(CurveRegion.HighDose, map.Regions[14], "the maximum itself is high dose");
            Assert.AreEqual(287, map.Regions.Count(r => r == CurveRegion.HighDose));
        }

        [TestMethod]
        public void ADepthShiftIsADistanceInTheBuildUpAndAPercentageBeyond()
        {
            // The evaluated curve 1 mm deeper.
            var report = RegionJudge.DepthDose(Curve(DepthDose, from: 0, to: 300), Curve(d => DepthDose(d - 1), from: 1, to: 300), Preset);

            var buildup = report[CurveRegion.Buildup]!;
            Assert.AreEqual(13, buildup.Points, "1 to 13 mm; the evaluated curve has nothing at 0");
            Assert.AreEqual(1, report.NotCompared);
            // Straight lines between samples 1 mm apart on a curved rise: 1 mm to within a few hundredths.
            Assert.AreEqual(1.0, buildup.Worst!.Value, 0.05);
            Assert.AreEqual(RegionVerdict.NotJudged, buildup.Verdict, "MPPG gives the build-up no tolerance");
            Assert.AreEqual(1, report.Notes.Count(n => n.Contains("no tolerance")));

            // Beyond the maximum the fall is exp(-0.005 d): 1 mm deeper is exp(0.005) - 1 = +0.501% at depth, less near
            // the maximum where the curve is level.
            var high = report[CurveRegion.HighDose]!;
            Assert.AreEqual(100 * (Math.Exp(0.005) - 1), high.Worst!.Value, 1e-3);
            Assert.AreEqual(RegionVerdict.Pass, high.Verdict);
            Assert.AreEqual(RegionVerdict.Pass, report.Verdict);
        }

        [TestMethod]
        public void ADepthDoseFivePercentLowFailsBeyondTheMaximumAndNotInTheBuildUp()
        {
            var report = RegionJudge.DepthDose(Curve(DepthDose, from: 0, to: 300), Curve(d => 0.95 * DepthDose(d), from: 0, to: 300), Preset);
            var high = report[CurveRegion.HighDose]!;
            Assert.AreEqual(-5.0, high.Worst!.Value, 1e-9);
            Assert.AreEqual(RegionVerdict.Fail, high.Verdict);
            Assert.AreEqual(0, high.OverHard, "exactly on the 5% hard limit");
            Assert.AreEqual(RegionVerdict.NotJudged, report[CurveRegion.Buildup]!.Verdict);
            Assert.AreEqual(RegionVerdict.Fail, report.Verdict);
        }

        [TestMethod]
        public void TheLastFiveMillimetresOfACalculatedDepthDoseAreNotJudged()
        {
            // The calculated dose drops off at the phantom's end: 40% low from 298 mm on, in a grid that ends at 300.
            var reference = Curve(DepthDose, from: 0, to: 300);
            var evaluated = Curve(d => d >= 298 ? 0.6 * DepthDose(d) : DepthDose(d), from: 0, to: 300);
            var report = RegionJudge.DepthDose(reference, evaluated, Preset, doseEndMm: 300);
            Assert.AreEqual(0, report[CurveRegion.HighDose]!.Worst!.Value, 1e-12);
            Assert.AreEqual(282, report[CurveRegion.HighDose]!.Points, "14 to 295 mm");
            Assert.AreEqual(5, report.NotCompared);
            Assert.AreEqual(1, report.Notes.Count(n => n.Contains("5 point(s) in the last 5 mm")));
            // Between two scans there is no calculated end, and every point is judged.
            Assert.AreEqual(-40, RegionJudge.DepthDose(reference, evaluated, Preset)[CurveRegion.HighDose]!.Worst!.Value, 1e-9);
        }
    }
}
