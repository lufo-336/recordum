using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Recordum.Core.Abstractions;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Models;
using Recordum.Core.Services;
using Recordum.Core.Time;
using Recordum.Plugins.Contracts.Events;
using Recordum.Plugins.Contracts.Hosting;
using Recordum.Presentation.Formatting;
using Recordum.Presentation.Resources;
using Recordum.Presentation.Services;

namespace Recordum.Presentation.ViewModels.HabitScreen.Sessions;

public sealed record SessionRowViewModel(
    Guid CompletionId,
    DateOnly Day,
    int Number,
    string TimeRangeText,
    int? DurationSeconds,
    string DurationText,
    bool NeedsDuration,
    TimeOnly InitialTime,
    bool IsTimed)
{
    /// <summary>Quello che legge l'accessibilità per la riga (TEL5-22): «2. 12:13–12:43 · 30:00».</summary>
    public string AccessibleName => $"{Number}. {TimeRangeText} · {DurationText}";
}

/// <summary>Un quadratino delle ultime settimane: quanto è pieno (0 = niente, 4 = il giorno più lungo) o un giorno che deve venire.</summary>
public readonly record struct SessionDayCell(DateOnly Day, int Level, bool IsAhead);

/// <summary>Elenco delle sessioni del giorno selezionato per un contatore a sessioni (TEL5-1): ordinate
/// cronologicamente, numerate, con ora/intervallo e durata (o «aggiungi durata»), totale del giorno e apertura
/// di <see cref="SessionEditViewModel"/> per aggiunta e correzione.</summary>
public sealed partial class SessionListViewModel : ObservableObject, IDisposable
{
    private readonly ICompletionService _completions;
    private readonly IConfirmationDialog _confirm;
    private readonly IClock _clock;
    private readonly List<IDisposable> _subscriptions = [];
    private int _generation;
    private bool _isRecordingQuick;

    /// <summary>Id della registrazione appena fatta col +1 rapido (per il toast Annulla).</summary>
    public event EventHandler<Guid>? QuickRecorded;

    public Guid HabitNodeId { get; private set; }
    public DayBoundary Boundary { get; private set; } = DayBoundary.Utc;
    public DateOnly SelectedDay { get; private set; }

    public ObservableCollection<SessionRowViewModel> Rows { get; } = [];

    [ObservableProperty] private string _summaryText = string.Empty;
    [ObservableProperty] private bool _isEmpty = true;
    [ObservableProperty] private SessionEditViewModel? _activeEdit;

    /// <summary>La settimana scorsa e questa, da lunedì a domenica.</summary>
    [ObservableProperty] private IReadOnlyList<SessionDayCell> _lastWeeks = [];

    public SessionListViewModel(
        ICompletionService completions,
        IConfirmationDialog confirm,
        IClock clock,
        IEventBus? events = null)
    {
        ArgumentNullException.ThrowIfNull(completions);
        ArgumentNullException.ThrowIfNull(confirm);
        ArgumentNullException.ThrowIfNull(clock);
        _completions = completions;
        _confirm = confirm;
        _clock = clock;

        if (events is not null)
        {
            _subscriptions.Add(events.SubscribeOnUi(WellKnownEvents.CompletionRecorded, OnCompletionEvent));
            _subscriptions.Add(events.SubscribeOnUi(WellKnownEvents.CompletionUpdated, OnCompletionEvent));
            _subscriptions.Add(events.SubscribeOnUi(WellKnownEvents.CompletionDeleted, OnCompletionEvent));
        }
    }

    public async Task LoadAsync(Guid habitNodeId, DayBoundary boundary, DateOnly day, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(boundary);
        var generation = ++_generation;
        HabitNodeId = habitNodeId;
        Boundary = boundary;
        SelectedDay = day;
        AddQuickCommand.NotifyCanExecuteChanged();

        var list = await CompletionDay.ListAsync(_completions, habitNodeId, boundary, day, ct).ConfigureAwait(true);
        var weeks = await LastWeeksAsync(habitNodeId, boundary.Today(_clock), ct).ConfigureAwait(true);
        if (generation != _generation) return;
        LastWeeks = weeks;

        var ordered = list
            .OrderBy(c => c.StartedAtMs ?? c.CompletedAtMs)
            .ThenBy(c => c.CompletedAtMs)
            .ToList();

        Rows.Clear();
        long totalSeconds = 0;
        for (var i = 0; i < ordered.Count; i++)
        {
            var c = ordered[i];
            if (c.DurationSeconds is { } sec) totalSeconds += sec;
            Rows.Add(BuildRow(c, day, boundary, i + 1));
        }

        SummaryText = HomeRowViewModel.FormatSessionsSummary(ordered.Count, totalSeconds);
        IsEmpty = ordered.Count == 0;
    }

