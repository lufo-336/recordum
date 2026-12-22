using Avalonia.Controls;
using Microsoft.Extensions.DependencyInjection;
using Recordum.Presentation.ViewModels.Export;
using Recordum.UI.Views.Export;

namespace Recordum.UI.Services;

/// <summary>La finestra «Esporta…» sopra quella in cui si trova l'utente, col ViewModel in uno scope per apertura.</summary>
public sealed class AvaloniaExportDialogLauncher(IServiceProvider services, Func<Window?> ownerResolver) : IExportDialogLauncher
{
    /// <summary>Test-friendly: la finestra è creata al volo.</summary>
    internal event Action<Window>? WindowCreatedForTests;

    public bool IsAvailable => true;

    public Task ShowForNodeAsync(Guid nodeId, string name, bool isGroup) => ShowAsync(vm => vm.LoadForNode(nodeId, name, isGroup));

    public Task ShowForLibraryAsync() => ShowAsync(vm => vm.LoadForLibrary());

    private async Task ShowAsync(Action<ExportDialogViewModel> load)
    {
        await using var scope = services.CreateAsyncScope();
        var vm = scope.ServiceProvider.GetRequiredService<ExportDialogViewModel>();
        load(vm);
        var window = new ExportDialog { DataContext = vm };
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

        // Chiusa a metà: prima che lo scope si porti via i servizi, il lavoro smette di usarli.
        await vm.StopAsync();
    }
}
