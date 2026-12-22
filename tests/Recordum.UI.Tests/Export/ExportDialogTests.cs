using System.Text;
using System.Text.Json;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Styling;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Recordum.Core.Enums;
using Recordum.Plugins.Contracts.Export;
using Recordum.Plugins.Contracts.ExtensionPoints;
using Recordum.Plugins.Contracts.Hosting;
using Recordum.Plugins.ExportEngine;
using Recordum.Presentation.Resources;
using Recordum.Presentation.Services;
using Recordum.Presentation.ViewModels.Export;
using Recordum.Presentation.ViewModels.HabitScreen;
using Recordum.UI.Services;
using Recordum.UI.Tests.Fixtures;
using Recordum.UI.Tests.Settings;
using Recordum.UI.Views.Export;
using Xunit;
using static Recordum.UI.Tests.Settings.SettingsHarness;

namespace Recordum.UI.Tests.Export;

/// <summary>«Esporta…» da capo a fondo: la finestra vera, l'archivio vero, il motore vero, un file vero.</summary>
public sealed class ExportDialogTests : IDisposable
{
    private readonly IDisposable _culture = TestCulture.Pin();
    private readonly string _dir = Directory.CreateTempSubdirectory("recordum-export-ui-").FullName;
    private readonly ChosenPlace _picker = new();
    private readonly OpenedFolders _folders = new();
    private readonly PrivateDbHost _host;

    public ExportDialogTests() => _host = new PrivateDbHost("export-ui", s =>
    {
        s.AddSingleton<ISaveFileDialog>(_picker);
        s.AddSingleton<IFolderOpener>(_folders);
    });

    public void Dispose()
    {
        _culture.Dispose();
        Directory.Delete(_dir, recursive: true);
    }

    private sealed class ChosenPlace : ISaveFileDialog
    {
        public string? Path { get; set; }
        public string? Proposed { get; private set; }
        public Task<string?> PromptAsync(string suggestedFileName, ExportFormat format)
        {
            Proposed = suggestedFileName;
            return Task.FromResult(Path);
        }
    }

    private sealed class OpenedFolders : IFolderOpener
    {
        public List<string> Paths { get; } = [];
        public bool IsAvailable => true;
        public Task OpenAsync(string folder) { Paths.Add(folder); return Task.CompletedTask; }
    }

    private string At(string name) => Path.Combine(_dir, name);

    private async Task StartEngineAsync() => await new ExportEngineActivator(
        _host.Provider.GetRequiredService<IPluginManager>(), _host.Provider.GetRequiredService<IExtensionPointRegistry>()).ActivateAsync();

    private async Task<(ExportDialog Window, Task Shown)> OpenAsync(
        Func<AvaloniaExportDialogLauncher, Task> show, ThemeVariant? variant = null)
    {
        var launcher = new AvaloniaExportDialogLauncher(_host.Provider, () => null);
        ExportDialog? created = null;
        launcher.WindowCreatedForTests += w =>
        {
            created = (ExportDialog)w;
            if (variant is not null) w.RequestedThemeVariant = variant;
        };
        var shown = show(launcher);
        await WaitAsync(() => created is { IsVisible: true });
        return (created!, shown);
    }

    // Col mouse, non col comando: così conta anche che il pulsante si veda, sia acceso e niente gli stia sopra.
    private static void Click(ExportDialog window, string name)
    {
        PrivateDbHost.Pump();
        var button = Find<Button>(window, name);
        var center = button.TranslatePoint(new Point(button.Bounds.Width / 2, button.Bounds.Height / 2), window)!.Value;
        window.MouseMove(center);
        window.MouseDown(center, MouseButton.Left);
        window.MouseUp(center, MouseButton.Left);
        PrivateDbHost.Pump();
    }

    private static bool Sees(ExportDialog window, string name) => Find<Control>(window, name).IsEffectivelyVisible;

