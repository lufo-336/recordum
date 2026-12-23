using System.Globalization;
using CommunityToolkit.Mvvm.Input;
using Recordum.Core.Abstractions;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Enums;
using Recordum.Core.Errors;
using Recordum.Core.Models;
using Recordum.Presentation.Formatting;
using Recordum.Presentation.Resources;
using Recordum.Core.Time;

namespace Recordum.Presentation.ViewModels.HabitScreen.QuickAdd;

/// <summary>Quick-add panel for Resistance (abstinence) habits.
/// Shows the live clean-streak elapsed time and offers Inizio / Ricaduta actions.
/// Does not record completions — all state is owned by <see cref="IAbstinenceService"/>.</summary>
public sealed partial class AbstinenceQuickAddViewModel : QuickAddViewModelBase, IDisposable
{
    private readonly IAbstinenceService _abstinence;
    private readonly ITickSource? _tick;
    private readonly INoteService? _notes;
    private long? _startedMs;

    public AbstinenceQuickAddViewModel(
        ICompletionService completions,
        IAbstinenceService abstinence,
        IClock clock,
        ITickSourceFactory? ticks,
        INoteService? notes = null)
        : base(completions, clock)
    {
        ArgumentNullException.ThrowIfNull(abstinence);
        _abstinence = abstinence;
        _notes = notes;

        _tick = ticks?.Create(TimeSpan.FromSeconds(1));
        if (_tick is not null)
            _tick.Tick += (_, _) => RefreshElapsed();
    }

    // ---- observable state ----

    [CommunityToolkit.Mvvm.ComponentModel.ObservableProperty]
    private AbstinenceStatus _status = AbstinenceStatus.NotStarted;

    [CommunityToolkit.Mvvm.ComponentModel.ObservableProperty]
    private string _elapsedDisplay = string.Empty;

    [CommunityToolkit.Mvvm.ComponentModel.ObservableProperty]
    private DateOnly? _relapsedOn;

    // ---- derived properties (re-raised when Status or RelapsedOn change in ReloadAsync) ----

    public bool CanStart => Status != AbstinenceStatus.Abstaining;
    public bool CanLapse  => Status == AbstinenceStatus.Abstaining;

    /// <summary>The start of the open period (null when none is open): the lower bound of a relapse time.</summary>
    public DateTimeOffset? StartedAt => _startedMs is { } s ? DateTimeOffset.FromUnixTimeMilliseconds(s) : null;

    public string RelapsedOnDisplay
    {
        get
        {
            if (RelapsedOn is not { } d) return string.Empty;
#pragma warning disable CA1863 // CompositeFormat caching not worth complexity for low-frequency UI string
            return string.Format(CultureInfo.CurrentCulture, Strings.Abstinence_RelapsedOn, DayText.Short(d));
#pragma warning restore CA1863
        }
    }

    // ---- events ----

    /// <summary>Raised after a successful Start or Lapse so the host can refresh the streak summary
    /// and calendar markers without waiting for a completion event (abstinence writes no completions).</summary>
    public event EventHandler? Changed;

    /// <summary>Raised by <see cref="RequestLapsePrompt"/>: the view opens the confirmation flyout.</summary>
    public event EventHandler? LapsePromptRequested;

    // ---- load ----

    /// <summary>Il confine ricevuto dallo screen: il giorno dell'ultima ricaduta si nomina secondo il
    /// giorno dell'abitudine, non secondo la data UTC.</summary>
    private DayBoundary _day = DayBoundary.Utc;

    /// <summary>Populates the VM from the service. Call after <see cref="QuickAddViewModelBase.Node"/>
    /// is set.</summary>
    public async Task LoadAsync(DayBoundary day, CancellationToken ct = default)
    {
        _day = day;
        await ReloadAsync(ct).ConfigureAwait(true);
    }

