namespace Recordum.Core.Backup;

/// <param name="LoggedPath">Cosa scrivere nello storico al posto del percorso scritto: sul telefono il backup si scrive in
/// una copia temporanea e poi si consegna al documento scelto, e lo storico deve dire dove sta il file (spec §9.3).</param>
public sealed record BackupOptions(BackupKind Kind, string? LoggedPath = null);
