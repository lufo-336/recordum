using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Recordum.Core.Content;
using Recordum.Core.Models;
using Recordum.Core.Recordings;
using Recordum.Data.Sync;
using Recordum.Data.Tests.Fixtures.Sync;
using Recordum.TestKit;
using static Recordum.Data.Tests.Fixtures.Sync.SyncDeviceSteps;

namespace Recordum.Data.Tests.Sync;

/// <summary>Di che cosa è fatta un'abitudine, cambiato su due dispositivi: elementi, blocchi in comune, scale e obiettivi.</summary>
public sealed class SyncContentTests : IAsyncLifetime
{
    private static readonly Guid Kg = SeedData.UnitOfMeasureSeed.All.Single(u => u.Code == "kg").Id;
    private static readonly Field Kilos = Field.Number("Peso", Kg);
    private static readonly Field Reps = Field.Number("Ripetizioni");
    private static readonly Field Mood = Field.Number("Energia");

    private readonly SyncDevice _pc = new("pc");
    private readonly SyncDevice _phone = new("telefono");
    private SeededHabit _bench = null!;
    private SeededHabit _squat = null!;

    private SyncDevice[] Both => [_pc, _phone];

    private Guid Set => _bench.Blocks[0];

    /// <summary>La panca con le sue serie, lo squat ancora vuoto; «Unisci» collegato.</summary>
    public async Task InitializeAsync()
    {
        await _pc.EditAsync(100, db =>
        {
            _bench = HabitRecipe.Measures("Panca", Mood).WithBlock("Serie", Kilos, Reps).AddTo(db);
            _squat = HabitRecipe.Done("Squat").AddTo(db);
        });
        foreach (var d in Both) await d.EditAsync(100, db => db.AppSettings.Add(new AppSetting { Key = SyncService.JoinedSettingKey, Value = "true" }));
        await _pc.SendAsync(_phone);
        await _phone.SendAsync(_pc);
    }

    public async Task DisposeAsync()
    {
        foreach (var d in Both) await d.DisposeAsync();
    }

    private static Recording Sets(Guid habit, Guid block, params decimal[] kilos) =>
        new(habit, Noon, false, null, [], [.. kilos.Select(k => new RecordingRound(null, block, [new(Kilos.Id, k)]))]);

    private static ElementSpec Elapsed(string? name = null) => new(Guid.Empty, ElementKind.Elapsed, 0) { Name = name };

    private async Task AssertContentAsync(Guid habit, params string?[] names)
    {
        foreach (var d in Both) (await d.Content().GetAsync(habit)).InOrder().Select(e => e.Name).Should().Equal(names, d.Name);
    }

    // ---- lo stesso blocco ----

    [Fact]
    public async Task A_block_changed_by_both_keeps_both_changes()
    {
        await _pc.EditAsync(200, async db => (await db.Blocks.SingleAsync(b => b.Id == Set)).Name = "Giro");
        await _phone.EditAsync(210, async db =>
        {
            var block = await db.Blocks.SingleAsync(b => b.Id == Set);
            (block.RepeatKind, block.RepeatCount) = (BlockRepeat.Usual, 4);
        });
        await _pc.At(220).Content().UpdateElementAsync(Reps.Id, e => e.Name = "Volte");
        await _phone.At(230).Content().UpdateElementAsync(Reps.Id, e => e.Name = "Reps");

        await SettleAsync(Both);

        foreach (var d in Both)
        {
            var block = (await d.Content().GetAsync(_bench.Id)).Blocks.Single();
            (block.Name, block.Repeat, block.RepeatCount, block.Elements[1].Name).Should().Be(("Giro", BlockRepeat.Usual, 4, "Reps"), d.Name);
        }
    }

    [Fact]
    public async Task The_same_block_added_to_the_same_habit_is_there_once()
    {
        await _pc.At(200).Library().AddToHabitAsync(_squat.Id, Set);
        await _phone.At(210).Library().AddToHabitAsync(_squat.Id, Set);
        await _phone.At(220).Recordings().RecordAsync(Sets(_squat.Id, Set, 100));

        await SettleAsync(Both);

        await AssertContentAsync(_squat.Id, "Peso", "Ripetizioni");
        foreach (var d in Both) (await d.Recordings().ListAsync(_squat.Id, new DateOnly(2027, 1, 2), new DateOnly(2027, 1, 2))).Should().ContainSingle(d.Name);
    }

