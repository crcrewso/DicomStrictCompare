using DSC.Library.Comparing;
using DSC.Library.Matching;

namespace DSC.Shared.Tests;

/// <summary>FX29: every CSV starts with the UTF-8 byte-order mark, which Excel needs to read "°" and accented names.</summary>
[TestClass]
public class CsvEncodingTests
{
    /// <summary>Every CSV in the folder starts with one mark, and there are as many files as expected.</summary>
    public static void AssertMarked(string folder, int files)
    {
        var csvs = Directory.GetFiles(folder, "*.csv");
        Assert.AreEqual(files, csvs.Length, string.Join(", ", csvs.Select(Path.GetFileName)));
        foreach (string csv in csvs)
        {
            byte[] bytes = File.ReadAllBytes(csv);
            CollectionAssert.AreEqual(new byte[] { 0xEF, 0xBB, 0xBF }, bytes.Take(3).ToArray(), Path.GetFileName(csv));
            Assert.AreNotEqual((byte)0xEF, bytes[3], "one mark only: " + Path.GetFileName(csv));
        }
    }

    [TestMethod]
    public void DosesVsDosesResultsAndUnpaired()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "resources"))) dir = dir.Parent;
        if (dir is null) Assert.Inconclusive("resources not found above " + AppContext.BaseDirectory);
        var doses = Directory.GetFiles(Path.Combine(dir!.FullName, "resources"), "RD*.dcm").OrderBy(f => f, StringComparer.Ordinal).ToList();
        string root = Directory.CreateTempSubdirectory("dsc-csv-").FullName;
        try
        {
            string a = Directory.CreateDirectory(Path.Combine(root, "a")).FullName, b = Directory.CreateDirectory(Path.Combine(root, "b")).FullName;
            File.Copy(doses[0], Path.Combine(a, "RD.dcm"));
            File.Copy(doses[1], Path.Combine(b, "RD.dcm"));
            var session = ComparisonRunner.Run(new ComparisonRequest(a, b, "Ref", "Tgt", new[] { new DtaSpec(3, 3, 95, true) },
                DoseMatchStrategy.PlanUidAndBeamNumber));
            string outDir = Path.Combine(root, "out");
            CsvReport.Write(session, outDir);
            AssertMarked(outDir, 2);
        }
        finally { Directory.Delete(root, true); }
    }
}
