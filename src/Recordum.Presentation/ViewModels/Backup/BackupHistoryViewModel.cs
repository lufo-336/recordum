using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Recordum.Core.Abstractions;
using Recordum.Core.Abstractions.Services;
using Recordum.Presentation.Resources;
using Recordum.Presentation.Services;

namespace Recordum.Presentation.ViewModels.Backup;

public sealed partial class BackupHistoryViewModel(
    IBackupLogService log, IFolderOpener folderOpener, IClock clock, IConfirmationDialog confirm) : ObservableObject
{
    public bool CanOpenFolder => folderOpener.IsAvailable;

    public ObservableCollection<BackupHistoryRowViewModel> Rows { get; } = [];

    /// <summary>Quello che non è riuscito nell'ultimo gesto sulla cronologia; null se è andato tutto bene.</summary>
    [ObservableProperty] private string? _message;

    public async Task LoadAsync(CancellationToken ct = default)
    {
        // Prima si legge e poi si riempie: due letture insieme (un backup finito e una prova) non raddoppiano le righe.
        var rows = await log.ListAsync(50, ct).ConfigureAwait(true);
        Rows.Clear();
        foreach (var r in rows)
            Rows.Add(new BackupHistoryRowViewModel(r, clock.LocalTimeZone));
    }

    [RelayCommand]
    private async Task DeleteAsync(BackupHistoryRowViewModel row)
    {
        ArgumentNullException.ThrowIfNull(row);
        Message = null;
        if (!await confirm.ConfirmAsync(Strings.Backup_History_Delete_Title, WhatGoesAway(row.Path), Strings.Backup_History_Delete).ConfigureAwait(true))
            return;
        if (!TryDeleteFile(row.Path))
        {
            Message = Strings.Backup_History_Delete_Failed;
            return;
        }

        await log.DeleteAsync(row.Id).ConfigureAwait(true);
        // Per id: con la domanda aperta l'elenco può essere stato riletto, e la riga di prima non è più la stessa.
        if (Rows.FirstOrDefault(r => r.Id == row.Id) is { } shown) Rows.Remove(shown);
    }

    private static string WhatGoesAway(string path)
    {
        // Sul telefono lo storico porta il nome del documento scelto col selettore di sistema: da qui non si tocca.
        if (!Path.IsPathFullyQualified(path)) return Strings.Backup_History_Delete_RowOnly;
        if (!File.Exists(path)) return Strings.Backup_History_Delete_Missing;
#pragma warning disable CA1863 // la lingua dell'app può cambiare nei test
        return string.Format(CultureInfo.CurrentCulture, Strings.Backup_History_Delete_Message, Path.GetFileName(path));
#pragma warning restore CA1863
    }

    private static bool TryDeleteFile(string path)
    {
        if (!Path.IsPathFullyQualified(path)) return true;
        try
        {
            if (File.Exists(path)) File.Delete(path);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }

    [RelayCommand]
    private async Task OpenFolderAsync(BackupHistoryRowViewModel row)
    {
        ArgumentNullException.ThrowIfNull(row);
        Message = null;
        var folder = Path.GetDirectoryName(row.Path);
        if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder))
        {
            Message = Strings.Backup_History_FolderGone;
            return;
        }

        await folderOpener.OpenAsync(folder).ConfigureAwait(true);
    }
}
