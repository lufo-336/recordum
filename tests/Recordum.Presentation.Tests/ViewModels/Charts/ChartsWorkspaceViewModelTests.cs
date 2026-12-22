using FluentAssertions;
using Recordum.Core.Abstractions.Services;
using Recordum.Presentation.Tests.Fixtures;
using Recordum.Presentation.ViewModels.Charts;
using Xunit;

namespace Recordum.Presentation.Tests.ViewModels.Charts;

/// <summary>Le Statistiche: l'elenco dei grafici, quello scelto, e il modulo per farne uno.</summary>
[Collection(ProcessGlobalCultureCollection.Name)]
public sealed class ChartsWorkspaceViewModelTests : IDisposable
{
    private readonly CultureScope _italian = new("it-IT");
    private readonly ChartRig _rig = new();
    private ChartsWorkspaceViewModel Vm => _rig.Workspace;

    public void Dispose() => _italian.Dispose();

    [Fact]
    public async Task It_opens_on_the_first_chart_in_the_order_people_read_names()
    {
        var run = _rig.Habit("Corsa");
        _rig.Series.Add(run.HabitNodeId, SeriesWhat.Days, new DateOnly(2026, 12, 22), 1);
        foreach (var name in new[] { "Zaino", "élite", "acqua", "Corsa" }) _rig.Saved(name, run);
        await Vm.LoadAsync();
        Vm.Charts.Select(c => c.Name).Should().Equal("acqua", "Corsa", "élite", "Zaino");
        Vm.Selected!.Name.Should().Be("acqua");
        Vm.Picture!.Panels.Should().ContainSingle();
    }

    [Fact]
    public async Task Without_charts_it_says_so_only_after_looking()
    {
        Vm.IsEmpty.Should().BeFalse("ancora non si sa");
        await Vm.LoadAsync();
        Vm.IsEmpty.Should().BeTrue();
        _rig.Saved("Uno", _rig.Habit("Corsa"));
        await Vm.LoadAsync();
        Vm.IsEmpty.Should().BeFalse();
    }

    [Fact]
    public async Task Coming_back_the_same_chart_is_there_with_today_in_it()
    {
        var run = _rig.Habit("Corsa");
        _rig.Saved("Uno", run);
        _rig.Saved("Due", run);
        await Vm.LoadAsync();
        Vm.Selected = Vm.Charts[1];
        await Vm.Pending;
        Vm.Picture!.Lines.Single().IsDrawn.Should().BeFalse();

        _rig.Series.Add(run.HabitNodeId, SeriesWhat.Days, new DateOnly(2026, 12, 22), 1);
        await Vm.LoadAsync();
        Vm.Selected!.Name.Should().Be("Uno");
        Vm.Picture!.Lines.Single().IsDrawn.Should().BeTrue();
    }

    [Fact]
    public async Task A_list_that_empties_its_selection_while_it_reloads_does_not_lose_it()
    {
        _rig.Saved("Uno", _rig.Habit("Corsa"));
        _rig.Saved("Due", _rig.Habit("Bici"));
        await Vm.LoadAsync();
        Vm.Selected = Vm.Charts[1];
        await Vm.Pending;
        // Una ListBox legata nei due versi scrive null quando la sua collezione si svuota.
        Vm.Charts.CollectionChanged += (_, e) => { if (e.Action == System.Collections.Specialized.NotifyCollectionChangedAction.Reset) Vm.Selected = null; };
        await Vm.LoadAsync();
        Vm.Selected!.Name.Should().Be("Uno");
        Vm.Picture.Should().NotBeNull();
    }

    [Fact]
    public async Task The_answer_for_the_chart_before_arrives_late_and_is_dropped()
    {
        var (run, bike) = (_rig.Habit("Corsa"), _rig.Habit("Bici"));
        _rig.Saved("Bici", bike);
        _rig.Saved("Corsa", run);
        await Vm.LoadAsync();
        var gate = new TaskCompletionSource();
        _rig.Series.Gate = () => gate.Task;
        Vm.Selected = Vm.Charts[0];
        Vm.Selected = Vm.Charts[1];
        var slow = Vm.Pending;
        _rig.Series.Gate = null;
        Vm.Selected = Vm.Charts[0];
        await Vm.Pending;
        gate.SetResult();
        await slow;
        Vm.Picture!.Lines.Single().Name.Should().Be("Bici");
    }

    [Fact]
    public async Task A_chart_that_cannot_be_read_says_it()
    {
        _rig.Saved("Uno", _rig.Habit("Corsa"));
        _rig.Series.Gate = () => throw new InvalidOperationException("disco");
        await Vm.LoadAsync();
        Vm.Picture.Should().BeNull();
        Vm.ErrorMessage.Should().NotBeNullOrEmpty();
        _rig.Series.Gate = null;
        await Vm.LoadAsync();
        Vm.ErrorMessage.Should().BeNull();
    }

    /// <summary>«Nessun grafico» quando l'elenco non si è letto farebbe credere di averli persi.</summary>
    [Fact]
    public async Task A_list_that_cannot_be_read_does_not_pass_for_an_empty_one()
    {
        _rig.Saved("Uno", _rig.Habit("Corsa"));
        _rig.Charts.NextListException = new InvalidOperationException("disco");
        await Vm.LoadAsync();
        Vm.ErrorMessage.Should().NotBeNullOrEmpty();
        Vm.IsEmpty.Should().BeFalse();
        Vm.IsBrowsing.Should().BeTrue("l'errore si deve vedere da qualche parte");
        await Vm.LoadAsync();
        Vm.ErrorMessage.Should().BeNull();
        Vm.Selected!.Name.Should().Be("Uno");
    }