    /// <summary>L'ultima abitudine che usava il blocco se ne va dal PC; sul telefono il blocco era già in un'altra, coi suoi pesi.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_block_purged_with_its_last_habit_stays_if_the_other_device_uses_it_elsewhere(bool phoneFirst)
    {
        await _phone.At(200).Library().AddToHabitAsync(_squat.Id, Set);
        var record = await _phone.At(210).Recordings().RecordAsync(Sets(_squat.Id, Set, 100, 110));
        await _pc.At(300).Trash().PurgeSubtreeAsync(_bench.Id);

        if (phoneFirst) await _phone.SendAsync(_pc);
        else await _pc.SendAsync(_phone);
        await SettleAsync(Both);

        await AssertContentAsync(_squat.Id, "Peso", "Ripetizioni");
        foreach (var d in Both)
        {
            (await d.Recordings().GetAsync(record))!.What.Rounds.Select(r => r.Values.Single().Number).Should().Equal([100m, 110m], d.Name);
            (await d.QueryAsync(db => db.HabitNodes.IgnoreQueryFilters().CountAsync())).Should().Be(1, "la panca se n'è andata davvero");
        }
    }

    [Fact]
    public async Task A_block_taken_out_of_the_library_here_and_used_there_is_in_the_library()
    {
        await _pc.At(200).Library().RemoveFromHabitAsync(_bench.Id, Set);
        await _pc.SendAsync(_phone);
        await _pc.At(300).Library().RemoveFromLibraryAsync(Set);
        await _phone.At(290).Library().AddToHabitAsync(_squat.Id, Set);

        await SettleAsync(Both);

        await AssertContentAsync(_squat.Id, "Peso", "Ripetizioni");
        foreach (var d in Both) (await d.Library().ListLibraryAsync()).Should().ContainSingle(d.Name).Which.Habits.Should().Be(1);
    }

    /// <summary>Tolto dalla libreria dopo che l'ultima abitudine l'aveva lasciato, o mentre quella è nel cestino: nessuno lo usa, e resta fuori.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_block_out_of_the_library_that_no_living_habit_uses_stays_out(bool habitInTheTrash)
    {
        if (habitInTheTrash) await _pc.EditAsync(200, async db => (await db.HabitNodes.SingleAsync(n => n.Id == _bench.Id)).DeletedAt = DateTime.UnixEpoch);
        else await _pc.At(200).Library().RemoveFromHabitAsync(_bench.Id, Set);
        await _pc.EditAsync(300, async db => (await db.Blocks.SingleAsync(b => b.Id == Set)).RemovedAt = DateTime.UnixEpoch);

        await SettleAsync(Both);

        foreach (var d in Both) (await d.QueryAsync(db => db.Blocks.SingleAsync(b => b.Id == Set))).RemovedAt.Should().NotBeNull(d.Name);
    }

    /// <summary>Una scala dell'utente cancellata qui perché nessuno la usava, e usata là nel frattempo.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_scale_deleted_here_stays_if_it_is_used_there(bool phoneFirst)
    {
        var scale = Guid.NewGuid();
        await _pc.EditAsync(200, db =>
        {
            db.ScaleTemplates.Add(new ScaleTemplate { Id = scale, Code = "mia", Name = "Mia", MinValue = 1, MaxValue = 3 });
            db.ScaleAnchors.Add(new ScaleAnchor { Id = Guid.NewGuid(), ScaleTemplateId = scale, Value = 1, Label = "poco" });
        });
        await _pc.SendAsync(_phone);
        var taste = Field.Rating("Gusto", scale);
        await _phone.EditAsync(300, db => { db.AddField(_squat.Id, taste); });
        var record = await _phone.At(310).Recordings().RecordAsync(new Recording(_squat.Id, Noon, false, null, [new(taste.Id, 2)], []));
        await _pc.EditAsync(400, async db =>
        {
            await db.ScaleAnchors.Where(a => a.ScaleTemplateId == scale).ExecuteDeleteAsync();
            await db.ScaleTemplates.Where(s => s.Id == scale).ExecuteDeleteAsync();
        });

        if (phoneFirst) await _phone.SendAsync(_pc);
        else await _pc.SendAsync(_phone);
        await SettleAsync(Both);

        await AssertContentAsync(_squat.Id, "Gusto");
        foreach (var d in Both)
        {
            (await d.Recordings().GetAsync(record))!.What.Values.Single().Number.Should().Be(2, d.Name);
            (await d.QueryAsync(db => db.ScaleAnchors.Where(a => a.ScaleTemplateId == scale).Select(a => a.Label).ToListAsync())).Should().Equal("poco");
        }
    }

