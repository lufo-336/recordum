namespace Recordum.Core.Abstractions.Security;

/// <summary>Verifica che una passphrase corrisponda alla chiave del database attualmente aperta, senza aprire il database né scrivere file.</summary>
public interface IPassphraseCheck
{
    Task<bool> MatchesAsync(string passphrase, CancellationToken ct = default);
}
