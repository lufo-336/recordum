using System.Globalization;
using System.Text.Json.Nodes;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Recordum.Core.Content;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Data;
using Recordum.Presentation.ViewModels.Workspace;
using Recordum.UI.Tests.Fixtures;
using Recordum.UI.Views.HabitEditor;
using Xunit;
using static Recordum.UI.Tests.HabitEditor.EditorPaneTests;

namespace Recordum.UI.Tests.HabitEditor;

/// <summary>Configura salva appena un valore cambia, quindi una casella che ne cambia uno mostrandosi scrive nei dati di chi
/// voleva solo guardare. È già successo (<c>4d01f9c</c>), e nel creatore la casella nascosta delle unità cancellava i litri di un
/// modello. Qui ogni riga si apre su abitudini con i valori più insoliti, anche quelli che l'app oggi non fa scegliere.</summary>
public class OpeningConfiguraWritesNothingTests
{
    /// <summary>Le tabelle da guardare e come ci si trova l'abitudine; quello che sta in un blocco è anche suo.</summary>
    private static readonly (string Table, string Where)[] Tables =
    [
        ("habit_nodes", "id = @id"), ("habit_configs", "habit_node_id = @id"), ("habit_config_histories", "habit_node_id = @id"),
        ("elements", "habit_node_id = @id OR block_id IN (SELECT block_id FROM habit_blocks WHERE habit_node_id = @id)"),
        ("habit_blocks", "habit_node_id = @id"), ("blocks", "id IN (SELECT block_id FROM habit_blocks WHERE habit_node_id = @id)"),
        ("goals", "habit_node_id = @id"), ("habit_node_tags", "habit_node_id = @id"),
    ];

    [AvaloniaTheory]
    [InlineData("Counter")] [InlineData("Session")] [InlineData("Action")] [InlineData("State")]
    [InlineData("Journal")] [InlineData("Resistance")] [InlineData("Group")]
    public async Task Opening_every_row_writes_nothing(string kind)
    {
        using var culture = TestCulture.Pin();
        var id = await SeedAsync(kind);
        var before = await DumpAsync(id);
        before.Should().HaveCountGreaterThan(1, "il confronto deve avere qualcosa da confrontare");

        var o = await OpenAsync(id);
        (o.Window.Width, o.Window.Height) = (1400, 1100);
        try
        {
            OpenEveryRow(await OpenConfiguraAsync(o));
            await SettleAsync();
            // Chiudere la colonna smonta le stesse caselle: neanche quello deve scrivere.
            o.Vm.Workspace.ActiveSubjectTab!.Screen.IsConfiguraOpen = false;
            PrivateDbHost.Pump();
            await Task.Delay(100);
            var after = await DumpAsync(id);
            string.Join('\n', Changes(before, after)).Should().BeEmpty("aprire e chiudere Configura non è una modifica");
        }
        finally { o.Window.Close(); }
    }

    /// <summary>Cambiare scheda smonta le caselle di un'abitudine e monta quelle dell'altra, avanti e indietro.</summary>
    [AvaloniaTheory]
    [InlineData("Counter", "Session")] [InlineData("Journal", "Resistance")] [InlineData("Group", "State")]
    public async Task Passing_between_two_open_habits_writes_in_neither(string first, string second)
    {
        using var culture = TestCulture.Pin();
        var (a, b) = (await SeedAsync(first), await SeedAsync(second));
        var before = (A: await DumpAsync(a), B: await DumpAsync(b));

        var o = await OpenAsync(a);
        (o.Window.Width, o.Window.Height) = (1400, 1100);
        try
        {
            OpenEveryRow(await OpenConfiguraAsync(o));
            await SettleAsync();
            await o.Vm.Workspace.OpenSubjectAsync(b, second == "Group" ? WorkspaceTabKind.Group : WorkspaceTabKind.Habit, "Seconda", pin: true);
            OpenEveryRow(await OpenConfiguraAsync(o));
            await SettleAsync();
            o.Vm.Workspace.Tabs.Should().HaveCount(2);
            for (var i = 0; i < 4; i++)
            {
                o.Vm.Workspace.ActivateTab(o.Vm.Workspace.Tabs[i % 2]);
                PrivateDbHost.Pump();
                OpenEveryRow(o.Window.GetVisualDescendants().OfType<EditorPane>().Single());
                await SettleAsync();
            }
            string.Join('\n', Changes(before.A, await DumpAsync(a))).Should().BeEmpty("la prima abitudine si è solo guardata");
            string.Join('\n', Changes(before.B, await DumpAsync(b))).Should().BeEmpty("la seconda abitudine si è solo guardata");
        }
        finally { o.Window.Close(); }
    }

