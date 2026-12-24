using System.Buffers.Binary;
using System.Security.Cryptography;

namespace Recordum.Data.Backup;

internal enum EnvelopeErrorKind
{
    BadMagic,
    UnsupportedVersion,
    NewerVersion,
    UnsupportedKdf,
    KdfParamsOutOfRange,
    OversizedPayload,
    Truncated,
    AuthenticationFailed,
    /// <summary>La passphrase è giusta, il contenuto no. Lo sa dire solo una busta col controllo della passphrase.</summary>
    Damaged,
}

/// <summary>
/// I 41 byte in testa a ogni file cifrato di Recordum (<c>.recbak</c> e <c>.rcsync</c>): firma, versione, come si ricava la chiave
/// dalla passphrase, salt e nonce. Si scrivono, si leggono e si controllano solo qui.
/// </summary>
internal sealed class EnvelopeHeader
{
    internal const int SaltLen = 16;
    internal const int NonceLen = 12;
    internal const int Length = NonceAt + NonceLen;

    private const int VersionAt = 4;       // 5..7 riservati
    private const int KdfAt = 8;
    private const int MemoryAt = 9;
    private const int IterationsAt = 11;
    private const int ParallelismAt = 12;
    private const int SaltAt = 13;
    private const int NonceAt = SaltAt + SaltLen;

    private const byte KdfArgon2id = 0x01;
    private const ushort DefaultMemoryMib = 64;
    private const byte DefaultIterations = 4;
    private const byte DefaultParallelism = 2;

    // CR3: i parametri arrivano da un file di cui non ci si fida. I tetti lasciano spazio per alzarli in futuro, ma un file
    // costruito apposta non può far chiedere 64 GiB ad Argon2id.
    private const int MinMemoryMib = 8;
    private const int MaxMemoryMib = 1024;
    private const byte MaxIterations = 24;
    private const byte MaxParallelism = 8;

    private EnvelopeHeader(byte[] bytes) => Bytes = bytes;

    /// <summary>I byte com'erano nel file: dalla versione 2 sono autenticati insieme al contenuto.</summary>
    internal byte[] Bytes { get; }
    internal byte Version => Bytes[VersionAt];
    internal ReadOnlySpan<byte> Nonce => Bytes.AsSpan(NonceAt, NonceLen);
    private ushort MemoryMib => BinaryPrimitives.ReadUInt16BigEndian(Bytes.AsSpan(MemoryAt, sizeof(ushort)));

    internal Task<byte[]> DeriveKeyAsync(Func<string, byte[], ushort, byte, byte, Task<byte[]>> derive, string passphrase) =>
        derive(passphrase, Bytes[SaltAt..NonceAt], MemoryMib, Bytes[IterationsAt], Bytes[ParallelismAt]);

    /// <param name="salt">Vuoto = uno nuovo a caso. Il nonce è sempre nuovo.</param>
    internal static EnvelopeHeader Create(ReadOnlySpan<byte> magic, byte version, ReadOnlySpan<byte> salt)
    {
        if (!salt.IsEmpty && salt.Length != SaltLen)
            throw new ArgumentException($"Salt must be {SaltLen} bytes.", nameof(salt));

        var bytes = new byte[Length];
        magic.CopyTo(bytes);
        bytes[VersionAt] = version;
        bytes[KdfAt] = KdfArgon2id;
        BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(MemoryAt), DefaultMemoryMib);
        bytes[IterationsAt] = DefaultIterations;
        bytes[ParallelismAt] = DefaultParallelism;
        if (salt.IsEmpty) RandomNumberGenerator.Fill(bytes.AsSpan(SaltAt, SaltLen));
        else salt.CopyTo(bytes.AsSpan(SaltAt));
        RandomNumberGenerator.Fill(bytes.AsSpan(NonceAt, NonceLen));
        return new EnvelopeHeader(bytes);
    }

    /// <summary>Legge la testa e rifiuta quello che questa versione dell'app non sa aprire, prima di ricavare la chiave. La versione si
    /// guarda per prima: di un formato più nuovo il resto potrebbe voler dire altro.</summary>
    internal static async Task<EnvelopeHeader> ReadAsync(
        Stream input, byte[] magic, byte oldest, byte newest, Func<EnvelopeErrorKind, string, Exception> createException, CancellationToken ct)
    {
        var bytes = new byte[Length];
        var read = await input.ReadAtLeastAsync(bytes, bytes.Length, throwOnEndOfStream: false, ct).ConfigureAwait(false);
        if (read < magic.Length || !bytes.AsSpan(0, magic.Length).SequenceEqual(magic))
            throw createException(EnvelopeErrorKind.BadMagic, "Not the expected kind of Recordum file.");
        if (read < bytes.Length)
            throw createException(EnvelopeErrorKind.Truncated, "The file ends inside its header.");

        var header = new EnvelopeHeader(bytes);
        if (header.Version < oldest)
            throw createException(EnvelopeErrorKind.UnsupportedVersion, $"Unsupported envelope version {header.Version}.");
        if (header.Version > newest)
            throw createException(EnvelopeErrorKind.NewerVersion, $"Envelope version {header.Version} requires a newer version of Recordum.");
        if (bytes[KdfAt] != KdfArgon2id)
            throw createException(EnvelopeErrorKind.UnsupportedKdf, $"Unsupported KDF {bytes[KdfAt]}.");
        if (header.MemoryMib is < MinMemoryMib or > MaxMemoryMib
            || bytes[IterationsAt] is < 1 or > MaxIterations
            || bytes[ParallelismAt] is < 1 or > MaxParallelism)
            throw createException(EnvelopeErrorKind.KdfParamsOutOfRange, "KDF parameters out of range.");
        return header;
    }
}
