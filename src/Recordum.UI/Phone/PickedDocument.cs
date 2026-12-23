using Avalonia.Platform.Storage;

namespace Recordum.UI.Phone;

/// <summary>Un documento scelto col selettore di sistema. In Avalonia 12 <see cref="IStorageFile"/> non si implementa fuori
/// dalla libreria: questa e' la cucitura che i selettori del telefono usano e che i test fingono.</summary>
public interface IPickedDocument : IDisposable
{
    string Name { get; }

    /// <summary>Il percorso vero, se il selettore ne ha dato uno (<c>file://</c>); <c>null</c> per un <c>content://</c>.</summary>
    string? LocalPath { get; }

    Task<Stream> OpenReadAsync();

    Task<Stream> OpenWriteAsync();

    /// <summary>Chi custodisce il documento: l'autorita' del <c>content://</c> (Drive, la memoria del telefono…). Vuota per un percorso.</summary>
    string Provider { get; }

    /// <summary>Chiede di poterlo rileggere e riscrivere anche dopo un riavvio, senza un altro selettore, e torna il segnalibro con
    /// cui riaprirlo. <c>null</c> o un'eccezione: il posto non lo concede.</summary>
    Task<string?> KeepAsync();

    /// <summary>Rinuncia al permesso preso con <see cref="KeepAsync"/>.</summary>
    Task ReleaseAsync();

    Task DeleteAsync();

    /// <summary>L'ultima modifica, se il posto la dice. La dimensione qui non c'e' apposta: dove il posto non la sa, Avalonia su
    /// Android risponde 0, e un file pieno sembrerebbe vuoto. Per sapere se e' vuoto si legge.</summary>
    Task<DateTimeOffset?> GetModifiedAsync();
}

/// <summary>Un <see cref="IStorageFile"/> del selettore di Avalonia (su Android: Storage Access Framework).</summary>
public sealed class StorageFileDocument(IStorageFile file) : IPickedDocument
{
    public string Name => file.Name;
    public string? LocalPath => file.TryGetLocalPath();
    public Task<Stream> OpenReadAsync() => file.OpenReadAsync();
    public Task<Stream> OpenWriteAsync() => file.OpenWriteAsync();
    public string Provider => file.Path is { IsAbsoluteUri: true, IsFile: false } uri ? uri.Authority : string.Empty;
    public Task<string?> KeepAsync() => file.SaveBookmarkAsync();
    public Task ReleaseAsync() => file is IStorageBookmarkItem kept ? kept.ReleaseBookmarkAsync() : Task.CompletedTask;
    public Task DeleteAsync() => file.DeleteAsync();
    public async Task<DateTimeOffset?> GetModifiedAsync() => (await file.GetBasicPropertiesAsync().ConfigureAwait(false)).DateModified;
    public void Dispose() => file.Dispose();
}
