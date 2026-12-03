using DSC.Shared.Graphs;

namespace DSC.Shared.Tests;

/// <summary>Field sizes and other text sort as if their numbers had leading zeros (crcrewso, 2026-12-02).</summary>
[TestClass]
public class NaturalKeyTests
{
    [TestMethod]
    public void NumbersWithinTextSortAsNumbers()
    {
        var fields = new[] { "10 × 10 cm", "3 × 3 cm", "20 × 5 cm", "5 × 20 cm", "40 × 40 cm", "10 × 10 cm, wedge 60 IN", "10 × 10 cm, wedge 15 OUT" };
        CollectionAssert.AreEqual(
            new[] { "3 × 3 cm", "5 × 20 cm", "10 × 10 cm", "10 × 10 cm, wedge 15 OUT", "10 × 10 cm, wedge 60 IN", "20 × 5 cm", "40 × 40 cm" },
            fields.OrderBy(ScanRows.NaturalKey, StringComparer.OrdinalIgnoreCase).ToArray());
        CollectionAssert.AreEqual(new[] { "2X2.mcc", "10x10.mcc" },
            new[] { "10x10.mcc", "2X2.mcc" }.OrderBy(ScanRows.NaturalKey, StringComparer.OrdinalIgnoreCase).ToArray());
        CollectionAssert.AreEqual(new[] { "", "9.5", "85.71", "100.00" },
            new[] { "100.00", "85.71", "", "9.5" }.OrderBy(ScanRows.NaturalKey, StringComparer.Ordinal).ToArray());
    }

    [TestMethod]
    public void TheColumnComparerSortsRowsByTheTextShown()
    {
        var rows = new[] { "P / 06x20cmJaw", "P / 06x5x20Jaw", "P / 06x10cmJaw", "worst of 10", "worst of 2" };
        var comparer = new NaturalComparer<string>(t => t);
        var sorted = rows.ToList();
        sorted.Sort((a, b) => comparer.Compare(a, b));
        CollectionAssert.AreEqual(new[] { "P / 06x5x20Jaw", "P / 06x10cmJaw", "P / 06x20cmJaw", "worst of 2", "worst of 10" }, sorted);
    }
}
