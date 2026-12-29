using DSC.Library;
using DSC.Library.Profiles;
using DSC.Library.Units;
using DSC.Shared.ViewModels;

namespace DSC.Shared.Tests;

/// <summary>
/// "Every scan in this file" carries only what the form changed (crcrewso, 2026-12-21: "should only fix the change made
/// with that table"): the form is filled from one scan, so its other values must not be stamped on the file's other scans.
/// </summary>
[TestClass]
public class HeaderFixWholeFileTests
{
    private static ScanRef Scan(double fieldMm)
    {
        var beam = new BeamKey(Modality.Photon, 6, false, Distance.FromMillimetres(fieldMm), Distance.FromMillimetres(fieldMm),
            Distance.FromMillimetres(1000));
        var points = Enumerable.Range(-10, 21).Select(i => new ProfilePoint(Distance.FromMillimetres(i * 10), 1, null));
        return new ScanRef("/scans/f.mcc", "", 2, new Profile(beam, new ScanKey(CurveType.Crossplane, Distance.FromMillimetres(100)), points));
    }

    private static HeaderFixViewModel Form(ScanHeaderFixes fixes) =>
        HeaderFixViewModel.For(Scan(100), ScanHeaderCheckResult.NotChecked, "/scans", fixes, scansInFile: 5);

    [TestMethod]
    public void OnlyTheChangedValueGoesToEveryScan()
    {
        var form = Form(new ScanHeaderFixes());
        form.WholeFile = true;
        form.WedgeAngle = "15";
        form.WedgeDirection = "OUT";
        var fix = form.ToFix()!;
        Assert.IsNull(fix.Scan, "for every scan");
        Assert.AreEqual((15.0, "OUT"), (fix.WedgeAngle!.Value, fix.WedgeDirection));
        Assert.IsNull(fix.Energy, "this scan's energy isn't stamped on the others");
        Assert.IsNull(fix.FieldInplaneMm, "nor its field");
        Assert.IsNull(fix.FieldCrossplaneMm);
        Assert.IsNull(fix.Fff);
        Assert.IsNull(fix.Curve);
    }

    [TestMethod]
    public void TheFilesFixKeepsWhatItSetUnlessChanged()
    {
        var fixes = new ScanHeaderFixes();
        fixes.Set(new ScanHeaderFix("f.mcc", null, Energy: 10));
        var form = Form(fixes);
        Assert.IsTrue(form.WholeFile, "opened on the file's fix");
        form.FieldInplaneMm = "200";
        var fix = form.ToFix()!;
        Assert.AreEqual(10, fix.Energy!.Value, "the file's energy fix stays");
        Assert.AreEqual(200, fix.FieldInplaneMm!.Value);
        Assert.IsNull(fix.FieldCrossplaneMm, "unchanged, so each scan's own");
    }

    [TestMethod]
    public void NothingChangedIsSaidNotSaved()
    {
        var form = Form(new ScanHeaderFixes());
        form.WholeFile = true;
        Assert.IsNull(form.ToFix());
        StringAssert.Contains(form.Problem, "Nothing is changed for every scan in this file");
    }

    [TestMethod]
    public void TheChangedValuesAreMarkedForTheFormToHighlight()
    {
        var form = Form(new ScanHeaderFixes());
        Assert.IsFalse(form.EnergyChanged || form.WedgeChanged || form.MirrorCrossplaneChanged, "nothing changed on opening");
        var raised = new List<string?>();
        form.PropertyChanged += (_, e) => raised.Add(e.PropertyName);
        form.WedgeAngle = "30";
        Assert.IsTrue(form.WedgeChanged);
        CollectionAssert.Contains(raised, nameof(HeaderFixViewModel.WedgeChanged), "the form is told");
        Assert.IsFalse(form.EnergyChanged, "only what changed");
        form.MirrorCrossplane = true;
        Assert.IsTrue(form.MirrorCrossplaneChanged);
        form.WedgeAngle = "open";
        Assert.IsFalse(form.WedgeChanged, "back as it was, not highlighted");
    }

    [TestMethod]
    public void DepthSsdAndFieldCentreAreSavedOnlyWhenChanged()
    {
        // crcrewso, 2026-12-29. They're new to the fixes file, so a fix of something else leaves them out.
        var form = Form(new ScanHeaderFixes());
        Assert.AreEqual(("1000", "100", "0", "0"), (form.SsdMm, form.DepthMm, form.FieldCentreInplaneMm, form.FieldCentreCrossplaneMm));
        StringAssert.EndsWith(form.FileSays, "crossplane profile at 100 mm, SSD 1000 mm");
        form.WedgeAngle = "15";
        var other = form.ToFix()!;
        Assert.AreEqual((null, null, null, null), (other.SsdMm, other.DepthMm, other.FieldCentreInplaneMm, other.FieldCentreCrossplaneMm));

        form.DepthMm = "200";
        form.FieldCentreInplaneMm = "-75";
        Assert.IsTrue(form.DepthChanged && form.FieldCentreInplaneChanged && !form.SsdChanged);
        var fix = form.ToFix()!;
        Assert.AreEqual((200.0, -75.0), (fix.DepthMm!.Value, fix.FieldCentreInplaneMm!.Value));
        Assert.IsNull(fix.SsdMm);

        form.WholeFile = true;
        var all = form.ToFix()!;
        Assert.AreEqual((200.0, -75.0), (all.DepthMm!.Value, all.FieldCentreInplaneMm!.Value));
        Assert.IsNull(all.Energy, "only what changed goes to every scan");

        form.SsdMm = "0";
        Assert.IsNull(form.ToFix());
        StringAssert.Contains(form.Problem, "SSD");
    }

    [TestMethod]
    public void ReopeningAFixKeepsItsDepthAndSaysWhatTheFileSaid()
    {
        var fixes = new ScanHeaderFixes();
        fixes.Set(new ScanHeaderFix("f.mcc", 2, DepthMm: 200, FieldCentreInplaneMm: -75, MirrorInplane: true));
        var file = Scan(100);
        var read = ScanHeaderFixes.Fixed(file.File, "", 2, file.Profile, fixes.For("f.mcc", 2)!);
        var form = HeaderFixViewModel.For(read, ScanHeaderCheckResult.NotChecked, "/scans", fixes, scansInFile: 5);
        Assert.AreEqual(("200", "-75"), (form.DepthMm, form.FieldCentreInplaneMm), "as typed, before the mirror turns it");
        StringAssert.Contains(form.FileSays, "at 100 mm");
        form.Energy = "10";
        var fix = form.ToFix()!;
        Assert.AreEqual((200.0, -75.0), (fix.DepthMm!.Value, fix.FieldCentreInplaneMm!.Value), "kept though not touched");
    }

    [TestMethod]
    public void OneScansFixStillCarriesTheWholeHeader()
    {
        var form = Form(new ScanHeaderFixes());
        form.WedgeAngle = "15";
        var fix = form.ToFix()!;
        Assert.AreEqual(2, fix.Scan);
        Assert.AreEqual((6.0, 100.0, 15.0), (fix.Energy!.Value, fix.FieldInplaneMm!.Value, fix.WedgeAngle!.Value), "as before");
    }
}