    private async Task<IReadOnlyList<SessionDayCell>> LastWeeksAsync(Guid habitNodeId, DateOnly today, CancellationToken ct)
    {
        var first = SeriesBuckets.StartOf(today, SeriesSpan.Week).AddDays(-7);
        var seconds = new Dictionary<DateOnly, long>();
        for (var month = new DateOnly(first.Year, first.Month, 1); month <= today; month = month.AddMonths(1))
            foreach (var d in await _completions.GetDailyMagnitudeAsync(habitNodeId, month.Year, month.Month, ct).ConfigureAwait(true))
                if (d.Date >= first && d.Date <= today) seconds[d.Date] = d.Seconds;
        var longest = seconds.Count == 0 ? 0 : seconds.Values.Max();
        // Una sessione senza durata è avvenuta: il giorno non resta vuoto.
        int Level(DateOnly day) => !seconds.TryGetValue(day, out var s) ? 0 : longest == 0 ? 1 : Math.Clamp((int)Math.Ceiling(4.0 * s / longest), 1, 4);
        return [.. Enumerable.Range(0, 14).Select(i => first.AddDays(i)).Select(d => new SessionDayCell(d, Level(d), d > today))];
    }

    public Task ReloadAsync(CancellationToken ct = default) =>
        HabitNodeId == Guid.Empty
            ? Task.CompletedTask
            : LoadAsync(HabitNodeId, Boundary, SelectedDay, ct);

    [RelayCommand]
    private void OpenAdd()
    {
        if (HabitNodeId == Guid.Empty) return;
        OpenEditor(SessionEditViewModel.ForAdd(HabitNodeId, SelectedDay, Boundary, _completions, _confirm, _clock));
    }

    [RelayCommand]
    private void OpenEdit(SessionRowViewModel? row)
    {
        if (row is null || HabitNodeId == Guid.Empty) return;
        OpenEditor(SessionEditViewModel.ForEdit(HabitNodeId, row, Boundary, _completions, _confirm, _clock));
    }

    [RelayCommand]
    private void CloseEdit() => ActiveEdit = null;

    private bool CanAddQuick() => HabitNodeId != Guid.Empty && !_isRecordingQuick;

    /// <summary>Registra +1 sessione rapida (senza durata né foglio) sul giorno selezionato (P1 telefono).</summary>
    [RelayCommand(CanExecute = nameof(CanAddQuick))]
    private async Task AddQuickAsync(CancellationToken ct)
    {
        if (!CanAddQuick()) return;
        _isRecordingQuick = true;
        AddQuickCommand.NotifyCanExecuteChanged();
        try
        {
            var (timestamp, ms, isRetroactive) = CompletionStamp.For(Boundary, _clock, SelectedDay);
            var recordedId = await _completions.RecordAsync(new Completion
            {
                HabitNodeId = HabitNodeId,
                CompletedAt = timestamp,
                CompletedAtMs = ms,
                IsRetroactive = isRetroactive,
            }, ct: ct).ConfigureAwait(true);
            await ReloadAsync(ct).ConfigureAwait(true);
            QuickRecorded?.Invoke(this, recordedId);
        }
        finally
        {
            _isRecordingQuick = false;
            AddQuickCommand.NotifyCanExecuteChanged();
        }
    }

    private void OpenEditor(SessionEditViewModel edit)
    {
        edit.Completed += OnEditCompleted;
        ActiveEdit = edit;
    }

    private void OnEditCompleted(object? sender, EventArgs e)
    {
        if (sender is SessionEditViewModel edit)
            edit.Completed -= OnEditCompleted;
        if (ReferenceEquals(ActiveEdit, sender))
            ActiveEdit = null;
    }

    private async void OnCompletionEvent(EventEnvelope envelope)
    {
        try
        {
            var habitId = envelope.Payload switch
            {
                CompletionRecordedPayload r => r.HabitNodeId,
                CompletionUpdatedPayload u => u.HabitNodeId,
                CompletionDeletedPayload d => d.HabitNodeId,
                _ => Guid.Empty,
            };
            if (habitId != HabitNodeId || HabitNodeId == Guid.Empty) return;
            await ReloadAsync().ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"SessionListViewModel reload failed: {ex}");
        }
    }

    private static SessionRowViewModel BuildRow(Completion c, DateOnly day, DayBoundary boundary, int number)
    {
        var isTimed = c.StartedAtMs is not null && c.EndedAtMs is not null;
        var initialTime = LocalTime(c.StartedAtMs ?? c.CompletedAtMs, boundary);
        var timeRange = isTimed
            ? $"{initialTime.ToString("HH:mm", CultureInfo.InvariantCulture)}–{LocalTime(c.EndedAtMs!.Value, boundary).ToString("HH:mm", CultureInfo.InvariantCulture)}"
            : initialTime.ToString("HH:mm", CultureInfo.InvariantCulture);
        var needsDuration = c.DurationSeconds is null;
        var durationText = c.DurationSeconds is { } sec
            ? DurationFormat.Format(sec)
            : Strings.Sessions_AddDuration;
        return new SessionRowViewModel(
            c.Id,
            day,
            number,
            timeRange,
            c.DurationSeconds,
            durationText,
            needsDuration,
            initialTime,
            isTimed);
    }

    private static TimeOnly LocalTime(long unixMs, DayBoundary boundary)
    {
        var local = TimeZoneInfo.ConvertTime(DateTimeOffset.FromUnixTimeMilliseconds(unixMs), boundary.TimeZone);
        return TimeOnly.FromDateTime(local.DateTime);
    }

    public void Dispose()
    {
        if (ActiveEdit is { } edit)
        {
            edit.Completed -= OnEditCompleted;
            ActiveEdit = null;
        }
        foreach (var s in _subscriptions) s.Dispose();
        _subscriptions.Clear();
    }
}
