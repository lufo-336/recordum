using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Recordum.Core.Abstractions;
using Recordum.Core.Abstractions.Services;
using Recordum.Presentation.Formatting;
using Recordum.Presentation.Resources;
using Recordum.Presentation.ViewModels.Quick;
using Recordum.Presentation.ViewModels.Timer;

namespace Recordum.Presentation.ViewModels.Home;

/// <summary>Toast "Annulla" per 5 s sul telefono dopo un tocco che registra (spec §10.1, onda 5).</summary>
public sealed partial class UndoToastViewModel : ObservableObject, IDisposable
{
    public static readonly TimeSpan Duration = TimeSpan.FromSeconds(5);

    private readonly ICompletionService _completions;
    private readonly IAbstinenceService _abstinence;
    private readonly IActiveTimerService _timers;
    private readonly IClock _clock;
    private readonly ITickSource _tick;

    private QuickActionUndoToken? _token;
    private DateTimeOffset _shownAt;
    private bool _disposed;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(UndoCommand))]
    private bool _isVisible;

    [ObservableProperty]
    private string _message = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(UndoCommand))]
    private bool _isUndoing;

    public UndoToastViewModel(
        ICompletionService completions,
        IAbstinenceService abstinence,
        IActiveTimerService timers,
        IClock clock,
        ITickSourceFactory? ticks = null)
    {
        ArgumentNullException.ThrowIfNull(completions);
        ArgumentNullException.ThrowIfNull(abstinence);
        ArgumentNullException.ThrowIfNull(timers);
        ArgumentNullException.ThrowIfNull(clock);
        _completions = completions;
        _abstinence = abstinence;
        _timers = timers;
        _clock = clock;
        _tick = (ticks ?? NullTickSourceFactory.Instance).Create(TimeSpan.FromMilliseconds(250));
        _tick.Tick += OnTick;
    }

    public void Show(string habitName, QuickActionResult result)
    {
        ArgumentNullException.ThrowIfNull(habitName);
        ArgumentNullException.ThrowIfNull(result);
        if (_disposed || result.Undo is null) return;
        if (FormatMessage(habitName, result) is not { } message) return;

        _token = result.Undo;
        _shownAt = _clock.UtcNow;
        Message = message;
        IsVisible = true;
        _tick.Start();
    }

    public void ShowStopped(SessionStoppedEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        Show(e.HabitName, new QuickActionResult(
            QuickActionOutcomeKind.SessionStopped,
            new CompletionUndoToken(e.HabitNodeId, e.Stop.Completion.Id, e.Stop.PreviousTimer),
            DurationSeconds: e.Stop.DurationSeconds));
    }

    public void Dismiss()
    {
        _token = null;
        IsVisible = false;
        _tick.Stop();
    }

    private bool CanUndo() => IsVisible && !IsUndoing && _token is not null;

    [RelayCommand(CanExecute = nameof(CanUndo))]
    private async Task UndoAsync()
    {
        // AsyncRelayCommand.ExecuteAsync non consulta CanExecute (CLAUDE.md §8): guardia anche qui dentro.
        if (_disposed || IsUndoing || !IsVisible || _token is null) return;

        var token = _token;
        IsUndoing = true;
        try
        {
            switch (token)
            {
                case CompletionUndoToken completion:
                    // Prima il timer, poi la cancellazione: se nel frattempo un timer è ripartito RestoreAsync lancia e
                    // la sessione registrata resta (cancellarla prima la perdeva; review del Task 2).
                    if (completion.StoppedTimer is { } timer)
                        await _timers.RestoreAsync(timer).ConfigureAwait(true);
                    await _completions.DeleteAsync(completion.CompletionId).ConfigureAwait(true);
                    break;
                case AbstinenceStartUndoToken abstinence:
                    await _abstinence.DeletePeriodAsync(abstinence.PeriodId).ConfigureAwait(true);
                    break;
            }
        }
#pragma warning disable CA1031 // un guasto dell'Annulla non deve far cadere la UI
        catch (Exception ex)
#pragma warning restore CA1031
        {
            System.Diagnostics.Debug.WriteLine($"Undo failed: {ex}");
        }
        finally
        {
            IsUndoing = false;
            if (ReferenceEquals(_token, token))
                Dismiss();
        }
    }

    private void OnTick(object? sender, EventArgs e)
    {
        if (_disposed || !IsVisible || IsUndoing) return;
        if (_clock.UtcNow - _shownAt >= Duration)
            Dismiss();
    }

    private static string? FormatMessage(string habitName, QuickActionResult result)
    {
#pragma warning disable CA1863 // stringhe localizzate con cultura corrente
        // Un +1 su un giorno passato: «{1} oggi» mentirebbe; col giorno noto dice il conteggio di quel giorno
        // (TEL5-25 b, «· 2 il 13 dic»), senza resta il testo neutro «· fatto».
        if (result.Kind == QuickActionOutcomeKind.CounterIncremented && result.IsRetroactive)
            return result.Day is { } day
                ? string.Format(CultureInfo.CurrentCulture, Strings.Undo_CounterOnDay, habitName, result.TodayCount ?? 0,
                    DayText.Short(day))
                : string.Format(CultureInfo.CurrentCulture, Strings.Undo_Checked, habitName);
        return result.Kind switch
        {
            QuickActionOutcomeKind.Checked => string.Format(CultureInfo.CurrentCulture, Strings.Undo_Checked, habitName),
            QuickActionOutcomeKind.CounterIncremented => string.Format(CultureInfo.CurrentCulture, Strings.Undo_Counter, habitName, result.TodayCount ?? 0),
            QuickActionOutcomeKind.SessionStopped => string.Format(CultureInfo.CurrentCulture, Strings.Undo_Session, habitName, FormatDuration(result.DurationSeconds ?? 0)),
            QuickActionOutcomeKind.AbstinenceStarted => string.Format(CultureInfo.CurrentCulture, Strings.Undo_AbstinenceStarted, habitName),
            _ => null,
        };
#pragma warning restore CA1863
    }

    private static string FormatDuration(int seconds)
    {
        if (seconds < 0) seconds = 0;
        var ts = TimeSpan.FromSeconds(seconds);
        return seconds < 3600
            ? ts.ToString(@"mm\:ss", CultureInfo.InvariantCulture)
            : string.Create(CultureInfo.InvariantCulture, $"{(int)ts.TotalHours}:{ts.Minutes:D2}:{ts.Seconds:D2}");
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _token = null;
        _tick.Tick -= OnTick;
        _tick.Stop();
        _tick.Dispose();
    }
}
