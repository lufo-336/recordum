using System.Globalization;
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
    IClock clock,
    PassphraseAttempts attempts) : ObservableObject
{
    private readonly IDeviceKeyAccess _keys = keys ?? throw new ArgumentNullException(nameof(keys));
    private readonly IPassphraseCheck _check = check ?? throw new ArgumentNullException(nameof(check));
    private readonly SecurityPreferences _prefs = prefs ?? throw new ArgumentNullException(nameof(prefs));
    private readonly IClock _clock = clock ?? throw new ArgumentNullException(nameof(clock));
    private readonly PassphraseAttempts _attempts = attempts ?? throw new ArgumentNullException(nameof(attempts));

    private bool _armed;
    private bool _paused;
    private DateTimeOffset? _pausedAt;
    private int _resumeSeq;
    private bool _confirmingDevice;
    private bool _pausedDuringPrompt;

    // Usciti mentre l'app chiedeva l'impronta: Android annulla il riquadro, e al ritorno va riaperto.
    private bool _leftDuringPrompt;

    // Riaperto da solo una volta per rientro: dove è il riquadro stesso a mettere in pausa l'app, chi lo annulla se lo ritroverebbe davanti per
    // sempre, e non arriverebbe più al campo della passphrase.
    private bool _askedAgain;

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
        if (!_armed) return;
        if (_confirmingDevice)
        {
            _leftDuringPrompt = true;
            return;
        }
        _paused = true;
        if (_pausedAt is not null) return;
        _pausedAt = _clock.UtcNow;
        // Un riquadro di sistema chiesto da Impostazioni mette in pausa l'activity: non è un'uscita, ma neanche un
        // lasciapassare (l'utente può andarsene col riquadro aperto). Gli si concede al più un minuto.
        _pausedDuringPrompt = _keys.IsConfirmingUser;
    }

    public async Task OnResumedAsync()
    {
        if (!_armed) return;
        if (_confirmingDevice)
        {
            _leftDuringPrompt = false;   // il riquadro è ancora aperto: era lui a coprire l'app
            return;
        }
        _paused = false;
        if (IsLocked)
        {
            await AskAgainAsync();
            return;
        }
        if (_pausedAt is null) return;

        var seq = ++_resumeSeq;
        var mode = await _keys.GetModeAsync();
        if (_paused || seq != _resumeSeq) return;
        if (_pausedAt is not { } pausedAt) return;
        var duringPrompt = _pausedDuringPrompt;
        _pausedAt = null;
        _pausedDuringPrompt = false;
        if (IsLocked) return;

        if (mode == DeviceUnlockMode.Remembered) return;
        var timeout = _prefs.RelockMinutes;
        if (duringPrompt && timeout >= 0) timeout = Math.Max(timeout, 1);
        if (!AccessPolicy.ShouldRelock(pausedAt, _clock.UtcNow, timeout)) return;

        IsLocked = true;
        _askedAgain = false;
        CanUseDevice = mode is DeviceUnlockMode.Biometric or DeviceUnlockMode.ScreenLock;
        ErrorMessage = null;
        Passphrase = "";

        if (CanUseDevice)
            await UnlockWithDeviceAsync();
    }

    /// <summary>Tornati su un'app già bloccata: l'impronta si richiede da sola, come al primo rientro. Con la sola schermata del blocco davanti,
    /// il campo della passphrase sembra l'unica strada.</summary>
    private async Task AskAgainAsync()
    {
        if (IsBusy) return;   // si sta controllando la passphrase: il tempo passato fuori lo conta lei, appena finisce
        var left = _pausedAt is not null;
        var interrupted = _leftDuringPrompt && !_askedAgain;
        _pausedAt = null;
        _pausedDuringPrompt = false;
        _leftDuringPrompt = false;
        if (!left && !interrupted) return;
        _askedAgain = !left;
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
        var wait = _attempts.RemainingWait();
        if (wait > TimeSpan.Zero)
        {
            ErrorMessage = FormatTooManyAttempts(wait);
            return;
        }

        IsBusy = true;
        ErrorMessage = null;
        var awayTooLong = false;
        try
        {
            var matches = await _check.MatchesAsync(candidate);
            // Usciti e rientrati prima della risposta (a schermo spento Android può fermare il controllo a metà per ore): chi ha il telefono
            // adesso può non essere chi l'ha scritta.
            if (!_paused)
            {
                awayTooLong = _pausedAt is { } left && AccessPolicy.ShouldRelock(left, _clock.UtcNow, _prefs.RelockMinutes);
                _pausedAt = null;
            }

            if (!matches)
            {
                var delay = _attempts.RecordFailure();
                ErrorMessage = delay > TimeSpan.Zero ? FormatTooManyAttempts(delay) : Strings.Unlock_WrongPassphrase;
            }
            else if (!awayTooLong)
            {
                Unlock();
            }
        }
        finally
        {
            Passphrase = "";
            IsBusy = false;
        }

        if (awayTooLong) await UnlockWithDeviceAsync();
    }

    private void Unlock()
    {
        _attempts.RecordSuccess();
        IsLocked = false;
        ErrorMessage = null;
        Passphrase = "";
        Unlocked?.Invoke(this, EventArgs.Empty);
    }

    internal static string FormatTooManyAttempts(TimeSpan remaining)
    {
        var seconds = Math.Max(1, (int)Math.Ceiling(remaining.TotalSeconds));
#pragma warning disable CA1863 // la cultura può cambiare nei test
        return string.Format(CultureInfo.CurrentCulture, Strings.Lock_TooManyAttempts, seconds);
#pragma warning restore CA1863
    }
}
