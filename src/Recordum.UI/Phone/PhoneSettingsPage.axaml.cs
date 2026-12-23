using System.Collections.ObjectModel;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Microsoft.Extensions.DependencyInjection;
using Recordum.Core.Abstractions;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Enums;
using Recordum.Data.Backup;
using Recordum.Presentation.Resources;
using Recordum.Presentation.ViewModels;
using Recordum.Presentation.ViewModels.Backup;
using Recordum.Presentation.ViewModels.Home;
using Recordum.Presentation.ViewModels.Settings;
using Recordum.UI.Diagnostics;

namespace Recordum.UI.Phone;

/// <summary>Scheda Impostazioni del telefono: elenca le categorie di <see cref="SettingsWindowViewModel"/>
/// con la rispettiva riga di stato. Quelle che questa testa non sa aprire restano visibili, "in arrivo".</summary>
public sealed partial class PhoneSettingsPage : ContentPage
{
    public static readonly AttachedProperty<string?> RowNameProperty =
        AvaloniaProperty.RegisterAttached<PhoneSettingsPage, Control, string?>("RowName");

    static PhoneSettingsPage()
    {
        RowNameProperty.Changed.AddClassHandler<Control>((control, e) => control.Name = e.NewValue as string);
    }

    public static string? GetRowName(Control element) => element.GetValue(RowNameProperty);
    public static void SetRowName(Control element, string? value) => element.SetValue(RowNameProperty, value);

    private readonly IServiceScopeFactory? _scopes;
    private int _refreshGeneration;

    public ObservableCollection<PhoneSettingsRow> Rows { get; } = [];

    internal Task RefreshTask { get; private set; } = Task.CompletedTask;

    internal event EventHandler<SettingsCategoryId>? CategoryRequested;

    public PhoneSettingsPage()
    {
        InitializeComponent();
        Header = Strings.Phone_Tab_Settings;
        DataContext = this;
    }

    public PhoneSettingsPage(IServiceScopeFactory scopes) : this()
    {
        ArgumentNullException.ThrowIfNull(scopes);
        _scopes = scopes;

        using (var scope = scopes.CreateScope())
        {
            var vm = scope.ServiceProvider.GetRequiredService<SettingsWindowViewModel>();
            for (var i = 0; i < vm.Categories.Count; i++)
            {
                var category = vm.Categories[i];
                Rows.Add(new PhoneSettingsRow
                {
                    Id = category.Id,
                    Name = category.Name,
                    IconKey = category.IconKey,
                    CanOpen = category.IsEnabled,
                    ShowSeparator = i < vm.Categories.Count - 1,
                    Status = category.IsEnabled ? string.Empty : Strings.Settings_ComingSoon,
                });
            }
        }

        RefreshTask = RefreshStatusAsync();
    }

    internal Task RefreshStatusAsync()
    {
        var task = RefreshCoreAsync(++_refreshGeneration);
        RefreshTask = task;
        return task;
    }

    private async Task RefreshCoreAsync(int generation)
    {
        if (_scopes is null) return;

        var appearanceStatus = await LoadAppearanceStatusAsync().ConfigureAwait(true);
        var backupStatus = await LoadBackupStatusAsync().ConfigureAwait(true);
        if (generation != _refreshGeneration) return;

        if (Rows.FirstOrDefault(r => r.Id == SettingsCategoryId.Appearance) is { } appearanceRow)
            appearanceRow.Status = appearanceStatus;
        if (Rows.FirstOrDefault(r => r.Id == SettingsCategoryId.Backup) is { } backupRow)
            backupRow.Status = backupStatus;
    }

    private async Task<string> LoadAppearanceStatusAsync()
    {
        try
        {
            using var scope = _scopes!.CreateScope();
            var appearance = scope.ServiceProvider.GetRequiredService<SettingsViewModel>();
            await appearance.InitializeAsync().ConfigureAwait(true);
            var theme = appearance.ThemeMode switch
            {
                ThemeMode.Light => Strings.Settings_Theme_Light,
                ThemeMode.Dark => Strings.Settings_Theme_Dark,
                _ => Strings.Settings_Theme_System,
            };
            var density = appearance.HomeRows switch
            {
                HomeRows.Compact => Strings.Settings_Appearance_HomeRows_Compact,
                HomeRows.Marks => Strings.Settings_Appearance_HomeRows_Marks,
                _ => Strings.Settings_Appearance_HomeRows_Comfortable,
            };
            return $"{theme} · {density}";
        }
#pragma warning disable CA1031 // un errore nel calcolo dello stato non deve rompere la pagina delle Impostazioni
        catch (Exception ex)
#pragma warning restore CA1031
        {
            CrashLogger.Log("PhoneSettingsPage.LoadAppearanceStatus", ex);
            return string.Empty;
        }
    }

    private async Task<string> LoadBackupStatusAsync()
    {
        try
        {
            using var scope = _scopes!.CreateScope();
            // Un backup che non riesce da giorni si deve vedere senza aprire la pagina; spento, non c'è niente da sistemare.
            var settings = scope.ServiceProvider.GetRequiredService<IAppSettingService>();
            if (await settings.GetAsync("backup.auto.enabled").ConfigureAwait(true) == "true"
                && !string.IsNullOrEmpty(await settings.GetAsync(BackupScheduler.LastErrorKey).ConfigureAwait(true)))
                return Strings.Phone_Settings_LastAutoFailed;

            var history = scope.ServiceProvider.GetRequiredService<BackupHistoryViewModel>();
            await history.LoadAsync().ConfigureAwait(true);
            var latest = history.Rows.OrderByDescending(r => r.CreatedAt).FirstOrDefault();
            if (latest is null) return Strings.Phone_Settings_NoBackup;

            var clock = scope.ServiceProvider.GetRequiredService<IClock>();
            var utc = latest.CreatedAt.Kind == DateTimeKind.Local
                ? latest.CreatedAt.ToUniversalTime()
                : DateTime.SpecifyKind(latest.CreatedAt, DateTimeKind.Utc);
            var when = TimeZoneInfo.ConvertTimeFromUtc(utc, clock.LocalTimeZone).ToString("g", CultureInfo.CurrentCulture);
#pragma warning disable CA1863 // la cultura può cambiare nei test
            return string.Format(CultureInfo.CurrentCulture, Strings.Phone_Settings_LastBackup, when);
#pragma warning restore CA1863
        }
#pragma warning disable CA1031 // un errore nel calcolo dello stato non deve rompere la pagina delle Impostazioni
        catch (Exception ex)
#pragma warning restore CA1031
        {
            CrashLogger.Log("PhoneSettingsPage.LoadBackupStatus", ex);
            return string.Empty;
        }
    }

    private void OnRowClick(object? sender, RoutedEventArgs e)
    {
        if (sender is not Control { DataContext: PhoneSettingsRow { CanOpen: true } row }) return;
        CategoryRequested?.Invoke(this, row.Id);
    }
}