    /// <summary>Resta perché è usata, non perché l'abbia cambiata qualcuno: il nome nuovo dato su un terzo dispositivo vale ancora.</summary>
    [Fact]
    public async Task A_scale_that_stays_because_it_is_used_keeps_the_name_given_elsewhere()
    {
        var scale = Guid.NewGuid();
        await using var tablet = new SyncDevice("tablet");
        await _pc.EditAsync(200, db => { db.ScaleTemplates.Add(new ScaleTemplate { Id = scale, Code = "mia", Name = "Mia", MinValue = 1, MaxValue = 3 }); });
        await _pc.SendAsync(_phone, tablet);
        await _phone.EditAsync(300, db => { db.AddField(_squat.Id, Field.Rating("Gusto", scale)); });
        await tablet.EditAsync(310, async db => (await db.ScaleTemplates.SingleAsync(s => s.Id == scale)).Name = "Nostra");
        await _pc.EditAsync(400, db => db.ScaleTemplates.Where(s => s.Id == scale).ExecuteDeleteAsync());

        await SettleAsync(_pc, _phone, tablet);

        (await _pc.QueryAsync(db => db.ScaleTemplates.SingleAsync(s => s.Id == scale))).Name.Should().Be("Nostra");
    }

    /// <summary>Nessuno la usa da nessuna parte: cancellata è cancellata.</summary>
    [Fact]
    public async Task A_scale_nobody_uses_goes_everywhere()
    {
        var scale = Guid.NewGuid();
        await _pc.EditAsync(200, db => db.ScaleTemplates.Add(new ScaleTemplate { Id = scale, Code = "mia", Name = "Mia", MinValue = 1, MaxValue = 3 }));
        await _pc.SendAsync(_phone);
        await _pc.EditAsync(300, db => db.ScaleTemplates.Where(s => s.Id == scale).ExecuteDeleteAsync());

        await SettleAsync(Both);

        foreach (var d in Both) (await d.QueryAsync(db => db.ScaleTemplates.AnyAsync(s => s.Id == scale))).Should().BeFalse(d.Name);
    }

    // ---- tolto qui, usato là ----

    [Fact]
    public async Task A_value_recorded_on_an_element_taken_away_meanwhile_is_there()
    {
        await _pc.At(200).Content().RemoveElementAsync(Mood.Id);
        var record = await _phone.At(300).Recordings().RecordAsync(new Recording(_bench.Id, Noon, false, null, [new(Mood.Id, 8)], []));

        await SettleAsync(Both);

        foreach (var d in Both) (await d.Recordings().GetAsync(record))!.What.Values.Should().ContainSingle(d.Name).Which.Number.Should().Be(8);
        await AssertContentAsync(_bench.Id, "Peso", "Ripetizioni");
    }

    /// <summary>Come fa chi lo toglie da solo: l'obiettivo su ciò che non c'è più si chiude.</summary>
    [Theory]
    [InlineData("elemento")]
    [InlineData("blocco")]
    [InlineData("elemento del blocco")]
    public async Task A_goal_made_there_on_something_taken_away_here_is_closed(string on)
    {
        if (on == "elemento") await _pc.At(200).Content().RemoveElementAsync(Mood.Id);
        else await _pc.At(200).Library().RemoveFromHabitAsync(_bench.Id, Set);
        await _phone.EditAsync(300, db => { db.AddGoal(_bench.Id, 50, on == "blocco" ? null : on == "elemento" ? Mood.Id : Kilos.Id, g => g.BlockId = on == "blocco" ? Set : null); });

        await SettleAsync(Both);

        foreach (var d in Both)
        {
            var goal = await d.QueryAsync(db => db.Goals.AsNoTracking().SingleAsync());
            (goal.IsClosed, goal.ClosedAt is not null).Should().Be((true, true), d.Name);
        }
    }

