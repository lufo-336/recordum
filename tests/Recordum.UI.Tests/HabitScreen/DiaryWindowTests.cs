using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;
using AvaloniaEdit;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Presentation.ViewModels;
using Recordum.Presentation.ViewModels.HabitBuilder;
using Recordum.Presentation.ViewModels.HabitScreen;
using Recordum.Presentation.ViewModels.HabitScreen.Journal;
using Recordum.UI.Controls;
using Recordum.UI.Tests.Fixtures;
using Recordum.UI.Views;
using Xunit;

namespace Recordum.UI.Tests.HabitScreen;

/// <summary>Il diario nella finestra vera (spec §7.5): «Diario» nella barra, F11 e ritorno, Esc un passo alla volta.</summary>
public sealed class DiaryWindowTests : IDisposable
{
    private readonly IDisposable _culture = TestCulture.Pin();
    private readonly List<Window> _windows = [];
    public void Dispose()
    {
        foreach (var w in _windows) w.Close();
        _culture.Dispose();
    }

    private static readonly PrivateDbHost Host = new("recordum-ui-diary-window");
    private static Guid _diary;

    private sealed class Builder : IHabitBuilderLauncher
    {
        public Func<Task<Guid?>>? Answer { get; set; }
        public Guid? Template { get; private set; }
        public Task<Guid?> LaunchAsync(Guid? parentGroupId = null, CancellationToken ct = default) => Answer!();
        public Task<Guid?> LaunchFromTemplateAsync(Guid templateId, Guid? parentGroupId = null, CancellationToken ct = default)
        {
            Template = templateId;
            return Answer!();
        }
    }

    private static async Task<Guid> AddDiaryAsync(PrivateDbHost host, string name)
    {
        using var scope = host.Provider.CreateScope();
        await scope.ServiceProvider.GetRequiredService<IAppSettingService>().SetAsync("ui.diary_bar", "shown");
        return await scope.ServiceProvider.GetRequiredService<IHabitNodeService>().CreateAsync(
            new HabitNode { NodeType = NodeType.Habit, HabitType = HabitType.Journal, Name = name, Color = "#A352A8" });
    }

    private async Task<(MainWindow Window, MainWindowViewModel Vm)> OpenWindowAsync(PrivateDbHost host)
    {
        var (window, vm) = await ShellFixture.OpenMainWindowAsync(host.Provider.CreateScope().ServiceProvider.GetRequiredService<MainWindowViewModel>());
        _windows.Add(window);
        return (window, vm);
    }

    /// <summary>La finestra col diario scelto nella Home, nella sua colonna.</summary>
    private async Task<(MainWindow Window, MainWindowViewModel Vm, HabitScreenViewModel Screen)> OpenAsync()
    {
        if (_diary == Guid.Empty) _diary = await AddDiaryAsync(Host, "Diario della sera");
        var (window, vm) = await OpenWindowAsync(Host);
        vm.Workspace.SidebarCollapsed = false;
        vm.Home.SelectedRow = vm.Home.Rows.Single(r => r.HabitNodeId == _diary);
        await UntilAsync(() => vm.Workspace.ActiveSubjectTab?.Screen is { JournalQuickEntry: not null });
        var screen = vm.Workspace.ActiveSubjectTab!.Screen;
        screen.FocusedColumn = null;
        screen.IsDiarioOpen = true;
        screen.IsCronologiaOpen = false;
        PrivateDbHost.Pump();
        return (window, vm, screen);
    }

    private static void Press(Window w, PhysicalKey key, RawInputModifiers with = RawInputModifiers.None)
    {
        w.KeyPressQwerty(key, with);
        w.KeyReleaseQwerty(key, with);
        PrivateDbHost.Pump();
    }

    private static async Task UntilAsync(Func<bool> done)
    {
        for (var i = 0; i < 300 && !done(); i++) { await Task.Delay(10); PrivateDbHost.Pump(); }
        done().Should().BeTrue("la condizione doveva avverarsi entro il tempo");
    }

    private static async Task PumpForAsync(int ms)
    {
        for (var t = 0; t < ms; t += 20) { await Task.Delay(20); PrivateDbHost.Pump(); }
    }