    /// <summary>Si vede una cosa alla volta: il modulo, l'elenco, o l'invito a fare il primo grafico. Prima di aver letto, niente.</summary>
    [Fact]
    public async Task One_thing_at_a_time_is_on_screen()
    {
        (bool, bool, bool) Shown() => (Vm.IsBrowsing, Vm.IsEmpty, Vm.IsBuilderOpen);
        Shown().Should().Be((false, false, false));
        var told = new List<string?>();
        Vm.PropertyChanged += (_, e) => told.Add(e.PropertyName);
        await Vm.LoadAsync();
        Shown().Should().Be((false, true, false));

        _rig.Saved("Uno", _rig.Habit("Corsa"));
        told.Clear();
        await Vm.LoadAsync();
        Shown().Should().Be((true, false, false));
        told.Should().Contain(nameof(Vm.IsBrowsing)).And.Contain(nameof(Vm.IsEmpty));

        told.Clear();
        await Vm.NewCommand.ExecuteAsync(null);
        Shown().Should().Be((false, false, true));
        told.Should().Contain(nameof(Vm.IsBrowsing));
    }

    /// <summary>Tornando qui i numeri si rileggono; l'elenco, se è lo stesso, non si rifà: perderebbe il punto in cui si era.</summary>
    [Fact]
    public async Task Coming_back_to_the_same_charts_keeps_the_list()
    {
        var id = _rig.Saved("Uno", _rig.Habit("Corsa"));
        await Vm.LoadAsync();
        var (item, picture) = (Vm.Selected, Vm.Picture);
        await Vm.LoadAsync();
        Vm.Selected.Should().BeSameAs(item);
        Vm.Picture.Should().NotBeNull().And.NotBeSameAs(picture);

        _rig.Charts.Store[id].Name = "Due";
        await Vm.LoadAsync();
        Vm.Selected!.Name.Should().Be("Due");
    }

    [Fact]
    public async Task A_chart_with_no_lines_left_says_what_to_do()
    {
        var id = _rig.Saved("Uno", _rig.Habit("Corsa"));
        _rig.Charts.Store[id].Series = [];
        await Vm.LoadAsync();
        Vm.Picture!.Problem.Should().NotBeNullOrEmpty();
        Vm.ErrorMessage.Should().BeNull();
    }

    // ---- il modulo ----

    [Fact]
    public async Task A_new_chart_is_saved_and_shown()
    {
        var run = _rig.Habit("Corsa");
        _rig.Saved("Altro", _rig.Habit("Bici"));
        await Vm.LoadAsync();
        await Vm.NewCommand.ExecuteAsync(null);
        Vm.IsBuilderOpen.Should().BeTrue();
        Vm.Builder.IsNew.Should().BeTrue();
        Vm.Builder.Series[0].SelectedHabit = run;
        await Vm.Builder.Series[0].WhenMeasuresLoaded;
        await Vm.Builder.SaveCommand.ExecuteAsync(null);
        await Vm.Pending;
        Vm.IsBuilderOpen.Should().BeFalse();
        Vm.Selected!.Name.Should().Be("Corsa");
        Vm.Charts.Should().HaveCount(2);
    }

    [Fact]
    public async Task Edit_opens_the_chart_on_screen_and_cancel_brings_it_back()
    {
        _rig.Saved("Uno", _rig.Habit("Corsa"));
        await Vm.LoadAsync();
        await Vm.EditCommand.ExecuteAsync(null);
        Vm.IsBuilderOpen.Should().BeTrue();
        (Vm.Builder.IsNew, Vm.Builder.Name).Should().Be((false, "Uno"));
        Vm.Builder.Name = "Altro";
        Vm.Builder.CancelCommand.Execute(null);
        Vm.IsBuilderOpen.Should().BeFalse();
        Vm.Selected!.Name.Should().Be("Uno");
        Vm.Picture.Should().NotBeNull();
    }

    [Fact]
    public async Task Going_away_and_coming_back_does_not_throw_the_draft_away()
    {
        await Vm.LoadAsync();
        await Vm.NewCommand.ExecuteAsync(null);
        Vm.Builder.Name = "Bozza";
        await Vm.LoadAsync();
        Vm.IsBuilderOpen.Should().BeTrue();
        Vm.Builder.Name.Should().Be("Bozza");
    }

    // ---- eliminare ----

    [Fact]
    public async Task Delete_asks_first_and_then_shows_the_next_one()
    {
        var habit = _rig.Habit("Corsa");
        foreach (var name in new[] { "a", "b", "c" }) _rig.Saved(name, habit);
        await Vm.LoadAsync();
        Vm.Selected = Vm.Charts[1];
        await Vm.Pending;

        _rig.Confirm.Result = false;
        await Vm.DeleteCommand.ExecuteAsync(null);
        _rig.Charts.Store.Should().HaveCount(3);
        _rig.Confirm.LastMessage.Should().Contain("«b»", "si dice quale grafico sparisce");

        _rig.Confirm.Result = true;
        await Vm.DeleteCommand.ExecuteAsync(null);
        await Vm.Pending;
        Vm.Charts.Select(c => c.Name).Should().Equal("a", "c");
        Vm.Selected!.Name.Should().Be("c");
        await Vm.DeleteCommand.ExecuteAsync(null);
        await Vm.DeleteCommand.ExecuteAsync(null);
        Vm.IsEmpty.Should().BeTrue();
        Vm.Picture.Should().BeNull();
    }

    [Fact]
    public void Without_a_chart_there_is_nothing_to_edit_or_delete()
    {
        Vm.EditCommand.CanExecute(null).Should().BeFalse();
        Vm.DeleteCommand.CanExecute(null).Should().BeFalse();
    }
}
