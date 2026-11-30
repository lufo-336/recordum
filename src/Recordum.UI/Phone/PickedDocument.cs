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
}

/// <summary>Un <see cref="IStorageFile"/> del selettore di Avalonia (su Android: Storage Access Framework).</summary>
public sealed class StorageFileDocument(IStorageFile file) : IPickedDocument
{
    public string Name => file.Name;
    public string? LocalPath => file.TryGetLocalPath();
    public Task<Stream> OpenReadAsync() => file.OpenReadAsync();
    public Task<Stream> OpenWriteAsync() => file.OpenWriteAsync();
    public void Dispose() => file.Dispose();
}