    private static async Task StartATimerAsync(MainWindowViewModel vm)
    {
        using var scope = Host.Provider.CreateScope();
        var timers = scope.ServiceProvider.GetRequiredService<IActiveTimerService>();
        if ((await timers.ListActiveAsync()).Count == 0)
        {
            var run = await scope.ServiceProvider.GetRequiredService<IHabitNodeService>().CreateAsync(
                new HabitNode { NodeType = NodeType.Habit, HabitType = HabitType.Counter, Name = "Corsa", Color = "#2F7FC1" });
            await scope.ServiceProvider.GetRequiredService<IHabitConfigService>().UpsertAsync(run, c =>
            {
                c.HasIntegratedTimer = true;
                c.TimerMode = TimerMode.Stopwatch;
            });
            await timers.StartAsync(run, TimerMode.Stopwatch);
        }
        await vm.TimerStatusBar.RefreshAsync();
        PrivateDbHost.Pump();
    }

    private static bool BarSeen(Window w) => w.GetVisualDescendants().OfType<DiaryToolbar>().Any(b => b.IsEffectivelyVisible);
    private static bool Seen(Window w, string name) => w.GetVisualDescendants().OfType<Control>().Any(c => c.Name == name && c.IsEffectivelyVisible);
    private static T Named<T>(Window w, string name) where T : Control => w.GetVisualDescendants().OfType<T>().Single(c => c.Name == name && c.IsEffectivelyVisible);
    private static TextEditor Editor(Window w) =>
        w.GetVisualDescendants().OfType<DiaryEditor>().Single(e => !e.IsReadOnly && e.IsEffectivelyVisible).GetLogicalDescendants().OfType<TextEditor>().Single();

    private static void Click(Window w, Control c)
    {
        var p = c.TranslatePoint(new Point(c.Bounds.Width / 2, c.Bounds.Height / 2), w)!.Value;
        w.MouseDown(p, MouseButton.Left);
        w.MouseUp(p, MouseButton.Left);
        PrivateDbHost.Pump();
    }

    private static List<MenuItem> Menu(Window w) => [.. w.GetVisualDescendants().OfType<MenuFlyoutPresenter>().SelectMany(p => p.GetVisualDescendants().OfType<MenuItem>())];
    private static string? Label(MenuItem item) => item.Header as string ?? (item.Header as TextBlock)?.Text;

    // ---- Schermo intero ----

    [AvaloniaTheory]
    [InlineData(WindowState.Normal)]
    [InlineData(WindowState.Maximized)]
    public async Task F11_gives_the_screen_to_the_page_and_the_window_back_as_it_was(WindowState before)
    {
        var (window, vm, screen) = await OpenAsync();
        await StartATimerAsync(vm);
        window.WindowState = before;
        PrivateDbHost.Pump();
        window.ApplyChrome(extended: true);   // come su Windows, dove la barra del titolo la disegniamo noi
        string[] around = ["Rail", "TabStrip", "Home", "TimerBar", "TitleBar"];
        foreach (var name in around) Seen(window, name).Should().BeTrue($"{name} c'è, prima");

        Press(window, PhysicalKey.F11);
        screen.DiarySize.Should().Be(DiarySize.FullScreen);
        window.WindowState.Should().Be(WindowState.FullScreen);
        window.ApplyChrome(extended: true);   // la piattaforma lo ridice anche dopo
        foreach (var name in around.Append("SidebarSplitter")) Seen(window, name).Should().BeFalse($"a schermo intero {name} non c'è");
        Editor(window).TextArea.TranslatePoint(default, window)!.Value.Y.Should().BeLessThan(60, "sopra il foglio non resta niente");

        Press(window, PhysicalKey.F11);
        window.WindowState.Should().Be(before);
        screen.DiarySize.Should().Be(DiarySize.Column);
        window.ApplyChrome(extended: true);
        foreach (var name in around) Seen(window, name).Should().BeTrue($"{name} torna");
    }

    [AvaloniaFact]
    public async Task Esc_comes_down_one_size_at_a_time_and_the_text_stays()
    {
        var (window, vm, screen) = await OpenAsync();
        Press(window, PhysicalKey.F11);
        window.KeyTextInput("Una giornata");
        PrivateDbHost.Pump();

        Press(window, PhysicalKey.Escape);
        (screen.DiarySize, window.WindowState).Should().Be((DiarySize.Window, WindowState.Normal));
        Seen(window, "Rail").Should().BeTrue("a tutta finestra la barra a sinistra c'è: si può andare altrove");

        Press(window, PhysicalKey.Escape);
        screen.DiarySize.Should().Be(DiarySize.Column);
        Editor(window).Text.Should().Be("Una giornata");

        // Si sta scrivendo: un Esc di troppo non chiude la colonna sotto le dita.
        Editor(window).TextArea.IsFocused.Should().BeTrue();
        Press(window, PhysicalKey.Escape);
        screen.ShowDiario.Should().BeTrue();

        Named<Button>(window, "SaveButton").Focus();
        Press(window, PhysicalKey.Escape);
        screen.ShowDiario.Should().BeFalse("fuori dal testo Esc chiude l'ultima colonna, come per le altre");
        screen.JournalQuickEntry!.ActiveText = "";
    }

