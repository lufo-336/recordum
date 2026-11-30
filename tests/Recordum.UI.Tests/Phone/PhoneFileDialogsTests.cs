using FluentAssertions;
using Recordum.UI.Phone;
using Xunit;

namespace Recordum.UI.Tests.Phone;

/// <summary>Task 9, spec telefono §9.3: un documento scelto col selettore di Android non è un percorso. Il salvataggio
/// scrive una copia in <c>TempDirectory</c> e la consegna dopo; l'apertura copia il documento in <c>TempDirectory</c>.
/// La copia si cancella sempre. Dove il selettore dà un percorso vero (file://) si usa quello.</summary>
public sealed class PhoneFileDialogsTests : IDisposable
{
    private readonly string _temp = Path.Combine(Path.GetTempPath(), $"recordum-phone-dialogs-{Guid.NewGuid():N}");

    public PhoneFileDialogsTests() => Directory.CreateDirectory(_temp);

    public void Dispose()
    {
        if (Directory.Exists(_temp)) Directory.Delete(_temp, recursive: true);
    }

    [Fact]
    public async Task Save_to_a_document_writes_a_temp_copy_then_delivers_it_and_deletes_the_copy()
    {
        var doc = new FakeDocument("recordum-20260304-0506.recbak");
        var dialog = new PhoneBackupSaveFileDialog(_ => Task.FromResult<IPickedDocument?>(doc), _temp);

        var target = await dialog.PromptAsync("recordum-20260304-0506.recbak", "Recordum backup (*.recbak)|*.recbak");

        target.Should().NotBeNull();
        Path.GetDirectoryName(target!.Path).Should().Be(_temp, "la copia sta in TempDirectory, mai nella temp di sistema");
        target.DisplayLocation.Should().Be("recordum-20260304-0506.recbak");
        await File.WriteAllBytesAsync(target.Path, [1, 2, 3], TestContext.Current.CancellationToken);

        await target.CommitAsync(TestContext.Current.CancellationToken);

        doc.Written.Should().Equal(1, 2, 3);
        File.Exists(target.Path).Should().BeFalse("consegnato il file, la copia si cancella");
    }

    [Fact]
    public async Task Discard_deletes_the_temp_copy_and_is_idempotent()
    {
        var dialog = new PhoneBackupSaveFileDialog(_ => Task.FromResult<IPickedDocument?>(new FakeDocument("b.recbak")), _temp);
        var target = (await dialog.PromptAsync("b.recbak", "*.recbak"))!;
        await File.WriteAllBytesAsync(target.Path, [9], TestContext.Current.CancellationToken);

        target.Discard();
        target.Discard();

        File.Exists(target.Path).Should().BeFalse();
    }

    [Fact]
    public async Task Cancelling_the_save_picker_returns_null()
    {
        var dialog = new PhoneBackupSaveFileDialog(_ => Task.FromResult<IPickedDocument?>(null), _temp);

        (await dialog.PromptAsync("b.recbak", "*.recbak")).Should().BeNull();
    }

    [Fact]
    public async Task A_picked_local_file_is_written_in_place_with_nothing_to_deliver()
    {
        var local = Path.Combine(_temp, "chosen.recbak");
        var doc = new FakeDocument("chosen.recbak", new Uri(local));
        var dialog = new PhoneBackupSaveFileDialog(_ => Task.FromResult<IPickedDocument?>(doc), _temp);

        var target = (await dialog.PromptAsync("chosen.recbak", "*.recbak"))!;
        await File.WriteAllBytesAsync(target.Path, [4], TestContext.Current.CancellationToken);
        await target.CommitAsync(TestContext.Current.CancellationToken);
        target.Discard();

        target.Path.Should().Be(local);
        File.Exists(local).Should().BeTrue("il file dell'utente non si cancella mai");
        doc.Written.Should().BeEmpty();
    }

    [Fact]
    public async Task Open_copies_the_document_into_temp_and_returns_that_path()
    {
        var doc = new FakeDocument("computer.recbak") { Content = [7, 8, 9] };
        var dialog = new PhoneOpenFileDialog(_ => Task.FromResult<IReadOnlyList<IPickedDocument>>([doc]), _temp);

        var path = await dialog.PromptAsync("Recordum backup (*.recbak)|*.recbak");

        path.Should().NotBeNull();
        path.Should().StartWith(_temp + Path.DirectorySeparatorChar, "la copia sta in TempDirectory");
        Path.GetFileName(path).Should().Be("computer.recbak",
            "la copia tiene il nome del documento: la pagina lo mostra e il ripristino riconosce l'estensione");
        (await File.ReadAllBytesAsync(path!, TestContext.Current.CancellationToken)).Should().Equal(7, 8, 9);
    }

    [Fact]
    public async Task The_previous_copies_are_deleted_at_the_next_prompt_and_on_dispose()
    {
        var dialog = new PhoneOpenFileDialog(_ => Task.FromResult<IReadOnlyList<IPickedDocument>>(
            [new FakeDocument("a.jpg") { Content = [1] }, new FakeDocument("b.jpg") { Content = [2] }]), _temp);

        var first = await dialog.PromptMultipleAsync("*.jpg");
        first.Should().HaveCount(2);
        var second = await dialog.PromptAsync("*.jpg");

        first.Should().OnlyContain(p => !File.Exists(p), "le copie di prima non servono più");
        File.Exists(second).Should().BeTrue();

        dialog.Dispose();
        File.Exists(second).Should().BeFalse();
    }

    [Fact]
    public async Task Cancelling_the_open_picker_returns_null_or_empty()
    {
        var dialog = new PhoneOpenFileDialog(_ => Task.FromResult<IReadOnlyList<IPickedDocument>>([]), _temp);

        (await dialog.PromptAsync("*.recbak")).Should().BeNull();
        (await dialog.PromptMultipleAsync("*.jpg")).Should().BeEmpty();
    }

    /// <summary>Un documento come quelli del selettore di Android: un <c>content://</c>, nessun percorso locale.</summary>
    private sealed class FakeDocument(string name, Uri? path = null) : IPickedDocument
    {
        public byte[] Content { get; init; } = [];
        public byte[] Written { get; private set; } = [];
        public string Name => name;
        public string? LocalPath => path is { IsFile: true } p ? p.LocalPath : null;

        public Task<Stream> OpenReadAsync() => Task.FromResult<Stream>(new MemoryStream(Content, writable: false));

        public Task<Stream> OpenWriteAsync() => Task.FromResult<Stream>(new CapturingStream(bytes => Written = bytes));

        public void Dispose() { }
    }

    private sealed class CapturingStream(Action<byte[]> onClose) : MemoryStream
    {
        protected override void Dispose(bool disposing)
        {
            if (disposing) onClose(ToArray());
            base.Dispose(disposing);
        }
    }
}