    private static void OpenEveryRow(EditorPane pane)
    {
        foreach (var row in pane.GetVisualDescendants().OfType<ConfigRow>().Where(r => r.IsVisible).ToList()) row.IsOpen = true;
        PrivateDbHost.Pump();
    }

    private static async Task SettleAsync()
    {
        for (var i = 0; i < 4; i++)
        {
            await Task.Delay(40);
            PrivateDbHost.Pump();
        }
    }

    private static async Task<Guid> SeedAsync(string kind)
    {
        var node = kind == "Group" ? NodeType.Group : NodeType.Habit;
        var type = kind == "Session" ? HabitType.Counter : kind == "Group" ? HabitType.Action : Enum.Parse<HabitType>(kind);
        var id = await CreateAsync($"Sola lettura {kind} {Guid.NewGuid():N}", node, type);
        using var scope = Host.Provider.CreateScope();
        await using var db = await scope.ServiceProvider.GetRequiredService<IDbContextFactory<RecordumDbContext>>().CreateDbContextAsync();
        var units = await db.UnitsOfMeasure.ToDictionaryAsync(u => u.Code, u => u.Id);
        var scale = (await db.ScaleTemplates.FirstAsync(s => s.Code == "mood-5")).Id;
        var config = await db.HabitConfigs.SingleOrDefaultAsync(c => c.HabitNodeId == id);
        if (config is null) db.HabitConfigs.Add(config = new() { Id = Guid.NewGuid(), HabitNodeId = id });
        db.Elements.RemoveRange(await db.Elements.Where(e => e.HabitNodeId == id && e.IsCounted).ToListAsync());
        Element Field(string? name, ElementKind kind, int order, Guid? unit = null, Guid? scaleId = null, bool decimals = false, Block? block = null)
        {
            var e = new Element { Id = Guid.NewGuid(), HabitNodeId = block is null ? id : null, BlockId = block?.Id, Name = name, Kind = kind, SortOrder = order, UnitOfMeasureId = unit, ScaleTemplateId = scaleId, HasDecimals = decimals };
            db.Elements.Add(e);
            return e;
        }
        Block Block(string name, BlockRepeat repeat, int? count, int order, bool removed = false)
        {
            var block = new Block { Id = Guid.NewGuid(), Name = name, RepeatKind = repeat, RepeatCount = count };
            db.HabitBlocks.Add(new HabitBlock { HabitNodeId = id, Block = block, BlockId = block.Id, SortOrder = order, RemovedAt = removed ? DateTime.UnixEpoch : null });
            return block;
        }
        void Goal(GoalPeriodType period, Guid? metric, decimal target = 2.5m, int? days = null, DateOnly? from = null, DateOnly? to = null) =>
            db.Goals.Add(new Goal { Id = Guid.NewGuid(), HabitNodeId = id, Name = "Obiettivo mio", ElementId = metric, TargetValue = target,
                PeriodType = period, RollingDays = days, PeriodStart = from, PeriodEnd = to, CreatedAt = DateTime.UnixEpoch });

        // Valori che nessuna schermata fa più scegliere, ma che un database di oggi può avere.
        (config.StreakToleranceMinutes, config.NoteMarkerColor, config.AiDataSharing) = (90, "#123456", AiDataSharing.LocalOnly);
        switch (kind)
        {
            case "Counter":
                Field("Litri", ElementKind.Quantity, 0, units["l"], decimals: true);
                Field("Durata coi chili", ElementKind.Time, 1, units["kg"]);
                Field("Durata", ElementKind.Time, 2, units["minutes"]);
                var counted = Field("Pagine", ElementKind.Quantity, 3);
                Field("Fatica", ElementKind.Rating, 4, scaleId: scale);
                Goal(GoalPeriodType.Fixed, counted.Id, from: new DateOnly(2026, 1, 1), to: new DateOnly(2026, 6, 30));
                (config.ScheduleType, config.ScheduleMonthlyDaysJson) = (ScheduleType.Monthly, "[1,15]");
                (config.StreakMode, config.StreakRecovery) = (StreakMode.Both, StreakRecovery.Retroactive);
                Field(null, ElementKind.Time, 7);   // il tempo della sessione, dopo i campi invece che prima
                Field("Giro di ieri", ElementKind.Time, 0, block: Block("Giri messi da parte", BlockRepeat.Free, null, 8, removed: true));
                (config.Repeatable, config.SeriesLabelsJson) = (true, "[\"Notte\",\"Pisolino\"]");
                break;
            case "Session":
                Field("Ripetizioni", ElementKind.Quantity, 0);
                Goal(GoalPeriodType.Rolling, null, days: 30);
                var rounds = Block("Scatti e pause", BlockRepeat.Usual, 3, 5);
                Field("Scatto", ElementKind.Time, 5, block: rounds);
                Field("Pausa", ElementKind.Time, 9, units["minutes"], block: rounds);
                Field("Carico", ElementKind.Quantity, 0, units["kg"], decimals: true, block: Block("Serie", BlockRepeat.Once, null, 6));
                break;
            case "Action":
                (config.ScheduleType, config.StreakMode, config.StreakRecovery) = (ScheduleType.Custom, StreakMode.Occurrences, StreakRecovery.Manual);
                Goal(GoalPeriodType.Open, null, target: 100);
                break;
            case "State":
                Field("Umore", ElementKind.Rating, 0, scaleId: scale);
                (config.ScheduleType, config.ScheduleEveryXDays, config.StreakRecovery) = (ScheduleType.EveryXDays, 3, StreakRecovery.GraceDay);
                break;
            case "Journal":
                (config.ScheduleType, config.ScheduleDaysJson) = (ScheduleType.SpecificDays, "[\"Mon\",\"Thu\"]");
                (await db.HabitNodes.SingleAsync(n => n.Id == id)).UiPrefsJson =
                    "{\"keyFigure\":\"sessions\",\"journalGesture\":\"Diary\"}";
                break;
            case "Resistance":
                Goal(GoalPeriodType.Rolling, null, days: 7);
                (config.ScheduleType, config.ScheduleWeeklyTarget) = (ScheduleType.WeeklyX, 4);
                break;
            case "Group":
                // Un traguardo di due giorni e mezzo «ogni giorno», quattro abitudini chieste e l'unica scelta non è più qui.
                Goal(GoalPeriodType.Rolling, null, days: 1);
                var goal = db.Goals.Local.Single();
                (goal.RequiredCount, goal.CountedHabitsJson) = (4, Recordum.Core.Services.GroupGoalRule.WriteHabits([Guid.NewGuid()]));
                (config.ScheduleType, config.StreakMode) = (ScheduleType.Daily, StreakMode.Weekly);
                break;
        }
        await db.SaveChangesAsync();
        return id;
    }

