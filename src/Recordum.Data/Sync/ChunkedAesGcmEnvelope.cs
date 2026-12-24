using System.Security.Cryptography;
using Recordum.Data.Backup;

namespace Recordum.Data.Sync;

/// <summary>
/// Busta binaria autenticata a blocchi (<c>Argon2id</c> + <c>AES-256-GCM</c>, versione <c>0x02</c>).
/// Cifra e decifra flussi in memoria costante: ogni blocco porta il proprio tag da 16 byte, l'ultimo blocco ha sempre
/// meno di <c>chunkSize</c> byte in chiaro (vuoto se il chiaro finisce sul confine) e ogni blocco autentica i 41 byte
/// di intestazione come AAD. La usano <c>.rcsync</c> e <c>.recbak</c>.
/// </summary>
internal sealed class ChunkedAesGcmEnvelope
{
    internal const byte FormatVersion = 0x02;
    internal const int DefaultChunkSize = 1 << 20;

    private readonly byte[] _magic;
    private readonly Func<EnvelopeErrorKind, string, Exception> _createException;
    private readonly Func<string, byte[], ushort, byte, byte, Task<byte[]>> _deriveKey;
    private readonly int _chunkSize;
    private readonly bool _passphraseCheck;

    /// <param name="passphraseCheck">Dopo la testa, 16 byte che autenticano la testa e basta: una passphrase sbagliata si riconosce prima
    /// di leggere il contenuto, e un contenuto rovinato non sembra più una passphrase sbagliata. Cambia il file: ce l'ha il
    /// <c>.recbak</c>, non il <c>.rcsync</c>, che è un formato già pubblico.</param>
    internal ChunkedAesGcmEnvelope(
        ReadOnlySpan<byte> magic,
        Func<EnvelopeErrorKind, string, Exception> createException,
        Func<string, byte[], ushort, byte, byte, Task<byte[]>> deriveKey,
        int chunkSize = DefaultChunkSize,
        bool passphraseCheck = false)
    {
        if (magic.Length != 4)
            throw new ArgumentException("Envelope magic must be 4 bytes.", nameof(magic));
        ArgumentNullException.ThrowIfNull(createException);
        ArgumentNullException.ThrowIfNull(deriveKey);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(chunkSize);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(chunkSize, int.MaxValue - AesGcmEnvelope.TagLen);

        _magic = magic.ToArray();
        _createException = createException;
        _deriveKey = deriveKey;
        _chunkSize = chunkSize;
        _passphraseCheck = passphraseCheck;
    }

