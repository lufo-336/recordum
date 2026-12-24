using System.Buffers.Binary;
using System.IO.Compression;
using FluentAssertions;
using Recordum.Core.Backup;
using Recordum.Data.Backup;
using Xunit;

namespace Recordum.Data.Tests.Backup;

public class BackupArchiveReaderTests
{
    [Fact]
    public async Task Reads_manifest_and_extracts_db_and_attachments()
    {
        var tmp = Directory.CreateTempSubdirectory("rec-bk-reader-");
        try
        {
            // Build a zip via the writer
            var dbFile = Path.Combine(tmp.FullName, "recordum.db");
            await File.WriteAllBytesAsync(dbFile, "DBBYTES"u8.ToArray());
            var att = Path.Combine(tmp.FullName, "attachments");
            Directory.CreateDirectory(att);
            await File.WriteAllBytesAsync(Path.Combine(att, "x.bin"), "ATT"u8.ToArray());
            var manifest = new BackupManifest("2.7", "3.10.0", DateTime.UtcNow, BackupKind.Manual, 7,
                new BackupCounts(1, 1, 0, 1), Array.Empty<PluginManifestSnapshot>(),
                new PermissionState(new Dictionary<string, IReadOnlyList<string>>()));
            var zipPath = Path.Combine(tmp.FullName, "in.zip");
            await using (var fs = File.Create(zipPath))
                await new BackupArchiveWriter().WriteAsync(fs, manifest, dbFile, att);

            var outDb = Path.Combine(tmp.FullName, "extracted.db");
            var outAtt = Path.Combine(tmp.FullName, "extracted_att");
            Directory.CreateDirectory(outAtt);

            var reader = new BackupArchiveReader();
            var loaded = await reader.ReadManifestAsync(zipPath);
            loaded.SchemaVersion.Should().Be("2.7");

            await reader.ExtractDbAsync(zipPath, outDb);
            File.ReadAllBytes(outDb).Should().Equal("DBBYTES"u8.ToArray());

            await reader.ExtractAttachmentsAsync(zipPath, outAtt);
            File.ReadAllBytes(Path.Combine(outAtt, "x.bin")).Should().Equal("ATT"u8.ToArray());
        }
        finally { Directory.Delete(tmp.FullName, recursive: true); }
    }

    [Fact]
    public async Task ExtractAttachments_preserves_per_note_subfolder_structure()
    {
        var tmp = Directory.CreateTempSubdirectory("rec-bk-reader-nested-");
        try
        {
            var dbFile = Path.Combine(tmp.FullName, "recordum.db");
            await File.WriteAllBytesAsync(dbFile, "DBBYTES"u8.ToArray());
            var att = Path.Combine(tmp.FullName, "attachments");
            var noteDir = Path.Combine(att, "22222222-2222-2222-2222-222222222222");
            Directory.CreateDirectory(noteDir);
            await File.WriteAllBytesAsync(Path.Combine(noteDir, "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb.jpg"), "PHOTO"u8.ToArray());
            var manifest = new BackupManifest("2.13", "3.10.0", DateTime.UtcNow, BackupKind.Manual, 7,
                new BackupCounts(1, 1, 0, 1), Array.Empty<PluginManifestSnapshot>(),
                new PermissionState(new Dictionary<string, IReadOnlyList<string>>()));
            var zipPath = Path.Combine(tmp.FullName, "in.zip");
            await using (var fs = File.Create(zipPath))
                await new BackupArchiveWriter().WriteAsync(fs, manifest, dbFile, att);

            var outAtt = Path.Combine(tmp.FullName, "extracted_att");
            var reader = new BackupArchiveReader();
            await reader.ExtractAttachmentsAsync(zipPath, outAtt);

            var restored = Path.Combine(outAtt, "22222222-2222-2222-2222-222222222222", "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb.jpg");
            File.Exists(restored).Should().BeTrue();
            File.ReadAllBytes(restored).Should().Equal("PHOTO"u8.ToArray());
        }
        finally { Directory.Delete(tmp.FullName, recursive: true); }
    }

