using System;
using System.Linq;
using DSC.Library.Profiles;
using DSC.Library.Units;
using DSC.Plots;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace DSC.Shared.Tests;

/// <summary>
/// A depth dose opens from 1 cm above the surface to 2 cm past where it falls below 5% of its maximum, and a profile
/// symmetric about the axis to 2 cm past its outer 5% point, rounded up to 5 mm (crcrewso, 2026-12-07: electron scans
/// "can be really really long"; "start -10 ... for consistency"; "5% + 2 cm"; "profiles should zoom to the same rule, symmetric").
/// </summary>
[TestClass]
public class OpeningViewTests
{
    private static readonly BeamKey Electron = new(Modality.Electron, 9, false,
        Distance.FromMillimetres(100), Distance.FromMillimetres(100), Distance.FromMillimetres(1000));
    private static readonly BeamKey Photon = new(Modality.Photon, 6, false,
        Distance.FromMillimetres(100), Distance.FromMillimetres(100), Distance.FromMillimetres(1000));

    /// <summary>A 9 MeV-like electron depth dose, 0.5 to 300 mm: up to 100% at 20 mm, down to 1% by 60 mm, then a 1% tail.</summary>
    private static double ElectronPdd(double d) =>
        d <= 20 ? 0.8 + 0.2 * d / 20 : d <= 60 ? 1 - 0.99 * (d - 20) / 40 : 0.01;

    /// <summary>A photon depth dose that never falls below 5% in 300 mm.</summary>
    private static double PhotonPdd(double d) => (1 - Math.Exp(-d / 5)) * Math.Exp(-0.005 * d);

    private static Profile Scan(BeamKey beam, Func<double, double> pdd, double scale = 1) =>
        new(beam, new ScanKey(CurveType.Pdd, null),
            Enumerable.Range(0, 600).Select(i => 0.5 + 0.5 * i).Select(d => new ProfilePoint(Distance.FromMillimetres(d), scale * pdd(d), null)),
            MeasurementConditions.Empty);

    private static (double Left, double Right) View(Profile a, Profile b)
    {
        var options = new ProfileComparisonOptions(1, 1, ProfileTest.Gamma, ProfileReference.Measured, 10, 10, false);
        var result = ProfileComparison.Compare(a, b, options);
        var multiplot = new ScottPlot.Multiplot();
        ProfilePlot.Fill(multiplot, result, new ProfilePlotLabels("test", "A", "B"));
        var limits = ScottPlot.IMultiplotExtensions.GetPlot(multiplot, 0).Axes.GetLimits();
        Assert.AreEqual(limits.Left, ScottPlot.IMultiplotExtensions.GetPlot(multiplot, 1).Axes.GetLimits().Left, 1e-9, "both plots share the view");
        ProfilePlot.ResetZoom(multiplot, result);
        var reset = ScottPlot.IMultiplotExtensions.GetPlot(multiplot, 0).Axes.GetLimits();
        Assert.AreEqual(limits.Right, reset.Right, 1e-9, "Reset zoom returns to the same view");
        return (limits.Left, limits.Right);
    }

    [TestMethod]
    public void AnElectronDepthDoseStopsTwoCentimetresPastFivePercent()
    {
        // 5% is first undercut at 58.5 mm; plus 20 is 78.5, rounded up to 80, not the scan's 300.
        var (left, right) = View(Scan(Electron, ElectronPdd), Scan(Electron, ElectronPdd));
        Assert.AreEqual(-10, left, 1e-9, "from 1 cm above the surface");
        Assert.AreEqual(80, right, 1e-9);
    }

    [TestMethod]
    public void ABremsstrahlungTailUnderFivePercentDoesNotWidenTheView()
    {
        // A 3% tail, as a high-energy electron beam's: a 2% rule would run to the scan's end.
        static double Tail(double d) => Math.Max(ElectronPdd(d), 0.03);
        Assert.AreEqual(80, View(Scan(Electron, Tail), Scan(Electron, Tail)).Right, 1e-9);
    }

    [TestMethod]
    public void TheDeeperOfTheTwoCurvesSetsTheEnd()
    {
        // B falls below 5% later, at 73 mm: its tail sets the end (93, so 95), so neither curve is cut early.
        static double Later(double d) => ElectronPdd(d * 0.8);
        Assert.AreEqual(95, View(Scan(Electron, ElectronPdd), Scan(Electron, Later)).Right, 1e-9);
    }