    internal async Task EncryptAsync(
        Stream input,
        Stream output,
        string passphrase,
        ReadOnlyMemory<byte> fixedSalt = default,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentException.ThrowIfNullOrEmpty(passphrase);

        var header = EnvelopeHeader.Create(_magic, FormatVersion, fixedSalt.Span);
        await output.WriteAsync(header.Bytes, ct).ConfigureAwait(false);

        var key = await header.DeriveKeyAsync(_deriveKey, passphrase).ConfigureAwait(false);
        var plainBuffer = new byte[_chunkSize];
        var cipherBuffer = new byte[_chunkSize + AesGcmEnvelope.TagLen];
        try
        {
            EnsureNonZeroKey(key);
            using var gcm = new AesGcm(key, AesGcmEnvelope.TagLen);

            if (_passphraseCheck)
            {
                EncryptChunk(gcm, header, 0, NonceRole.PassphraseCheck, plainBuffer.AsSpan(0, 0), cipherBuffer.AsSpan(0, 0), cipherBuffer.AsSpan(0, AesGcmEnvelope.TagLen));
                await output.WriteAsync(cipherBuffer.AsMemory(0, AesGcmEnvelope.TagLen), ct).ConfigureAwait(false);
            }

            ulong chunkIndex = 0;
            while (true)
            {
                if (chunkIndex > uint.MaxValue)
                    throw _createException(EnvelopeErrorKind.OversizedPayload, "The contents exceed the maximum supported size.");

                var read = await input.ReadAtLeastAsync(plainBuffer, _chunkSize, throwOnEndOfStream: false, ct).ConfigureAwait(false);
                var isFinal = read < _chunkSize;

                EncryptChunk(
                    gcm,
                    header,
                    (uint)chunkIndex,
                    isFinal ? NonceRole.FinalChunk : NonceRole.Chunk,
                    plainBuffer.AsSpan(0, read),
                    cipherBuffer.AsSpan(0, read),
                    cipherBuffer.AsSpan(read, AesGcmEnvelope.TagLen));

                await output.WriteAsync(cipherBuffer.AsMemory(0, read + AesGcmEnvelope.TagLen), ct).ConfigureAwait(false);
                if (isFinal)
                    break;

                chunkIndex++;
            }
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plainBuffer);
            CryptographicOperations.ZeroMemory(key);
        }
    }

    internal async Task DecryptAsync(
        Stream input,
        Stream output,
        string passphrase,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentException.ThrowIfNullOrEmpty(passphrase);

        var header = await EnvelopeHeader.ReadAsync(input, _magic, FormatVersion, FormatVersion, _createException, ct).ConfigureAwait(false);
        await DecryptAsync(header, input, output, passphrase, ct).ConfigureAwait(false);
    }

    /// <summary>Come l'altra, con la testa già letta: chi ha più versioni da aprire sceglie dopo averla vista.</summary>
    internal async Task DecryptAsync(EnvelopeHeader header, Stream input, Stream output, string passphrase, CancellationToken ct)
    {
        var key = await header.DeriveKeyAsync(_deriveKey, passphrase).ConfigureAwait(false);
        var plainBuffer = new byte[_chunkSize];
        var cipherBuffer = new byte[_chunkSize + AesGcmEnvelope.TagLen];
        try
        {
            EnsureNonZeroKey(key);
            using var gcm = new AesGcm(key, AesGcmEnvelope.TagLen);

            if (_passphraseCheck)
            {
                if (await input.ReadAtLeastAsync(cipherBuffer.AsMemory(0, AesGcmEnvelope.TagLen), AesGcmEnvelope.TagLen, throwOnEndOfStream: false, ct).ConfigureAwait(false) < AesGcmEnvelope.TagLen)
                    throw _createException(EnvelopeErrorKind.Truncated, "The file ends before its contents.");
                DecryptChunk(gcm, header, 0, NonceRole.PassphraseCheck, cipherBuffer.AsSpan(0, 0), cipherBuffer.AsSpan(0, AesGcmEnvelope.TagLen), plainBuffer.AsSpan(0, 0));
            }

            ulong chunkIndex = 0;
            while (true)
            {
                if (chunkIndex > uint.MaxValue)
                    throw _createException(EnvelopeErrorKind.OversizedPayload, "The contents exceed the maximum supported size.");

                var read = await input.ReadAtLeastAsync(cipherBuffer, cipherBuffer.Length, throwOnEndOfStream: false, ct).ConfigureAwait(false);
                if (read < AesGcmEnvelope.TagLen)
                    throw _createException(EnvelopeErrorKind.Truncated, "The file ends before its last chunk.");

                var isFinal = read < cipherBuffer.Length;
                var plainLen = read - AesGcmEnvelope.TagLen;

                DecryptChunk(
                    gcm,
                    header,
                    (uint)chunkIndex,
                    isFinal ? NonceRole.FinalChunk : NonceRole.Chunk,
                    cipherBuffer.AsSpan(0, plainLen),
                    cipherBuffer.AsSpan(plainLen, AesGcmEnvelope.TagLen),
                    plainBuffer.AsSpan(0, plainLen));

                if (plainLen > 0)
                    await output.WriteAsync(plainBuffer.AsMemory(0, plainLen), ct).ConfigureAwait(false);

                if (isFinal)
                {
                    if (await input.ReadAtLeastAsync(cipherBuffer.AsMemory(0, 1), 1, throwOnEndOfStream: false, ct).ConfigureAwait(false) > 0)
                        throw _createException(ContentsError, "Trailing data after the last chunk.");
                    break;
                }

                chunkIndex++;
            }
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plainBuffer);
            CryptographicOperations.ZeroMemory(key);
        }
    }

    /// <summary>Che cosa dire di un blocco che non si autentica: se la passphrase è già stata controllata, il guasto è nel file.</summary>
    private EnvelopeErrorKind ContentsError => _passphraseCheck ? EnvelopeErrorKind.Damaged : EnvelopeErrorKind.AuthenticationFailed;

    /// <summary>L'ultimo byte del nonce dice che cosa autentica: i tre usi della stessa chiave non si scambiano mai fra loro.</summary>
    private enum NonceRole : byte
    {
        Chunk = 0x00,
        FinalChunk = 0x01,
        PassphraseCheck = 0x02,
    }

    private void DecryptChunk(
        AesGcm gcm,
        EnvelopeHeader header,
        uint chunkIndex,
        NonceRole role,
        ReadOnlySpan<byte> cipherSpan,
        ReadOnlySpan<byte> tagSpan,
        Span<byte> plainSpan)
    {
        Span<byte> nonce = stackalloc byte[EnvelopeHeader.NonceLen];
        ComputeNonce(header.Nonce, chunkIndex, role, nonce);
        try
        {
            gcm.Decrypt(nonce, cipherSpan, tagSpan, plainSpan, header.Bytes);
        }
        catch (AuthenticationTagMismatchException)
        {
            throw role == NonceRole.PassphraseCheck
                ? _createException(EnvelopeErrorKind.AuthenticationFailed, "Wrong passphrase, or a damaged header.")
                : _createException(ContentsError, "The contents are damaged, or the passphrase is wrong.");
        }
    }

    private static void EncryptChunk(
        AesGcm gcm,
        EnvelopeHeader header,
        uint chunkIndex,
        NonceRole role,
        ReadOnlySpan<byte> plainSpan,
        Span<byte> cipherSpan,
        Span<byte> tagSpan)
    {
        Span<byte> nonce = stackalloc byte[EnvelopeHeader.NonceLen];
        ComputeNonce(header.Nonce, chunkIndex, role, nonce);
        gcm.Encrypt(nonce, plainSpan, cipherSpan, tagSpan, header.Bytes);
    }

    private static void ComputeNonce(ReadOnlySpan<byte> baseNonce, uint chunkIndex, NonceRole role, Span<byte> destination)
    {
        baseNonce.CopyTo(destination);
        destination[7] ^= (byte)(chunkIndex >> 24);
        destination[8] ^= (byte)(chunkIndex >> 16);
        destination[9] ^= (byte)(chunkIndex >> 8);
        destination[10] ^= (byte)chunkIndex;
        destination[11] ^= (byte)role;
    }

    private static void EnsureNonZeroKey(ReadOnlySpan<byte> key)
    {
        // Difesa in profondità: una chiave tutta a zero (cache azzerata altrove) non cifra né decifra mai.
        if (key.Length != AesGcmEnvelope.KeyLen)
            throw new CryptographicException($"Derived key must be {AesGcmEnvelope.KeyLen} bytes.");
        Span<byte> zeros = stackalloc byte[AesGcmEnvelope.KeyLen];
        if (CryptographicOperations.FixedTimeEquals(key, zeros))
            throw new CryptographicException("Derived key is all zero.");
    }
}
