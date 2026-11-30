using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Recordum.Core.Abstractions;
using Recordum.Core.Abstractions.Security;
using Recordum.Presentation.Resources;
using Recordum.Presentation.Services;

namespace Recordum.Presentation.ViewModels.Startup;

/// <summary>Velo di "Blocca di nuovo" sopra la cornice: il database resta aperto e il rientro dopo il timeout chiede conferma.</summary>
public sealed partial class AppLockViewModel(
    IDeviceKeyAccess keys,
    IPassphraseCheck check,
    SecurityPreferences prefs,
    IClock clock) : ObservableObject
{
    private readonly IDeviceKeyAccess _keys = keys ?? throw new ArgumentNullException(nameof(keys));
    private readonly IPassphraseCheck _check = check ?? throw new ArgumentNullException(nameof(check));
    private readonly SecurityPreferences _prefs = prefs ?? throw new ArgumentNullException(nameof(prefs));
    private readonly IClock _clock = clock ?? throw new ArgumentNullException(nameof(clock));

    private bool _armed;
    private DateTimeOffset? _pausedAt;
    private bool _confirmingDevice;

    [ObservableProperty]
    private bool _isLocked;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(UnlockWithDeviceCommand))]
    private bool _canUseDevice;

    [ObservableProperty]
    private string _passphrase = "";

    [ObservableProperty]
    private string? _errorMessage;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(UnlockWithDeviceCommand))]
    [NotifyCanExecuteChangedFor(nameof(UnlockWithPassphraseCommand))]
    private bool _isBusy;

    public event EventHandler? Unlocked;

    public void Arm() => _armed = true;

    public void OnPaused()
    {
        if (!_armed || IsLocked || _confirmingDevice) return;
        _pausedAt = _clock.UtcNow;
    }

    public async Task OnResumedAsync()
    {
        if (!_armed || _confirmingDevice) return;
        if (_pausedAt is not { } pausedAt) return;
        _pausedAt = null;
        if (IsLocked) return;

        var mode = await _keys.GetModeAsync();
        if (mode == DeviceUnlockMode.Remembered) return;
        if (!AccessPolicy.ShouldRelock(pausedAt, _clock.UtcNow, _prefs.RelockMinutes)) return;

        IsLocked = true;
        CanUseDevice = mode is DeviceUnlockMode.Biometric or DeviceUnlockMode.ScreenLock;
        ErrorMessage = null;
        Passphrase = "";

        if (CanUseDevice)
            await UnlockWithDeviceAsync();
    }

    private bool CanUnlockWithDevice() => !IsBusy && CanUseDevice;

    [RelayCommand(CanExecute = nameof(CanUnlockWithDevice))]
    private async Task UnlockWithDeviceAsync()
    {
        if (IsBusy || !CanUseDevice || !IsLocked) return;
        _confirmingDevice = true;
        IsBusy = true;
        ErrorMessage = null;
        try
        {
            if (await _keys.ConfirmUserAsync())
                Unlock();
        }
        finally
        {
            IsBusy = false;
            _confirmingDevice = false;
        }
    }

    private bool CanUnlockWithPassphrase() => !IsBusy;

    [RelayCommand(CanExecute = nameof(CanUnlockWithPassphrase))]
    private async Task UnlockWithPassphraseAsync()
    {
        if (IsBusy || !IsLocked) return;
        var candidate = Passphrase;
        Passphrase = "";
        IsBusy = true;
        ErrorMessage = null;
        try
        {
            if (await _check.MatchesAsync(candidate))
                Unlock();
            else
                ErrorMessage = Strings.Unlock_WrongPassphrase;
        }
        finally
        {
            Passphrase = "";
            IsBusy = false;
        }
    }

    private void Unlock()
    {
        IsLocked = false;
        ErrorMessage = null;
        Passphrase = "";
        Unlocked?.Invoke(this, EventArgs.Empty);
    }
}
