namespace Recordum.Core.Abstractions.Security;

/// <summary>Perché lo sblocco biometrico o con blocco schermo non ha consegnato la chiave.</summary>
public enum SecretDeclineReason
{
    /// <summary>L'utente ha annullato il riquadro o ha scelto "Usa la passphrase".</summary>
    Cancelled,

    /// <summary>Una nuova impronta o un cambio del blocco schermo ha invalidato la chiave del Keystore.</summary>
    KeyInvalidated,

    /// <summary>Troppi tentativi falliti: sensore temporaneamente o permanentemente bloccato.</summary>
    TooManyAttempts,

    /// <summary>Sensore o credenziale non disponibili in questo momento.</summary>
    Unavailable,
}