    /// <summary>L'obiettivo era nato prima: si chiude quando la cosa se n'è andata, non appena nato.</summary>
    [Fact]
    public async Task The_goal_closes_when_the_thing_went_away()
    {
        await _phone.EditAsync(210, db => { db.AddGoal(_bench.Id, 50, Mood.Id); });
        await _pc.At(300).Content().RemoveElementAsync(Mood.Id);

        await SettleAsync(Both);

        foreach (var d in Both)
        {
            (await d.QueryAsync(db => db.Database.SqlQueryRaw<string>("SELECT closed_at AS Value FROM goals").SingleAsync()))
                .Should().Be("1970-01-01 00:00:00.301", "scritto come lo scrive l'app, o due testi diversi direbbero la stessa ora");
        }
    }

    /// <summary>Un obiettivo su ciò che c'è, o sulle volte, resta com'è; e anche quello su un blocco tolto da un'altra abitudine.</summary>
    [Fact]
    public async Task Goals_on_what_is_there_stay_open()
    {
        await _pc.At(200).Library().AddToHabitAsync(_squat.Id, Set);
        await _pc.SendAsync(_phone);
        await _pc.At(300).Library().RemoveFromHabitAsync(_squat.Id, Set);
        await _phone.EditAsync(400, db =>
        {
            db.AddGoal(_bench.Id, 1, Mood.Id);
            db.AddGoal(_bench.Id, 2, Kilos.Id);
            db.AddGoal(_bench.Id, 3, null, g => g.BlockId = Set);
            db.AddGoal(_bench.Id, 4);
        });

        await SettleAsync(Both);

        foreach (var d in Both) (await d.QueryAsync(db => db.Goals.CountAsync(g => !g.IsClosed))).Should().Be(4, d.Name);
    }

    /// <summary>Staccato qui, l'obiettivo fatto là sul blocco di prima continua sulla copia, come quelli che c'erano già.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_goal_made_there_on_a_block_detached_here_moves_to_the_copy(bool onTheBlock)
    {
        var mine = await _pc.At(200).Library().DetachAsync(_bench.Id, Set);
        await _phone.EditAsync(300, db => { db.AddGoal(_bench.Id, 50, onTheBlock ? null : Kilos.Id, g => g.BlockId = onTheBlock ? Set : null); });

        await SettleAsync(Both);

        foreach (var d in Both)
        {
            var copy = (await d.Content().GetAsync(_bench.Id)).Blocks.Single();
            copy.Id.Should().Be(mine);
            var goal = await d.QueryAsync(db => db.Goals.AsNoTracking().SingleAsync());
            (goal.IsClosed, goal.BlockId, goal.ElementId).Should().Be((false, onTheBlock ? mine : null, onTheBlock ? null : copy.Elements.Single(e => e.Name == "Peso").Id), d.Name);
        }
    }

    /// <summary>Anche la linea di un grafico segue la copia; se non c'è una copia resta dov'è, sui valori di prima.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_chart_line_made_there_on_a_block_gone_from_here_follows_the_copy_if_there_is_one(bool detached)
    {
        if (detached) await _pc.At(200).Library().DetachAsync(_bench.Id, Set);
        else await _pc.At(200).Library().RemoveFromHabitAsync(_bench.Id, Set);
        await _phone.EditAsync(300, db =>
        {
            var chart = new Chart { Id = Guid.NewGuid(), Name = "Pesi", ChartType = "line", ConfigJson = "{}" };
            db.Charts.Add(chart);
            db.AddChartLine(chart.Id, _bench.Id, Kilos.Id);
        });

        await SettleAsync(Both);

        foreach (var d in Both)
        {
            var line = await d.QueryAsync(db => db.ChartSeries.SingleAsync());
            var copy = (await d.Content().GetAsync(_bench.Id)).Blocks.SingleOrDefault();
            line.ElementId.Should().Be(detached ? copy!.Elements.Single(e => e.Name == "Peso").Id : Kilos.Id, d.Name);
        }
    }

    /// <summary>Staccato due volte: si va avanti finché c'è una copia che sta ancora nell'abitudine.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_goal_follows_the_copy_of_the_copy(bool thenTakenAway)
    {
        var first = await _pc.At(200).Library().DetachAsync(_bench.Id, Set);
        var second = await _pc.At(210).Library().DetachAsync(_bench.Id, first);
        if (thenTakenAway) await _pc.At(220).Library().RemoveFromHabitAsync(_bench.Id, second);
        await _phone.EditAsync(300, db => { db.AddGoal(_bench.Id, 50, null, g => g.BlockId = Set); });

        await SettleAsync(Both);

        foreach (var d in Both)
        {
            var goal = await d.QueryAsync(db => db.Goals.SingleAsync());
            (goal.BlockId, goal.IsClosed).Should().Be(thenTakenAway ? (Set, true) : (second, false), d.Name);
        }
    }

