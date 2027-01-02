using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Content;
using Recordum.Core.Errors;
using Recordum.Core.Models;
using Recordum.Data.Services;
using Recordum.Data.Tests.Fixtures;
using Recordum.Plugins.Contracts.Events;
using Recordum.TestKit;
using Xunit;

namespace Recordum.Data.Tests.Services;

/// <summary>Il contenuto di un'abitudine, letto e scritto senza passare dalle schermate di oggi.</summary>
public sealed class HabitContentServiceTests : IAsyncLifetime
{
    private static readonly Guid Km = Guid.Parse("00000001-0000-0000-0000-000000000014");
    private static readonly Guid Kg = Guid.Parse("00000001-0000-0000-0000-000000000003");
    private readonly DbFixture _fx = new();
    private readonly RecordingEventBus _events = new();
    private HabitContentService _sut = null!;

    public Task InitializeAsync()
    {
        _sut = new HabitContentService(_fx.Factory, _fx.Clock, _events);
        return Task.CompletedTask;
    }

    public async Task DisposeAsync() => await _fx.DisposeAsync();

    private async Task<T> SeedAsync<T>(Func<RecordumDbContext, T> seed)
    {
        await using var db = await _fx.Factory.CreateDbContextAsync();
        var made = seed(db);
        await db.SaveChangesAsync();
        return made;
    }

    private async Task<Element?> RowAsync(Guid id)
    {
        await using var db = await _fx.Factory.CreateDbContextAsync();
        return await db.Elements.AsNoTracking().SingleOrDefaultAsync(e => e.Id == id);
    }

    private static ElementSpec Quantity(string name, int order = 0, Guid? unit = null) => new(Guid.NewGuid(), ElementKind.Quantity, order) { Name = name, UnitId = unit };

    [Fact]
    public async Task What_goes_in_comes_back()
    {
        var habit = await SeedAsync(db => HabitRecipe.Done("Corsa").AddTo(db));
        var origin = await _sut.AddElementAsync(habit.Id, Quantity("Peso", 0, Kg));
        var spec = new ElementSpec(Guid.NewGuid(), ElementKind.Quantity, 3) { Name = "Giri", UnitId = Km, HasDecimals = true, IsCounted = true, Step = 0.5m, OriginId = origin };

        (await _sut.AddElementAsync(habit.Id, spec)).Should().Be(spec.Id);

        var content = await _sut.GetAsync(habit.Id);
        content.Blocks.Should().BeEmpty();
        content.Loose.Should().HaveCount(2);
        content.Loose[1].Should().Be(spec with { UnitNature = Core.Services.MeasureNature.Adds });
        content.Loose[0].UnitNature.Should().Be(Core.Services.MeasureNature.Reads, "i chili si leggono");
        _events.Published.OfType<HabitUpdatedPayload>().Should().HaveCount(2).And.OnlyContain(p => p.HabitNodeId == habit.Id);
    }

    [Fact]
    public async Task Many_habits_are_read_together_and_a_missing_one_is_empty()
    {
        var (run, smoke, none) = (await SeedAsync(db => HabitRecipe.Measures("Corsa", Field.Number("Km")).AddTo(db)), await SeedAsync(db => HabitRecipe.Abstaining().AddTo(db)), Guid.NewGuid());

        var all = await _sut.GetManyAsync([run.Id, smoke.Id, none]);

        all.Should().HaveCount(3);
        all[run.Id].Loose.Should().ContainSingle().Which.Name.Should().Be("Km");
        all[smoke.Id].Loose.Should().ContainSingle().Which.Kind.Should().Be(ElementKind.Elapsed);
        all[none].Should().BeEquivalentTo(HabitContent.Empty);
    }

    [Fact]
    public async Task A_content_that_cannot_be_is_refused_and_nothing_is_written()
    {
        var smoke = await SeedAsync(db => HabitRecipe.Abstaining().AddTo(db));

        var add = () => _sut.AddElementAsync(smoke.Id, Quantity("Sigarette")).AsTask();

        (await add.Should().ThrowAsync<HabitContentException>()).Which.Problems.Should().Equal(ContentProblem.ElapsedNotAlone);
        (await _sut.GetAsync(smoke.Id)).Loose.Should().ContainSingle();
        _events.Published.Should().BeEmpty();
    }

    [Fact]
    public async Task A_change_that_breaks_the_rules_is_refused()
    {
        var run = await SeedAsync(db => HabitRecipe.Measures("Corsa", Field.Number("Km")).AddTo(db));
        var km = run.Fields[0];

        var change = () => _sut.UpdateElementAsync(km, e => e.Kind = ElementKind.Rating).AsTask();
        (await change.Should().ThrowAsync<HabitContentException>()).Which.Problems.Should().Equal(ContentProblem.RatingWithoutScale);

        await _sut.UpdateElementAsync(km, e => (e.Name, e.UnitOfMeasureId) = ("Distanza", Km));
        var row = (await RowAsync(km))!;
        (row.Kind, row.Name, row.UnitOfMeasureId).Should().Be((ElementKind.Quantity, "Distanza", Km));
    }

    [Fact]
    public async Task A_scale_too_narrow_for_what_is_recorded_is_refused()
    {
        var scales = await SeedAsync(db => db.ScaleTemplates.Where(s => s.Code == "nrs-pain" || s.Code == "mood-5").ToDictionary(s => s.Code, s => s.Id));
        var pain = await SeedAsync(db => HabitRecipe.Rated("Dolore", Field.Rating("Livello", scales["nrs-pain"])).AddTo(db));
        await SeedAsync(db => db.AddRecord(pain.Id, _fx.Clock.UtcNow, (pain.Fields[0], 9m)));

        var change = () => _sut.UpdateElementAsync(pain.Fields[0], e => e.ScaleTemplateId = scales["mood-5"]).AsTask();

        await change.Should().ThrowAsync<Exception>("un 9 non sta in una scala fino a 5");
        (await RowAsync(pain.Fields[0]))!.ScaleTemplateId.Should().Be(scales["nrs-pain"]);
    }

