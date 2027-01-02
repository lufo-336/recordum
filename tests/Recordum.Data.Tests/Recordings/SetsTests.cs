using FluentAssertions;
using Recordum.TestKit;
using Xunit;

namespace Recordum.Data.Tests.Recordings;

/// <summary>Le serie salvate insieme: una registrazione per serie, o un giro per serie se sono di un blocco.</summary>
public sealed class SetsTests
{
    private static Old.CompletionSet Set(Field field, decimal value, string? label = null) => new(label, [RecordingDb.Number(field.Id, value)]);

    [Fact]
    public async Task Three_loose_sets_are_three_recordings_with_their_names()
    {
        await using var db = new RecordingDb();
        var kg = Field.Number("Carico");
        var habit = await db.AddAsync(HabitRecipe.Sets("Panca", kg));
        var draft = db.Draft(habit);
        draft.Notes = "bene";

        var ids = await db.Completions.RecordSetsAsync(draft, [Set(kg, 40, "Riscaldamento"), Set(kg, 60), Set(kg, 50, "Scarico")]);

        (await db.SavedAsync()).Should().Equal(
            "08-18 10:00:00.000 Riscaldamento «bene» | Carico=40", "08-18 10:00:00.001 | Carico=60", "08-18 10:00:00.002 Scarico | Carico=50");
        ids.Should().HaveCount(3).And.OnlyHaveUniqueItems();
        (await db.TimesTodayAsync(habit)).Should().Be((3, 3));
        db.Bus.Published.Should().HaveCount(3);

        foreach (var id in ids) await db.Completions.DeleteAsync(id);
        (await db.SavedAsync()).Should().BeEmpty();
    }

    /// <summary>Il blocco è quello dell'utente: le sue serie sono giri di una registrazione sola.</summary>
    [Fact]
    public async Task Three_sets_of_a_block_are_three_rounds()
    {
        await using var db = new RecordingDb();
        var kg = Field.Number("Carico");
        var habit = await db.AddAsync(HabitRecipe.Sets("Panca").WithBlock("Serie", kg));

        var ids = await db.Completions.RecordSetsAsync(db.Draft(habit), [Set(kg, 40), Set(kg, 60), Set(kg, 50)]);

        (await db.SavedAsync()).Should().Equal("08-18 10:00:00.000 | Serie 0: Carico=40 | Serie 1: Carico=60 | Serie 2: Carico=50");
        (await db.Completions.GetAsync(ids.Single()))!.Values.Select(v => (v.SeriesIndex, v.ValueInteger)).Should().Equal((0, 40), (1, 60), (2, 50));
        (await db.TimesTodayAsync(habit)).Should().Be((3, 3));
    }

    /// <summary>In avanti finirebbero nel giorno dopo.</summary>
    [Fact]
    public async Task At_the_last_instant_of_the_day_they_stay_in_that_day_and_in_order()
    {
        await using var db = new RecordingDb();
        var kg = Field.Number("Carico");
        var habit = await db.AddAsync(HabitRecipe.Sets("Panca", kg));
        var midnight = RecordingDb.Ten.AddHours(14);

        await db.Completions.RecordSetsAsync(db.Draft(habit, midnight.AddMilliseconds(-1)), [Set(kg, 40), Set(kg, 60), Set(kg, 50)]);

        (await db.SavedAsync()).Should().Equal("08-18 23:59:59.997 | Carico=40", "08-18 23:59:59.998 | Carico=60", "08-18 23:59:59.999 | Carico=50");
    }

    [Fact]
    public async Task One_wrong_set_writes_none()
    {
        await using var db = new RecordingDb();
        var (kg, other) = (Field.Number("Carico"), Field.Number("Di un'altra"));
        var habit = await db.AddAsync(HabitRecipe.Sets("Panca", kg));
        await db.AddAsync(HabitRecipe.Measures("Altra", other));

        var act = async () => await db.Completions.RecordSetsAsync(db.Draft(habit), [Set(kg, 40), Set(other, 60)]);

        await act.Should().ThrowAsync<ArgumentException>();
        (await db.SavedAsync()).Should().BeEmpty();
        db.Bus.Published.Should().BeEmpty();
    }

    [Fact]
    public async Task Several_sets_in_one_recording_are_refused()
    {
        await using var db = new RecordingDb();
        var kg = Field.Number("Carico");
        var habit = await db.AddAsync(HabitRecipe.Sets("Panca", kg));
        var second = RecordingDb.Number(kg.Id, 60);
        second.SeriesIndex = 1;

        var act = async () => await db.Completions.RecordAsync(db.Draft(habit), [RecordingDb.Number(kg.Id, 40), second]);

        await act.Should().ThrowAsync<ArgumentException>();
    }
}
