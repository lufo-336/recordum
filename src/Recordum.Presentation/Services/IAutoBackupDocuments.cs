namespace Recordum.Presentation.Services;

/// <summary>I due file che il telefono riscrive a turno per i backup automatici: si scelgono una volta sola col selettore di
/// Android. Sul computer i backup vanno in una cartella (<see cref="IFolderPicker"/>) e questa scelta non c'e'.</summary>
public interface IAutoBackupDocuments
{
    /// <summary>Vero dove i backup automatici vanno in due file scelti (telefono).</summary>
    bool IsAvailable { get; }

    /// <summary>I due file scelti; <c>null</c> finche' nessuno li ha scelti.</summary>
    Task<AutoBackupFiles?> GetAsync(CancellationToken ct = default);

    /// <summary>Apre il selettore di sistema due volte di seguito. Solo <see cref="AutoBackupFilesPick.Chosen"/> cambia la scelta
    /// di prima. Se un backup e' in corso, la scelta nuova vale da quando finisce.</summary>
    Task<AutoBackupFilesPick> PickAsync(CancellationToken ct = default);
}

/// <param name="First">Il nome del primo file come lo mostra il posto in cui sta (<c>Recordum telefono 1.recbak</c>).</param>
public sealed record AutoBackupFiles(string First, string Second, AutoBackupFilesPlace Place);

public enum AutoBackupFilesPlace
{
    /// <summary>Tutti e due su Google Drive: li carica l'app Drive.</summary>
    GoogleDrive,
    /// <summary>Tutti e due nella memoria del telefono: chi perde il telefono perde anche i backup.</summary>
    ThisPhone,
    /// <summary>Un altro posto, o due posti diversi.</summary>
    Elsewhere,
}

public enum AutoBackupFilesPick
{
    Chosen,
    /// <summary>L'utente ha chiuso il primo o il secondo selettore: vale ancora la scelta di prima.</summary>
    Cancelled,
    /// <summary>Lo stesso file due volte: una scrittura interrotta rovinerebbe l'unica copia.</summary>
    SameFile,
    /// <summary>Quel posto non permette a Recordum di riscrivere il file piu' avanti senza chiedere.</summary>
    NotReusable,
}
