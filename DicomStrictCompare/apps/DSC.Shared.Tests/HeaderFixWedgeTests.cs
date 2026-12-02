using DSC.Shared.ViewModels;

namespace DSC.Shared.Tests;

/// <summary>The fix form's wedge direction: empty and greyed out for an open field (crcrewso, 2026-12-01).</summary>
[TestClass]
public class HeaderFixWedgeTests
{
    private static HeaderFixViewModel Form() => new()
    {
        File = "scan.mcc", ScanNumber = 1, ScansInFile = 1, FileSays = "", CheckSays = "", HasFix = false, FixesPath = "dsc-header-fixes.json",
    };

    [TestMethod]
    public void AnOpenFieldHasNoDirectionAndAWedgeGetsOneBack()
    {
        var form = Form();
        Assert.IsFalse(form.IsWedged);
        Assert.IsNull(form.WedgeDirection, "open: empty");

        form.WedgeAngle = "15";
        Assert.IsTrue(form.IsWedged);
        Assert.AreEqual("IN", form.WedgeDirection, "a wedge starts at IN");

        form.WedgeDirection = "OUT";
        form.WedgeAngle = "open";
        Assert.IsNull(form.WedgeDirection);
        form.WedgeAngle = "30";
        Assert.AreEqual("OUT", form.WedgeDirection, "the last direction comes back");
    }

    [TestMethod]
    public void TheMirrorTicksAreSavedOnlyWhenTicked()
    {
        var form = Form();
        form.Energy = "6"; form.FieldCrossplaneMm = "100"; form.FieldInplaneMm = "100";
        var plain = form.ToFix()!;
        Assert.IsNull(plain.MirrorInplane);
        Assert.IsNull(plain.MirrorCrossplane);

        form.MirrorInplane = true;
        var mirrored = form.ToFix()!;
        Assert.AreEqual(true, mirrored.MirrorInplane);
        Assert.IsNull(mirrored.MirrorCrossplane);
    }
}