    /// <summary>Nella copia quell'elemento non c'è più: non c'è dove continuare.</summary>
    [Fact]
    public async Task A_goal_on_an_element_gone_from_the_copy_is_closed()
    {
        await _pc.At(200).Library().DetachAsync(_bench.Id, Set);
        await _pc.At(210).Content().RemoveElementAsync((await _pc.Content().GetAsync(_bench.Id)).Blocks.Single().Elements.Single(e => e.Name == "Peso").Id);
        await _phone.EditAsync(300, db => { db.AddGoal(_bench.Id, 50, Kilos.Id); });

        await SettleAsync(Both);

        foreach (var d in Both)
        {
            var goal = await d.QueryAsync(db => db.Goals.SingleAsync());
            (goal.ElementId, goal.IsClosed).Should().Be((Kilos.Id, true), d.Name);
        }
    }

    /// <summary>La copia è di un'altra abitudine: lì l'obiettivo non c'entra, e si chiude.</summary>
    [Fact]
    public async Task A_goal_does_not_move_to_the_copy_of_another_habit()
    {
        await _pc.At(200).Library().AddToHabitAsync(_squat.Id, Set);
        await _pc.SendAsync(_phone);
        await _pc.At(300).Library().DetachAsync(_squat.Id, Set);
        await _pc.At(310).Library().RemoveFromHabitAsync(_bench.Id, Set);
        await _phone.EditAsync(400, db => { db.AddGoal(_bench.Id, 50, null, g => g.BlockId = Set); });

        await SettleAsync(Both);

        foreach (var d in Both)
        {
            var goal = await d.QueryAsync(db => db.Goals.SingleAsync());
            (goal.BlockId, goal.IsClosed).Should().Be((Set, true), d.Name);
        }
    }

    /// <summary>Staccato da tutti e due, due copie; una poi se ne va: l'obiettivo di un terzo passa a quella rimasta.</summary>
    [Fact]
    public async Task Of_two_copies_the_goal_follows_the_one_still_there()
    {
        await using var tablet = new SyncDevice("tablet");
        await tablet.MergeAsync(await _pc.WriteFileAsync());
        Guid[] copies = [await _pc.At(200).Library().DetachAsync(_bench.Id, Set), await _phone.At(210).Library().DetachAsync(_bench.Id, Set)];
        await CrossAsync(Both);
        copies = [.. copies.OrderBy(c => c.ToString(), StringComparer.Ordinal)];
        await _pc.At(300).Library().RemoveFromHabitAsync(_bench.Id, copies[0]);
        await tablet.EditAsync(400, db => { db.AddGoal(_bench.Id, 50, null, g => g.BlockId = Set); });

        await SettleAsync(_pc, _phone, tablet);

        var goal = await _pc.QueryAsync(db => db.Goals.SingleAsync());
        (goal.BlockId, goal.IsClosed).Should().Be((copies[1], false));
    }

    // ---- «Da quanto va avanti» sta da solo (C7) ----

    [Theory]
    [InlineData(200, 210, true)]
    [InlineData(210, 200, false)]
    public async Task Elapsed_and_a_quantity_added_together_the_first_one_stays(long elapsedAt, long quantityAt, bool elapsedStays)
    {
        var steps = Field.Number("Passi");
        var clock = await _pc.At(elapsedAt).Content().AddElementAsync(_squat.Id, Elapsed());
        await _phone.EditAsync(quantityAt, db => { db.AddField(_squat.Id, steps, 1); });
        await _phone.EditAsync(quantityAt + 1, db => { db.AddGoal(_squat.Id, 1000, steps.Id); });
        // Cambiarli dopo non cambia chi c'era prima.
        await (elapsedStays ? _pc : _phone).At(400).Content().UpdateElementAsync(elapsedStays ? clock : steps.Id, e => e.Name = "Rinominato");

        await SettleAsync(Both);

        foreach (var d in Both)
        {
            (await d.Content().GetAsync(_squat.Id)).InOrder().Select(e => (e.Id, e.Name)).Should().Equal([(elapsedStays ? clock : steps.Id, "Rinominato")], d.Name);
            var gone = (await d.QueryAsync(db => db.Elements.Where(e => e.HabitNodeId == _squat.Id).ToListAsync())).Should().HaveCount(2, "tolto non è cancellato").And.Subject.Single(e => e.RemovedAt != null);
            gone.UpdatedAtMs.Should().Be(401, "dopo tutto quello che si è visto, o il file di un altro lo rimetterebbe");
            (await d.QueryAsync(db => db.Goals.SingleAsync())).IsClosed.Should().Be(elapsedStays, d.Name);
        }
    }

