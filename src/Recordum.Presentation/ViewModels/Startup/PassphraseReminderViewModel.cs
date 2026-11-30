using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Recordum.Core.Abstractions;
using Recordum.Core.Abstractions.Security;
using Recordum.Presentation.Resources;
using Recordum.Presentation.Services;

namespace Recordum.Presentation.ViewModels.Startup;

/// <summary>Ripasso periodico della passphrase dopo lo sblocco (schermo 1d, spec §8.4).</summary>
public sealed partial class PassphraseReminderViewModel(
    IPassphraseCheck check,
    SecurityPreferences prefs,
    IDeviceKeyAccess keys,
    IClock clock,
    PassphraseAttempts attempts) : ObservableObject
{
    private readonly IPassphraseCheck _check = check ?? throw new ArgumentNullException(nameof(check));
    private readonly SecurityPreferences _prefs = prefs ?? throw new ArgumentNullException(nameof(prefs));
    private readonly IDeviceKeyAccess _keys = keys ?? throw new ArgumentNullException(nameof(keys));
    private readonly IClock _clock = clock ?? throw new ArgumentNullException(nameof(clock));
    private readonly PassphraseAttempts _attempts = attempts ?? throw new ArgumentNullException(nameof(attempts));

    [ObservableProperty]
    private string _passphrase = "";

    [ObservableProperty]
    private string? _message;

    [ObservableProperty]
    private bool _isWrong;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CheckCommand))]
    private bool _isConfirmed;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CheckCommand))]
    [NotifyCanExecuteChangedFor(nameof(NotNowCommand))]
    private bool _isBusy;

    public event EventHandler? Closed;

    public async Task<bool> IsDueAsync()
    {
        if (!AccessPolicy.IsReminderDue(_prefs.ReminderLastUtc, _clock.UtcNow, _prefs.ReminderDays))
            return false;

        var mode = await _keys.GetModeAsync();
        return mode != DeviceUnlockMode.PassphraseEachTime;
    }

    private bool CanCheck() => !IsBusy && !IsConfirmed;

    [RelayCommand(CanExecute = nameof(CanCheck))]
    private async Task CheckAsync()
    {
        if (IsBusy || IsConfirmed) return;
        if (string.IsNullOrWhiteSpace(Passphrase)) return;

        var candidate = Passphrase;
        Passphrase = "";
        var wait = _attempts.RemainingWait();
        if (wait > TimeSpan.Zero)
        {
            IsWrong = true;
            Message = AppLockViewModel.FormatTooManyAttempts(wait);
            return;
        }

        IsBusy = true;
        IsWrong = false;
        Message = null;
        try
        {
            if (await _check.MatchesAsync(candidate))
            {
                _attempts.RecordSuccess();
                await _prefs.MarkReminderCheckedAsync();
                IsConfirmed = true;
                Message = Strings.Reminder_Right;
            }
            else
            {
                IsWrong = true;
                var delay = _attempts.RecordFailure();
                Message = delay > TimeSpan.Zero ? AppLockViewModel.FormatTooManyAttempts(delay) : Strings.Reminder_Wrong;
            }
        }
        finally
        {
            Passphrase = "";
            IsBusy = false;
        }
    }

    private bool CanNotNow() => !IsBusy;

    [RelayCommand(CanExecute = nameof(CanNotNow))]
    private async Task NotNowAsync()
    {
        if (IsBusy) return;
        Passphrase = "";
        IsBusy = true;
        try
        {
            await _prefs.MarkReminderCheckedAsync();
            Closed?.Invoke(this, EventArgs.Empty);
        }
        finally
        {
            Passphrase = "";
            IsBusy = false;
        }
    }

    [RelayCommand]
    private void Done() => Closed?.Invoke(this, EventArgs.Empty);
}
