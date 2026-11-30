namespace Recordum.Presentation.Services;

/// <summary>Il selettore di sistema per salvare un backup. Un documento scelto col selettore di Android non e' un
/// percorso: il backup si scrive in <see cref="BackupSaveTarget.Path"/> e poi <see cref="BackupSaveTarget.CommitAsync"/> lo
/// consegna dove l'utente ha scelto (spec telefono §9.3).</summary>
public interface IBackupSaveFileDialog
{
    /// <summary><c>null</c> = annullato.</summary>
    Task<BackupSaveTarget?> PromptAsync(string defaultFileName, string filter);
}

/// <summary>Dove scrivere un backup e come consegnarlo.</summary>
/// <param name="Path">Il file che il chiamante scrive (sul computer quello scelto; sul telefono una copia in <c>TempDirectory</c>).</param>
/// <param name="DisplayLocation">Come si mostra all'utente dove e' finito il file (e cosa resta nello storico).</param>
/// <param name="CommitAsync">Dopo la scrittura: consegna il file (computer: niente; telefono: copia nel documento scelto).</param>
/// <param name="Discard">Cancella la copia temporanea, se c'e'. Idempotente; sul computer non fa niente (il file e' dell'utente).</param>
public sealed record BackupSaveTarget(string Path, string DisplayLocation, Func<CancellationToken, Task> CommitAsync, Action Discard)
{
    /// <summary>Un percorso vero: si scrive li' e non c'e' niente da consegnare ne' da cancellare.</summary>
    public static BackupSaveTarget Local(string path) => new(path, path, _ => Task.CompletedTask, static () => { });
}
