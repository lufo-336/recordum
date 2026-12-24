using System.Security.Cryptography;
using System.Text;
using FluentAssertions;
using Recordum.Core.Backup;
using Recordum.Data.Backup;
using Recordum.Data.Sync;

namespace Recordum.Data.Tests.Backup;

[CollectionDefinition("BackupEnvelope", DisableParallelization = true)]
public sealed class BackupEnvelopeCollection;

/// <summary>Il file <c>.recbak</c> v2 (<c>docs/formats/backup-file.md</c>): che cosa si scrive, e che un file rovinato non si apre mai
/// e dice la cosa giusta. Blocchi da 16 byte e chiave finta per provare ogni byte in poco tempo; quelli veri sono 1 MiB e Argon2id.</summary>
[Collection("BackupEnvelope")]
public sealed class BackupEnvelopeTests
{
    private const string Pass = "correct-horse-battery-staple";
    private const int Chunk = 16;
    private const int Head = 41;
    private const int KeyCheck = 16;
    private const int Body = Head + KeyCheck;
    private const int ChunkOnDisk = Chunk + 16;

    // Ignora i parametri di Argon2id apposta: cambiarli nella testa lascia la stessa chiave, e a rifiutare il file resta solo l'autenticazione.
    private static Task<byte[]> FakeKeyAsync(string passphrase, byte[] salt, ushort mem, byte iterations, byte parallel) =>
        Task.FromResult(SHA256.HashData(Encoding.UTF8.GetBytes($"{passphrase}:{Convert.ToHexString(salt)}")));

    private static AesGcmBackupCipher Small() => new(FakeKeyAsync, Chunk);

    private static byte[] Plain(int size) => [.. Enumerable.Range(0, size).Select(i => (byte)(i * 31 + 7))];

    private static async Task<byte[]> SealAsync(int size, string passphrase = Pass)
    {
        using var output = new MemoryStream();
        await Small().EncryptAsync(new MemoryStream(Plain(size)), output, passphrase);
        return output.ToArray();
    }

    /// <summary>Il codice dell'errore (null = si è aperto) e quanti byte in chiaro sono usciti prima.</summary>
    private static async Task<(string? Code, long Written)> OpenAsync(byte[] file, string passphrase = Pass)
    {
        using var output = new MemoryStream();
        try { await Small().DecryptAsync(new MemoryStream(file), output, passphrase); }
        catch (RestoreException ex) { return (ex.Code, output.Length); }
        return (null, output.Length);
    }

    [Fact]
    public async Task A_new_file_is_version_2_and_carries_a_key_check()
    {
        var file = await SealAsync(48);

        file[..4].Should().Equal("RCBK"u8.ToArray());
        file[4].Should().Be(2);
        file[5..8].Should().Equal(0, 0, 0);
        file[8].Should().Be(1, "Argon2id");
        (file[9] << 8 | file[10], file[11], file[12]).Should().Be((64, (byte)4, (byte)2));
        // 48 byte = 3 blocchi pieni, più l'ultimo vuoto: un blocco pieno non è mai l'ultimo.
        file.Length.Should().Be(Body + 3 * ChunkOnDisk + 16);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(15)]
    [InlineData(16)]
    [InlineData(17)]
    [InlineData(48)]
    [InlineData(1000)]
    public async Task Round_trip_for_sizes_around_the_chunk(int size)
    {
        using var output = new MemoryStream();
        await Small().DecryptAsync(new MemoryStream(await SealAsync(size)), output, Pass);
        output.ToArray().Should().Equal(Plain(size));
    }

    [Theory]
    [InlineData(40)]
    [InlineData(48)]
    public async Task A_file_cut_at_any_point_never_opens_and_says_it_is_damaged(int size)
    {
        var file = await SealAsync(size);
        for (var length = 0; length < file.Length; length++)
        {
            var (code, _) = await OpenAsync(file[..length]);
            code.Should().Be(length < 4 ? "invalid_format" : "damaged", $"tagliato a {length} byte su {file.Length}");
        }
    }

    [Fact]
    public async Task A_bit_changed_in_any_byte_never_opens_and_says_what_is_wrong()
    {
        var file = await SealAsync(40);
        for (var i = 0; i < file.Length; i++)
        {
            var changed = (byte[])file.Clone();
            changed[i] ^= 0x01;
            var (code, written) = await OpenAsync(changed);
            code.Should().Be(i switch
            {
                < 4 => "invalid_format",          // non è un nostro file
                4 => "incompatible_schema",       // versione 3
                8 => "invalid_format",            // derivazione della chiave sconosciuta
                < Body => "invalid_passphrase",   // la testa autenticata: da qui non si distingue da una passphrase sbagliata
                _ => "damaged",
            }, $"byte {i}");
            if (i < Body) written.Should().Be(0, $"byte {i}: niente in chiaro prima del controllo");
        }
    }

