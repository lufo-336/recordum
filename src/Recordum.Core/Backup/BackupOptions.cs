namespace Recordum.Core.Backup;

/// <param name="LoggedPath">Cosa scrivere nello storico al posto del percorso scritto: sul telefono il backup si scrive in
/// una copia temporanea e poi si consegna al documento scelto, e lo storico deve dire dove sta il file (spec §9.3).</param>
/// <param name="DeliverAsync">Consegna il file scritto dove l'utente l'ha scelto; gira dopo la cifratura e prima della riga
/// dello storico, cosi' una consegna fallita fa fallire il backup invece di lasciare una riga senza file.</param>
public sealed record BackupOptions(
    BackupKind Kind,
    string? LoggedPath = null,
    Func<CancellationToken, Task>? DeliverAsync = null);
