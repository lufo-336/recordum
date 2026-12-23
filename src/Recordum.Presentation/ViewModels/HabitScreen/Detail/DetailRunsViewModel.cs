#pragma warning disable CA1863 // CompositeFormat caching not worth it for a few labels per reload
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using Recordum.Core.Abstractions;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Core.Services;
using Recordum.Presentation.Formatting;
using Recordum.Presentation.Resources;

namespace Recordum.Presentation.ViewModels.HabitScreen.Detail;

/// <param name="When">«3 set – 13 ott 2026», «dal 20 dic 2026, in corso».</param>
/// <param name="Length">«41 giorni», «3 settimane», «41g 6h».</param>
/// <param name="Fraction">Quanto è lungo rispetto al più lungo mostrato, da 0 a 1.</param>
public sealed record DetailRun(string When, string Length, double Fraction, bool IsCurrent);

/// <summary>I periodi in cui un'abitudine è andata bene: i più lunghi giorni di fila, o i periodi di un'astinenza dall'ultimo.</summary>
public sealed partial class DetailRunsViewModel : ObservableObject, IDisposable
{
    private const int Longest = 5, Latest = 10;
    private readonly IStreakAggregator _streaks;
    private readonly IAbstinenceService _abstinence;
    private readonly IClock _clock;
    private readonly ITickSource? _tick;
    private int _generation;
    private long? _openSinceMs;

    [ObservableProperty] private string _title = "";
    [ObservableProperty] private string? _caption;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEmpty))]
    private IReadOnlyList<DetailRun> _items = [];

    [ObservableProperty] private string _emptyText = "";

    public bool IsEmpty => Items.Count == 0;

    public DetailRunsViewModel(IStreakAggregator streaks, IAbstinenceService abstinence, IClock clock, ITickSourceFactory? ticks = null)
    {
        (_streaks, _abstinence, _clock) = (streaks, abstinence, clock);
        _tick = ticks?.Create(TimeSpan.FromMinutes(1));
        if (_tick is not null) _tick.Tick += OnTick;
    }

    /// <summary>Il periodo in corso cresce anche mentre lo si guarda: la testa, lì sopra, lo dice al secondo.</summary>
    private void OnTick(object? sender, EventArgs e)
    {
        if (_openSinceMs is not { } since) return;
        var length = DurationFormat.FormatElapsed(TimeSpan.FromMilliseconds(_clock.UtcNowMs - since));
        if (Items.Any(i => i.IsCurrent && i.Length != length)) Items = [.. Items.Select(i => i.IsCurrent ? i with { Length = length } : i)];
    }

    public Task LoadAsync(DetailSubject subject, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(subject);
        return subject.Node.HabitType == HabitType.Resistance ? LoadPeriodsAsync(subject, ct) : LoadRunsAsync(subject, ct);
    }

    private async Task LoadRunsAsync(DetailSubject s, CancellationToken ct)
    {
        var generation = ++_generation;
        var history = await _streaks.GetHistoryAsync(s.Node.Id, s.Start, s.Today, ct).ConfigureAwait(true);
        if (generation != _generation) return;
        var byWeeks = s.Config?.StreakMode == StreakMode.Weekly;
        var shown = history.Where(r => r.Length > 1).OrderByDescending(r => r.Length).ThenByDescending(r => r.Start).ToList();   // un giorno solo non è «di fila»
        // Quello in corso c'è sempre: è con lui che ci si confronta.
        shown = [.. shown.Take(Longest), .. shown.Skip(Longest).Where(r => r.IsCurrent)];
        Show(Strings.Detail_Runs_Title, null, byWeeks ? Strings.Detail_Streak_EmptyWeeks : Strings.Detail_Streak_Empty, [.. shown.Select(r => new DetailRun(
            // A settimane il motore segna il giorno in cui la settimana si chiude: il periodo comincia il suo lunedì.
            When(byWeeks ? SeriesBuckets.StartOf(r.Start, SeriesSpan.Week) : r.Start, r.End, r.IsCurrent),
            byWeeks ? Count(r.Length, Strings.Count_Weeks_One, Strings.Count_Weeks_Many) : Count(r.Length, Strings.Count_Days_One, Strings.Count_Days_Many),
            (double)r.Length / shown[0].Length, r.IsCurrent))]);
    }

    private async Task LoadPeriodsAsync(DetailSubject s, CancellationToken ct)
    {
        var generation = ++_generation;
        var all = await _abstinence.ListPeriodsAsync(s.Node.Id, s.Start, s.Today, ct).ConfigureAwait(true);
        if (generation != _generation) return;
        var now = _clock.UtcNowMs;
        TimeSpan Long(AbstinencePeriod p) => TimeSpan.FromMilliseconds((p.EndedAtMs ?? now) - p.StartedAtMs);
        var periods = all.Where(p => p.EndedAtMs != p.StartedAtMs).OrderByDescending(p => p.StartedAtMs).ToList();   // durata zero = riparazione dell'unione
        var shown = periods.Take(Latest).ToList();
        var longest = periods.Count == 0 ? TimeSpan.Zero : periods.Max(Long);
        var caption = periods.Count < 2 ? null : string.Format(CultureInfo.CurrentCulture, Strings.Detail_Periods_Caption,
            DurationFormat.FormatElapsed(TimeSpan.FromMilliseconds(periods.Average(p => Long(p).TotalMilliseconds))), DurationFormat.FormatElapsed(longest));
        Show(periods.Count > shown.Count ? string.Format(CultureInfo.CurrentCulture, Strings.Detail_Periods_TitleLast, shown.Count, periods.Count) : Strings.Detail_Periods_Title,
            caption, Strings.Abstinence_NotStarted, [.. shown.Select(p => new DetailRun(
                When(s.Day.DayOf(p.StartedAtMs), p.EndedAtMs is { } e ? s.Day.DayOf(e) : s.Today, p.EndedAtMs is null),
                DurationFormat.FormatElapsed(Long(p)), longest > TimeSpan.Zero ? Long(p) / longest : 0, p.EndedAtMs is null))],
            shown.FirstOrDefault(p => p.EndedAtMs is null)?.StartedAtMs);
    }

    private void Show(string title, string? caption, string empty, IReadOnlyList<DetailRun> items, long? openSinceMs = null)
    {
        _openSinceMs = openSinceMs;
        if (openSinceMs is null) _tick?.Stop(); else _tick?.Start();
        Title = title;
        Caption = caption;
        EmptyText = empty;
        Items = items;
    }

    private static string When(DateOnly first, DateOnly last, bool current)
        => current ? string.Format(CultureInfo.CurrentCulture, Strings.Detail_Run_Since, DayText.Range(first, first)) : DayText.Range(first, last);

    private static string Count(int n, string one, string many) => n == 1 ? one : string.Format(CultureInfo.CurrentCulture, many, n);

    public void Dispose()
    {
        if (_tick is null) return;
        _tick.Tick -= OnTick;
        _tick.Dispose();
    }
}