    /// <summary>Il sistema può togliere lo schermo intero da solo (la sua scorciatoia, il pulsante della barra): la pagina torna
    /// nella finestra. Un cambio di passaggio, o la finestra ridotta a icona, non contano.</summary>
    [AvaloniaFact]
    public async Task Leaving_the_full_screen_from_outside_is_understood()
    {
        var (window, vm, screen) = await OpenAsync();
        Press(window, PhysicalKey.F11);

        window.WindowState = WindowState.Normal;
        await PumpForAsync(60);
        window.WindowState = WindowState.FullScreen;
        await PumpForAsync(700);
        screen.DiarySize.Should().Be(DiarySize.FullScreen, "era un cambio di passaggio");

        window.WindowState = WindowState.Minimized;
        await PumpForAsync(700);
        screen.DiarySize.Should().Be(DiarySize.FullScreen, "ridotta a icona ci torna");
        window.WindowState = WindowState.FullScreen;
        PrivateDbHost.Pump();

        window.WindowState = WindowState.Normal;
        await UntilAsync(() => screen.DiarySize == DiarySize.Window);
        window.WindowState.Should().Be(WindowState.Normal);
        Seen(window, "Rail").Should().BeTrue();
    }

    [AvaloniaFact]
    public async Task Going_to_the_statistics_gives_the_window_back()
    {
        var (window, vm, screen) = await OpenAsync();
        Press(window, PhysicalKey.F11);

        Press(window, PhysicalKey.Digit4, RawInputModifiers.Control);
        await UntilAsync(() => vm.IsChartsWorkspace);

        window.WindowState.Should().Be(WindowState.Normal);
        Seen(window, "Rail").Should().BeTrue();
    }

    [AvaloniaFact]
    public async Task Ctrl_shift_B_hides_the_bar_and_calls_it_back()
    {
        var (window, vm, screen) = await OpenAsync();
        screen.ToggleFocusCommand.Execute(HabitColumn.Diario);
        PrivateDbHost.Pump();
        BarSeen(window).Should().BeTrue();

        Press(window, PhysicalKey.B, RawInputModifiers.Control | RawInputModifiers.Shift);
        BarSeen(window).Should().BeFalse();
        Editor(window).Text.Should().BeEmpty("Ctrl+Maiusc+B non è Ctrl+B");
        Press(window, PhysicalKey.B, RawInputModifiers.Control | RawInputModifiers.Shift);
        BarSeen(window).Should().BeTrue();
    }

    // ---- Esc è di ciò che sta sopra ----

    [AvaloniaTheory]
    [InlineData(DiarySize.Column)]
    [InlineData(DiarySize.Window)]
    public async Task Esc_closes_the_menu_of_the_tags_and_nothing_else(DiarySize size)
    {
        var (window, vm, screen) = await OpenAsync();
        if (size == DiarySize.Window) screen.ToggleFocusCommand.Execute(HabitColumn.Diario);
        PrivateDbHost.Pump();
        Editor(window).TextArea.Focus();
        window.KeyTextInput("#la");
        PrivateDbHost.Pump();
        var menu = window.GetLogicalDescendants().OfType<Popup>().Single(p => p.Name == "TagMenu");
        menu.IsOpen.Should().BeTrue();

        Press(window, PhysicalKey.Escape);

        menu.IsOpen.Should().BeFalse();
        screen.DiarySize.Should().Be(size);
        screen.ShowDiario.Should().BeTrue();
        screen.JournalQuickEntry!.ActiveText = "";
    }

    /// <summary>Una tendina aperta è nella finestra, e Esc è suo: prima chiudeva la colonna sotto, e la tendina restava lì.</summary>
    [AvaloniaFact]
    public async Task Esc_closes_an_open_dropdown_not_a_column()
    {
        var (window, vm, screen) = await OpenAsync();
        var sort = Named<ComboBox>(window, "SortBox");
        sort.Focus();
        sort.IsDropDownOpen = true;
        PrivateDbHost.Pump();

        Press(window, PhysicalKey.Escape);

        sort.IsDropDownOpen.Should().BeFalse();
        screen.ShowDiario.Should().BeTrue();

        Press(window, PhysicalKey.Escape);
        screen.ShowDiario.Should().BeFalse("chiusa la tendina, Esc torna alle colonne");
    }

