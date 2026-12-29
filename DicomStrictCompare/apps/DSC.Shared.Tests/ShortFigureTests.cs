using DSC.Library.Profiles;
using DSC.Library.Units;
using DSC.Plots;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using ScottPlot;

namespace DSC.Shared.Tests;

/// <summary>The scans tabs' figure in a small window (crane, 2026-12-29): titles in lines that fit, and the points given room.</summary>
[TestClass]
public class ShortFigureTests
{
    private static Multiplot Figure(bool isShort)
    {
        var curve = new Profile(new BeamKey(Modality.Electron, 9, false, Distance.FromMillimetres(100), Distance.FromMillimetres(100), Distance.FromMillimetres(1000)),
            new ScanKey(CurveType.Pdd, null),
            Enumerable.Range(1, 300).Select(d => new ProfilePoint(Distance.FromMillimetres(d), Math.Exp(-0.005 * d), null)), MeasurementConditions.Empty);
        var result = ProfileComparison.Compare(curve, curve, new ProfileComparisonOptions(1, 1, ProfileTest.Gamma, ProfileReference.Measured, 10, 10, false));
        var multiplot = new Multiplot();
        ProfilePlot.Fill(multiplot, result, new ProfilePlotLabels("test", "A", "B"), legend: false, isShort: isShort);
        return multiplot;
    }

    private static string Title(IMultiplot m) => IMultiplotExtensions.GetPlot(m, 1).Axes.Title.Label.Text;

    [TestMethod]
    public void ANarrowWindowBreaksTheTitleAndAWideOneJoinsItAgain()
    {
        var figure = Figure(isShort: false);
        string whole = Title(figure).Replace('\n', ' ');
        StringAssert.Contains(whole, "Gamma 1%/1 mm/10%");
        ProfilePlot.FitTitles(figure, 420);
        var lines = Title(figure).Split('\n');
        Assert.IsTrue(lines.Length > 1, Title(figure));
        Assert.AreEqual(whole, string.Join(" ", lines), "no word is lost");
        Assert.IsTrue(lines.All(l => l.Length < 60), Title(figure));
        ProfilePlot.FitTitles(figure, 3000);
        Assert.AreEqual(whole, Title(figure));
    }

    [TestMethod]
    public void AShortFigureTitlesItsPointsWithTheResultAlone()
    {
        string whole = Title(Figure(isShort: false)).Replace('\n', ' '), brief = Title(Figure(isShort: true));
        Assert.IsFalse(brief.Contains("Gamma"), brief);
        StringAssert.Contains(brief, "points pass");
        StringAssert.EndsWith(whole, brief);
        Assert.IsTrue(ProfilePlot.IsShort(300) && !ProfilePlot.IsShort(418), "the window's opening size keeps the criterion");
        Assert.IsFalse(ProfilePlot.IsShort(0), "not laid out yet");
    }
}
