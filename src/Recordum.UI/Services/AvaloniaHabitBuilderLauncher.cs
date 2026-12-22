using System.ComponentModel;
using Avalonia.Controls;
using Microsoft.Extensions.DependencyInjection;
using Recordum.Presentation.Resources;
using Recordum.Presentation.Services;
using Recordum.Presentation.ViewModels.HabitBuilder;
using Recordum.UI.Views;
using Recordum.UI.Views.HabitBuilder;

namespace Recordum.UI.Services;

/// <summary>Gemella di <c>WpfHabitBuilderLauncher</c>: il builder in una finestra modale con le decorazioni di
/// sistema (decisione 1 di F2b: il chrome nostro e' solo della finestra principale). Si chiude con l'id quando
/// "Lancia" lo imposta, con null su "Annulla" o sulla X. Il ViewModel vive in uno scope per apertura, cosi' i
/// servizi con scope (composizione, dati di riferimento) non sopravvivono alla finestra. Il resolver
/// dell'owner e' iniettato come in <see cref="AvaloniaConfirmationDialog"/>.</summary>
public sealed class AvaloniaHabitBuilderLauncher(IServiceProvider services, Func<Window?> ownerResolver) : IHabitBuilderLauncher
{
    /// <summary>Test-friendly: la finestra e' creata al volo e non ha altro modo di essere raggiunta.</summary>
    internal event Action<Window>? WindowCreatedForTests;

    public Task<Guid?> LaunchAsync(Guid? parentId = null, CancellationToken ct = default) =>
        ShowAsync(parentId, templateId: null, ct);

    public Task<Guid?> LaunchFromTemplateAsync(Guid templateId, Guid? parentId = null, CancellationToken ct = default) =>
        ShowAsync(parentId, templateId, ct);

    private async Task<Guid?> ShowAsync(Guid? parentId, Guid? templateId, CancellationToken ct)
    {
        await using var scope = services.CreateAsyncScope();
        var vm = scope.ServiceProvider.GetRequiredService<HabitBuilderViewModel>();
        vm.SetParent(parentId);
        await vm.InitializeAsync(ct).ConfigureAwait(true);   // i selettori di unita' e scala prima di aprire
        if (templateId is { } id) await vm.LoadTemplateAsync(id, ct).ConfigureAwait(true);   // riempito prima di mostrarlo
        vm.MarkPristine();

        var view = new HabitBuilderView { DataContext = vm };
        var window = new RecordumWindow
        {
            Title = Strings.HabitBuilder_Title,
            Width = 1080,     // 720 per la composizione + 360 per l'anteprima viva
            Height = 680,
            MinWidth = 720,
            MinHeight = 480,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = view,
            ClosesOnEscape = true,
        };

        void OnVmPropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(HabitBuilderViewModel.CreatedHabitNodeId) && vm.CreatedHabitNodeId is not null)
                window.Close();
        }

        // «Annulla» è una scelta; Esc, la X e Alt+F4 possono scappare: con qualcosa di composto si chiede (TEL5-21).
        var leaving = false;
        var asking = false;
        async void OnClosing(object? sender, WindowClosingEventArgs e)
        {
            if (leaving || !vm.HasUnsavedEdits) return;
            e.Cancel = true;
            if (asking) return;
            asking = true;
            try
            {
                leaving = await services.GetRequiredService<IConfirmationDialog>()
                    .ConfirmAsync(Strings.HabitBuilder_Discard_Title, Strings.HabitBuilder_Discard_Message, Strings.Confirm_Discard).ConfigureAwait(true);
            }
            finally { asking = false; }
            if (leaving) window.Close();
        }

        window.Closing += OnClosing;
        vm.PropertyChanged += OnVmPropertyChanged;
        view.CancelButton.Click += (_, _) => { leaving = true; window.Close(); };
        WindowCreatedForTests?.Invoke(window);
        try
        {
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
        finally { vm.PropertyChanged -= OnVmPropertyChanged; }

        return vm.CreatedHabitNodeId;
    }
}