    [Theory]
    [InlineData("swapped")]
    [InlineData("missing")]
    [InlineData("repeated")]
    [InlineData("first missing")]
    [InlineData("trailing byte")]
    [InlineData("last twice")]
    [InlineData("from another backup")]
    public async Task Rearranged_chunks_are_damage_not_a_wrong_passphrase(string how)
    {
        var file = await SealAsync(56);
        var head = file[..Body];
        byte[] C(int i) => file[(Body + i * ChunkOnDisk)..Math.Min(file.Length, Body + (i + 1) * ChunkOnDisk)];
        byte[] changed = how switch
        {
            "swapped" => [.. head, .. C(1), .. C(0), .. C(2), .. C(3)],
            "missing" => [.. head, .. C(0), .. C(2), .. C(3)],
            "repeated" => [.. head, .. C(0), .. C(0), .. C(1), .. C(2), .. C(3)],
            "first missing" => [.. head, .. C(1), .. C(2), .. C(3)],
            "trailing byte" => [.. file, 0],
            "last twice" => [.. file, .. C(3)],
            "from another backup" => [.. head, .. C(0), .. (await SealAsync(56))[(Body + ChunkOnDisk)..(Body + 2 * ChunkOnDisk)], .. C(2), .. C(3)],
            _ => throw new ArgumentOutOfRangeException(nameof(how)),
        };

        (await OpenAsync(changed)).Code.Should().Be("damaged");
    }

    [Fact]
    public async Task A_wrong_passphrase_is_known_before_reading_the_contents()
    {
        var file = await SealAsync(1000);
        using var input = new MemoryStream(file);
        using var output = new MemoryStream();

        var act = () => Small().DecryptAsync(input, output, "another-passphrase");

        (await act.Should().ThrowAsync<RestoreException>()).Which.Code.Should().Be("invalid_passphrase");
        output.Length.Should().Be(0);
        input.Position.Should().Be(Body, "su un archivio di giga la risposta non deve costare la lettura del file");
    }

    [Fact]
    public async Task A_newer_file_asks_for_a_newer_app_whatever_else_it_says()
    {
        var file = await SealAsync(40);
        file[4] = 3;
        file[8] = 9;       // una derivazione che oggi non esiste
        file[9] = 0xFF;    // e un parametro che oggi si rifiuta

        (await OpenAsync(file)).Code.Should().Be("incompatible_schema");
    }

    [Fact]
    public async Task The_sync_file_keeps_its_own_layout()
    {
        // La busta è la stessa classe, ma il .rcsync è un formato pubblico già scritto: niente controllo della passphrase nel mezzo.
        using var output = new MemoryStream();
        await new SyncFileCipher(FakeKeyAsync, Chunk).EncryptAsync(new MemoryStream(Plain(48)), output, Pass);

        output.ToArray()[..5].Should().Equal([.. "RCSY"u8, 2]);
        output.Length.Should().Be(Head + 3 * ChunkOnDisk + 16);
    }

    private static byte[] Version1() => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "recbak", "linux.recbak"));

    [Fact]
    public async Task A_version_1_file_still_opens()
    {
        var file = Version1();
        file[4].Should().Be(1, "è un file scritto prima del formato a blocchi");
        using var output = new MemoryStream();

        await new AesGcmBackupCipher().DecryptAsync(new MemoryStream(file), output, RecbakReferenceSeed.Passphrase);

        output.ToArray()[..2].Should().Equal("PK"u8.ToArray());
    }

    [Theory]
    [InlineData(-1, "invalid_passphrase")]   // la versione 1 ha un'autenticazione sola: non sa dire quale delle due
    [InlineData(100, "invalid_passphrase")]
    [InlineData(9, "invalid_format")]        // 16 GiB di memoria chiesti ad Argon2id: rifiutati prima di prenderli
    public async Task A_damaged_version_1_file_does_not_open(int at, string code)
    {
        var file = Version1();
        file[at < 0 ? file.Length + at : at] ^= 0x40;

        var act = () => new AesGcmBackupCipher().DecryptAsync(new MemoryStream(file), Stream.Null, RecbakReferenceSeed.Passphrase);

        (await act.Should().ThrowAsync<RestoreException>()).Which.Code.Should().Be(code);
    }

    [Fact]
    public async Task Memory_does_not_grow_with_the_file()
    {
        const int size = 64 * 1024 * 1024;
        var cipher = new AesGcmBackupCipher(FakeKeyAsync);
        using (var warm = new MemoryStream())   // le allocazioni una tantum del JIT restano fuori dal conto
        {
            await cipher.EncryptAsync(new MemoryStream([1]), warm, Pass);
            warm.Position = 0;
            await cipher.DecryptAsync(warm, Stream.Null, Pass);
        }
        using var file = new MemoryStream(size + 4096);

        var before = GC.GetTotalAllocatedBytes(precise: true);
        await cipher.EncryptAsync(new Zeros(size), file, Pass);
        var writing = GC.GetTotalAllocatedBytes(precise: true) - before;
        file.Position = 0;
        before = GC.GetTotalAllocatedBytes(precise: true);
        await cipher.DecryptAsync(file, Stream.Null, Pass);
        var reading = GC.GetTotalAllocatedBytes(precise: true) - before;

        writing.Should().BeLessThan(16L * 1024 * 1024);
        reading.Should().BeLessThan(16L * 1024 * 1024);
    }

    /// <summary>Tanti byte da leggere, senza averli in memoria.</summary>
    private sealed class Zeros(long length) : Stream
    {
        private long _left = length;
        public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));
        public override int Read(Span<byte> buffer)
        {
            var n = (int)Math.Min(buffer.Length, _left);
            buffer[..n].Clear();
            _left -= n;
            return n;
        }
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) => ValueTask.FromResult(Read(buffer.Span));
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
