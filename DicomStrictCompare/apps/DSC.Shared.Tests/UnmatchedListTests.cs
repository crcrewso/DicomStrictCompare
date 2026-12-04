using DSC.Library.Matching;

namespace DSC.Shared.Tests;

/// <summary>The Unmatched tab lists the source's missing doses by default (crcrewso, 2026-12-02).</summary>
[TestClass]
public class UnmatchedListTests
{
    [TestMethod]
    public void OnlyTheSourcesMissingDosesUnlessTicked()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !(Directory.Exists(Path.Combine(dir.FullName, "resources"))
                                    && Directory.EnumerateFiles(Path.Combine(dir.FullName, "resources"), "RP.*.dcm").Any())) dir = dir.Parent;
        if (dir is null) Assert.Inconclusive("resources/ not found");
        var contents = DSC.Library.Results.DICOM.RTFolderReader.Read(Path.Combine(dir!.FullName, "resources"));
        var doses = contents.Doses.ToArray();
        // Every dose on the source side, one on the target side: the rest of the source is unmatched, and the target has
        // nothing of its own. Then the reverse, so the target has the unmatched ones.
        var match = DoseMatcher.Match(doses, doses.Take(1).ToArray(), DoseMatchStrategy.PlanLabelAndBeamName);
        var reverse = DoseMatcher.Match(doses.Take(1).ToArray(), doses, DoseMatchStrategy.PlanLabelAndBeamName);
        Assert.IsTrue(match.UnmatchedReference.Count > 0 && reverse.UnmatchedEvaluated.Count > 0);

        var lines = UnmatchedList.Lines(match, false, "AAA15", "AAA18");
        Assert.IsTrue(lines.Where(l => !match.AmbiguousKeys.Contains(l)).All(l => l.StartsWith("AAA15: ", StringComparison.Ordinal)), lines[0]);
        Assert.AreEqual(0, UnmatchedList.Lines(reverse, false, "AAA15", "AAA18").Count(l => l.StartsWith("AAA18: ", StringComparison.Ordinal)),
            "the target's own are left out by default");
        Assert.AreEqual(reverse.UnmatchedEvaluated.Count,
            UnmatchedList.Lines(reverse, true, "AAA15", "AAA18").Count(l => l.StartsWith("AAA18: ", StringComparison.Ordinal)));
        StringAssert.StartsWith(UnmatchedList.HiddenNote(reverse, false, "AAA18"), $"{reverse.UnmatchedEvaluated.Count} AAA18 dose(s) with no reference");
        Assert.IsNull(UnmatchedList.HiddenNote(reverse, true, "AAA18"));
        Assert.AreEqual(0, UnmatchedList.Lines(null, true, null, null).Count);
    }
}
