using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Abstractions.Services.Dtos;
using Recordum.Data.Services;
using Recordum.Data.Services.Queries;
using Recordum.Data.Tests.Fixtures;
using Recordum.TestKit;

namespace Recordum.Data.Tests.Recordings;

/// <summary>Un database in cui si registra come fa l'app, e si legge la riga che ne è uscita.</summary>
internal sealed class RecordingDb : IAsyncDisposable
{
    /// <summary>Le 10 del 18 agosto, due ore avanti su UTC.</summary>
    public static readonly DateTimeOffset Ten = new(2026, 8, 18, 10, 0, 0, TimeSpan.FromHours(2));

    public static readonly DateOnly Today = new(2026, 8, 18);

    private static readonly TimeZoneInfo Plus2 = TimeZoneInfo.CreateCustomTimeZone("Test+2", TimeSpan.FromHours(2), "Test+2", "Test+2");

    public RecordingDb()
    {
        Clock = new FakeClock(Ten, Plus2);
        Fx = new DbFixture(Clock);
        Recordings = new RecordingService(Fx.Factory, Bus, Fx.ResetTimes);
        Completions = new CompletionService(Fx.Factory, Clock, NullLogger<CompletionService>.Instance, Bus, Fx.ResetTimes);
        Timers = new ActiveTimerService(Fx.Factory, Clock, Completions, Bus);
    }

    public FakeClock Clock { get; }
    public DbFixture Fx { get; }
    public RecordingEventBus Bus { get; } = new();
    public RecordingService Recordings { get; }
    public CompletionService Completions { get; }
    public ActiveTimerService Timers { get; }

    public async Task<SeededHabit> AddAsync(HabitRecipe recipe)
    {
        var habit = default(SeededHabit);
        await WriteAsync(db => habit = recipe.AddTo(db));
        return habit!;
    }

    public async Task WriteAsync(Action<RecordumDbContext> write)
    {
        await using var db = await Fx.Factory.CreateDbContextAsync();
        write(db);
        await db.SaveChangesAsync();
    }

    public async Task<T> ReadAsync<T>(Func<RecordumDbContext, Task<T>> read)
    {
        await using var db = await Fx.Factory.CreateDbContextAsync();
        return await read(db);
    }

    public Old.Completion Draft(SeededHabit habit, DateTimeOffset? at = null) =>
        new() { HabitNodeId = habit.Id, CompletedAt = (at ?? Clock.UtcNow).UtcDateTime, CompletedAtMs = (at ?? Clock.UtcNow).ToUnixTimeMilliseconds() };

    public static Old.CompletionValue Number(Guid field, decimal value) => new() { MetricDefinitionId = field, ValueDecimal = value };

    /// <summary>Tutto quello che c'è nelle tre tabelle, una riga per registrazione: <c>ora etichetta «nota» | valori sciolti | giro: valori</c>. Un valore è
    /// <c>elemento=numero</c>, o <c>elemento=secondi s ora-ora pausa</c>; un elemento senza nome si chiama con la sua specie.</summary>
    public async Task<string[]> SavedAsync()
    {
        await using var db = await Fx.Factory.CreateDbContextAsync();
        var rows = await db.Completions.AsNoTracking().Include(c => c.Rounds).ThenInclude(r => r.Block).Include(c => c.Values).ThenInclude(v => v.Element)
            .OrderBy(c => c.CompletedAtMs).ToListAsync();
        return [.. rows.Select(c =>
        {
            var head = string.Join(' ', new[] { At(c.CompletedAtMs, "MM-dd HH:mm:ss.fff"), c.IsRetroactive ? "dopo" : null, c.Label, c.Notes is { } note ? $"«{note}»" : null }.OfType<string>());
            var places = c.Rounds.OrderBy(r => r.RoundIndex).Select(r => $"{r.Block.Name} {r.RoundIndex}: {Text(c.Values.Where(v => v.CompletionRoundId == r.Id))}".TrimEnd());
            return string.Join(" | ", new[] { head, Text(c.Values.Where(v => v.CompletionRoundId is null)) }.Concat(places).Where(p => p.Length > 0));
        })];
    }

    private static string Text(IEnumerable<Core.Models.CompletionValue> values) => string.Join(", ", values.OrderBy(v => v.Element.SortOrder).ThenBy(v => v.Element.Name).Select(v =>
        $"{v.Element.Name ?? v.Element.Kind.ToString()}={v.ValueDecimal?.ToString("0.##", CultureInfo.InvariantCulture)}{v.ValueText}{(v.ValueSeconds is { } s ? s + "s" : "")}" +
        (v.StartedAtMs is { } start ? $" {At(start, "HH:mm:ss")}-{At(v.EndedAtMs!.Value, "HH:mm:ss")} pausa {v.PausedSeconds}" : "")));

    private static string At(long ms, string format) => DateTimeOffset.FromUnixTimeMilliseconds(ms).ToOffset(Plus2.BaseUtcOffset).ToString(format, CultureInfo.InvariantCulture);

    /// <summary>Quante volte oggi, per il grafico e per il calendario: due strade, lo stesso numero.</summary>
    public async Task<(decimal Chart, decimal Calendar)> TimesTodayAsync(SeededHabit habit)
    {
        var chart = await new HabitSeriesQueryService(Fx.Factory, Fx.ResetTimes, Clock).GetAsync(habit.Id, SeriesWhat.Times, null, Today, Today);
        var calendar = await Completions.GetDailyMagnitudeAsync(habit.Id, Today.Year, Today.Month);
        return (chart.Sum(d => d.Sum), calendar.SingleOrDefault(d => d.Date == Today)?.Magnitude ?? 0);
    }

    public async Task<HomeTreeRow> HomeAsync(SeededHabit habit) =>
        (await new HabitTreeQueryService(Fx.Factory, Clock, Fx.ResetTimes).GetHomeTreeAsync()).Single(r => r.HabitNodeId == habit.Id);

    public ValueTask DisposeAsync() => Fx.DisposeAsync();
}
