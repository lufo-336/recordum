using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Recordum.Core.Abstractions;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Models;
using Recordum.Core.Time;
using Recordum.Presentation.Formatting;
using Recordum.Presentation.Resources;
using Recordum.Presentation.Services;

namespace Recordum.Presentation.ViewModels.HabitScreen.Sessions;

/// <summary>Editor/aggiunta di una singola sessione del giorno (TEL5-1): correzione di durata netta e ora
/// (<see cref="ICompletionService.CorrectSessionAsync"/>), eliminazione con conferma, oppure aggiunta di una nuova
/// sessione nel giorno scelto tramite <see cref="DayBoundary"/> e <see cref="IClock"/>.</summary>
public sealed partial class SessionEditViewModel : ObservableObject
{
    private readonly Guid _habitNodeId;
    private readonly DateOnly _day;
    private readonly DayBoundary _boundary;
    private readonly ICompletionService _completions;
    private readonly IConfirmationDialog _confirm;
    private readonly IClock _clock;
    private readonly bool _hadInitialDuration;
    private bool _syncing;
    private bool _timeEdited;

    public Guid? CompletionId { get; }
    public int SessionNumber { get; }
    public bool IsNew => CompletionId is null;

#pragma warning disable CA1863
    public string Title => IsNew
        ? Strings.Sessions_Add
        : string.Format(CultureInfo.CurrentCulture, Strings.Sessions_Edit_Title, SessionNumber);
#pragma warning restore CA1863

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    [NotifyCanExecuteChangedFor(nameof(AddCommand))]
    [NotifyCanExecuteChangedFor(nameof(DeleteCommand))]
    [NotifyCanExecuteChangedFor(nameof(AddMinutesCommand))]
    private bool _isBusy;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    [NotifyCanExecuteChangedFor(nameof(AddCommand))]
    private string _durationText = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    [NotifyCanExecuteChangedFor(nameof(AddCommand))]
    private int? _durationSeconds;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    [NotifyCanExecuteChangedFor(nameof(AddCommand))]
    private string _timeText = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    [NotifyCanExecuteChangedFor(nameof(AddCommand))]
    private TimeOnly? _time;

    [ObservableProperty]
    private string? _errorMessage;

    public bool IsDurationValid { get; private set; } = true;
    public bool IsTimeValid { get; private set; } = true;

    public bool CanSave => !IsNew && !IsBusy && IsDurationValid && IsTimeValid;
    public bool CanAdd => IsNew && !IsBusy && IsDurationValid && IsTimeValid;
    public bool CanDelete => !IsNew && !IsBusy;
    private bool CanAddMinutes() => !IsBusy;

    public event EventHandler? Completed;

