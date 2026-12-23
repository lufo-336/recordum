using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Recordum.Core.Abstractions.Security;
using Recordum.Presentation.Resources;
using Recordum.Presentation.Services;

namespace Recordum.Presentation.ViewModels.Startup;

/// <summary>La schermata che sta davanti all'app: chiede (o crea) la passphrase del database.
/// Non conosce Argon2 né SQLCipher — <see cref="IDbUnlockService"/> lo fa — e non sa in che finestra
/// vive: chi la mostra aspetta <see cref="Result"/>, che si completa solo quando lo sblocco riesce
/// (o viene annullato con <see cref="Cancel"/>).
/// <para>I testi sono proprietà del ViewModel, non letti dalla vista: la vista si lega e basta.
/// Sono letti alla costruzione. Su Avalonia la finestra di sblocco si mostra nella cultura del sistema operativo: la
/// lingua scelta dall'utente vive nel database cifrato, che a quel punto e' ancora chiuso.</para></summary>
public sealed partial class UnlockViewModel : ObservableObject
{
    private readonly IDbUnlockService _service;
    private readonly DbUnlockState _state;
    private readonly RememberUnavailableReason _rememberUnavailable;
    private readonly DeviceUnlockMode? _declinedMode;
    private readonly DeviceUnlockMode? _proposedMode;
    private readonly Func<Task<StoredKeyResult>>? _retryStoredKeyAsync;
    private readonly TaskCompletionSource<IDbKeyProvider> _result = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private SecretDeclineReason? _declined;

    /// <param name="canRememberOnDevice">Il portachiavi c'e'. Lo decide chi costruisce la finestra, fuori dal thread UI
    /// (la sonda puo' bloccare): il ViewModel non lo chiede al servizio.</param>
    /// <param name="storedKeyRejected">La chiave ricordata e' stata provata e non apriva piu' i dati.</param>
    /// <param name="rememberUnavailable">Perche' la casella e' spenta, quando lo e': cambia la spiegazione (F2c-5).</param>
    /// <param name="declined">Ragione per cui lo sblocco con impronta/blocco schermo ha chiesto la passphrase.</param>
    /// <param name="declinedMode">Modo a cui si riferiva <paramref name="declined"/> (distingue impronta e blocco schermo su <c>KeyInvalidated</c>).</param>
    /// <param name="proposedMode">Modo proposto dalla testa per la casella "Ricorda" (Android: Biometric/ScreenLock/null; Desktop: null).</param>
    /// <param name="rememberOnDeviceDefault">Stato iniziale della casella quando attiva; <c>null</c> = <paramref name="canRememberOnDevice"/> (Desktop).</param>
    /// <param name="retryStoredKeyAsync">Richiama il tentativo biometrico dal pulsante "Riprova".</param>
    public UnlockViewModel(
        IDbUnlockService service,
        DbUnlockState state,
        bool canRememberOnDevice,
        bool storedKeyRejected,
        RememberUnavailableReason rememberUnavailable = RememberUnavailableReason.NoKeyring,
        SecretDeclineReason? declined = null,
        DeviceUnlockMode? declinedMode = null,
        DeviceUnlockMode? proposedMode = null,
        bool? rememberOnDeviceDefault = null,
        Func<Task<StoredKeyResult>>? retryStoredKeyAsync = null)
    {
        ArgumentNullException.ThrowIfNull(service);
        _service = service;
        _state = state;
        CanRemember = canRememberOnDevice;
        _rememberOnDevice = canRememberOnDevice && (rememberOnDeviceDefault ?? true);
        _storedKeyRejected = storedKeyRejected;
        _rememberUnavailable = rememberUnavailable;
        _declinedMode = declinedMode;
        _proposedMode = proposedMode;
        _retryStoredKeyAsync = retryStoredKeyAsync;
        if (state == DbUnlockState.Unsupported) _errorMessage = Strings.Unlock_Unsupported;
        ApplyDeclinedState(declined);
    }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SubmitCommand))]
    [NotifyCanExecuteChangedFor(nameof(RetryBiometricCommand))]
    private bool _isBusy;

    [ObservableProperty]
    private string _passphrase = "";

    [ObservableProperty]
    private string _confirmation = "";

    [ObservableProperty]
    private string? _errorMessage;

    /// <summary>La casella "Ricorda su questo dispositivo": spuntata se il portachiavi c'e', altrimenti spenta.</summary>
    [ObservableProperty]
    private bool _rememberOnDevice;

    /// <summary>Mostra la riga sopra il campo: la chiave ricordata non apre piu' i dati.</summary>
    [ObservableProperty]
    private bool _storedKeyRejected;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowDeclined))]
    private string? _declinedMessage;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RetryBiometricCommand))]
    private bool _showRetryBiometric;

    [ObservableProperty]
    private string _rememberLabel = Strings.Unlock_RememberOnDevice;

    [ObservableProperty]
    private string? _biometricFallbackHint;

    /// <summary>Il portachiavi c'e': la casella e' modificabile.</summary>
    public bool CanRemember { get; }

    /// <summary>La casella si mostra (non nel modulo inerte "non supportato").</summary>
    public bool ShowRemember => !IsUnsupported;

    /// <summary>La spiegazione al posto della casella attiva: senza portachiavi la passphrase si chiede a ogni avvio.</summary>
    public bool ShowRememberUnavailable => ShowRemember && !CanRemember;

    /// <summary>Mostra la riga gialla quando lo sblocco biometrico o con blocco schermo è stato rifiutato.</summary>
    public bool ShowDeclined => DeclinedMessage is not null;

    /// <summary>Solo la creazione chiede di ripetere la passphrase: chi la sta scegliendo, e non ne
    /// esiste un recupero, non deve poterla sbagliare a digitare.</summary>
    public bool RequiresConfirmation => _state == DbUnlockState.NeedsCreation;

    /// <summary>Un database Windows su un sistema senza DPAPI: nessuna passphrase lo apre, il modulo
    /// è inerte e resta il messaggio.</summary>
    public bool IsUnsupported => _state == DbUnlockState.Unsupported;

