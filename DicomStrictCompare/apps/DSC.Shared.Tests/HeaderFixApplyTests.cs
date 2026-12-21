using DSC.Shared.ViewModels;

namespace DSC.Shared.Tests;

/// <summary>The header-fix form's Apply (crcrewso, 2026-12-21: "apply the change and let it recalculate but not close the popup").</summary>
[TestClass]
public class HeaderFixApplyTests
{
    private static HeaderFixViewModel Form() => new()
    {
        File = "scan.mcc", ScanNumber = 2, ScansInFile = 1, FileSays = "", CheckSays = "", HasFix = false, FixesPath = "unused.json",
        Energy = "6", FieldInplaneMm = "100", FieldCrossplaneMm = "100",   // as the header fills them
    };

    [TestMethod]
    public void ApplyIsOfferedOnlyWhenTheTabCanApply()
    {
        var form = Form();
        Assert.IsFalse(form.CanApply);
        form.ApplyNow = () => Task.CompletedTask;
        Assert.IsTrue(form.CanApply);
    }

    [TestMethod]
    public async Task ApplyRunsOnceAndSaveWithNothingChangedNeedNotRunAgain()
    {
        var form = Form();
        int runs = 0;
        form.ApplyNow = () => { runs++; return Task.CompletedTask; };
        form.WedgeAngle = "15";
        form.WedgeDirection = "OUT";
        Assert.IsFalse(form.AlreadyApplied, "nothing applied yet");
        await form.ApplyAsync();
        Assert.AreEqual(1, runs);
        Assert.IsTrue(form.AlreadyApplied, "Save would only close");
        Assert.IsFalse(form.IsApplying);
        form.WedgeAngle = "30";
        Assert.IsFalse(form.AlreadyApplied, "changed since: Save saves and recalculates");
    }

    [TestMethod]
    public async Task AValueThatCantBeUsedIsntApplied()
    {
        var form = Form();
        int runs = 0;
        form.ApplyNow = () => { runs++; return Task.CompletedTask; };
        form.FieldInplaneMm = "wide";
        await form.ApplyAsync();
        Assert.AreEqual(0, runs);
        Assert.IsTrue(form.HasProblem);
        Assert.IsFalse(form.HasAppliedNote);
    }
}
