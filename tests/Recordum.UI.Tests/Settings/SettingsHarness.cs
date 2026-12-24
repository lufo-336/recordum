using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Styling;
using Avalonia.VisualTree;
using FluentAssertions;
using Recordum.Presentation.ViewModels.Settings;
using Recordum.UI.Services;
using Recordum.UI.Tests.Fixtures;
using Recordum.UI.Views.Settings;

namespace Recordum.UI.Tests.Settings;

/// <summary>Apre la vera finestra Impostazioni col vero launcher, sulla categoria richiesta e già letta.</summary>
internal static class SettingsHarness
{
    public static async Task<(SettingsWindow Window, Task Shown)> OpenAsync(
        IServiceProvider services, SettingsCategoryId? category = null, ThemeVariant? variant = null, double? width = null, double? height = null)
    {
        var launcher = new AvaloniaSettingsWindowLauncher(services, () => null);
        SettingsWindow? created = null;
        launcher.WindowCreatedForTests += w =>
        {
            created = (SettingsWindow)w;
            if (variant is not null) w.RequestedThemeVariant = variant;
            if (width is { } wide) w.Width = wide;
            if (height is { } tall) w.Height = tall;
        };
        var shown = launcher.ShowAsync(category);
        await WaitAsync(() => created is { IsVisible: true, DataContext: SettingsWindowViewModel { IsLoading: false } });
        created.Should().NotBeNull();
        return (created!, shown);
    }

    /// <summary>Un limite in secondi, non in giri: c'è chi aspetta un backup vero, e in CI la macchina intera può rallentare.</summary>
    public static async Task WaitAsync(Func<bool> condition)
    {
        for (var waited = Stopwatch.StartNew(); !condition() && waited.Elapsed < TimeSpan.FromSeconds(30);)
        {
            PrivateDbHost.Pump();
            await Task.Delay(10);
        }
        PrivateDbHost.Pump();
        condition().Should().BeTrue("in 30 secondi non è arrivato allo stato atteso");
    }

    public static async Task CloseAsync(Window window, Task shown)
    {
        window.Close();
        await shown;
    }

    public static SettingsWindowViewModel ViewModel(SettingsWindow window) => (SettingsWindowViewModel)window.DataContext!;

    public static T Find<T>(Visual root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().Single(c => c.Name == name);

    public static T Page<T>(Visual root) where T : Control => root.GetVisualDescendants().OfType<T>().Single();

    /// <summary>Niente di ciò che si vede esce dai bordi laterali: né testi, né comandi.</summary>
    public static void NothingSticksOut(TopLevel window)
    {
        var width = window.ClientSize.Width;
        var controls = window.GetVisualDescendants().OfType<Control>()
            .Where(c => c is TextBlock or Button or TextBox or CheckBox or ToggleSwitch or RadioButton or ItemsControl)
            .Where(c => c.IsEffectivelyVisible && c.Bounds.Width > 0).ToList();
        controls.Should().NotBeEmpty();
        foreach (var c in controls)
        {
            var x = c.TranslatePoint(default, window)!.Value.X;
            var what = $"{c.GetType().Name} {c.Name} «{(c as TextBlock)?.Text}»";
            x.Should().BeGreaterThanOrEqualTo(-0.5, what);
            (x + c.Bounds.Width).Should().BeLessThanOrEqualTo(width + 0.5, what);
        }
    }
}
