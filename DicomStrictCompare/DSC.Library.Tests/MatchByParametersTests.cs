using System;
using System.IO;
using System.Linq;
using DSC.Library.Matching;
using DSC.Library.Results.DICOM;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace DSC.Library.Tests
{
    /// <summary>
    /// The beam-parameters match, a prototype (crcrewso, 2026-12-03). Tried on the QAE18 sets it paired exactly as plan
    /// label did, 1,362 of 1,362 across PRD E15V15 and TST E18V15, once the plan's frame of reference was in the key.
    /// </summary>
    [TestClass]
    public class MatchByParametersTests
    {
        [TestMethod]
        public void EveryPairByPlanLabelIsAlsoAPairByBeamParameters()
        {
            var doses = RTFolderReader.Read(TestData.ResourcesDirectory ?? throw new AssertInconclusiveException("resources not found"), recursive: true, headersOnly: true).Doses;
            DoseMatchResult M(DoseMatchStrategy s) => DoseMatcher.Match(doses, doses, new PairingRules(s) { Algorithms = AlgorithmTokens.Default });
            static (string, string) Files(MatchedDosePair p) => (Path.GetFileName(p.Source.Dose.SourcePath), Path.GetFileName(p.Target.Dose.SourcePath));
            var byLabel = M(DoseMatchStrategy.PlanLabelAndBeamName).Pairs.Select(Files).ToHashSet();
            var byParameters = M(DoseMatchStrategy.BeamParameters);
            Assert.IsTrue(byLabel.IsSubsetOf(byParameters.Pairs.Select(Files)), byParameters.ToString());
            Assert.AreEqual(0, byParameters.UnmatchedReference.Count);
        }

        [TestMethod]
        public void TheSameBeamOnOtherGridsIsOneBeam()
        {
            // P1 2 mm, P1 5 mm and P1Ref hold the same fields calculated on 2, 5 and 1 mm grids: the grid is the
            // calculation's, not the beam's, so they share a key, and every pairing is compared (the worst kept).
            var doses = RTFolderReader.Read(TestData.ResourcesDirectory ?? throw new AssertInconclusiveException("resources not found"), recursive: true, headersOnly: true).Doses;
            var open6 = doses.Where(d => Path.GetFileName(d.Dose.SourcePath).Contains(".X-100A-10.0-", StringComparison.Ordinal)).ToArray();
            Assert.IsTrue(open6.Length >= 3, string.Join(", ", open6.Select(d => d.Dose.SourcePath)));
            var prints = open6.Select(BeamFingerprint.Of).Distinct().ToArray();
            Assert.AreEqual(1, prints.Length, string.Join(Environment.NewLine, prints));
            StringAssert.Contains(prints[0], "MU ");
            StringAssert.Contains(prints[0], "FoR ");
        }
    }
}
