using System;
using System.IO;
using System.Linq;
using System.Text;
using DSC.Library.Checks;
using DSC.Library.Results.DICOM;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace DSC.Library.Tests
{
    /// <summary>Header checks on committed pairs whose differences are known, and one heterogeneity setting changed in memory.</summary>
    [TestClass]
    public class HeaderChecksTests
    {
        private static RTDoseWithPlan File(string fragment) =>
            RTFolderReader.Read(TestData.ResourcesDirectory!).Doses
                .Single(d => Path.GetFileName(d.Dose.SourcePath).Contains(fragment, StringComparison.Ordinal));

        /// <summary>The same dose with (3004,0014) set to <paramref name="value"/>, its plan and beam kept.</summary>
        private static RTDoseWithPlan WithCorrection(RTDoseWithPlan dose, string value)
        {
            if (value.Length % 2 == 1) value += " ";
            var dataset = dose.Dose.Dataset.WithElement(DicomTags.TissueHeterogeneityCorrection, Encoding.ASCII.GetBytes(value));
            var copy = RTDoseResult.From(DicomFileReader.Read(DicomFileWriter.ToBytes(dataset), "in memory"));
            return new RTDoseWithPlan(copy, dose.Plan, dose.Beam, dose.MonitorUnits);
        }

        [TestMethod]
        public void ADoseAgreesWithItself()
        {
            var dose = File("P1Ref.X-100A");
            var r = HeaderChecks.For(dose, dose);
            Assert.AreEqual(0, r.Findings.Count, r.Summary);
            Assert.IsFalse(r.Flagged);
            Assert.AreEqual("agree", r.Summary);
        }

        [TestMethod]
        public void DifferentMonitorUnitsAreFlagged()
        {
            var r = HeaderChecks.For(File("P5 Varied MU.X-095A"), File("P5 Varied MU.X-101A"));
            Assert.IsTrue(r.Flagged, r.Summary);
            CollectionAssert.Contains(r.FlaggedChecks.ToList(), "MU");
            StringAssert.Contains(r.Summary, "MU 95 vs 101");
        }

        [TestMethod]
        public void TwoAndFiveMillimetreGridsAreFlaggedAsGrid()
        {
            var r = HeaderChecks.For(File("P1 2 mm.X-100A"), File("P1 5 mm.X-100A"));
            Assert.IsTrue(r.Grid.Significant);
            CollectionAssert.Contains(r.FlaggedChecks.ToList(), "grid");
            StringAssert.StartsWith(r.Summary, "grid ");
        }

        [TestMethod]
        public void ADroppedRoiOverrideIsNotedNotFlagged()
        {
            // A note since 2026-11-30: the tag records an HU override but not a material one (crcrewso's E15/E18 finding).
            var dose = File("P1Ref.X-100A");
            var withOverride = WithCorrection(dose, "IMAGE\\ROI_OVERRIDE");
            var imageOnly = WithCorrection(dose, "IMAGE");
            var r = HeaderChecks.For(withOverride, imageOnly);
            Assert.IsFalse(r.Flagged, r.Summary);
            Assert.AreEqual(CheckLevel.Note, r.Findings.Single().Level);
            Assert.AreEqual("heterogeneity correction IMAGE\\ROI_OVERRIDE vs IMAGE", r.Findings.Single().Text);
            Assert.AreEqual(0, HeaderChecks.For(withOverride, WithCorrection(dose, "ROI_OVERRIDE\\IMAGE")).Findings.Count,
                "the order of the values does not matter");
        }

        [TestMethod]
        public void AsNotesKeepsEveryFindingButFlagsNone()
        {
            var r = new HeaderCheckResult(new[]
            {
                new HeaderFinding("grid", CheckLevel.Flag, "grid a"),
                new HeaderFinding("plan", CheckLevel.Note, "plan b"),
            }, GridMismatch.Of(File("P1Ref.X-100A").Dose, File("P1Ref.X-100A").Dose));
            Assert.IsTrue(r.Flagged);
            var notes = r.AsNotes();
            Assert.IsFalse(notes.Flagged);
            Assert.AreEqual(r.Summary, notes.Summary, "the findings are still described");
            Assert.AreEqual(0, notes.FlaggedChecks.Count());
        }

        [TestMethod]
        public void FlagsComeBeforeNotes()
        {
            var r = new HeaderCheckResult(new[]
            {
                new HeaderFinding("grid", CheckLevel.Flag, "a"),
                new HeaderFinding("machine", CheckLevel.Note, "b"),
            }, GridMismatch.Same);
            Assert.IsTrue(r.Flagged);
            Assert.AreEqual("a; b", r.Summary);
            Assert.IsTrue(HeaderChecks.NotedPlanSettings.Contains("machine"), "a machine name is described, not flagged");
        }
    }
}
