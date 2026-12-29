using Avalonia.Controls;
using Microsoft.Extensions.DependencyInjection;
using Recordum.Core.Abstractions;
using Recordum.Core.Backup;
using Recordum.Presentation.Bootstrap;
using Recordum.Presentation.ViewModels.Backup;
using Recordum.UI.Views.Backup;

namespace Recordum.UI.Services;

/// <summary>Le finestre modali di backup, ripristino e passphrase sopra quella in cui si trova l'utente, con il ViewModel in
/// uno scope per apertura (i servizi di backup sono con scope). Dopo un ripristino riuscito l'app si chiude: il database e'
/// stato sostituito e l'avvio successivo lo riapre.</summary>
public sealed class AvaloniaBackupDialogLauncher(IServiceProvider services, Func<Window?> ownerResolver) : IBackupDialogLauncher
{
    /// <summary>Test-friendly: le finestre sono create al volo.</summary>
    internal event Action<Window>? WindowCreatedForTests;

    public async Task<string?> ShowBackupAsync()
    {
        await using var scope = services.CreateAsyncScope();
        var vm = scope.ServiceProvider.GetRequiredService<BackupDialogViewModel>();
        await ShowAsync(new BackupDialog { DataContext = vm });
        return vm.SuccessPath;
    }

    public async Task<bool> ShowAutoBackupPassphraseAsync(bool replacesOne)
    {
        await using var scope = services.CreateAsyncScope();
        var vm = scope.ServiceProvider.GetRequiredService<AutoBackupPassphraseViewModel>();
        vm.ReplacesOne = replacesOne;
        await ShowAsync(new AutoBackupPassphraseDialog { DataContext = vm });
        return vm.IsSaved;
    }

    public Task<bool> ShowRestoreAsync() => ShowRestoreCoreAsync(undoSnapshots: null);

    public Task<bool> ShowUndoRestoreAsync(IReadOnlyList<PreRestoreSnapshot> snapshots)
    {
        ArgumentNullException.ThrowIfNull(snapshots);
        return snapshots.Count == 0 ? Task.FromResult(false) : ShowRestoreCoreAsync(snapshots);
    }

    private async Task<bool> ShowRestoreCoreAsync(IReadOnlyList<PreRestoreSnapshot>? undoSnapshots)
    {
        await using var scope = services.CreateAsyncScope();
        var vm = scope.ServiceProvider.GetRequiredService<RestoreDialogViewModel>();
        if (undoSnapshots is { Count: > 0 })
            vm.UseUndoSnapshots(undoSnapshots);
        // Il database e' stato sostituito: da qui all'uscita nessun backup automatico deve toccarlo. Subito, non alla
        // chiusura della finestra: quella resta aperta a dire che e' fatto finche' l'utente non la chiude.
        vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(RestoreDialogViewModel.IsCompleted) && vm.IsCompleted)
                services.GetService<BackupSchedulerHost>()?.Dispose();
        };
        await ShowAsync(new RestoreDialog { DataContext = vm });
        if (!vm.IsCompleted) return false;
        services.GetRequiredService<IApplicationLifetime>().Shutdown();
        return true;
    }

    private async Task ShowAsync(Window window)
    {
        WindowCreatedForTests?.Invoke(window);
        if (ownerResolver() is { } owner)
            await window.ShowDialog(owner);
        else
        {
            var closed = new TaskCompletionSource();
            window.Closed += (_, _) => closed.TrySetResult();
            window.Show();
            await closed.Task;
        }
    }
}