    private async Task ReloadAsync(CancellationToken ct = default)
    {
        var state = await _abstinence.GetStateAsync(Node!.Id, ct).ConfigureAwait(true);
        Status      = state.Status;
        _startedMs  = state.CurrentStartedAtMs;
        RelapsedOn  = state.LastEndedAtMs is { } e
            ? _day.DayOf(e)
            : null;

        // CanStart / CanLapse / RelapsedOnDisplay are computed; notify bindings.
        OnPropertyChanged(nameof(CanStart));
        OnPropertyChanged(nameof(CanLapse));
        OnPropertyChanged(nameof(StartedAt));
        OnPropertyChanged(nameof(FreeForDisplay));
        OnPropertyChanged(nameof(RelapsedOnDisplay));

        RefreshElapsed();

        // Drive the 1-second refresh tick only while actively abstaining.
        if (Status == AbstinenceStatus.Abstaining) _tick?.Start(); else _tick?.Stop();
    }

    private void RefreshElapsed()
        => ElapsedDisplay = _startedMs is { } s
            ? DurationFormat.FormatStopwatch(Clock.UtcNow - DateTimeOffset.FromUnixTimeMilliseconds(s))
            : string.Empty;

    // ---- commands ----

    [RelayCommand]
    private async Task StartAsync()
    {
        try
        {
            ErrorMessage = null;
            await _abstinence.StartAsync(Node!.Id, CompletionDay).ConfigureAwait(true);
        }
        catch (AbstinenceStartBeforeLastEndException)
        {
            ErrorMessage = Strings.Abstinence_Error_BeforeLastEnd;
            return;
        }
        await ReloadAsync().ConfigureAwait(true);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    [RelayCommand]
    private async Task LapseAsync()
    {
        try
        {
            ErrorMessage = null;
            await _abstinence.LapseAsync(Node!.Id, CompletionDay).ConfigureAwait(true);
        }
        catch (AbstinenceLapseBeforeStartException)
        {
            ErrorMessage = Strings.Abstinence_Error_BeforeStart;
            return;
        }
        await ReloadAsync().ConfigureAwait(true);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Closes the open period at <paramref name="at"/> (the phone's relapse sheet: "Now" or "Earlier…" with day
    /// and time) and, when <paramref name="note"/> has text, saves it as a quick note on the relapse's day. The instant
    /// must lie in (start, now]: otherwise <see cref="QuickAddViewModelBase.ErrorMessage"/> says why and nothing is
    /// written. False when nothing was recorded.</summary>
    public async Task<bool> LapseAtAsync(DateTimeOffset at, string? note, CancellationToken ct = default)
    {
        if (!CanLapse || Node is null) return false;
        if (at > Clock.UtcNow)
        {
            ErrorMessage = Strings.Abstinence_Error_Future;
            return false;
        }
        if (StartedAt is { } started && at <= started)
        {
            ErrorMessage = Strings.Abstinence_Error_BeforeStartTime;
            return false;
        }
        try
        {
            ErrorMessage = null;
            await _abstinence.LapseAtAsync(Node.Id, at, ct).ConfigureAwait(true);
        }
        catch (AbstinenceLapseBeforeStartException)
        {
            // Il periodo è cambiato fra la lettura e la scrittura (un'unione, un'altra scheda).
            ErrorMessage = Strings.Abstinence_Error_BeforeStartTime;
            return false;
        }
        catch (ArgumentOutOfRangeException)
        {
            ErrorMessage = Strings.Abstinence_Error_Future;
            return false;
        }
        if (_notes is not null && !string.IsNullOrWhiteSpace(note))
        {
            await _notes.CreateAsync(new Note
            {
                HabitNodeId = Node.Id,
                Category = NoteCategory.Veloce,
                BodyMd = note.Trim(),
                TargetDate = _day.DayOf(at),
            }, ct).ConfigureAwait(true);
        }
        await ReloadAsync(ct).ConfigureAwait(true);
        Changed?.Invoke(this, EventArgs.Empty);
        return true;
    }

    /// <summary>"free for 23g 4h" for the relapse sheet's header; empty when no period is open.</summary>
    public string FreeForDisplay
    {
        get
        {
            if (StartedAt is not { } started) return string.Empty;
#pragma warning disable CA1863 // CompositeFormat caching not worth complexity for low-frequency UI string
            return string.Format(CultureInfo.CurrentCulture, Strings.Sheet_Relapse_FreeFor,
                DurationFormat.FormatElapsed(Clock.UtcNow - started));
#pragma warning restore CA1863
        }
    }

    /// <summary>Now on the wall clock of the device: "today at 14:32" in the relapse sheet.</summary>
    public DateTimeOffset LocalNow => TimeZoneInfo.ConvertTime(Clock.UtcNow, Clock.LocalTimeZone);

    /// <summary>The start of the open period on the device's wall clock; null when none is open.</summary>
    public DateTimeOffset? LocalStartedAt => StartedAt is { } s ? TimeZoneInfo.ConvertTime(s, Clock.LocalTimeZone) : null;

    /// <summary>The instant of <paramref name="time"/> on <paramref name="day"/> on the device's wall clock ("Earlier…"
    /// with day and time). A time skipped by the spring change moves forward by the gap: for a time that does not exist
    /// <see cref="TimeZoneInfo.GetUtcOffset(DateTime)"/> gives the standard offset (2:30 → 3:30, measured in the tests).</summary>
    public DateTimeOffset LocalInstant(DateOnly day, TimeOnly time)
    {
        var wall = day.ToDateTime(time, DateTimeKind.Unspecified);
        return new DateTimeOffset(wall, Clock.LocalTimeZone.GetUtcOffset(wall)).ToUniversalTime();
    }

    private bool _lapsePromptPending;

    /// <summary>Asks the view to open the relapse confirmation (the host's way to start a lapse). Without an open
    /// period there is nothing to close. The request stays pending until a view takes it with
    /// <see cref="TakeLapsePrompt"/>: a screen just opened from the Home has no view yet.</summary>
    public void RequestLapsePrompt()
    {
        if (!CanLapse) return;
        _lapsePromptPending = true;
        LapsePromptRequested?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>The view calls this when it can show the flyout: true once per request, and only while a period is open.</summary>
    public bool TakeLapsePrompt()
    {
        var pending = _lapsePromptPending;
        _lapsePromptPending = false;
        return pending && CanLapse;
    }

    /// <summary>"The relapse goes on {day}." when the chosen day is not today; empty otherwise.</summary>
    public string LapseOnDisplay
    {
        get
        {
            if (CompletionDay == DayBoundary.Today(Clock)) return string.Empty;
#pragma warning disable CA1863 // CompositeFormat caching not worth complexity for low-frequency UI string
            return string.Format(CultureInfo.CurrentCulture, Strings.Head_Abstinence_LapseOn,
                CompletionDay.ToString("D", CultureInfo.CurrentCulture));
#pragma warning restore CA1863
        }
    }

    // ---- QuickAddViewModelBase contract ----

    /// <summary>Abstinence has no "save completion" step — Start/Lapse are the actions.</summary>
    public override Task SaveAsync(CancellationToken ct = default) => Task.CompletedTask;

    /// <summary>Ferma e dispone la sorgente del battito. Senza questo, una scheda chiusa mentre
    /// l'abitudine sta astenendo lascia il timer nativo acceso per sempre — <see cref="_tick"/> resta
    /// avviato da <see cref="ReloadAsync"/>, e nessuno lo fermava mai perché questa classe non era
    /// <see cref="IDisposable"/> (review Task 4, giro 1: né <c>HabitScreenViewModel</c> 495 né 625,
    /// che già cercano <c>is IDisposable</c> sul quick-add uscente, potevano trovare qualcosa da
    /// fermare). <see cref="QuickAddViewModelBase"/> non implementa <see cref="IDisposable"/>, quindi
    /// non c'è una base da incatenare.</summary>
    public void Dispose() => _tick?.Dispose();
}
