namespace Recordum.Presentation.Services;

/// <summary>Come si custodisce e si sblocca la chiave del database sul dispositivo (spec §8.1, T10).</summary>
public enum DeviceUnlockMode
{
    /// <summary>Solo biometria forte (Keystore RSA-OAEP): si invalida se si aggiunge un'impronta.</summary>
    Biometric,

    /// <summary>Impronta o credenziale del dispositivo (PIN/sequenza/password), non invalidata da nuove impronte.</summary>
    ScreenLock,

    /// <summary>Chiave ricordata senza richiesta interattiva (libsecret su Linux, Keystore senza auth su Android).</summary>
    Remembered,

    /// <summary>Nessuna chiave salvata: passphrase ogni volta.</summary>
    PassphraseEachTime,
}

/// <summary>Accesso alla configurazione del portachiavi di sblocco del dispositivo (Desktop: libsecret o vuoto su
/// Windows DPAPI; Android: Keystore con impronta, blocco schermo, senza chiedere, passphrase).</summary>
public interface IDeviceKeyAccess
{
    /// <summary>Modi effettivamente supportati da questo dispositivo/testa in questo momento.</summary>
    IReadOnlyList<DeviceUnlockMode> SupportedModes { get; }

    /// <summary>Il modo predefinito proposto al primo avvio o dopo un'invalidazione; <c>null</c> se il dispositivo
    /// non offre un modo protetto.</summary>
    DeviceUnlockMode? ProposedMode { get; }

    /// <summary>Vero se il dispositivo sa coprire l'anteprima nelle app recenti senza bloccare gli screenshot.</summary>
    bool CanHideInRecents { get; }

    /// <summary>Vero da quando <see cref="ConfirmUserAsync"/> parte fino alla sua fine, anche in caso di eccezione.</summary>
    bool IsConfirmingUser { get; }

    /// <summary>Legge il modo attualmente attivo (fuori dal thread UI).</summary>
    Task<DeviceUnlockMode> GetModeAsync(CancellationToken ct = default);

    /// <summary>Riscrive o rimuove la chiave del database nel portachiavi secondo <paramref name="mode"/>.</summary>
    Task SetModeAsync(DeviceUnlockMode mode, CancellationToken ct = default);

    /// <summary>Chiede una conferma interattiva all'utente (impronta o blocco schermo) per sbloccare la schermata di
    /// blocco; restituisce <c>false</c> se annullato o se il modo richiede la passphrase.</summary>
    Task<bool> ConfirmUserAsync(CancellationToken ct = default);
}

/// <summary>Regole pure sui modi d'apertura, condivise da avvio e portachiavi.</summary>
public static class DeviceUnlockModes
{
    /// <summary>Il modo preferito (l'ultimo tentato o rifiutato) se il dispositivo lo regge ancora, altrimenti il modo
    /// proposto dal dispositivo: tolte tutte le impronte, un modo "impronta" ripiega sul blocco schermo invece di
    /// fallire alla creazione della chiave (review del branch, 2026-12-04).</summary>
    public static DeviceUnlockMode? PreferUsable(DeviceUnlockMode? preferred, DeviceUnlockMode? proposed) =>
        preferred switch
        {
            DeviceUnlockMode.Biometric when proposed == DeviceUnlockMode.Biometric => preferred,
            DeviceUnlockMode.ScreenLock when proposed is DeviceUnlockMode.Biometric or DeviceUnlockMode.ScreenLock => preferred,
            DeviceUnlockMode.Remembered => preferred,
            _ => proposed,
        };
}
