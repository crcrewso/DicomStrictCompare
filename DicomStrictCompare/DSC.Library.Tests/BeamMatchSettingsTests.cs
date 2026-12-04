using System;
using System.IO;
using System.Linq;
using DSC.Library.Comparing;
using DSC.Library.Matching;
using DSC.Library.Results.DICOM;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace DSC.Library.Tests
{
    /// <summary>
    /// Beam-parameter matching chosen in the pop-up (DM2, crcrewso 2026-12-04): parameters in a fixed order, each with
    /// Use, Must match and a tolerance; relax from the bottom; many to one or many to many; MU to 1 MU.
    /// </summary>
    [TestClass]
    public class BeamMatchSettingsTests
    {
        private static RTDoseWithPlan[] Doses() =>
            RTFolderReader.Read(TestData.ResourcesDirectory ?? throw new AssertInconclusiveException("resources not found"), headersOnly: true)
                .Doses.ToArray();

        private static RTDoseWithPlan[] Named(RTDoseWithPlan[] doses, string part) =>
            doses.Where(d => Path.GetFileName(d.Dose.SourcePath).Contains(part, StringComparison.Ordinal)).ToArray();

        private static DoseMatchResult Match(RTDoseWithPlan[] reference, RTDoseWithPlan[] evaluated, BeamMatchSettings settings) =>
            DoseMatcher.Match(reference, evaluated, new PairingRules(DoseMatchStrategy.BeamParameters) { BeamMatch = settings });

        [TestMethod]
        public void TheTextFormReadsBack()
        {
            var s = BeamMatchSettings.Parse("many; -machine, mu!=2, plan~, grid=0.5")!;
            Assert.AreEqual(BeamPairing.ManyToMany, s.Pairing);
            Assert.IsFalse(s[BeamParameter.Machine].Use);
            Assert.IsTrue(s[BeamParameter.MonitorUnits].MustMatch);
            Assert.AreEqual(2.0, s[BeamParameter.MonitorUnits].Tolerance);
            Assert.IsTrue(s[BeamParameter.PlanLabel].Use && s[BeamParameter.PlanLabel].Loose);
            Assert.AreEqual(0.5, s[BeamParameter.Grid].Tolerance);
            Assert.AreEqual(s.Format(), BeamMatchSettings.Parse(s.Format())!.Format());
            Assert.IsNull(BeamMatchSettings.Parse("one; nonsense"));
            Assert.IsNull(BeamMatchSettings.Parse("mu=-1"));
        }

        [TestMethod]
        public void TheDefaultsAreTheAgreedOnes()
        {
            var d = BeamMatchSettings.Default;
            Assert.AreEqual(BeamPairing.ManyToOne, d.Pairing);
            Assert.AreEqual(1.0, d[BeamParameter.MonitorUnits].Tolerance, "MU to 1 MU");
            Assert.AreEqual(1.0, d[BeamParameter.Mlc].Tolerance, "leaves to 1 mm");
            Assert.IsFalse(d[BeamParameter.PlanLabel].Use);
            // Relaxed from the bottom: the machine's name first, then MU, then the isocentre.
            var levels = d.Levels();
            Assert.AreEqual(4, levels.Count);
            CollectionAssert.DoesNotContain(levels[1].ToArray(), BeamParameter.Machine);
            CollectionAssert.Contains(levels[1].ToArray(), BeamParameter.MonitorUnits);
            CollectionAssert.DoesNotContain(levels[2].ToArray(), BeamParameter.MonitorUnits);
            CollectionAssert.DoesNotContain(levels[3].ToArray(), BeamParameter.Isocentre);
        }

        [TestMethod]
        public void MuMatchesToOneMu()
        {
            // P5 holds P1's fields at 95, 99 and 101 MU; P1Ref's are 100 MU. With MU required, 99 and 101 pair, 95 doesn't.
            var doses = Doses();
            var reference = Named(doses, "P1Ref.");
            var evaluated = Named(doses, "P5 Varied MU.");
            var must = BeamMatchSettings.Parse("mu!")!;
            var m = Match(reference, evaluated, must);
            var paired = m.Pairs.Select(p => Path.GetFileName(p.Target.Dose.SourcePath)).ToArray();
            Assert.IsTrue(paired.Length > 0 && paired.All(f => f.Contains("099A") || f.Contains("101A")), string.Join(", ", paired));
            Assert.IsTrue(m.UnmatchedEvaluated.All(u => Path.GetFileName(u.Dose.Dose.SourcePath).Contains("095A")), m.ToString());
            Assert.IsTrue(m.UnmatchedEvaluated.Count > 0);
        }

        [TestMethod]
        public void ScaleByMuIsOffByDefaultAndReadsBack()
        {
            Assert.IsFalse(BeamMatchSettings.Default.ScaleByMu);
            var s = BeamMatchSettings.Parse("many; scale-mu; mu=1")!;
            Assert.IsTrue(s.ScaleByMu);
            StringAssert.StartsWith(s.Format(), "many; scale-mu; ");
            Assert.AreEqual(s.Format(), BeamMatchSettings.Parse(s.Format())!.Format());
            Assert.IsFalse(BeamMatchSettings.Parse(BeamMatchSettings.Default.Format())!.ScaleByMu);
        }

        [TestMethod]
        public void ScaledPairsSayByHowMuch()
        {
            // DM3: P5's 95, 99 and 101 MU fields against P1Ref's 100 MU, scaled by 100/95, 100/99 and 100/101.
            var doses = Doses();
            var plain = Match(Named(doses, "P1Ref."), Named(doses, "P5 Varied MU."), BeamMatchSettings.Default);
            Assert.IsTrue(plain.Pairs.All(p => p.DoseScale == 1), "off by default: nothing scaled");
            var m = Match(Named(doses, "P1Ref."), Named(doses, "P5 Varied MU."), BeamMatchSettings.Parse("scale-mu")!);
            Assert.IsTrue(m.Pairs.Count > 0);
            foreach (var p in m.Pairs)
            {
                double want = p.Source.MonitorUnits!.Value / p.Target.MonitorUnits!.Value;
                Assert.AreEqual(want, p.DoseScale, 1e-12, p.ToString());
                StringAssert.Contains(p.Key.MatchNote, $"scaled × {want.ToString("0.0000", System.Globalization.CultureInfo.InvariantCulture)} (MU 100/", p.ToString());
            }
            Assert.IsTrue(m.Pairs.Any(p => p.Target.Dose.SourcePath.Contains("099A", StringComparison.Ordinal)));
        }

        [TestMethod]
        public void AScaled99MuFieldAgreesWithThe100MuReference()
        {
            // The point of DM3: 99 MU is 1% low everywhere; scaled by 100/99 it agrees with 100 MU to the strict test's 0.1%.
            var doses = Doses();
            var reference = Named(doses, "P1Ref.");
            var evaluated = Named(doses, "P5 Varied MU.").Where(d => d.Dose.SourcePath.Contains("099A", StringComparison.Ordinal)).ToArray();
            var criteria = new[] { new Criterion(new Dta(true, 0.10, 0.001, 0, relative: true), true) };
            double Failed(string settings)
            {
                var pair = Match(reference, evaluated, BeamMatchSettings.Parse(settings)!).Pairs.First();
                var batch = new BatchComparer(DoseGridReader.Read) { SkipIdenticalPairs = false };
                var o = batch.CompareMany(new[] { pair }, criteria).Outcomes.Single();
                Assert.AreEqual(pair.DoseScale, o.DoseScale);
                return o.PercentFailed!.Value;
            }
            double unscaled = Failed("one"), scaled = Failed("one; scale-mu");
            Assert.IsTrue(unscaled > 50, $"unscaled, 1% low fails 0.1%: {unscaled:0.0}% failed");
            Assert.IsTrue(scaled < 1, $"scaled, it passes: {scaled:0.00}% failed");
        }

        [TestMethod]
        public void ARelaxedPairSaysWhatItLeftOut()
        {
            // By default MU may be dropped: the 95 MU fields pair too, and their rows say so.
            var doses = Doses();
            var m = Match(Named(doses, "P1Ref."), Named(doses, "P5 Varied MU."), BeamMatchSettings.Default);
            Assert.AreEqual(0, m.UnmatchedEvaluated.Count, m.ToString());
            var at95 = m.Pairs.Where(p => p.Target.Dose.SourcePath.Contains("095A", StringComparison.Ordinal)).ToArray();
            Assert.IsTrue(at95.Length > 0);
            Assert.IsTrue(at95.All(p => p.Key.MatchNote is { } n && n.Contains("without MU", StringComparison.Ordinal)), string.Join(", ", at95.Select(p => p.Key)));
            Assert.IsTrue(m.Pairs.Where(p => !p.Target.Dose.SourcePath.Contains("095A", StringComparison.Ordinal)).All(p => p.Key.MatchNote is null));
        }

        [TestMethod]
        public void ManyToOneKeepsOneReferenceManyToManyKeepsEvery()
        {
            // The same field on 1, 2 and 5 mm grids: one evaluated dose matches all three references.
            var doses = Doses();
            var reference = doses.Where(d => Path.GetFileName(d.Dose.SourcePath).Contains(".X-100A-10.0-", StringComparison.Ordinal)).ToArray();
            Assert.IsTrue(reference.Length >= 3);
            var evaluated = Named(doses, "P1 5 mm.X-100A");
            var one = Match(reference, evaluated, BeamMatchSettings.Default);
            Assert.AreEqual(1, one.Pairs.Count, one.ToString());
            StringAssert.Contains(one.Pairs[0].Source.Dose.SourcePath, "P1 5 mm", "its own grid's twin is preferred");
            var many = Match(reference, evaluated, BeamMatchSettings.Default with { Pairing = BeamPairing.ManyToMany });
            Assert.AreEqual(reference.Length, many.Pairs.Count, many.ToString());
            Assert.AreEqual(many.Pairs.Count, many.Pairs.Select(p => p.Key).Distinct().Count(), "every pairing is its own row");
        }

        [TestMethod]
        public void GridIsAParameterWhenUsed()
        {
            var doses = Doses();
            var reference = doses.Where(d => Path.GetFileName(d.Dose.SourcePath).Contains(".X-100A-10.0-", StringComparison.Ordinal)).ToArray();
            var evaluated = Named(doses, "P1 5 mm.X-100A");
            var m = Match(reference, evaluated, BeamMatchSettings.Parse("many; grid!")!);
            Assert.AreEqual(1, m.Pairs.Count, m.ToString());
            StringAssert.Contains(m.Pairs[0].Source.Dose.SourcePath, "P1 5 mm");
        }

        [TestMethod]
        public void TheIsocentreDepthIsTheSameOnEveryGrid()
        {
            // The same field on 1, 2 and 5 mm grids: one depth, to within half the coarser voxel. (On PRD E15V15, whose
            // plans state the SSD, all 1,629 depths were within 1.1 mm of SAD less SSD; these plans state none.)
            var same = Doses().Where(d => Path.GetFileName(d.Dose.SourcePath).Contains(".X-100A-10.0-", StringComparison.Ordinal)).ToArray();
            Assert.IsTrue(same.Length >= 3);
            var depths = same.Select(d => (d, depth: CentralAxis.IsocentreDepthMm(d, d.Beam!, d.Plan!.SetupFor(d.Beam!)))).ToArray();
            Assert.IsTrue(depths.All(x => x.depth is not null), string.Join(", ", depths.Select(x => Path.GetFileName(x.d.Dose.SourcePath))));
            double coarsest = same.Max(d => d.Dose.PixelSpacing.Max());
            double spread = depths.Max(x => x.depth!.Value) - depths.Min(x => x.depth!.Value);
            Assert.IsTrue(spread <= coarsest / 2 + 0.6, $"depths {string.Join(", ", depths.Select(x => x.depth))}");
        }

        [TestMethod]
        public void DepthStandsInForTheIsocentreAcrossImageSets()
        {
            // With neither the image set nor the isocentre's coordinates, the depth still pairs P5's 99 and 101 MU fields.
            var doses = Doses();
            var m = Match(Named(doses, "P1Ref."), Named(doses, "P5 Varied MU."), BeamMatchSettings.Parse("one; -image, -isocentre, depth!, mu!")!);
            Assert.IsTrue(m.Pairs.Count > 0, m.ToString());
            Assert.IsTrue(m.Pairs.All(p => p.Target.Dose.SourcePath.Contains("099A", StringComparison.Ordinal) || p.Target.Dose.SourcePath.Contains("101A", StringComparison.Ordinal)));
        }

        [TestMethod]
        public void AMachineIsMatchedByItsOtherNames()
        {
            var names = NameAliases.Parse("TrueBeamB = TrueBeamC; TrueBeamD = TrueBeamA, ClinacA");
            Assert.AreEqual("TrueBeamB", names.Of("truebeamc"), "whole names, ignoring case");
            Assert.AreEqual("TrueBeamD", names.Of("ClinacA"));
            Assert.AreEqual("TrueBeamD", names.Of("TrueBeamD"));
            Assert.AreEqual("TrueBeamE", names.Of("TrueBeamE"), "a name not listed is its own");
            Assert.AreEqual("TrueBeamB = TrueBeamC; TrueBeamD = TrueBeamA, ClinacA", names.ToString());
            Assert.AreEqual("X", NameAliases.Parse("").Of("X"));
            Assert.AreEqual("15X", NameAliases.Parse("15X = 16X").Of("16x"), "an energy's other name");
            Assert.ThrowsExactly<FormatException>(() => NameAliases.Parse("TrueBeamB"));
            Assert.ThrowsExactly<FormatException>(() => NameAliases.Parse("A = C; B = C"), "one name, two machines");
        }

        [TestMethod]
        public void TrailingNumbersComeOffEvaluatedNames()
        {
            Assert.AreEqual("Plan", BeamParameterMatcher.WithoutTrailingNumber("Plan-01"));
            Assert.AreEqual("Plan", BeamParameterMatcher.WithoutTrailingNumber("Plan02"));
            Assert.AreEqual("Plan", BeamParameterMatcher.WithoutTrailingNumber("Plan3"));
            Assert.AreEqual("Plan", BeamParameterMatcher.WithoutTrailingNumber("Plan_4"));
            Assert.AreEqual("Plan", BeamParameterMatcher.WithoutTrailingNumber("Plan"));
        }
    }
}
