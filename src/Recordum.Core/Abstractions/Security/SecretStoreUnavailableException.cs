namespace Recordum.Core.Abstractions.Security;

/// <summary>Ogni guasto del portachiavi (libreria assente, servizio irraggiungibile, collezione bloccata,
/// rifiuto biometrico) esce così. Il messaggio non contiene mai il valore di un segreto.</summary>
public sealed class SecretStoreUnavailableException : Exception
{
    /// <summary>Valorizzato quando il portachiavi non ha aperto la chiave per un rifiuto dell'utente,
    /// invalidazione del sensore o blocco dei tentativi; <c>null</c> per un guasto generico.</summary>
    public SecretDeclineReason? Declined { get; }

    public SecretStoreUnavailableException(string message, SecretDeclineReason? declined = null)
        : base(message)
    {
        Declined = declined;
    }

    public SecretStoreUnavailableException(string message, Exception inner, SecretDeclineReason? declined = null)
        : base(message, inner)
    {
        Declined = declined;
    }
}
