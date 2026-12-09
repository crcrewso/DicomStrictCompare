using DSC.Shared.ViewModels;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace DSC.Shared.Tests;

/// <summary>The criteria list's ↑ and ↓ (crcrewso, 2026-12-09: "criteria reordering").</summary>
[TestClass]
public class CriteriaOrderTests
{
    private static MainViewModel NewModel() => new((_, _) => Task.FromResult<string?>(null));

    [TestMethod]
    public void Up_and_down_move_the_chosen_criterion_and_keep_it_chosen()
    {
        var vm = NewModel();
        vm.AddCriterionCommand.Execute(null);
        vm.AddCriterionCommand.Execute(null);
        var first = vm.Criteria[0];
        var last = vm.Criteria[^1];
        int n = vm.Criteria.Count;

        vm.SelectedCriterion = last;
        vm.MoveCriterionUpCommand.Execute(null);
        Assert.AreEqual(n - 2, vm.Criteria.IndexOf(last));
        Assert.AreSame(last, vm.SelectedCriterion);

        vm.SelectedCriterion = first;
        vm.MoveCriterionDownCommand.Execute(null);
        Assert.AreEqual(1, vm.Criteria.IndexOf(first));
        Assert.AreSame(first, vm.SelectedCriterion);
    }

    [TestMethod]
    public void The_ends_of_the_list_cannot_move_past_themselves()
    {
        var vm = NewModel();
        vm.AddCriterionCommand.Execute(null);
        vm.SelectedCriterion = vm.Criteria[0];
        Assert.IsFalse(vm.MoveCriterionUpCommand.CanExecute(null));
        Assert.IsTrue(vm.MoveCriterionDownCommand.CanExecute(null));
        vm.SelectedCriterion = vm.Criteria[^1];
        Assert.IsTrue(vm.MoveCriterionUpCommand.CanExecute(null));
        Assert.IsFalse(vm.MoveCriterionDownCommand.CanExecute(null));
        vm.SelectedCriterion = null;
        Assert.IsFalse(vm.MoveCriterionUpCommand.CanExecute(null));
        Assert.IsFalse(vm.MoveCriterionDownCommand.CanExecute(null));
    }

    [TestMethod]
    public void The_next_run_uses_the_new_order()
    {
        var vm = NewModel();
        vm.AddCriterionCommand.Execute(null);
        var moved = vm.Criteria[^1];
        moved.DoseDifferencePercent = 7;
        vm.SelectedCriterion = moved;
        while (vm.MoveCriterionUpCommand.CanExecute(null)) vm.MoveCriterionUpCommand.Execute(null);
        Assert.AreSame(moved, vm.Criteria[0]);
        Assert.AreEqual(7.0, vm.Criteria.Select(c => c.ToSpec()).First().DoseDifferencePercent);
    }
}