    [RelayCommand(CanExecute = nameof(CanAddMinutes))]
    private void AddMinutes(object? minutes)
    {
        if (IsBusy) return;
        var delta = minutes switch
        {
            int i => i,
            string s when int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed) => parsed,
            _ => 0,
        };
        if (delta == 0) return;
        var next = Math.Max(0, (DurationSeconds ?? 0) + delta * 60);
        if (DurationSeconds == next)
        {
            _syncing = true;
            try
            {
                IsDurationValid = true;
                DurationText = SessionDurationText.Format(next);
            }
            finally
            {
                _syncing = false;
            }
            SaveCommand.NotifyCanExecuteChanged();
            AddCommand.NotifyCanExecuteChanged();
            return;
        }
        DurationSeconds = next;
    }

    private SessionEditViewModel(
        Guid habitNodeId,
        Guid? completionId,
        int sessionNumber,
        DateOnly day,
        DayBoundary boundary,
        ICompletionService completions,
        IConfirmationDialog confirm,
        IClock clock,
        int? initialDurationSeconds,
        TimeOnly? initialTime)
    {
        _habitNodeId = habitNodeId;
        CompletionId = completionId;
        SessionNumber = sessionNumber;
        _day = day;
        _boundary = boundary;
        _completions = completions;
        _confirm = confirm;
        _clock = clock;
        _hadInitialDuration = initialDurationSeconds is not null;

        _syncing = true;
        try
        {
            _durationSeconds = initialDurationSeconds;
            _durationText = initialDurationSeconds is { } sec ? SessionDurationText.Format(sec) : string.Empty;
            _time = initialTime;
            _timeText = initialTime is { } t ? t.ToString("HH:mm", CultureInfo.InvariantCulture) : string.Empty;
        }
        finally
        {
            _syncing = false;
        }
    }

    public static SessionEditViewModel ForEdit(
        Guid habitNodeId,
        SessionRowViewModel row,
        DayBoundary boundary,
        ICompletionService completions,
        IConfirmationDialog confirm,
        IClock clock)
    {
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(boundary);
        ArgumentNullException.ThrowIfNull(completions);
        ArgumentNullException.ThrowIfNull(confirm);
        ArgumentNullException.ThrowIfNull(clock);
        return new SessionEditViewModel(
            habitNodeId, row.CompletionId, row.Number, row.Day, boundary, completions, confirm, clock,
            row.DurationSeconds, row.InitialTime);
    }

    public static SessionEditViewModel ForAdd(
        Guid habitNodeId,
        DateOnly day,
        DayBoundary boundary,
        ICompletionService completions,
        IConfirmationDialog confirm,
        IClock clock)
    {
        ArgumentNullException.ThrowIfNull(boundary);
        ArgumentNullException.ThrowIfNull(completions);
        ArgumentNullException.ThrowIfNull(confirm);
        ArgumentNullException.ThrowIfNull(clock);
        return new SessionEditViewModel(
            habitNodeId, null, 0, day, boundary, completions, confirm, clock,
            initialDurationSeconds: null, initialTime: null);
    }

    partial void OnDurationTextChanged(string value)
    {
        if (_syncing) return;
        _syncing = true;
        try
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                IsDurationValid = !_hadInitialDuration;
                DurationSeconds = null;
            }
            else if (SessionDurationText.TryParse(value, out var sec))
            {
                IsDurationValid = true;
                DurationSeconds = sec;
            }
            else
            {
                IsDurationValid = false;
            }
        }
        finally
        {
            _syncing = false;
        }
        SaveCommand.NotifyCanExecuteChanged();
        AddCommand.NotifyCanExecuteChanged();
    }

    partial void OnDurationSecondsChanged(int? value)
    {
        if (_syncing) return;
        _syncing = true;
        try
        {
            if ((value is { } sec && sec < 0) || (value is null && _hadInitialDuration))
            {
                IsDurationValid = false;
                if (value is null) DurationText = string.Empty;
            }
            else
            {
                IsDurationValid = true;
                DurationText = value is { } s ? SessionDurationText.Format(s) : string.Empty;
            }
        }
        finally
        {
            _syncing = false;
        }
        SaveCommand.NotifyCanExecuteChanged();
        AddCommand.NotifyCanExecuteChanged();
    }

    partial void OnTimeTextChanged(string value)
    {
        if (_syncing) return;
        _syncing = true;
        try
        {
            var trimmed = value?.Trim();
            if (string.IsNullOrEmpty(trimmed))
            {
                IsTimeValid = true;
                Time = null;
                _timeEdited = false;
            }
            else if (HourText.TryParse(trimmed, out var t))
            {
                IsTimeValid = !IsNew || TryResolveLocalTime(t, out _);
                Time = t;
                _timeEdited = true;
            }
            else
            {
                IsTimeValid = false;
            }
        }
        finally
        {
            _syncing = false;
        }
        SaveCommand.NotifyCanExecuteChanged();
        AddCommand.NotifyCanExecuteChanged();
    }

    partial void OnTimeChanged(TimeOnly? value)
    {
        if (_syncing) return;
        _syncing = true;
        try
        {
            IsTimeValid = value is not { } t || !IsNew || TryResolveLocalTime(t, out _);
            TimeText = value is { } v ? v.ToString("HH:mm", CultureInfo.InvariantCulture) : string.Empty;
            _timeEdited = value is not null;
        }
        finally
        {
            _syncing = false;
        }
        SaveCommand.NotifyCanExecuteChanged();
        AddCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand(CanExecute = nameof(CanSave))]
    private async Task SaveAsync(CancellationToken ct)
    {
        if (!CanSave || CompletionId is not { } id) return;
        IsBusy = true;
        ErrorMessage = null;
        try
        {
            await _completions.CorrectSessionAsync(id, DurationSeconds, _timeEdited ? Time : null, ct).ConfigureAwait(true);
            Completed?.Invoke(this, EventArgs.Empty);
        }
        catch (ArgumentOutOfRangeException)
        {
            ErrorMessage = Strings.Sessions_Edit_OutOfDay;
        }
        catch (Exception ex)
        {
            ErrorMessage = SaveFailure.Cause(ex) ?? Strings.QuickAdd_Error_Unexpected;
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand(CanExecute = nameof(CanAdd))]
    private async Task AddAsync(CancellationToken ct)
    {
        if (!CanAdd) return;
        if (_timeEdited && Time is { } targetTime && !TryResolveLocalTime(targetTime, out _))
        {
            IsTimeValid = false;
            AddCommand.NotifyCanExecuteChanged();
            return;
        }
        IsBusy = true;
        ErrorMessage = null;
        try
        {
            var (timestamp, ms, isRetroactive) = ResolveAddStamp();
            var draft = new Completion
            {
                HabitNodeId = _habitNodeId,
                CompletedAt = timestamp,
                CompletedAtMs = ms,
                DurationSeconds = DurationSeconds,
                IsRetroactive = isRetroactive,
            };
            ApplyInterval(draft);
            await _completions.RecordAsync(draft, ct: ct).ConfigureAwait(true);
            Completed?.Invoke(this, EventArgs.Empty);
        }
        catch (ArgumentOutOfRangeException)
        {
            ErrorMessage = Strings.Sessions_Edit_OutOfDay;
        }
        catch (Exception ex)
        {
            ErrorMessage = SaveFailure.Cause(ex) ?? Strings.QuickAdd_Error_Unexpected;
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand(CanExecute = nameof(CanDelete))]
    private async Task DeleteAsync(CancellationToken ct)
    {
        if (!CanDelete || CompletionId is not { } id) return;
        var ok = await _confirm.ConfirmAsync(
            Strings.Sessions_Edit_Delete,
            Strings.Sessions_Delete_Confirm,
            Strings.Confirm_Delete).ConfigureAwait(true);
        if (!ok) return;

        IsBusy = true;
        ErrorMessage = null;
        try
        {
            await _completions.DeleteAsync(id, ct).ConfigureAwait(true);
            Completed?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception ex)
        {
            ErrorMessage = SaveFailure.Cause(ex) ?? Strings.QuickAdd_Error_Unexpected;
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>TEL5-18: una sessione aggiunta con la durata diventa un intervallo, come quella del cronometro
    /// (<c>CompletedAt</c> = fine). Con l'ora: inizio a quell'ora, fine dopo la durata, che deve restare nel giorno.
    /// Senza ora, oggi: fatta dopo, quindi finisce adesso. Senza durata, o su un giorno passato senza ora (mezzogiorno
    /// stimato), resta un istante.</summary>
    private void ApplyInterval(Completion draft)
    {
        if (DurationSeconds is not { } duration) return;
        long startMs, endMs;
        if (_timeEdited)
        {
            startMs = draft.CompletedAtMs;
            endMs = startMs + duration * 1000L;
            if (_boundary.DayOf(endMs) != _day)
                throw new ArgumentOutOfRangeException(nameof(draft), "Session ends outside the selected day.");
        }
        else if (!draft.IsRetroactive)
        {
            endMs = draft.CompletedAtMs;
            startMs = endMs - duration * 1000L;
        }
        else
        {
            return;
        }
        draft.StartedAtMs = startMs;
        draft.StartedAt = DateTimeOffset.FromUnixTimeMilliseconds(startMs).UtcDateTime;
        draft.EndedAtMs = endMs;
        draft.EndedAt = DateTimeOffset.FromUnixTimeMilliseconds(endMs).UtcDateTime;
        draft.CompletedAtMs = endMs;
        draft.CompletedAt = draft.EndedAt.Value;
    }

    private (DateTime Timestamp, long Ms, bool IsRetroactive) ResolveAddStamp()
    {
        if (!_timeEdited || Time is not { } targetTime)
            return CompletionStamp.For(_boundary, _clock, _day);

        if (!TryResolveLocalTime(targetTime, out var instant))
            throw new ArgumentOutOfRangeException(nameof(Time), "Time falls outside the selected day.");
        return (instant.UtcDateTime, instant.ToUnixTimeMilliseconds(), _day != _boundary.Today(_clock));
    }

    private bool TryResolveLocalTime(TimeOnly targetTime, out DateTimeOffset instant)
    {
        var tz = _boundary.TimeZone;
        var calendarDate = targetTime >= _boundary.ResetTime ? _day : _day.AddDays(1);
        var wall = calendarDate.ToDateTime(targetTime);
        while (tz.IsInvalidTime(wall)) wall = wall.AddMinutes(1);
        var offset = tz.IsAmbiguousTime(wall)
            ? tz.GetAmbiguousTimeOffsets(wall).Max()
            : tz.GetUtcOffset(wall);
        instant = new DateTimeOffset(wall, offset);
        return _boundary.DayOf(instant) == _day;
    }
}