    [AvaloniaFact]
    public async Task From_the_window_to_a_document_that_opens()
    {
        var id = await HabitCaseSeeds.SeedAsync(_host.Provider, HabitCase.Journal);
        await StartEngineAsync();
        var (window, shown) = await OpenAsync(l => l.ShowForNodeAsync(id, "Esempio Journal", isGroup: false));
        window.Title.Should().Be("Esporta «Esempio Journal»");
        Sees(window, "SavedPanel").Should().BeFalse();

        foreach (var (choice, name) in new[] { ("PdfChoice", "a.pdf"), ("HtmlChoice", "a.html"), ("MarkdownChoice", "a.md"), ("CsvChoice", "a.csv"), ("JsonChoice", "a.json") })
        {
            Find<RadioButton>(window, choice).IsChecked = true;
            _picker.Path = At(name);
            Click(window, "RunButton");
            await WaitAsync(() => Find<TextBlock>(window, "SavedText").Text?.Contains(At(name), StringComparison.Ordinal) == true);
            Sees(window, "ErrorText").Should().BeFalse();
        }

        _picker.Proposed.Should().Be("Esempio Journal 2026-10-28.json");
        Encoding.ASCII.GetString((await File.ReadAllBytesAsync(At("a.pdf")))[..5]).Should().Be("%PDF-");
        (await File.ReadAllTextAsync(At("a.html"))).Should().Contain("Giornata 0: <strong>lenta</strong>, poi una passeggiata.").And.Contain("28 ottobre 2026");
        (await File.ReadAllTextAsync(At("a.md"))).Should().Contain("Giornata 0: **lenta**, poi una passeggiata.");
        (await File.ReadAllTextAsync(At("a.csv"))).Should().Contain("Giornata 0: lenta, poi una passeggiata.");
        using var json = JsonDocument.Parse(await File.ReadAllBytesAsync(At("a.json")));
        json.RootElement.GetProperty("habits")[0].GetProperty("notes").GetArrayLength().Should().Be(5);

        Click(window, "OpenFolderButton");
        _folders.Paths.Should().Equal(_dir);
        await CloseAsync(window, shown);
    }

    [AvaloniaFact]
    public async Task While_it_writes_esc_stops_it_and_then_closes_the_window()
    {
        var slow = new SlowFormatter();
        _host.Provider.GetRequiredService<IExtensionPointRegistry>().Register(new ExtensionRegistration(slow.PluginId, slow.PointId, slow));
        var (window, shown) = await OpenAsync(l => l.ShowForLibraryAsync());
        _picker.Path = At("a.pdf");
        Click(window, "RunButton");
        await WaitAsync(() => slow.Started);
        (Sees(window, "RunningPanel"), Sees(window, "StopButton"), Sees(window, "CloseButton")).Should().Be((true, true, false));
        Find<StackPanel>(window, "Choices").IsEnabled.Should().BeFalse();

        window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
        await WaitAsync(() => Sees(window, "CloseButton"));
        window.IsVisible.Should().BeTrue();
        slow.Finish();

        window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
        await shown.WaitAsync(TimeSpan.FromSeconds(20));
        window.IsVisible.Should().BeFalse();
        Directory.GetFileSystemEntries(_dir).Should().BeEmpty();
    }

    [AvaloniaFact]
    public async Task Closed_half_way_it_writes_nothing_and_waits_for_the_work_to_end()
    {
        var slow = new SlowFormatter();
        _host.Provider.GetRequiredService<IExtensionPointRegistry>().Register(new ExtensionRegistration(slow.PluginId, slow.PointId, slow));
        var (window, shown) = await OpenAsync(l => l.ShowForLibraryAsync());
        _picker.Path = At("a.pdf");
        Click(window, "RunButton");
        await WaitAsync(() => slow.Started);

        window.Close();
        PrivateDbHost.Pump();
        shown.IsCompleted.Should().BeFalse("i servizi della finestra servono ancora al lavoro in corso");
        slow.Finish();
        await shown.WaitAsync(TimeSpan.FromSeconds(20));
        Directory.GetFileSystemEntries(_dir).Should().BeEmpty();
    }

