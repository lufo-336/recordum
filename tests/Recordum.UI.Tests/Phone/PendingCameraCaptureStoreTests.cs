using FluentAssertions;
using Recordum.UI.Phone;
using Xunit;

namespace Recordum.UI.Tests.Phone;

/// <summary>Onda 5, Task 5 (Sonda 4): gli URI delle righe MediaStore create prima di aprire la fotocamera sopravvivono a un
/// processo ucciso; all'avvio dopo, le righe vuote si cancellano (niente tessere grigie in Galleria) e quelle con byte
/// restano (l'utente ha scattato, decisione T8); i file `cam-*` rimasti in TempDirectory si cancellano.</summary>
public sealed class PendingCameraCaptureStoreTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "recordum-camstore-" + Guid.NewGuid().ToString("N"));
    private string FilesDir => Path.Combine(_root, "files");
    private string TempDir => Path.Combine(_root, "temp");

    public PendingCameraCaptureStoreTests()
    {
        Directory.CreateDirectory(FilesDir);
        Directory.CreateDirectory(TempDir);
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    private PendingCameraCaptureStore NewStore() => new(FilesDir, TempDir);

    [Fact]
    public void Added_uris_survive_a_new_instance()
    {
        var store = NewStore();
        store.Add("content://media/external/images/media/1");
        store.Add("content://media/external/images/media/2");

        NewStore().Load().Should().Equal(
            "content://media/external/images/media/1", "content://media/external/images/media/2");
    }

    [Fact]
    public void Adding_the_same_uri_twice_keeps_one()
    {
        var store = NewStore();
        store.Add("content://x/1");
        store.Add("content://x/1");

        NewStore().Load().Should().Equal("content://x/1");
    }

    [Fact]
    public void Remove_takes_the_uri_out_of_the_file()
    {
        var store = NewStore();
        store.Add("content://x/1");
        store.Add("content://x/2");

        store.Remove("content://x/1");

        NewStore().Load().Should().Equal("content://x/2");
    }

    [Fact]
    public void Missing_file_loads_empty()
    {
        NewStore().Load().Should().BeEmpty();
    }

    [Theory]
    [InlineData("{not json")]
    [InlineData("{\"uris\": 42}")]
    [InlineData("")]
    public void A_corrupt_file_loads_empty_and_is_reset_clean(string content)
    {
        File.WriteAllText(Path.Combine(FilesDir, PendingCameraCaptureStore.FileName), content);
        var store = NewStore();

        store.Load().Should().BeEmpty();
        store.Add("content://x/1");

        NewStore().Load().Should().Equal("content://x/1");
    }

    [Fact]
    public void The_write_leaves_no_temporary_file_beside_it()
    {
        NewStore().Add("content://x/1");

        Directory.GetFiles(FilesDir).Select(Path.GetFileName).Should().Equal(PendingCameraCaptureStore.FileName);
    }

    [Fact]
    public void Sweep_deletes_empty_or_unreadable_rows_keeps_rows_with_bytes_and_clears_the_file()
    {
        var store = NewStore();
        store.Add("content://x/empty");
        store.Add("content://x/photo");
        store.Add("content://x/unreadable");
        var lengths = new Dictionary<string, long?>
        {
            ["content://x/empty"] = 0,
            ["content://x/photo"] = 2_400_000,
            ["content://x/unreadable"] = null,
        };
        var deleted = new List<string>();

        var result = store.Sweep(uri => lengths[uri], deleted.Add);

        deleted.Should().BeEquivalentTo("content://x/empty", "content://x/unreadable");
        result.Deleted.Should().Be(2);
        result.Kept.Should().Be(1);
        NewStore().Load().Should().BeEmpty("ogni URI esaminato esce dal file, anche quelli con la foto");
    }

    [Fact]
    public void Sweep_keeps_in_the_file_a_row_whose_delete_failed()
    {
        var store = NewStore();
        store.Add("content://x/empty");
        store.Add("content://x/photo");

        store.Sweep(uri => uri.EndsWith("empty", StringComparison.Ordinal) ? 0 : 10,
            _ => throw new UnauthorizedAccessException("revoked"));

        NewStore().Load().Should().Equal(new[] { "content://x/empty" }, "si riprova al prossimo avvio");
    }

    // Review agy del Task 5: lo sweep non tocca lo scatto in corso (riga ancora a 0 byte, fotocamera aperta).
    [Fact]
    public void Sweep_skips_the_active_capture_and_keeps_it_in_the_file()
    {
        var store = NewStore();
        store.Add("content://x/old-empty");
        store.Add("content://x/active");
        var deleted = new List<string>();

        var result = store.Sweep(_ => 0, deleted.Add, isActive: uri => uri == "content://x/active");

        deleted.Should().Equal("content://x/old-empty");
        result.Deleted.Should().Be(1);
        NewStore().Load().Should().Equal("content://x/active");
    }

    [Fact]
    public void Sweep_of_an_empty_store_does_nothing()
    {
        var calls = 0;
        var result = NewStore().Sweep(_ => { calls++; return 0; }, _ => calls++);

        calls.Should().Be(0);
        result.Deleted.Should().Be(0);
        result.Kept.Should().Be(0);
    }

    [Fact]
    public void SweepTempFiles_deletes_only_leftover_cam_files()
    {
        File.WriteAllBytes(Path.Combine(TempDir, "cam-1.jpg"), [1, 2, 3]);
        File.WriteAllBytes(Path.Combine(TempDir, "cam-2.jpg"), [4]);
        File.WriteAllBytes(Path.Combine(TempDir, "restore-plain.db"), [5]);

        var n = NewStore().SweepTempFiles();

        n.Should().Be(2);
        Directory.GetFiles(TempDir).Select(Path.GetFileName).Should().Equal("restore-plain.db");
    }

    [Fact]
    public void NewTempPath_is_a_cam_file_inside_TempDirectory()
    {
        var path = NewStore().NewTempPath();

        Path.GetDirectoryName(path).Should().Be(TempDir);
        Path.GetFileName(path).Should().StartWith("cam-").And.EndWith(".jpg");
        File.Exists(path).Should().BeFalse();
    }
}
