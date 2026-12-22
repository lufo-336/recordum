namespace Recordum.Presentation.ViewModels.Backup;

public interface IBackupDialogLauncher
{
    /// <summary>Dove è finito il backup, come lo si mostra all'utente; null se non ne ha fatto uno.</summary>
    Task<string?> ShowBackupAsync();

    /// <summary>True se il restore ha sostituito il database: l'app si sta chiudendo e il database resta chiuso fino
    /// all'uscita (F2c-2), quindi chi chiama non lo deve piu' interrogare.</summary>
    Task<bool> ShowRestoreAsync();

    /// <summary>Imposta la passphrase dei backup automatici. True se è stata salvata.</summary>
    /// <param name="replacesOne">Ce n'è già una.</param>
    Task<bool> ShowAutoBackupPassphraseAsync(bool replacesOne);
}