    [Fact]
    public async Task Taken_away_it_leaves_the_page_and_its_values_stay()
    {
        var run = await SeedAsync(db => HabitRecipe.Measures("Corsa", Field.Number("Km"), Field.Number("Battiti")).AddTo(db));
        var (km, beats) = (run.Fields[0], run.Fields[1]);
        await SeedAsync(db => db.AddRecord(run.Id, _fx.Clock.UtcNow, (km, 5m)));
        (await _sut.GetUsageAsync(km)).Should().Be(new ElementUsage(1, false, 0));
        (await _sut.GetUsageAsync(beats)).Should().Be(new ElementUsage(0, false, 0));

        await _sut.RemoveElementAsync(km);
        await _sut.RemoveElementAsync(beats);

        (await _sut.GetAsync(run.Id)).Loose.Should().BeEmpty();
        (await RowAsync(km))!.RemovedAt.Should().Be(_fx.Clock.UtcNow.UtcDateTime);
        (await RowAsync(beats)).Should().BeNull("non l'ha mai usato nessuno");
        (await _sut.GetUsageAsync(km)).Values.Should().Be(1);
    }

    private async Task<(SeededHabit Habit, Field Reps)> SeedGymAsync()
    {
        var reps = Field.Number("Ripetizioni");
        return (await SeedAsync(db => HabitRecipe.Measures("Palestra", Field.Number("Battiti")).WithIntervals("Lavoro", "Riposo").WithBlock("Serie", reps).AddTo(db)), reps);
    }

    [Fact]
    public async Task Blocks_come_back_with_their_elements_and_one_order_for_all()
    {
        var (gym, reps) = await SeedGymAsync();
        await SeedAsync(db => db.Blocks.Where(b => b.Id == gym.Blocks[1]).ExecuteUpdate(s => s.SetProperty(b => b.RepeatKind, BlockRepeat.Usual).SetProperty(b => b.RepeatCount, 4)));

        var content = await _sut.GetAsync(gym.Id);

        content.InOrder().Select(e => e.Name).Should().Equal("Lavoro", "Riposo", "Battiti", "Ripetizioni");
        content.Blocks.Select(b => (b.Id, b.Name, b.Repeat, b.RepeatCount, b.SortOrder)).Should()
            .Equal((gym.Blocks[0], "Giro", BlockRepeat.Free, null, -1), (gym.Blocks[1], "Serie", BlockRepeat.Usual, 4, 1));

        await _sut.ReorderAsync(gym.Id, [gym.Blocks[1], gym.Fields[0], reps.Id]);

        content = await _sut.GetAsync(gym.Id);
        content.InOrder().Select(e => e.Name).Should().Equal("Ripetizioni", "Battiti", "Lavoro", "Riposo");
        content.Blocks.Select(b => b.SortOrder).Concat(content.Loose.Select(e => e.SortOrder)).Should().BeEquivalentTo([0, 1, 2]);
    }

    [Fact]
    public async Task An_element_of_a_block_changes_in_every_habit_that_uses_it()
    {
        var (gym, reps) = await SeedGymAsync();
        var other = await SeedAsync(db => HabitRecipe.Done("Squat").AddTo(db));
        await SeedAsync(db => db.UseBlock(other.Id, gym.Blocks[1]));

        await _sut.UpdateElementAsync(reps.Id, e => e.Name = "Colpi");

        (await _sut.GetAsync(other.Id)).InOrder().Should().ContainSingle().Which.Name.Should().Be("Colpi");
        _events.Published.OfType<HabitUpdatedPayload>().Select(p => p.HabitNodeId).Should().BeEquivalentTo([gym.Id, other.Id]);
        var change = () => _sut.UpdateElementAsync(reps.Id, e => e.Kind = ElementKind.Rating).AsTask();
        (await change.Should().ThrowAsync<HabitContentException>()).Which.Problems.Should().Equal(ContentProblem.RatingWithoutScale);

        await _sut.RemoveElementAsync(reps.Id);
        (await _sut.GetAsync(gym.Id)).Blocks[1].Elements.Should().BeEmpty();
    }

    [Fact]
    public async Task A_block_taken_away_from_a_habit_is_not_there()
    {
        var (gym, _) = await SeedGymAsync();
        await SeedAsync(db => db.HabitBlocks.Where(l => l.BlockId == gym.Blocks[0]).ExecuteUpdate(s => s.SetProperty(l => l.RemovedAt, DateTime.UnixEpoch)));

        (await _sut.GetAsync(gym.Id)).Blocks.Should().ContainSingle().Which.Name.Should().Be("Serie");
    }

    [Fact]
    public async Task A_new_order_keeps_everyone()
    {
        var run = await SeedAsync(db => HabitRecipe.Measures("Corsa", Field.Number("a"), Field.Number("b"), Field.Number("c")).AddTo(db));

        await _sut.ReorderAsync(run.Id, [run.Fields[2], Guid.NewGuid(), run.Fields[0], run.Fields[2]]);

        (await _sut.GetAsync(run.Id)).Loose.Select(e => (e.Name, e.SortOrder)).Should().Equal(("c", 0), ("a", 1), ("b", 2));
    }
}