    // Riga per riga e colonna per colonna, così un rosso dice che cosa è stato scritto. Le colonne aperte della schermata si
    // ricordano sull'abitudine (ui_prefs_json › openColumns): è l'unica scrittura che aprire e chiudere Configura deve fare, e
    // con lei cambia l'ora della riga dell'abitudine.
    private static List<string> Changes(List<string> before, List<string> after)
    {
        if (before.Count != after.Count) return [$"righe: {before.Count} prima, {after.Count} dopo", .. after.Except(before)];
        return [.. before.Zip(after).SelectMany(p => p.First.Split(" | ").Zip(p.Second.Split(" | "))
            .Where(c => c.First != c.Second && !(p.First.StartsWith("habit_nodes", StringComparison.Ordinal) && c.First.StartsWith("updated_at", StringComparison.Ordinal)))
            .Select(c => $"{p.First.Split(':')[0]}: {c.First} → {c.Second}"))];
    }

    // Le righe dell'abitudine così come stanno nel file, updated_at_ms compreso: anche riscrivere lo stesso valore è una scrittura.
    private static async Task<List<string>> DumpAsync(Guid id)
    {
        using var scope = Host.Provider.CreateScope();
        await using var db = await scope.ServiceProvider.GetRequiredService<IDbContextFactory<RecordumDbContext>>().CreateDbContextAsync();
        await db.Database.OpenConnectionAsync();
        List<string> rows = [];
        foreach (var (table, where) in Tables)
        {
            await using var cmd = db.Database.GetDbConnection().CreateCommand();
#pragma warning disable CA2100 // nomi di tabella fissi di questo test
            cmd.CommandText = $"SELECT * FROM {table} WHERE {where.Replace("@id", $"'{id.ToString("D").ToUpperInvariant()}'", StringComparison.Ordinal)} ORDER BY 1, 2";
#pragma warning restore CA2100
            await using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync())
                rows.Add(table + ": " + string.Join(" | ", Enumerable.Range(0, r.FieldCount).Select(i => $"{r.GetName(i)}={Text(r.GetName(i), r.GetValue(i))}")));
        }
        return rows;

        static string? Text(string column, object value)
        {
            var text = Convert.ToString(value, CultureInfo.InvariantCulture);
            if (column != "ui_prefs_json" || string.IsNullOrEmpty(text)) return text;
            var prefs = JsonNode.Parse(text)!.AsObject();
            prefs.Remove("openColumns");
            return prefs.Count == 0 ? string.Empty : prefs.ToJsonString();
        }
    }
}