    [AvaloniaFact]
    public async Task Esc_with_a_menu_open_closes_the_menu_not_a_column()
    {
        var (window, vm, screen) = await OpenAsync();
        Click(window, Named<Button>(window, "MenuButton"));
        Menu(window).Should().NotBeEmpty();

        Press(window, PhysicalKey.Escape);

        Menu(window).Should().BeEmpty();
        screen.ShowDiario.Should().BeTrue();
    }

    // ---- L'elenco ----

    /// <summary>Ctrl+1 si preme per vedere l'elenco: con l'elenco già lì non deve farlo sparire.</summary>
    [AvaloniaFact]
    public async Task Ctrl_1_never_hides_the_list()
    {
        var (window, vm, screen) = await OpenAsync();
        Press(window, PhysicalKey.Digit1, RawInputModifiers.Control);
        Seen(window, "Home").Should().BeTrue();
        vm.Workspace.SidebarCollapsed.Should().BeFalse();

        Press(window, PhysicalKey.F11);
        Press(window, PhysicalKey.Digit3, RawInputModifiers.Control);
        window.WindowState.Should().Be(WindowState.Normal);
        Seen(window, "Home").Should().BeTrue();
        vm.Home.ActiveTab.Should().Be(HomeTab.Trash);
        Press(window, PhysicalKey.Digit1, RawInputModifiers.Control);
    }

    /// <summary>Con l'elenco chiuso la riga scelta non si vede: Canc non la butta, Spazio non la registra, le frecce non cambiano
    /// giorno. Ctrl+F invece l'elenco lo riporta, perché è lì che si cerca.</summary>
    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_list_that_is_not_on_screen_does_not_answer_the_keys(bool closed)
    {
        var (window, vm, screen) = await OpenAsync();
        if (closed) vm.Workspace.SidebarCollapsed = true;
        else screen.FocusedColumn = HabitColumn.Diario;
        PrivateDbHost.Pump();
        window.FocusManager!.Focus(null);

        foreach (var key in new[] { PhysicalKey.Delete, PhysicalKey.F2, PhysicalKey.ArrowLeft, PhysicalKey.ArrowDown }) Press(window, key);
        await PumpForAsync(60);

        vm.Home.DaysBack.Should().Be(0);
        vm.Home.SelectedRow!.IsRenaming.Should().BeFalse();
        using (var scope = Host.Provider.CreateScope())
            (await scope.ServiceProvider.GetRequiredService<IHabitNodeService>().GetAsync(_diary)).Should().NotBeNull("non è finito nel cestino");

        Press(window, PhysicalKey.F, RawInputModifiers.Control);
        if (closed) Named<TextBox>(window, "SearchBox").IsFocused.Should().BeTrue();
        else screen.DiarySize.Should().Be(DiarySize.Window, "davanti a una pagina da scrivere Ctrl+F non la porta via");
        vm.Workspace.SidebarCollapsed = false;
    }

    [AvaloniaFact]
    public async Task Ctrl_F_searches_the_habits_from_any_point_of_the_home()
    {
        var (window, vm, screen) = await OpenAsync();
        Named<Button>(window, "SaveButton").Focus();
        PrivateDbHost.Pump();

        Press(window, PhysicalKey.F, RawInputModifiers.Control);

        Named<TextBox>(window, "SearchBox").IsFocused.Should().BeTrue("l'elenco delle scorciatoie lo promette senza condizioni");
        Press(window, PhysicalKey.Escape);
        screen.ShowDiario.Should().BeTrue("Esc chiude la ricerca");
    }

    // ---- «Diario» nella barra ----