    [Theory]
    [InlineData(200, 210, true)]
    [InlineData(210, 200, false)]
    public async Task Elapsed_and_a_block_added_together_the_first_one_stays(long elapsedAt, long blockAt, bool elapsedStays)
    {
        await _pc.At(elapsedAt).Content().AddElementAsync(_squat.Id, Elapsed("Da allora"));
        await _phone.At(blockAt).Library().AddToHabitAsync(_squat.Id, Set);
        // Spostarlo dopo non cambia chi c'era prima.
        await _phone.EditAsync(400, async db => (await db.HabitBlocks.SingleAsync(l => l.HabitNodeId == _squat.Id)).SortOrder = 5);

        await SettleAsync(Both);

        if (elapsedStays) await AssertContentAsync(_squat.Id, "Da allora");
        else await AssertContentAsync(_squat.Id, "Peso", "Ripetizioni");
        await AssertContentAsync(_bench.Id, "Energia", "Peso", "Ripetizioni");
    }

    /// <summary>Se c'erano già due cose, se ne va solo l'ultima arrivata.</summary>
    [Fact]
    public async Task Elapsed_added_after_two_other_things_goes_alone()
    {
        await _pc.EditAsync(200, db => { db.AddField(_squat.Id, Field.Number("Uno"), 1); });
        await _pc.EditAsync(205, db => { db.AddField(_squat.Id, Field.Number("Due"), 2); });
        await _phone.At(210).Content().AddElementAsync(_squat.Id, Elapsed("Da allora"));

        await SettleAsync(Both);

        await AssertContentAsync(_squat.Id, "Uno", "Due");
    }

    [Fact]
    public async Task Two_elapsed_added_together_become_one()
    {
        await _pc.At(200).Content().AddElementAsync(_squat.Id, Elapsed("Prima"));
        await _phone.At(210).Content().AddElementAsync(_squat.Id, Elapsed("Dopo"));

        await SettleAsync(Both);

        await AssertContentAsync(_squat.Id, "Prima");
    }

    /// <summary>Nello stesso istante non c'è un prima: i due dispositivi devono comunque scegliere la stessa.</summary>
    [Fact]
    public async Task Two_elapsed_added_at_the_same_instant_the_lowest_id_stays()
    {
        foreach (var d in Both) await d.At(200).Content().AddElementAsync(_squat.Id, Elapsed(d.Name));

        await SettleAsync(Both);

        var clocks = await _pc.QueryAsync(db => db.Elements.IgnoreQueryFilters().Where(e => e.HabitNodeId == _squat.Id).ToListAsync());
        clocks.Should().HaveCount(2);
        clocks.Single(e => e.RemovedAt == null).Id.Should().Be(clocks.MinBy(e => e.Id.ToString(), StringComparer.Ordinal)!.Id);
    }

    /// <summary>Con una cosa già tolta accanto non c'è niente da riparare.</summary>
    [Fact]
    public async Task Elapsed_in_place_of_something_taken_away_is_fine()
    {
        await _pc.EditAsync(200, async db =>
        {
            (await db.Elements.SingleAsync(e => e.Id == Mood.Id)).RemovedAt = DateTime.UnixEpoch;
            (await db.HabitBlocks.SingleAsync(l => l.HabitNodeId == _bench.Id)).RemovedAt = DateTime.UnixEpoch;
        });
        await _pc.At(300).Content().AddElementAsync(_bench.Id, Elapsed("Da allora"));

        (await _phone.MergeAsync(await _pc.WriteFileAsync())).Repaired.Should().Be(0);

        await SettleAsync(Both);
        await AssertContentAsync(_bench.Id, "Da allora");
    }
}