    [Theory]
    [InlineData(CompressionLevel.Optimal)]
    [InlineData(CompressionLevel.NoCompression)]
    public async Task An_entry_never_writes_more_than_it_declares(CompressionLevel level)   // CR3
    {
        // Lo spazio si controlla sulle dimensioni dichiarate: un archivio che mente non deve poter scrivere di più. .NET si ferma dove dice la
        // voce, ma fino alla 10.0.10 quelle non compresse le copiava tutte: allora la si rifiuta. La CI ha un .NET più nuovo dei nostri PC.
        var tmp = Directory.CreateTempSubdirectory("rec-bk-reader-bomb-");
        try
        {
            var zipPath = Path.Combine(tmp.FullName, "bomb.zip");
            await using (var fs = File.Create(zipPath))
            using (var zip = new ZipArchive(fs, ZipArchiveMode.Create))
            {
                await using var es = zip.CreateEntry("db/recordum.db", level).Open();
                await es.WriteAsync(new byte[10_000_000]);
            }
            var bytes = await File.ReadAllBytesAsync(zipPath);
            var entry = bytes.AsSpan().LastIndexOf((ReadOnlySpan<byte>)[0x50, 0x4B, 0x01, 0x02]);   // la voce nell'indice dell'archivio
            BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(entry + 24)).Should().Be(10_000_000);
            BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(entry + 24), 100);
            await File.WriteAllBytesAsync(zipPath, bytes);

            BackupArchiveReader.ReadSizes(zipPath).Should().Be((100d, 0d));
            var outDb = Path.Combine(tmp.FullName, "extracted.db");
            try { await new BackupArchiveReader().ExtractDbAsync(zipPath, outDb); }
            catch (RestoreException refused)
            {
                refused.Code.Should().Be("damaged");
                return;
            }

            new FileInfo(outDb).Length.Should().BeLessThanOrEqualTo(100);
        }
        finally { Directory.Delete(tmp.FullName, recursive: true); }
    }

    [Fact]
    public async Task An_entry_shorter_than_it_declares_is_refused_and_the_others_are_not_read()
    {
        var tmp = Directory.CreateTempSubdirectory("rec-bk-reader-lies-");
        try
        {
            var zipPath = Path.Combine(tmp.FullName, "lies.zip");
            await using (var fs = File.Create(zipPath))
            using (var zip = new ZipArchive(fs, ZipArchiveMode.Create))
                foreach (var name in (string[])["db/recordum.db", "attachments/n/1.jpg", "attachments/n/2.jpg"])
                {
                    await using var es = zip.CreateEntry(name, CompressionLevel.NoCompression).Open();
                    await es.WriteAsync(new byte[1000]);
                }
            var bytes = await File.ReadAllBytesAsync(zipPath);
            for (var at = 0; (at = Array.IndexOf(bytes, (byte)0x50, at)) >= 0 && at < bytes.Length - 28; at++)
                if (bytes.AsSpan(at, 4).SequenceEqual((ReadOnlySpan<byte>)[0x50, 0x4B, 0x01, 0x02]))
                    BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(at + 24), 5000);
            await File.WriteAllBytesAsync(zipPath, bytes);
            BackupArchiveReader.ReadSizes(zipPath).Should().Be((5000d, 10_000d));

            var outDir = Path.Combine(tmp.FullName, "out");
            var db = () => new BackupArchiveReader().ExtractDbAsync(zipPath, Path.Combine(tmp.FullName, "out.db"));
            var photos = () => new BackupArchiveReader().ExtractAttachmentsAsync(zipPath, outDir);

            (await db.Should().ThrowAsync<RestoreException>()).Which.Code.Should().Be("damaged");
            (await photos.Should().ThrowAsync<RestoreException>()).Which.Code.Should().Be("damaged");
            Directory.GetFiles(outDir, "*", SearchOption.AllDirectories).Should().HaveCount(1, "alla prima ci si ferma");
        }
        finally { Directory.Delete(tmp.FullName, recursive: true); }
    }

    [Fact]
    public async Task ExtractAttachments_rejects_zip_slip_path_traversal_entries()
    {
        var tmp = Directory.CreateTempSubdirectory("rec-bk-reader-zipslip-");
        try
        {
            var zipPath = Path.Combine(tmp.FullName, "malicious.zip");
            await using (var fs = File.Create(zipPath))
            using (var zip = new ZipArchive(fs, ZipArchiveMode.Create))
            {
                // Attempts to escape destinationDir via a ".." segment inside the attachments/ prefix.
                var evil = zip.CreateEntry("attachments/../../evil.txt");
                await using var es = evil.Open();
                await using var sw = new StreamWriter(es);
                await sw.WriteAsync("payload");
            }

            var outAtt = Path.Combine(tmp.FullName, "extracted_att");
            var reader = new BackupArchiveReader();
            await reader.ExtractAttachmentsAsync(zipPath, outAtt);

            File.Exists(Path.Combine(tmp.FullName, "evil.txt")).Should().BeFalse();
            Directory.Exists(outAtt).Should().BeTrue();
            Directory.EnumerateFileSystemEntries(outAtt).Should().BeEmpty();
        }
        finally { Directory.Delete(tmp.FullName, recursive: true); }
    }
}
