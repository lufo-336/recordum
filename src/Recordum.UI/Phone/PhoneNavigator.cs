using Recordum.Presentation.Services;
using Recordum.Presentation.ViewModels.HabitBuilder;
using Recordum.Presentation.ViewModels.HabitEditor;
using Recordum.Presentation.ViewModels.Settings;

namespace Recordum.UI.Phone;

/// <summary>Implementa i launcher di navigazione e creazione sulla cornice mobile (<see cref="PhoneShell"/>).</summary>
public sealed class PhoneNavigator :
    IHabitNavigator,
    IHabitTemplatePickerLauncher,
    IHabitBuilderLauncher,
    ISettingsWindowLauncher
{
    public PhoneShell? Shell { get; set; }

    public Task OpenHabitAtDayAsync(Guid habitNodeId, string title, DateOnly day) =>
        Shell?.PushHabitAsync(habitNodeId, title, day) ?? Task.CompletedTask;

    public Task ShowAsync(SettingsCategoryId? initialCategory = null)
    {
        if (Shell is not { } shell) return Task.CompletedTask;
        if (initialCategory is { } category && PhoneShell.IsOpenableSettingsCategory(category))
            return shell.PushSettingsCategoryAsync(category);
        shell.Tabs.SelectedIndex = 3;
        return Task.CompletedTask;
    }

    // Pagine al Task 8.
    public Task<Guid?> PickAsync(Guid? parentId = null, CancellationToken ct = default) =>
        Task.FromResult<Guid?>(null);

    // Pagine al Task 8.
    public Task<Guid?> LaunchAsync(Guid? parentId = null, CancellationToken ct = default) =>
        Task.FromResult<Guid?>(null);

    // Pagine al Task 8.
    public Task<Guid?> LaunchFromTemplateAsync(Guid templateId, Guid? parentId = null, CancellationToken ct = default) =>
        Task.FromResult<Guid?>(null);
}