    /// <summary>A field from <paramref name="from"/> to <paramref name="to"/> mm with 3 mm linear penumbrae, scanned -100 to 100 mm.</summary>
    private static Profile Transverse(double from, double to) =>
        new(Photon, new ScanKey(CurveType.Crossplane, Distance.FromMillimetres(100)),
            Enumerable.Range(0, 401).Select(i => -100 + 0.5 * i).Select(x => new ProfilePoint(Distance.FromMillimetres(x),
                Math.Clamp(Math.Min(x - from + 1.5, to + 1.5 - x) / 3, 0, 1), null)),
            MeasurementConditions.Empty);

    [TestMethod]
    public void AnOffAxisSmallFieldOpensSymmetricAboutTheAxis()
    {
        // Its outer 5% point is about 41.4 mm; plus 20 mm is 61.4, rounded up to the next 5 mm, 65 (crcrewso, 2026-12-07:
        // symmetric, "an off axis 2x2 from 2 to 4" about the axis).
        var (left, right) = View(Transverse(20, 40), Transverse(20, 40));
        Assert.AreEqual(-65, left, 1e-9);
        Assert.AreEqual(65, right, 1e-9);
    }

    [TestMethod]
    public void ACentredFieldOpensJustPastItsPenumbra()
    {
        // A 10 cm field: 5% at about 51.4 mm, plus 20 is 71.4, so -75 to 75 rather than the whole -100 to 100.
        var (left, right) = View(Transverse(-50, 50), Transverse(-50, 50));
        Assert.AreEqual((-75.0, 75.0), (left, right));
    }

    [TestMethod]
    public void AFieldWiderThanTheScanOpensAtTheScanItself()
    {
        // Never below 5% inside the scan: the view is the scan's farther end, not wider.
        var (left, right) = View(Transverse(-150, 150), Transverse(-150, 150));
        Assert.AreEqual((-100.0, 100.0), (left, right));
    }

    [TestMethod]
    public void EveryEdgeIsAMultipleOfFiveMillimetres()
    {
        // crcrewso, 2026-12-07: "the edges of scans should always be rounded to nice numbers". A scan from -97.3 to 98.6 mm
        // of a field wider than it opens at -100 to 100; a depth dose ending at 287.2 mm, at 290.
        static Profile Odd(double from, double to) =>
            new(Photon, new ScanKey(CurveType.Crossplane, Distance.FromMillimetres(100)),
                Enumerable.Range(0, 101).Select(i => from + (to - from) * i / 100).Select(x => new ProfilePoint(Distance.FromMillimetres(x), 1, null)),
                MeasurementConditions.Empty);
        Assert.AreEqual((-100.0, 100.0), View(Odd(-97.3, 98.6), Odd(-97.3, 98.6)));
        static Profile ShortPdd() => new(Photon, new ScanKey(CurveType.Pdd, null),
            Enumerable.Range(0, 100).Select(i => 3.2 + 2.88 * i).Select(d => new ProfilePoint(Distance.FromMillimetres(d), PhotonPdd(d), null)),
            MeasurementConditions.Empty);
        Assert.AreEqual((-10.0, 290.0), View(ShortPdd(), ShortPdd()));
    }

    /// <summary>The Graphs tab's dose lines open at the same view, from plain positions and values (crcrewso, 2026-12-07:
    /// restore the electron graphs "now that we have ... default zoom settings").</summary>
    [TestMethod]
    public void TheGraphsTabSharesTheRuleOnPlainCurves()
    {
        double[] z = Enumerable.Range(0, 600).Select(i => 0.5 + 0.5 * i).ToArray();
        var pdd = (z, z.Select(ElectronPdd).ToArray());
        Assert.AreEqual((-10.0, 80.0), ProfilePlot.OpeningView(true, new[] { pdd, pdd }), "as the scan figure of the same curve");
        double[] x = Enumerable.Range(0, 401).Select(i => -100 + 0.5 * i).ToArray();
        var field = (x, x.Select(v => Math.Clamp(Math.Min(v + 50 + 1.5, 50 + 1.5 - v) / 3, 0, 1)).ToArray());
        Assert.AreEqual((-75.0, 75.0), ProfilePlot.OpeningView(false, new[] { field }));
        var photon = (z, z.Select(PhotonPdd).ToArray());
        Assert.AreEqual((-10.0, 300.0), ProfilePlot.OpeningView(true, new[] { photon }), "never below 5%: the whole line");
        Assert.AreEqual((-10.0, 5.0), ProfilePlot.OpeningView(true, Array.Empty<(double[], double[])>()), "nothing to show");
    }

    [TestMethod]
    public void APhotonDepthDoseKeepsTheWholeScan()
    {
        var (left, right) = View(Scan(Photon, PhotonPdd), Scan(Photon, PhotonPdd));
        Assert.AreEqual(-10, left, 1e-9);
        Assert.AreEqual(300, right, 1e-9, "never below 5%, so the whole scan");
    }
}
