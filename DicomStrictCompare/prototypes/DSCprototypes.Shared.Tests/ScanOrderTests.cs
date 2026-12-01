using DSCprototypes.Shared.Graphs;

namespace DSCprototypes.Shared.Tests;

/// <summary>How the scans tabs order their curve list (crcrewso, 2026-11-30).</summary>
[TestClass]
public sealed class ScanOrderTests
{
    [TestMethod]
    public void CurvesAreDepthDoseThenInplaneThenCrossplane()
    {
        var order = ScanRows.InCurveOrder(new[] { "Crossplane", "Diagonal", "Inplane", "Depth dose", "Crossplane" }).ToArray();
        CollectionAssert.AreEqual(new[] { "Depth dose", "Inplane", "Crossplane", "Diagonal" }, order);
    }

    [TestMethod]
    public void EnergiesSortByNumberThenMvThenMvFffThenMeV()
    {
        var energies = new (string Label, double Energy, bool Electron, bool Fff)[]
        {
            ("15 MV", 15, false, false), ("6 MeV", 6, true, false), ("10 MV FFF", 10, false, true), ("6 MV FFF", 6, false, true),
            ("9 MeV", 9, true, false), ("10 MV", 10, false, false), ("6 MV", 6, false, false), ("12 MeV", 12, true, false),
        };
        CollectionAssert.AreEqual(
            new[] { "6 MV", "6 MV FFF", "6 MeV", "9 MeV", "10 MV", "10 MV FFF", "12 MeV", "15 MV" },
            energies.OrderBy(e => ScanRows.EnergyKey(e.Energy, e.Electron, e.Fff)).Select(e => e.Label).ToArray());
    }
}