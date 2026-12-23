namespace Recordum.Presentation.ViewModels.Backup;

/// <summary>La dimensione di un file come la si legge in una cartella.</summary>
internal static class FileSize
{
    public static string Display(long bytes) => bytes < 1024 ? $"{bytes} B"
        : bytes < 1024 * 1024 ? $"{bytes / 1024.0:F1} KB"
        : $"{bytes / 1048576.0:F1} MB";
}
