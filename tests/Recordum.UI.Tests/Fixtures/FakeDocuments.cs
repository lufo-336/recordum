using Avalonia.Platform.Storage;
using Recordum.UI.Phone;

namespace Recordum.UI.Tests.Fixtures;

/// <summary>I documenti dietro il selettore di Android, finti ma con le sue asprezze: si riaprono da un segnalibro solo se il
/// permesso è stato tenuto, aprirli in scrittura li svuota subito, i guasti non sono <see cref="IOException"/>, e dopo una
/// scrittura la rilettura può mostrare per un po' il contenuto di prima.</summary>
internal sealed class FakeDocumentStore
{
    public const string Drive = "com.google.android.apps.docs.storage";
    public const string Phone = "com.android.externalstorage.documents";

    /// <summary>Che cosa fa l'utente a ogni selettore che si apre: sceglie un file che c'è già, oppure chiude (null). Finite le
    /// risposte, accetta il nome proposto e nasce un file vuoto.</summary>
    public Queue<FakeFile?> Answers { get; } = new();

    /// <summary>Il nome proposto da ogni selettore aperto, come lo compone Android (nome + estensione).</summary>
    public List<string> Asked { get; } = [];

    public List<FakeFile> Files { get; } = [];

    /// <summary>Dove nascono i file nuovi.</summary>
    public string Provider { get; set; } = Drive;

    /// <summary>Documenti presi e non ancora chiusi.</summary>
    public int StillOpen { get; private set; }

    public FakeFile Add(string name, byte[]? content = null, DateTimeOffset? modified = null)
    {
        var file = new FakeFile($"bookmark-{Files.Count + 1}", name, Provider) { Content = content ?? [], Modified = modified };
        Files.Add(file);
        return file;
    }

    public Task<IPickedDocument?> PickSaveAsync(FilePickerSaveOptions options)
    {
        Asked.Add($"{options.SuggestedFileName}.{options.DefaultExtension}");
        var file = Answers.TryDequeue(out var answer) ? answer : Add(Asked[^1]);
        return Task.FromResult<IPickedDocument?>(file is null ? null : new Handle(this, file));
    }

    /// <summary>Come Avalonia: torna il documento anche se non c'è più o se manca il permesso, e il guasto arriva ad aprirlo.</summary>
    public Task<IPickedDocument?> ReopenAsync(string bookmark) =>
        Task.FromResult<IPickedDocument?>(Files.Find(f => f.Bookmark == bookmark) is { } file ? new Handle(this, file) : null);

    private sealed class Handle : IPickedDocument
    {
        private readonly FakeDocumentStore _store;
        private readonly FakeFile _file;
        private bool _closed;

        public Handle(FakeDocumentStore store, FakeFile file)
        {
            (_store, _file) = (store, file);
            store.StillOpen++;
        }

        public string Name => _file.Name;
        public string? LocalPath => null;
        public string Provider => _file.Provider;

        public Task<Stream> OpenReadAsync()
        {
            Usable();
            var stale = _file.StaleReads > 0;
            if (stale) _file.StaleReads--;
            return Task.FromResult<Stream>(new MemoryStream(stale ? _file.Before : _file.Content, writable: false));
        }

        public async Task<Stream> OpenWriteAsync()
        {
            Usable();
            _file.Writes++;
            (_file.Before, _file.Content) = (_file.Content, []);
            await _file.Ready.ConfigureAwait(false);
            return new FakeFile.Pipe(_file);
        }

        public Task<string?> KeepAsync()
        {
            ObjectDisposedException.ThrowIf(_closed, this);
            if (_file.KeepFails is { } ex) return Task.FromException<string?>(ex);
            if (_file.CannotBeKept) return Task.FromResult<string?>(null);
            _file.Kept = true;
            return Task.FromResult<string?>(_file.Bookmark);
        }

        public Task ReleaseAsync()
        {
            ObjectDisposedException.ThrowIf(_closed, this);
            _file.Kept = false;
            return Task.CompletedTask;
        }

        public Task DeleteAsync()
        {
            ObjectDisposedException.ThrowIf(_closed, this);
            if (_file.CannotBeDeleted) throw new InvalidOperationException("java.lang.UnsupportedOperationException: delete");
            _file.Deleted = true;
            return Task.CompletedTask;
        }

        public Task<DateTimeOffset?> GetModifiedAsync()
        {
            Usable();
            return Task.FromResult(_file.Modified);
        }

        public void Dispose()
        {
            if (_closed) return;
            _closed = true;
            _store.StillOpen--;
        }

        private void Usable()
        {
            ObjectDisposedException.ThrowIf(_closed, this);
            if (_file.Deleted) throw new InvalidOperationException("java.io.FileNotFoundException");
        }
    }
}

internal sealed class FakeFile(string bookmark, string name, string provider)
{
    public string Bookmark => bookmark;
    public string Name => name;
    public string Provider => provider;

    public byte[] Content { get; set; } = [];

    /// <summary>Il contenuto prima dell'ultima apertura in scrittura.</summary>
    public byte[] Before { get; set; } = [];

    public DateTimeOffset? Modified { get; set; }

    /// <summary>Quante volte è stato aperto in scrittura, cioè svuotato.</summary>
    public int Writes { get; set; }

    /// <summary>Finché non finisce, chi lo apre in scrittura aspetta (rete lenta).</summary>
    public Task Ready { get; set; } = Task.CompletedTask;

    /// <summary>Recordum può riaprirlo da solo.</summary>
    public bool Kept { get; set; }

    public bool Deleted { get; set; }
    public bool CannotBeDeleted { get; set; }
    public bool CannotBeKept { get; set; }
    public Exception? KeepFails { get; set; }

    /// <summary>Quanti byte prende prima di rompersi (rete caduta, disco pieno); null = tutti.</summary>
    public int? BreaksAfter { get; set; }

    public Exception BreaksWith { get; set; } = new InvalidOperationException("java.io.IOException: write failed: EPIPE");

    /// <summary>Quanti byte tiene senza dire niente di quelli persi; null = tutti.</summary>
    public int? KeepsOnly { get; set; }

    /// <summary>Quante delle prossime letture mostrano ancora il contenuto di prima.</summary>
    public int StaleReads { get; set; }

    // Non un MemoryStream derivato: il suo Write(span) richiama Write(byte[]) della classe derivata, all'infinito.
    internal sealed class Pipe(FakeFile file) : Stream
    {
        private readonly MemoryStream _given = new();

        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => _given.Length;
        public override long Position { get => _given.Position; set => throw new NotSupportedException(); }

        public override void Write(byte[] buffer, int offset, int count)
        {
            var room = file.BreaksAfter is { } limit ? (int)Math.Min(count, Math.Max(0, limit - Length)) : count;
            _given.Write(buffer, offset, room);
            var all = _given.ToArray();
            file.Content = file.KeepsOnly is { } kept && kept < all.Length ? all[..kept] : all;
            if (room < count) throw file.BreaksWith;
        }

        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
    }
}
