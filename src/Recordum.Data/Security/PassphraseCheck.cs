using System.Security.Cryptography;
using Recordum.Core.Abstractions.Security;
using Recordum.Core.Errors;

namespace Recordum.Data.Security;

/// <summary>Verifica una passphrase rispetto alla chiave attualmente aperta tramite Argon2id sul salt della cartella dati.</summary>
public sealed class PassphraseCheck(IDbStoragePaths paths, IDbKeyProvider current) : IPassphraseCheck
{
    private readonly IDbStoragePaths _paths = paths ?? throw new ArgumentNullException(nameof(paths));
    private readonly IDbKeyProvider _current = current ?? throw new ArgumentNullException(nameof(current));

    public async Task<bool> MatchesAsync(string passphrase, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(passphrase) || passphrase.Length < PassphraseKeyProvider.MinPassphraseLength)
            return false;

        return await Task.Run(async () =>
        {
            try
            {
                var probe = new PassphraseKeyProvider(passphrase, _paths.SaltFilePath);
                using var candidate = await probe.GetKeyAsync(ct).ConfigureAwait(false);
                using var actual = await _current.GetKeyAsync(ct).ConfigureAwait(false);
                return CryptographicOperations.FixedTimeEquals(candidate.RawKey, actual.RawKey);
            }
            catch (KeyUnavailableException)
            {
                return false;
            }
        }, ct).ConfigureAwait(false);
    }
}
