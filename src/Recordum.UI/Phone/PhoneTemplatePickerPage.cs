using Recordum.UI.Controls;
using Avalonia.Controls;
using Microsoft.Extensions.DependencyInjection;
using Recordum.Presentation.Resources;
using Recordum.Presentation.ViewModels.HabitEditor;
using Recordum.UI.Diagnostics;
using Recordum.UI.Views;

namespace Recordum.UI.Phone;

public enum PickerOutcomeKind { Cancelled, Created, OpenBuilder, CustomizeTemplate }

/// <summary>Esito della pagina del selettore sul telefono: abitudine/gruppo creato, apertura del creatore
/// (vuoto o da un modello, col genitore del selettore) o annullamento.</summary>
public sealed record PickerOutcome(
    PickerOutcomeKind Kind,
    Guid? CreatedHabitNodeId = null,
    Guid? TemplateId = null,
    Guid? ParentForBuilder = null)
{
    public static PickerOutcome Cancelled { get; } = new(PickerOutcomeKind.Cancelled);
    public static PickerOutcome Created(Guid habitNodeId) => new(PickerOutcomeKind.Created, CreatedHabitNodeId: habitNodeId);
    public static PickerOutcome OpenBuilder(Guid? parentId) => new(PickerOutcomeKind.OpenBuilder, ParentForBuilder: parentId);
    public static PickerOutcome CustomizeTemplate(Guid templateId, Guid? parentId) =>
        new(PickerOutcomeKind.CustomizeTemplate, TemplateId: templateId, ParentForBuilder: parentId);
}

/// <summary>Pagina del selettore di modelli spinta su Oggi: possiede uno scope DI per apertura e lo
/// libera al <see cref="Dispose"/> quando la pagina viene tolta dalla pila.</summary>
public sealed class PhoneTemplatePickerPage : ContentPage, IDisposable
{
    private readonly IServiceScope _scope;
    private readonly TaskCompletionSource<PickerOutcome> _tcs = new();
    private HabitTemplatePickerViewModel? _vm;
    private HabitTemplatePickerView? _view;
    private bool _disposed;

    public Task<PickerOutcome> Completion => _tcs.Task;

    internal bool IsDisposed => _disposed;

    internal Task LoadingTask { get; }

    public PhoneTemplatePickerPage(IServiceScopeFactory scopes, Guid? parentId)
    {
        ArgumentNullException.ThrowIfNull(scopes);
        this.SetResourceReference(BackgroundProperty, "Brush.Background");
        Header = Strings.HabitTemplatePicker_Title;
        _scope = scopes.CreateScope();
        LoadingTask = LoadAsync(parentId);
    }

    private async Task LoadAsync(Guid? parentId)
    {
        try
        {
            var vm = _scope.ServiceProvider.GetRequiredService<HabitTemplatePickerViewModel>();
            await vm.LoadAsync(parentId).ConfigureAwait(true);
            if (_disposed) return;

            var view = new HabitTemplatePickerView
            {
                DataContext = vm,
                DetailDockedAtBottom = true,
            };
            view.Finished += OnViewFinished;
            _vm = vm;
            _view = view;
            Content = view;
        }
#pragma warning disable CA1031 // caricamento asincrono della pagina: evita eccezioni non osservate sul dispatcher
        catch (Exception ex)
#pragma warning restore CA1031
        {
            if (!_disposed)
                CrashLogger.Log("PhoneTemplatePickerPage.LoadAsync", ex);
            _tcs.TrySetResult(PickerOutcome.Cancelled);
        }
    }

    private void OnViewFinished(object? sender, EventArgs e)
    {
        if (_vm is not { } vm) return;
        if (vm.OpenBuilderRequested)
            _tcs.TrySetResult(PickerOutcome.OpenBuilder(vm.ParentForBuilder));
        else if (vm.CustomizeTemplateRequested is { } templateId)
            _tcs.TrySetResult(PickerOutcome.CustomizeTemplate(templateId, vm.ParentForBuilder));
        else if (vm.CreatedHabitNodeId is { } habitId)
            _tcs.TrySetResult(PickerOutcome.Created(habitId));
        else
            _tcs.TrySetResult(PickerOutcome.Cancelled);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (_view is not null)
            _view.Finished -= OnViewFinished;
        _tcs.TrySetResult(PickerOutcome.Cancelled);
        _scope.Dispose();
    }
}
