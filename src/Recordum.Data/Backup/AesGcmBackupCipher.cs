using System.Security.Cryptography;
using System.Text;
using Konscious.Security.Cryptography;
using Recordum.Core.Abstractions.Security;
using Recordum.Core.Backup;
using Recordum.Data.Sync;

namespace Recordum.Data.Backup;

/// <summary>
/// Il file <c>.recbak</c> (<c>docs/formats/backup-file.md</c>). Si scrive nella versione 2, a blocchi e in memoria costante; si legge
/// anche la 1, che si scriveva fino a dicembre 2026.
/// </summary>
public sealed class AesGcmBackupCipher : IBackupCipher
{
    private static readonly byte[] Magic = "RCBK"u8.ToArray();
    private readonly ChunkedAesGcmEnvelope _chunked;
    private readonly AesGcmEnvelope _version1;

    public AesGcmBackupCipher()
        : this(AesGcmEnvelope.DeriveKeyArgon2idAsync)
    {
    }

    internal AesGcmBackupCipher(
        Func<string, byte[], ushort, byte, byte, Task<byte[]>> deriveKey, int chunkSize = ChunkedAesGcmEnvelope.DefaultChunkSize)
    {
        _chunked = new ChunkedAesGcmEnvelope(Magic, CreateException, deriveKey, chunkSize, passphraseCheck: true);
        _version1 = new AesGcmEnvelope(CreateException, deriveKey);
    }

    public Task EncryptAsync(Stream input, Stream output, string passphrase, CancellationToken ct = default) =>
        _chunked.EncryptAsync(input, output, passphrase, ct: ct);

    public async Task DecryptAsync(Stream input, Stream output, string passphrase, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentException.ThrowIfNullOrEmpty(passphrase);

        var header = await EnvelopeHeader.ReadAsync(
            input, Magic, AesGcmEnvelope.FormatVersion, ChunkedAesGcmEnvelope.FormatVersion, CreateException, ct).ConfigureAwait(false);
        if (header.Version == AesGcmEnvelope.FormatVersion)
            await _version1.DecryptAsync(header, input, output, passphrase, ct).ConfigureAwait(false);
        else
            await _chunked.DecryptAsync(header, input, output, passphrase, ct).ConfigureAwait(false);
    }

    private static RestoreException CreateException(EnvelopeErrorKind kind, string message) => new(
        kind switch
        {
            EnvelopeErrorKind.AuthenticationFailed => "invalid_passphrase",
            EnvelopeErrorKind.Damaged or EnvelopeErrorKind.Truncated => "damaged",
            EnvelopeErrorKind.NewerVersion => "incompatible_schema",
            _ => "invalid_format",
        },
        message);
}

/// <summary>La versione 1: un blocco solo, autenticato tutto insieme e quindi tenuto in memoria. Non si scrive più, si legge per sempre.</summary>
internal sealed class AesGcmEnvelope(
    Func<EnvelopeErrorKind, string, Exception> createException,
    Func<string, byte[], ushort, byte, byte, Task<byte[]>> deriveKey)
{
    internal const byte FormatVersion = 0x01;
    internal const int TagLen = 16;
    internal const int KeyLen = 32;

    // CR3: un file costruito apposta non può riempire la memoria prima che si controlli la sua autenticazione.
    private const long MaxCipherTextBytes = 2L * 1024 * 1024 * 1024;

    internal async Task DecryptAsync(EnvelopeHeader header, Stream input, Stream output, string passphrase, CancellationToken ct)
    {
        var body = await ReadAllBoundedAsync(input, ct).ConfigureAwait(false);
        if (body.Length < TagLen)
            throw createException(EnvelopeErrorKind.Truncated, "The file ends before its authentication tag.");

        var plain = new byte[body.Length - TagLen];
        var key = await header.DeriveKeyAsync(deriveKey, passphrase).ConfigureAwait(false);
        try
        {
            using var gcm = new AesGcm(key, TagLen);
            gcm.Decrypt(header.Nonce, body.AsSpan(0, plain.Length), body.AsSpan(plain.Length), plain);
        }
        catch (AuthenticationTagMismatchException)
        {
            throw createException(EnvelopeErrorKind.AuthenticationFailed, "Wrong passphrase or damaged file.");
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
        }

        await output.WriteAsync(plain, ct).ConfigureAwait(false);
    }

    internal static async Task<byte[]> DeriveKeyArgon2idAsync(
        string passphrase,
        byte[] salt,
        ushort memMib,
        byte iters,
        byte parallel)
    {
        using var argon = new Argon2id(Encoding.UTF8.GetBytes(passphrase))
        {
            Salt = salt,
            DegreeOfParallelism = parallel,
            Iterations = iters,
            MemorySize = memMib * 1024,
        };
        return await argon.GetBytesAsync(KeyLen).ConfigureAwait(false);
    }

    private async Task<byte[]> ReadAllBoundedAsync(Stream input, CancellationToken ct)
    {
        using var ms = new MemoryStream();
        var buffer = new byte[81920];
        int read;
        while ((read = await input.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
        {
            if (ms.Length + read > MaxCipherTextBytes)
                throw createException(EnvelopeErrorKind.OversizedPayload, "The file exceeds the maximum size of its version.");
            ms.Write(buffer, 0, read);
        }
        return ms.ToArray();
    }
}