    [AvaloniaFact]
    public async Task With_one_diary_the_rail_opens_its_page_ready_to_write()
    {
        var host = new PrivateDbHost("recordum-ui-diary-one");
        await AddDiaryAsync(host, "Diario della sera");
        var (window, vm) = await OpenWindowAsync(host);
        var rail = Named<Button>(window, "DiaryButton");

        Click(window, rail);
        await UntilAsync(() => vm.IsDiaryShown);
        await UntilAsync(() => Seen(window, "PageHead") && Editor(window).TextArea.IsFocused);

        Named<TextBlock>(window, "PageDay").Text.Should().Be("domenica 15 marzo");
        window.KeyTextInput("Buongiorno");
        PrivateDbHost.Pump();
        Editor(window).Text.Should().Be("Buongiorno");
        rail.FindAncestorOfType<Border>()!.Classes.Contains("active").Should().BeTrue("la barra dice dove si è");
        Named<Button>(window, "HomeButton").FindAncestorOfType<Border>()!.Classes.Contains("active").Should().BeFalse();

        Click(window, Named<Button>(window, "HomeButton"));
        Seen(window, "Home").Should().BeTrue("Oggi riporta l'elenco");
        vm.IsTodayShown.Should().BeTrue();
        ScreenshotProbeTests.Capture(window, "diary-window-column-light");
    }

    [AvaloniaFact]
    public async Task With_more_than_one_the_rail_asks_which()
    {
        var host = new PrivateDbHost("recordum-ui-diary-more");
        await AddDiaryAsync(host, "Diario della sera");
        var second = await AddDiaryAsync(host, "Idee_e_appunti");
        var (window, vm) = await OpenWindowAsync(host);

        Click(window, Named<Button>(window, "DiaryButton"));
        await UntilAsync(() => Menu(window).Count == 2);
        Menu(window).Select(Label).Should().Equal(["Diario della sera", "Idee_e_appunti"], "il nome intero, col suo trattino basso");
        ScreenshotProbeTests.Capture(window, "diary-rail-menu-light");

        Press(window, PhysicalKey.Escape);
        await UntilAsync(() => Menu(window).Count == 0);
        vm.Diary.IsMenuOpen.Should().BeFalse("chiuso senza scegliere");
        vm.IsDiaryShown.Should().BeFalse();

        Click(window, Named<Button>(window, "DiaryButton"));
        await UntilAsync(() => Menu(window).Count == 2);
        Click(window, Menu(window)[1]);
        await UntilAsync(() => vm.IsDiaryShown && Seen(window, "PageTitle"));
        vm.Workspace.ActiveSubjectTab!.Screen.Node!.Id.Should().Be(second);
        Named<TextBlock>(window, "PageTitle").Text.Should().Be("Idee_e_appunti");
    }

    [AvaloniaFact]
    public async Task Without_one_the_rail_offers_to_create_it_and_opens_what_is_created()
    {
        var builder = new Builder();
        var host = new PrivateDbHost("recordum-ui-diary-none", s => s.AddSingleton<IHabitBuilderLauncher>(builder));
        builder.Answer = async () => await AddDiaryAsync(host, "Il mio diario");
        var (window, vm) = await OpenWindowAsync(host);

        Click(window, Named<Button>(window, "DiaryButton"));
        await UntilAsync(() => Menu(window).Count == 2);
        Menu(window).Select(Label).Should().Equal("Non hai ancora un diario", "Crea un diario…");
        Menu(window)[0].IsEffectivelyEnabled.Should().BeFalse();

        Click(window, Menu(window)[1]);
        await UntilAsync(() => vm.IsDiaryShown && Seen(window, "PageTitle"));
        builder.Template.Should().NotBeNull("si parte dal modello del diario");
        Named<TextBlock>(window, "PageTitle").Text.Should().Be("Il mio diario");
        vm.Home.Rows.Should().ContainSingle(r => r.Name == "Il mio diario", "e sta anche nell'elenco");
    }

    /// <summary>La finestra intera, per l'occhio: la pagina con la barra a sinistra.</summary>
    [AvaloniaTheory]
    [InlineData("Light")]
    [InlineData("Dark")]
    public async Task The_whole_window_for_the_eye(string variant)
    {
        var (window, vm, screen) = await OpenAsync();
        window.RequestedThemeVariant = variant == "Dark" ? Avalonia.Styling.ThemeVariant.Dark : Avalonia.Styling.ThemeVariant.Light;
        screen.OpenDiaryPage();
        PrivateDbHost.Pump();
        window.KeyTextInput("Siamo partiti presto.");
        await PumpForAsync(700);
        ScreenshotProbeTests.Capture(window, $"diary-window-{variant}".ToLowerInvariant());
        Seen(window, "PageHead").Should().BeTrue();
        Seen(window, "Rail").Should().BeTrue();
        screen.JournalQuickEntry!.ActiveText = "";
    }
}
