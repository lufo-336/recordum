namespace Recordum.Core.Backup;

/// <summary>Dove va il prossimo backup automatico. Ogni testa ha il suo: sul computer una cartella con un file per backup, sul
/// telefono due documenti scelti dall'utente che si riscrivono a turno.</summary>
public interface IAutoBackupDestination
{
    /// <summary>Il posto del prossimo backup; <c>null</c> se nessuno l'ha ancora scelto. Lo scheduler lo chiede solo quando un
    /// backup e' dovuto e prima della passphrase. Un'eccezione vale come un guasto di quel posto (disco staccato, file sparito).</summary>
    Task<AutoBackupPlace?> NextAsync(CancellationToken ct = default);
}

/// <param name="Path">Il file su cui <see cref="IBackupService.CreateAsync"/> scrive.</param>
/// <param name="Options">Come: tipo, nome per la cronologia e, se il file va portato altrove, la consegna.</param>
public sealed record AutoBackupPlace(string Path, BackupOptions Options);
