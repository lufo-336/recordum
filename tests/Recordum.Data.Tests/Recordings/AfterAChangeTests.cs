using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Recordum.TestKit;
using Xunit;

namespace Recordum.Data.Tests.Recordings;

/// <summary>L'abitudine cambia da Configura: quello che si era già registrato resta com'era.</summary>
public sealed class AfterAChangeTests
{
    private static MetricDefinitionService Fields(RecordingDb db) => new(db.Fx.Factory, db.Clock, db.Bus);

    [Fact]
    public async Task The_times_counted_before_the_first_field_still_count()
    {
        await using var db = new RecordingDb();
        var habit = await db.AddAsync(HabitRecipe.Tally());
        var id = await db.Completions.RecordAsync(db.Draft(habit));

        await Fields(db).CreateAsync(new Old.MetricDefinition { HabitNodeId = habit.Id, Name = "Bicchieri", Type = Old.MetricType.Integer });

        (await db.SavedAsync()).Should().Equal("08-18 10:00:00.000 | Quantity=1");
        (await db.TimesTodayAsync(habit)).Should().Be((1, 1));
        (await db.Completions.GetAsync(id))!.Values.Should().BeEmpty();
    }

    /// <summary>Un giro senza valori non si vede dagli elementi: il blocco è usato lo stesso.</summary>
    [Fact]
    public async Task A_block_whose_rounds_say_nothing_is_kept()
    {
        await using var db = new RecordingDb();
        var reps = Field.Number("Ripetizioni");
        var habit = await db.AddAsync(HabitRecipe.Sets("Piegamenti").WithBlock("Serie", reps));
        await db.Completions.RecordAsync(db.Draft(habit));

        await Fields(db).DeleteAsync(reps.Id);

        (await db.SavedAsync()).Should().Equal("08-18 10:00:00.000 | Serie 0:");
        (await db.ReadAsync(x => x.HabitBlocks.SingleAsync())).RemovedAt.Should().NotBeNull();
        (await db.TimesTodayAsync(habit)).Should().Be((1, 1));
    }

    /// <summary>Un elemento che cambia specie tiene i valori di prima: correggere il resto della registrazione non li rifiuta.</summary>
    [Fact]
    public async Task A_value_of_an_older_kind_does_not_block_a_correction()
    {
        await using var db = new RecordingDb();
        var (weight, reps) = (Field.Number("Peso"), Field.Number("Ripetizioni"));
        var habit = await db.AddAsync(HabitRecipe.Measures("Panca", weight, reps));
        var id = await db.Completions.RecordAsync(db.Draft(habit), [RecordingDb.Number(weight.Id, 60), RecordingDb.Number(reps.Id, 8)]);
        await db.WriteAsync(x => x.Elements.Single(e => e.Id == weight.Id).Kind = Core.Content.ElementKind.Time);

        var now = (await db.Recordings.GetAsync(id))!.What;
        await db.Recordings.CorrectAsync(id, now with { Values = [now.Values[0], now.Values[1] with { Number = 10 }] });

        (await db.SavedAsync()).Should().Equal("08-18 10:00:00.000 | Peso=60, Ripetizioni=10");
        await db.Invoking(x => x.Recordings.RecordAsync(now).AsTask()).Should().ThrowAsync<ArgumentException>("una registrazione nuova vuole la specie di oggi");
    }
}