    /// <summary>Un PDF lungo: sta impaginando finché il test non dice basta.</summary>
    private sealed class SlowFormatter : IExportFormatter
    {
        private readonly ManualResetEventSlim _go = new();
        public bool Started { get; private set; }
        public void Finish() => _go.Set();
        public string PluginId => "test.slow";
        public ExtensionPointId PointId => WellKnownExtensionPoints.ExportFormat;
        public ExportFormat Format => ExportFormat.Pdf;
        public bool CanFormat(ExportFormat format) => format == ExportFormat.Pdf;
        public ExportOutput Write(ExportModel model)
        {
            Started = true;
            _go.Wait(TimeSpan.FromSeconds(20));
            return ExportOutput.Single([1]);
        }
    }

    [AvaloniaFact]
    public async Task Only_what_the_chosen_format_can_hold_is_on_screen()
    {
        await StartEngineAsync();
        var (window, shown) = await OpenAsync(l => l.ShowForLibraryAsync());
        string[] Seen() => [.. new[] { "Figures", "Map", "Records", "Notes", "Photos" }.Where(n => Sees(window, "Include" + n))];

        Seen().Should().Equal("Figures", "Map", "Records", "Notes", "Photos");
        Find<CheckBox>(window, "IncludeNotes").IsChecked = false;
        PrivateDbHost.Pump();
        Seen().Should().Equal("Figures", "Map", "Records", "Notes");
        Find<CheckBox>(window, "IncludeNotes").IsChecked = true;
        Find<RadioButton>(window, "MarkdownChoice").IsChecked = true;
        PrivateDbHost.Pump();
        Seen().Should().Equal("Figures", "Records", "Notes", "Photos");
        Find<RadioButton>(window, "CsvChoice").IsChecked = true;
        PrivateDbHost.Pump();
        Seen().Should().Equal("Notes");
        await CloseAsync(window, shown);
    }

    [AvaloniaFact]
    public async Task Without_the_engine_the_window_says_so_and_does_not_let_you_try()
    {
        var (window, shown) = await OpenAsync(l => l.ShowForLibraryAsync());
        Find<TextBlock>(window, "ErrorText").Text.Should().Be(Strings.Export_Error_Engine);
        Sees(window, "ErrorText").Should().BeTrue();
        Find<Button>(window, "RunButton").IsEffectivelyEnabled.Should().BeFalse();
        await CloseAsync(window, shown);
    }

    [AvaloniaFact]
    public async Task Every_choice_has_a_name_and_an_explanation_for_who_does_not_see_the_window()
    {
        await StartEngineAsync();
        var (window, shown) = await OpenAsync(l => l.ShowForLibraryAsync());
        foreach (var name in new[] { "PdfChoice", "HtmlChoice", "MarkdownChoice", "CsvChoice", "JsonChoice" })
        {
            var choice = Find<RadioButton>(window, name);
            AutomationProperties.GetName(choice).Should().NotBeNullOrEmpty(name);
            AutomationProperties.GetHelpText(choice).Should().NotBeNullOrEmpty(name);
        }
        AccessibilityProbe.TypeNamedControls(window).Should().BeEmpty();
        await CloseAsync(window, shown);
    }

    [AvaloniaTheory]
    [InlineData("light", "it-IT")]
    [InlineData("dark", "it-IT")]
    [InlineData("light", "en-US")]
    public async Task What_it_looks_like(string theme, string language)
    {
        using var culture = TestCulture.Pin(language);
        var id = await HabitCaseSeeds.SeedAsync(_host.Provider, HabitCase.Measured);
        await StartEngineAsync();
        var variant = theme == "dark" ? ThemeVariant.Dark : ThemeVariant.Light;
        var (window, shown) = await OpenAsync(l => l.ShowForNodeAsync(id, "Esempio Measured", isGroup: false), variant);
        NothingSticksOut(window);
        // Su un portatile da 768 punti, tolta la barra delle applicazioni, i pulsanti devono restare sullo schermo.
        window.Bounds.Height.Should().BeLessThan(690);
        ScreenshotProbeTests.Capture(window, $"export-{language[..2]}-{theme}");

        _picker.Path = At("Esempio Measured 2026-10-28.pdf");
        Click(window, "RunButton");
        await WaitAsync(() => Sees(window, "SavedPanel"));
        NothingSticksOut(window);
        ScreenshotProbeTests.Capture(window, $"export-saved-{language[..2]}-{theme}");
        await CloseAsync(window, shown);
    }
}