#pragma warning disable CA1822 // proprietà d'istanza apposta: la vista si lega a un'istanza, non a un membro statico
    public string Title => Strings.Unlock_Title;

    public string Heading => RequiresConfirmation ? Strings.Unlock_CreateHeading : Strings.Unlock_EnterHeading;

    /// <summary>L'avvertenza "non si può recuperare": solo alla creazione, quando la si può ancora leggere.</summary>
    public string? Hint => RequiresConfirmation ? Strings.Unlock_CreateHint : null;

    public string PassphraseLabel => Strings.Unlock_PassphraseLabel;

    public string ConfirmLabel => Strings.Unlock_ConfirmLabel;

    public string SubmitLabel => Strings.Unlock_Submit;

    public string RetryBiometricLabel => Strings.Unlock_RetryBiometric;

    public string RememberUnavailableHint => _rememberUnavailable switch
    {
        RememberUnavailableReason.TimedOut => Strings.Unlock_RememberTimedOut,
        RememberUnavailableReason.NotSupported => Strings.Unlock_RememberNotSupported,
        _ => Strings.Unlock_RememberUnavailable,
    };

    public string StoredKeyRejectedMessage => Strings.Unlock_StoredKeyRejected;
#pragma warning restore CA1822

    /// <summary>Si completa col provider quando lo sblocco riesce; è annullato da <see cref="Cancel"/>.</summary>
    public Task<IDbKeyProvider> Result => _result.Task;

    /// <summary>La finestra è stata chiusa senza sbloccare: chi aspetta <see cref="Result"/> non resti appeso.</summary>
    public void Cancel() => _result.TrySetCanceled();

    private bool CanSubmit() => !IsBusy && !IsUnsupported && !_result.Task.IsCompleted;

    private bool CanRetryBiometric() =>
        !IsBusy && !IsUnsupported && !_result.Task.IsCompleted && _declined == SecretDeclineReason.Cancelled;

    private void ApplyDeclinedState(SecretDeclineReason? declined)
    {
        _declined = declined;
        DeclinedMessage = FormatDeclinedMessage(declined, _declinedMode);
        ShowRetryBiometric = !IsUnsupported && declined == SecretDeclineReason.Cancelled;
        RememberLabel = FormatRememberLabel(_proposedMode, declined);
        BiometricFallbackHint = ShowRemember && CanRemember && _proposedMode is DeviceUnlockMode.Biometric or DeviceUnlockMode.ScreenLock
            ? Strings.Unlock_Biometric_Fallback
            : null;
        if (declined == SecretDeclineReason.KeyInvalidated && CanRemember &&
            _proposedMode is DeviceUnlockMode.Biometric or DeviceUnlockMode.ScreenLock)
        {
            RememberOnDevice = true;
        }
    }

    private static string? FormatDeclinedMessage(SecretDeclineReason? declined, DeviceUnlockMode? declinedMode) =>
        declined switch
        {
            SecretDeclineReason.Cancelled => Strings.Unlock_Declined_Cancelled,
            SecretDeclineReason.KeyInvalidated => declinedMode == DeviceUnlockMode.ScreenLock
                ? Strings.Unlock_Declined_KeyInvalidated_ScreenLock
                : Strings.Unlock_Declined_KeyInvalidated,
            SecretDeclineReason.TooManyAttempts => Strings.Unlock_Declined_TooManyAttempts,
            SecretDeclineReason.Unavailable => Strings.Unlock_Declined_Unavailable,
            _ => null,
        };

    private static string FormatRememberLabel(DeviceUnlockMode? proposedMode, SecretDeclineReason? declined) =>
        proposedMode switch
        {
            DeviceUnlockMode.Biometric => declined == SecretDeclineReason.KeyInvalidated
                ? Strings.Unlock_Biometric_ReEnable
                : Strings.Unlock_Biometric_Enable,
            DeviceUnlockMode.ScreenLock => Strings.Unlock_ScreenLock_Enable,
            _ => Strings.Unlock_RememberOnDevice,
        };

    [RelayCommand(CanExecute = nameof(CanRetryBiometric))]
    private async Task RetryBiometricAsync()
    {
        if (!CanRetryBiometric()) return;
        ErrorMessage = null;
        IsBusy = true;
        try
        {
            var attempt = _retryStoredKeyAsync is not null
                ? await _retryStoredKeyAsync().ConfigureAwait(true)
                : await Task.Run(() => _service.TryUnlockWithStoredKeyAsync()).ConfigureAwait(true);

            switch (attempt.Outcome)
            {
                case StoredKeyOutcome.Unlocked when attempt.Provider is not null:
                    Passphrase = "";
                    Confirmation = "";
                    _result.TrySetResult(attempt.Provider);
                    break;
                case StoredKeyOutcome.Declined:
                    ApplyDeclinedState(attempt.Declined);
                    break;
                case StoredKeyOutcome.StoredKeyRejected:
                    StoredKeyRejected = true;
                    ApplyDeclinedState(null);
                    break;
                default:
                    ApplyDeclinedState(SecretDeclineReason.Unavailable);
                    break;
            }
        }
#pragma warning disable CA1031 // un guasto imprevisto del portachiavi non deve lasciare la finestra appesa a "occupato"
        catch (Exception)
#pragma warning restore CA1031
        {
            ApplyDeclinedState(SecretDeclineReason.Unavailable);
        }
        finally
        {
            IsBusy = false;
            SubmitCommand.NotifyCanExecuteChanged();
            RetryBiometricCommand.NotifyCanExecuteChanged();
        }
    }

    [RelayCommand(CanExecute = nameof(CanSubmit))]
    private async Task SubmitAsync()
    {
        // AsyncRelayCommand.ExecuteAsync NON consulta CanExecute (solo Execute lo fa, via la UI): il
        // pulsante grigio da solo non basta, e il modulo "non supportato" chiamerebbe il servizio.
        if (!CanSubmit()) return;
        ErrorMessage = null;

        if (RequiresConfirmation && !string.Equals(Passphrase, Confirmation, StringComparison.Ordinal))
        {
            ErrorMessage = Strings.Unlock_Mismatch;   // prima del servizio: nessun Argon2 per un refuso
            return;
        }

        IsBusy = true;
        try
        {
            var outcome = await _service.UnlockAsync(_state, Passphrase, !CanRemember ? RememberChoice.LeaveAsIs : RememberOnDevice ? RememberChoice.Remember : RememberChoice.Forget);
            switch (outcome.Outcome)
            {
                case UnlockOutcome.Unlocked when outcome.Provider is not null:
                    Passphrase = "";
                    Confirmation = "";
                    _result.TrySetResult(outcome.Provider);
                    break;
                case UnlockOutcome.WrongPassphrase:
                    Passphrase = "";   // quella sbagliata non resta nel campo
                    ErrorMessage = Strings.Unlock_WrongPassphrase;
                    break;
                case UnlockOutcome.PassphraseTooShort:
                    ErrorMessage = Strings.Unlock_TooShort;
                    break;
                default:
                    ErrorMessage = Strings.Unlock_Failed;
                    break;
            }
        }
#pragma warning disable CA1031 // un servizio che lancia non deve lasciare la finestra appesa a "occupato"
        catch (Exception)
#pragma warning restore CA1031
        {
            ErrorMessage = Strings.Unlock_Failed;
        }
        finally
        {
            IsBusy = false;
            SubmitCommand.NotifyCanExecuteChanged();   // dopo un successo, CanSubmit diventa false
            RetryBiometricCommand.NotifyCanExecuteChanged();
        }
    }
}

/// <summary>Perche' la passphrase non si puo' ricordare in questo avvio.</summary>
public enum RememberUnavailableReason
{
    /// <summary>Nessun portachiavi raggiungibile (Linux senza Secret Service): si chiedera' a ogni avvio.</summary>
    NoKeyring,
    /// <summary>Il portachiavi c'e' ma non ha risposto in tempo: vale solo per questo avvio.</summary>
    TimedOut,
    /// <summary>Il sistema non ha un portachiavi che Recordum usa (Windows con un database a passphrase).</summary>
    NotSupported,
}
