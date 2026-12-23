namespace Recordum.Presentation.ViewModels.Backup;

/// <summary>La dimensione di un file come la si legge in una cartella. Lo spazio non va a capo: su una riga stretta l'unità
/// restava da sola.</summary>
internal static class FileSize
{
    public static string Display(long bytes) => bytes < 1024 ? $"{bytes}\u00A0B"
        : bytes < 1024 * 1024 ? $"{bytes / 1024.0:F1}\u00A0KB"
        : $"{bytes / 1048576.0:F1}\u00A0MB";
}
