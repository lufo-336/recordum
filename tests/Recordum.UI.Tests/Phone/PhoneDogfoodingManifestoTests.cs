using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.VisualTree;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Recordum.Core;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Presentation.Bootstrap;
using Recordum.Presentation.Resources;
using Recordum.Presentation.Services;
using Recordum.Presentation.ViewModels;
using Recordum.Presentation.ViewModels.HabitScreen;
using Recordum.Presentation.ViewModels.HabitScreen.Journal;
using Recordum.Presentation.ViewModels.HabitScreen.QuickAdd;
using Recordum.Presentation.ViewModels.Home;
using Recordum.Presentation.ViewModels.Timer;
using Recordum.Presentation.ViewModels.Workspace;
using Recordum.UI.Bootstrap;
using Recordum.UI.Phone;
using Recordum.UI.Tests.Fixtures;
using Recordum.UI.Views.Rows;
using Xunit;

namespace Recordum.UI.Tests.Phone;

/// <summary>Onda 5, Task 11 Step 1: le nove righe di <c>docs/DOGFOODING.md</c> (il manifesto dell'autore) provate da codice
/// sulla cornice del telefono a 360 × 780. Per ogni gesto: l'esito letto dai servizi (non dalla vista), i bersagli
/// tattili ≥ 40 px del foglio o della pagina aperta, nessun testo oltre il bordo destro, e un PNG chiaro e scuro.</summary>
public class PhoneDogfoodingManifestoTests
{
    private const double PhoneWidth = 360;
    private const double MinTouch = 40;
    private static readonly DateTimeOffset Now = new(2026, 10, 28, 10, 0, 0, TimeSpan.Zero);

    private sealed record Shown(
        Window Window,
        PhoneShell Shell,
        HomeViewModel Home,
        TimerStatusBarViewModel Timer,
        UndoToastViewModel Undo,
        PrivateDbHost Db);

    private sealed class ThemeScope : IDisposable
    {
        private readonly ThemeVariant? _before;

        public ThemeScope(string theme)
        {
            var app = Application.Current!;
            _before = app.RequestedThemeVariant;
            app.RequestedThemeVariant = theme == "dark" ? ThemeVariant.Dark : ThemeVariant.Light;
        }

        public void Dispose() => Application.Current!.RequestedThemeVariant = _before;
    }

    // ── Scaffolding ──────────────────────────────────────────────────────────────────────────────────────────────────

    private static PrivateDbHost NewDb()
    {
        var db = new PrivateDbHost("phonemanifesto", s => s.AddRecordumPhoneShell());
        db.Clock.Now = Now;
        return db;
    }

    private static async Task<Shown> ShowAsync(PrivateDbHost db)
    {
        var home = db.Provider.GetRequiredService<HomeViewModel>();
        var timer = db.Provider.GetRequiredService<TimerStatusBarViewModel>();
        var undo = db.Provider.GetRequiredService<UndoToastViewModel>();
        var shell = new PhoneShell(home, timer, db.Provider.GetRequiredService<ISubjectScreenFactory>(), null, undo);
        var window = new Window { Width = 360, Height = 780, Content = shell };
        window.Show();
        await home.LoadCommand.ExecuteAsync(null);
        await timer.LoadAsync();
        PrivateDbHost.Pump();
        return new Shown(window, shell, home, timer, undo, db);
    }

    private static void Close(Shown s)
    {
        s.Window.Close();
        s.Shell.Dispose();
    }

    private static async Task PumpAsync(int times = 30)
    {
        for (var i = 0; i < times; i++) { await Task.Delay(10); PrivateDbHost.Pump(); }
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        for (var i = 0; i < 300 && !condition(); i++) { await Task.Delay(10); PrivateDbHost.Pump(); }
        PrivateDbHost.Pump();
    }

    // Albero logico prima del visuale: un controllo dentro uno ScrollViewer ancora nascosto non ha il template applicato.
    private static T Named<T>(Visual root, string name) where T : Control =>
        ((root as ILogical)?.GetLogicalDescendants().OfType<T>() ?? [])
            .Concat(root.GetVisualDescendants().OfType<T>())
            .First(x => x.Name == name);

    private static T? SheetOf<T>(Shown s) where T : Control =>
        s.Shell.Sheet.GetVisualDescendants().OfType<T>().FirstOrDefault();

    /// <summary>Un tocco vero: mouse giù/su al centro del controllo.</summary>
    private static void Tap(Window window, Control control)
    {
        var center = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window)!.Value;
        window.MouseDown(center, MouseButton.Left);
        window.MouseUp(center, MouseButton.Left);
        PrivateDbHost.Pump();
    }

    /// <summary>Alzare ClickEvent non esegue il Command: con un Command lo si esegue (rispettando CanExecute).</summary>
    private static void Click(Button b)
    {
        if (b.Command is { } command)
        {
            if (command.CanExecute(b.CommandParameter)) command.Execute(b.CommandParameter);
        }
        else b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    }

    private static string Format(string format, params object[] args) =>
        string.Format(CultureInfo.CurrentCulture, format, args);

    private static HabitRow RowOf(Control root, Guid habitId) =>
        root.GetVisualDescendants().OfType<HabitRow>()
            .Single(r => r.DataContext is HomeRowViewModel vm && vm.HabitNodeId == habitId);

    private static GroupRow GroupRowOf(Control root, Guid groupId) =>
        root.GetVisualDescendants().OfType<GroupRow>()
            .Single(r => r.DataContext is HomeRowViewModel vm && vm.HabitNodeId == groupId);

    // Il +1 e ▶/■ condividono la classe quicklog: si cercano per nome.
    private static Button QuickLogOf(Control root, Guid habitId) =>
        RowOf(root, habitId).GetVisualDescendants().OfType<Button>().Single(b => b.Name == "QuickLog");

    private static Button SessionToggleOf(Control root, Guid habitId) =>
        RowOf(root, habitId).GetVisualDescendants().OfType<Button>().Single(b => b.Name == "SessionToggle");

    private static HomeRowViewModel? RowVm(Shown s, Guid id) => s.Home.Rows.FirstOrDefault(r => r.HabitNodeId == id);

    // ── Controlli comuni ─────────────────────────────────────────────────────────────────────────────────────────────

    /// <summary>Ogni <see cref="Button"/> visibile sotto <paramref name="root"/> è alto almeno 40 px (i RepeatButton dello
    /// Slider non sono bersagli di tocco; i chip dei #tag, se visibili, si elencano a parte).</summary>
    private static void AssertFingerTargets(Control root, string what, Func<Button, bool>? only = null)
    {
        var small = root.GetVisualDescendants().OfType<Button>()
            .Where(b => b is not RepeatButton && b.IsEffectivelyVisible && b.Bounds.Width > 0 && b.Bounds.Height > 0)
            .Where(b => !b.GetVisualAncestors().OfType<ItemsControl>().Any(i => i.Name == "TagSuggestions"))
            .Where(b => only is null || only(b))
            .Where(b => b.Bounds.Height < MinTouch)
            .Select(b => $"{b.Name ?? b.GetType().Name} = {b.Bounds.Height:0.#} px")
            .ToList();
        small.Should().BeEmpty($"{what}: ogni pulsante visibile è un bersaglio da dito (≥ {MinTouch} px)");
    }

    /// <summary>Nessun <see cref="TextBlock"/> visibile esce dal bordo destro dello schermo (le ellissi sono ammesse).</summary>
    private static void AssertNoTextBeyondTheEdge(Window window, Control root, string what)
    {
        var beyond = root.GetVisualDescendants().OfType<TextBlock>()
            .Where(t => t.IsEffectivelyVisible && t.Bounds.Width > 0 && Equals(t.TextTrimming, TextTrimming.None))
            .Select(t => (Block: t, Right: t.TranslatePoint(new Point(t.Bounds.Width, 0), window)?.X ?? 0))
            .Where(x => x.Right > PhoneWidth + 0.5)
            .Select(x => $"{x.Block.Name ?? x.Block.Text} → {x.Right:0.#} px")
            .ToList();
        beyond.Should().BeEmpty($"{what}: nessun testo oltre {PhoneWidth} px");
    }

    private static void AssertSheetFits(Shown s, Control sheet, string what)
    {
        AssertFingerTargets(sheet, what);
        AssertNoTextBeyondTheEdge(s.Window, sheet, what);
        sheet.Bounds.Width.Should().BeGreaterThanOrEqualTo(300, $"{what}: il foglio prende la larghezza dello schermo");
        var origin = sheet.TranslatePoint(new Point(0, 0), s.Window)!.Value;
        (origin.Y + sheet.Bounds.Height).Should().BeLessThanOrEqualTo(780.5, $"{what}: il foglio sta tutto nello schermo");
    }

    // ── Semina coi servizi veri ──────────────────────────────────────────────────────────────────────────────────────

    private static async Task ResetTimeAsync(PrivateDbHost db)
    {
        using var scope = db.Provider.CreateScope();
        await scope.ServiceProvider.GetRequiredService<IAppSettingService>().SetAsync("daily_reset_time", "00:00");
    }

    private static async Task<Guid> CreateNodeAsync(PrivateDbHost db, HabitType type, string name,
        Guid? parentId = null, string color = "#2F6FB0")
    {
        using var scope = db.Provider.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<IHabitNodeService>().CreateAsync(new HabitNode
        {
            NodeType = NodeType.Habit, HabitType = type, Name = name, Color = color, ParentId = parentId,
        });
    }

    private static async Task<Guid> CreateGroupAsync(PrivateDbHost db, string name)
    {
        using var scope = db.Provider.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<IHabitNodeService>().CreateAsync(new HabitNode
        {
            NodeType = NodeType.Group, Name = name, Color = "#C98A1E",
        });
    }

    private static async Task<Guid> CreateMeasuredCounterAsync(PrivateDbHost db, string name, string metric, MetricType type,
        Guid? scaleId = null)
    {
        var id = await CreateNodeAsync(db, HabitType.Counter, name);
        using var scope = db.Provider.CreateScope();
        await scope.ServiceProvider.GetRequiredService<IMetricDefinitionService>().CreateAsync(new MetricDefinition
        {
            HabitNodeId = id, Name = metric, Type = type, SortOrder = 0, ScaleTemplateId = scaleId,
        });
        await scope.ServiceProvider.GetRequiredService<IHabitConfigService>().UpsertAsync(id, x => x.Repeatable = false);
        return id;
    }

    private static async Task<Guid> CreateSessionCounterAsync(PrivateDbHost db, string name)
    {
        var id = await CreateNodeAsync(db, HabitType.Counter, name, color: "#D0603A");
        using var scope = db.Provider.CreateScope();
        await scope.ServiceProvider.GetRequiredService<IHabitConfigService>().UpsertAsync(id, cfg =>
        {
            cfg.HasIntegratedTimer = true;
            cfg.TimerMode = TimerMode.Session;
            cfg.SessionBaseTimer = true;
        });
        return id;
    }

    private static async Task<Guid> SeedJournalAsync(PrivateDbHost db, JournalPrimaryGesture gesture, string name)
    {
        using var scope = db.Provider.CreateScope();
        var sp = scope.ServiceProvider;
        await sp.GetRequiredService<IAppSettingService>().SetAsync("daily_reset_time", "00:00");
        var id = await HabitCaseSeeds.SeedAsync(sp, HabitCase.Journal);
        await sp.GetRequiredService<IHabitNodeService>().UpdateAsync(id, n => n.Name = name);
        await sp.GetRequiredService<IHabitUiPrefsService>().SetAsync(id, new HabitUiPrefs { JournalGesture = gesture });
        return id;
    }

    private static async Task<IReadOnlyList<Completion>> CompletionsAsync(PrivateDbHost db, Guid id)
    {
        using var scope = db.Provider.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<ICompletionService>().ListByHabitAsync(id);
    }

    private static async Task<IReadOnlyList<Note>> NotesAsync(PrivateDbHost db, Guid id)
    {
        using var scope = db.Provider.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<INoteService>().ListByHabitAsync(id);
    }

    private static async Task<AbstinenceStatus> AbstinenceStatusAsync(PrivateDbHost db, Guid id)
    {
        using var scope = db.Provider.CreateScope();
        return (await scope.ServiceProvider.GetRequiredService<IAbstinenceService>().GetStateAsync(id)).Status;
    }

    private static async Task<T> OpenSheetAsync<T>(Shown s, Guid id) where T : Control
    {
        await PumpAsync(5);
        await s.Home.Rows.Single(r => r.HabitNodeId == id).QuickActionCommand.ExecuteAsync(null);
        await WaitUntilAsync(() => s.Shell.Sheet.IsOpen && SheetOf<T>(s) is not null);
        await PumpAsync();
        return SheetOf<T>(s) ?? throw new InvalidOperationException($"Il foglio {typeof(T).Name} non si è aperto.");
    }

    // ── 1. Routine del mattino ───────────────────────────────────────────────────────────────────────────────────────

    [AvaloniaTheory]
    [InlineData("light")]
    [InlineData("dark")]
    public async Task Row1_Routine_del_mattino_a_tick_from_the_home_records_the_action(string theme)
    {
        using var culture = TestCulture.Pin();
        using var themeScope = new ThemeScope(theme);
        var db = NewDb();
        await ResetTimeAsync(db);
        var group = await CreateGroupAsync(db, "Routine del mattino");
        var wake = await CreateNodeAsync(db, HabitType.Action, "Sveglia presto", group, "#C98A1E");
        var vitamins = await CreateNodeAsync(db, HabitType.Action, "Vitamine", group, "#2E7D6B");
        var stretch = await CreateNodeAsync(db, HabitType.Action, "Stretching", group, "#6A5ACD");
        var s = await ShowAsync(db);
        try
        {
            var actions = new[] { wake, vitamins, stretch };
            foreach (var id in actions) QuickLogOf(s.Window, id).IsEffectivelyVisible.Should().BeTrue();

            Tap(s.Window, QuickLogOf(s.Window, vitamins));
            await WaitUntilAsync(() => RowVm(s, vitamins)?.IsDoneOnDay == true);

            // L'esito dai servizi: una registrazione per "Vitamine", niente per le altre due.
            (await CompletionsAsync(db, vitamins)).Should().ContainSingle();
            (await CompletionsAsync(db, wake)).Should().BeEmpty();
            (await CompletionsAsync(db, stretch)).Should().BeEmpty();
            RowVm(s, vitamins)!.IsDoneOnDay.Should().BeTrue("la riga è fatta");
            RowVm(s, wake)!.IsDoneOnDay.Should().BeFalse();
            var groupVm = RowVm(s, group)!;
            groupVm.ChildrenTotal.Should().Be(3);
            groupVm.ChildrenDoneToday.Should().Be(1);

            foreach (var id in actions)
            {
                AssertFingerTargets(RowOf(s.Window, id), "routine: riga", b => b.Name is "QuickLog" or "SessionToggle");
                AssertNoTextBeyondTheEdge(s.Window, RowOf(s.Window, id), "routine: riga");
            }
            AssertNoTextBeyondTheEdge(s.Window, GroupRowOf(s.Window, group), "routine: gruppo");

            ScreenshotProbeTests.Capture(s.Window, $"phone-manifesto-1-routine-{theme}");
        }
        finally { Close(s); }
    }

    // ── 2. Attività generiche ────────────────────────────────────────────────────────────────────────────────────────

    [AvaloniaTheory]
    [InlineData("light")]
    [InlineData("dark")]
    public async Task Row2_Attivita_generiche_plus_one_from_the_home_then_undo(string theme)
    {
        using var culture = TestCulture.Pin();
        using var themeScope = new ThemeScope(theme);
        var db = NewDb();
        await ResetTimeAsync(db);
        var id = await CreateNodeAsync(db, HabitType.Counter, "Attività generiche", color: "#D0603A");
        var s = await ShowAsync(db);
        try
        {
            Tap(s.Window, QuickLogOf(s.Window, id));
            await WaitUntilAsync(() => s.Undo.IsVisible &&
                s.Window.GetVisualDescendants().OfType<PhoneUndoToast>().Single().Bounds.Height > 0);

            (await CompletionsAsync(db, id)).Should().ContainSingle("+1 dalla Home: conteggio 1");
            s.Undo.Message.Should().Be(Format(Strings.Undo_Counter, "Attività generiche", 1));

            var toast = s.Window.GetVisualDescendants().OfType<PhoneUndoToast>().Single();
            toast.IsEffectivelyVisible.Should().BeTrue("la barra \"Annulla\" (5 s) compare");
            AssertFingerTargets(toast, "attività: barra Annulla");
            AssertNoTextBeyondTheEdge(s.Window, toast, "attività: barra Annulla");
            AssertFingerTargets(RowOf(s.Window, id), "attività: riga", b => b.Name is "QuickLog" or "SessionToggle");
            AssertNoTextBeyondTheEdge(s.Window, RowOf(s.Window, id), "attività: riga");

            ScreenshotProbeTests.Capture(s.Window, $"phone-manifesto-2-attivita-{theme}");

            var undoButton = toast.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "UndoButton");
            Tap(s.Window, undoButton);
            await WaitUntilAsync(() => !s.Undo.IsVisible);

            (await CompletionsAsync(db, id)).Should().BeEmpty("Annulla toglie la registrazione");
        }
        finally { Close(s); }
    }

    // ── 3. Smettere di qualcosa ──────────────────────────────────────────────────────────────────────────────────────

    [AvaloniaTheory]
    [InlineData("light")]
    [InlineData("dark")]
    public async Task Row3_Smettere_di_qualcosa_start_from_the_home_then_relapse_from_the_sheet(string theme)
    {
        using var culture = TestCulture.Pin();
        using var themeScope = new ThemeScope(theme);
        var db = NewDb();
        await ResetTimeAsync(db);
        var id = await CreateNodeAsync(db, HabitType.Resistance, "Smettere di fumare", color: "#C98A1E");
        var s = await ShowAsync(db);
        try
        {
            AssertFingerTargets(RowOf(s.Window, id), "astinenza: riga", b => b.Name is "QuickLog" or "SessionToggle");

            // Inizio dalla Home: la prima azione rapida apre il periodo.
            await s.Home.Rows.Single(r => r.HabitNodeId == id).QuickActionCommand.ExecuteAsync(null);
            for (var i = 0; i < 300 && await AbstinenceStatusAsync(db, id) != AbstinenceStatus.Abstaining; i++)
            {
                await Task.Delay(10);
                PrivateDbHost.Pump();
            }
            (await AbstinenceStatusAsync(db, id)).Should().Be(AbstinenceStatus.Abstaining, "Inizio dalla Home");
            s.Shell.Sheet.IsOpen.Should().BeFalse("l'inizio non chiede un foglio");

            // Dopo qualche ora, la Ricaduta dal foglio.
            db.Clock.Now += TimeSpan.FromHours(3);
            // In headless la Home non batte da sola (HomeClockTicker senza sorgente): il battito si dà a mano, o la
            // riga resta a 0:00:00 mentre il foglio dice «libero da 3h 0m».
            var row = s.Home.Rows.Single(r => r.HabitNodeId == id);
            row.RefreshClock();
            await PumpAsync();
            var sheet = await OpenSheetAsync<PhoneRelapseSheet>(s, id);
            s.Shell.Today.StackDepth.Should().Be(1, "il foglio si apre sopra la Home");
            AssertSheetFits(s, sheet, "astinenza: foglio ricaduta");

            ScreenshotProbeTests.Capture(s.Window, $"phone-manifesto-3-astinenza-{theme}");

            Click(Named<Button>(sheet, "RecordButton"));
            await WaitUntilAsync(() => !s.Shell.Sheet.IsOpen);

            s.Shell.Sheet.IsOpen.Should().BeFalse("registrata, il foglio si chiude");
            (await AbstinenceStatusAsync(db, id)).Should().Be(AbstinenceStatus.Relapsed, "Ricaduta dal foglio");
        }
        finally { Close(s); }
    }

    // ── 4. Evacuazioni ───────────────────────────────────────────────────────────────────────────────────────────────

    [AvaloniaTheory]
    [InlineData("light")]
    [InlineData("dark")]
    public async Task Row4_Evacuazioni_a_bristol_value_is_chosen_in_the_value_sheet(string theme)
    {
        using var culture = TestCulture.Pin();
        using var themeScope = new ThemeScope(theme);
        var db = NewDb();
        await ResetTimeAsync(db);
        Guid scaleId;
        using (var scope = db.Provider.CreateScope())
        {
            // Una scala 1–7 di prova (la Bristol): gli scaglioni sono l'unica fonte dei nomi.
            var anchors = Enumerable.Range(1, 7).Select(v => new ScaleAnchorDraft(v, $"Tipo {v}")).ToList();
            scaleId = await scope.ServiceProvider.GetRequiredService<IScaleTemplateService>()
                .CreateAsync(new ScaleDraft("Bristol", 1, 7, ScalePrecision.Integer, anchors));
        }
        var id = await CreateMeasuredCounterAsync(db, "Evacuazioni", "bristol", MetricType.Integer, scaleId);
        var s = await ShowAsync(db);
        try
        {
            var sheet = await OpenSheetAsync<PhoneMeasuredSheet>(s, id);
            s.Shell.Today.StackDepth.Should().Be(1, "il foglio si apre sopra la Home");
            var cell = ((CounterSeriesQuickAddViewModel)sheet.DataContext!).Series[0].Cells.Single();
            cell.SliderValue = 4;
            await PumpAsync(5);

            ScreenshotProbeTests.Capture(s.Window, $"phone-manifesto-4-evacuazioni-{theme}");
            AssertSheetFits(s, sheet, "evacuazioni: foglio del valore");

            // Sul telefono la cella si impila: il nome sopra, la scala a tutta larghezza, gli estremi che non si
            // sovrappongono (un PNG col cursore largo 70 px e "Tipo 1" sopra "Tipo 7" passava i controlli di bordo).
            var slider = Named<Slider>(sheet, "ScaleSlider");
            slider.Bounds.Width.Should().BeGreaterThan(260, "la scala prende la larghezza del foglio");
            var min = Named<TextBlock>(sheet, "ScaleMin");
            var max = Named<TextBlock>(sheet, "ScaleMax");
            var minRight = min.TranslatePoint(new Point(min.Bounds.Width, 0), s.Window)!.Value.X;
            var maxLeft = max.TranslatePoint(new Point(0, 0), s.Window)!.Value.X;
            minRight.Should().BeLessThan(maxLeft, "gli estremi della scala non si sovrappongono");
            var name = sheet.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Classes.Contains("CellName") && t.IsEffectivelyVisible);
            name.TranslatePoint(new Point(0, name.Bounds.Height), s.Window)!.Value.Y
                .Should().BeLessThanOrEqualTo(slider.TranslatePoint(new Point(0, 0), s.Window)!.Value.Y, "il nome sta sopra la scala");

            Click(Named<Button>(sheet, "SaveButton"));
            await WaitUntilAsync(() => !s.Shell.Sheet.IsOpen);

            s.Shell.Sheet.IsOpen.Should().BeFalse();
            var saved = (await CompletionsAsync(db, id)).Should().ContainSingle().Subject;
            saved.Values.Should().ContainSingle().Which.ValueDecimal.Should().Be(4m, "il valore vero della scala");
        }
        finally { Close(s); }
    }

    // ── 5. Lettura ───────────────────────────────────────────────────────────────────────────────────────────────────

    [AvaloniaTheory]
    [InlineData("light")]
    [InlineData("dark")]
    public async Task Row5_Lettura_twelve_pages_in_the_value_sheet_sum_to_twelve_today(string theme)
    {
        using var culture = TestCulture.Pin();
        using var themeScope = new ThemeScope(theme);
        var db = NewDb();
        await ResetTimeAsync(db);
        var id = await CreateMeasuredCounterAsync(db, "Lettura", "pagine", MetricType.Integer);
        var s = await ShowAsync(db);
        try
        {
            var sheet = await OpenSheetAsync<PhoneMeasuredSheet>(s, id);
            s.Shell.Today.StackDepth.Should().Be(1);
            Named<TextBox>(sheet, "ValueBox").Text = "12";
            await PumpAsync(5);
            AssertSheetFits(s, sheet, "lettura: foglio del valore");

            ScreenshotProbeTests.Capture(s.Window, $"phone-manifesto-5-lettura-{theme}");

            Click(Named<Button>(sheet, "SaveButton"));
            await WaitUntilAsync(() => !s.Shell.Sheet.IsOpen);

            s.Shell.Sheet.IsOpen.Should().BeFalse();
            var today = db.Clock.Now.UtcDateTime.Date;
            var sum = (await CompletionsAsync(db, id))
                .Where(c => c.CompletedAt.Date == today)
                .SelectMany(c => c.Values)
                .Sum(v => v.ValueInteger ?? 0);
            sum.Should().Be(12, "la somma di oggi");
        }
        finally { Close(s); }
    }

    // ── 6. Umore ─────────────────────────────────────────────────────────────────────────────────────────────────────

    [AvaloniaTheory]
    [InlineData("light")]
    [InlineData("dark")]
    public async Task Row6_Umore_a_tap_on_a_step_of_the_state_sheet_records_it(string theme)
    {
        using var culture = TestCulture.Pin();
        using var themeScope = new ThemeScope(theme);
        var db = NewDb();
        Guid id;
        using (var scope = db.Provider.CreateScope())
        {
            var sp = scope.ServiceProvider;
            await sp.GetRequiredService<IAppSettingService>().SetAsync("daily_reset_time", "00:00");
            id = await HabitCaseSeeds.SeedAsync(sp, HabitCase.State);   // scala 1–5, qualche giorno di storia
            await sp.GetRequiredService<IHabitNodeService>().UpdateAsync(id, n => n.Name = "Umore");
        }
        var before = (await CompletionsAsync(db, id)).Select(c => c.Id).ToHashSet();
        var s = await ShowAsync(db);
        try
        {
            var sheet = await OpenSheetAsync<PhoneStateSheet>(s, id);
            s.Shell.Today.StackDepth.Should().Be(1);
            var steps = sheet.GetVisualDescendants().OfType<Button>().Where(b => b.Name == "StepButton").ToList();
            steps.Should().HaveCount(5);
            AssertSheetFits(s, sheet, "umore: foglio Stato");

            ScreenshotProbeTests.Capture(s.Window, $"phone-manifesto-6-umore-{theme}");

            Click(steps[3]);
            await WaitUntilAsync(() => !s.Shell.Sheet.IsOpen);

            s.Shell.Sheet.IsOpen.Should().BeFalse("un tocco sullo scaglione salva e chiude");
            var added = (await CompletionsAsync(db, id)).Where(c => !before.Contains(c.Id)).Should().ContainSingle().Subject;
            added.Values.Should().ContainSingle().Which.ValueDecimal.Should().Be(4m);
        }
        finally { Close(s); }
    }

    // ── 7. Allenamento ───────────────────────────────────────────────────────────────────────────────────────────────

    // Un contatore con metriche E un cronometro integrato è una "sessione" (il timer vince sui campi): il foglio "A serie"
    // e il ▶/■ della riga sono perciò due abitudini dello stesso allenamento.
    [AvaloniaTheory]
    [InlineData("light")]
    [InlineData("dark")]
    public async Task Row7_Allenamento_a_set_from_the_series_sheet_and_a_timed_session_from_the_row(string theme)
    {
        using var culture = TestCulture.Pin();
        using var themeScope = new ThemeScope(theme);
        var db = NewDb();
        Guid seriesId;
        using (var scope = db.Provider.CreateScope())
        {
            var sp = scope.ServiceProvider;
            await sp.GetRequiredService<IAppSettingService>().SetAsync("daily_reset_time", "00:00");
            seriesId = await HabitCaseSeeds.SeedAsync(sp, HabitCase.Series);   // serie: ripetizioni e kg
            await sp.GetRequiredService<IHabitNodeService>().UpdateAsync(seriesId, n => n.Name = "Allenamento");
        }
        var sessionId = await CreateSessionCounterAsync(db, "Allenamento a tempo");
        db.Clock.Now = Now;
        var s = await ShowAsync(db);
        try
        {
            // A serie: una serie in più, il foglio resta aperto.
            var sheet = await OpenSheetAsync<PhoneSeriesSheet>(s, seriesId);
            s.Shell.Today.StackDepth.Should().Be(1);
            AssertSheetFits(s, sheet, "allenamento: foglio A serie");
            var before = (await CompletionsAsync(db, seriesId)).Count;
            var logged = Named<ItemsControl>(sheet, "LoggedSets");
            var listed = logged.ItemCount;

            Click(Named<Button>(sheet, "AddButton"));
            await WaitUntilAsync(() => logged.ItemCount == listed + 1);

            s.Shell.Sheet.IsOpen.Should().BeTrue("fra una serie e l'altra il foglio resta aperto");
            (await CompletionsAsync(db, seriesId)).Should().HaveCount(before + 1, "una registrazione per serie");

            ScreenshotProbeTests.Capture(s.Window, $"phone-manifesto-7-allenamento-{theme}");

            Click(Named<Button>(sheet, "DoneButton"));
            await WaitUntilAsync(() => !s.Shell.Sheet.IsOpen);
            s.Shell.Sheet.IsOpen.Should().BeFalse();

            // Sessione: ▶ dalla riga, poi ■ dopo 2m 05s → una registrazione con durata.
            AssertFingerTargets(RowOf(s.Window, sessionId), "allenamento: riga sessione", b => b.Name is "QuickLog" or "SessionToggle" or "TodayIncrement");
            AssertNoTextBeyondTheEdge(s.Window, RowOf(s.Window, sessionId), "allenamento: riga sessione");
            Tap(s.Window, SessionToggleOf(s.Window, sessionId));
            await WaitUntilAsync(() => s.Timer.IsVisible && RowVm(s, sessionId)?.SessionToggleGlyph == QuickLogGlyph.Stop);
            s.Timer.IsVisible.Should().BeTrue("▶ avvia il cronometro");
            AssertNoTextBeyondTheEdge(s.Window, RowOf(s.Window, sessionId), "allenamento: riga sessione accesa");

            db.Clock.Now += TimeSpan.FromSeconds(125);
            Tap(s.Window, SessionToggleOf(s.Window, sessionId));
            await WaitUntilAsync(() => !s.Timer.IsVisible && s.Undo.IsVisible &&
                s.Window.GetVisualDescendants().OfType<PhoneUndoToast>().Single().Bounds.Height > 0);

            var session = (await CompletionsAsync(db, sessionId)).Should().ContainSingle("■ ferma e registra la sessione").Subject;
            session.DurationSeconds.Should().Be(125);
            s.Undo.Message.Should().Be(Format(Strings.Undo_Session, "Allenamento a tempo", "02:05"));
            var toast = s.Window.GetVisualDescendants().OfType<PhoneUndoToast>().Single();
            AssertFingerTargets(toast, "allenamento: barra Annulla");
            AssertNoTextBeyondTheEdge(s.Window, toast, "allenamento: barra Annulla");
            AssertNoTextBeyondTheEdge(s.Window, RowOf(s.Window, sessionId), "allenamento: riga sessione dopo ■");

            ScreenshotProbeTests.Capture(s.Window, $"phone-manifesto-7b-allenamento-sessione-{theme}");
        }
        finally { Close(s); }
    }

    // ── 8. Diario del cibo ───────────────────────────────────────────────────────────────────────────────────────────

    [AvaloniaTheory]
    [InlineData("light")]
    [InlineData("dark")]
    public async Task Row8_Diario_del_cibo_a_quick_note_is_saved_from_its_sheet(string theme)
    {
        using var culture = TestCulture.Pin();
        using var themeScope = new ThemeScope(theme);
        var db = NewDb();
        var id = await SeedJournalAsync(db, JournalPrimaryGesture.QuickNote, "Diario del cibo");
        var before = (await NotesAsync(db, id)).Count;
        var s = await ShowAsync(db);
        try
        {
            var sheet = await OpenSheetAsync<PhoneQuickNoteSheet>(s, id);
            s.Shell.Today.StackDepth.Should().Be(1, "il foglio si apre sopra la Home");
            Named<TextBox>(sheet, "DraftBox").Text = "Pranzo: risotto ai funghi, insalata.";
            await PumpAsync(5);
            AssertSheetFits(s, sheet, "cibo: foglio Nota veloce");

            ScreenshotProbeTests.Capture(s.Window, $"phone-manifesto-8-cibo-{theme}");

            Click(Named<Button>(sheet, "SaveButton"));
            await WaitUntilAsync(() => !s.Shell.Sheet.IsOpen);

            s.Shell.Sheet.IsOpen.Should().BeFalse("Salva chiude il foglio");
            var notes = await NotesAsync(db, id);
            notes.Should().HaveCount(before + 1);
            notes.Should().Contain(n => n.BodyMd.Contains("risotto ai funghi", StringComparison.Ordinal), "nota salvata");
        }
        finally { Close(s); }
    }

    // ── 9. Diario della giornata ─────────────────────────────────────────────────────────────────────────────────────

    [AvaloniaTheory]
    [InlineData("light")]
    [InlineData("dark")]
    public async Task Row9_Diario_della_giornata_text_survives_closing_and_is_saved(string theme)
    {
        using var culture = TestCulture.Pin();
        using var themeScope = new ThemeScope(theme);
        var db = NewDb();
        var id = await SeedJournalAsync(db, JournalPrimaryGesture.Diary, "Diario della giornata");
        var before = (await NotesAsync(db, id)).Count;
        var s = await ShowAsync(db);
        const string text = "Una giornata lenta: passeggiata, lettura e poi la cena.";
        try
        {
            var page = await OpenDiaryAsync(s, id);
            s.Shell.Today.StackDepth.Should().Be(2, "il diario è una pagina a tutto schermo");
            s.Shell.Sheet.IsOpen.Should().BeFalse();
            Named<TextBox>(page, "EditorBox").Text = text;
            await PumpAsync(3);

            // Chiudere con ✕ non perde il testo: una bozza nuova si conserva senza dialog.
            Click(Named<Button>(page, "CloseButton"));
            await WaitUntilAsync(() => s.Shell.Today.StackDepth == 1 && !s.Shell.Today.IsNavigating);
            s.Shell.Today.StackDepth.Should().Be(1);
            string? draft;
            using (var scope = db.Provider.CreateScope())
                draft = await scope.ServiceProvider.GetRequiredService<IAppSettingService>().GetAsync("diary.draft." + id.ToString("N"));
            draft.Should().Contain("passeggiata", "il testo scritto è salvato in bozza alla chiusura");

            // Riaperta, il testo c'è; Salva lo scrive come voce del diario.
            var reopened = await OpenDiaryAsync(s, id);
            Named<TextBox>(reopened, "EditorBox").Text.Should().Be(text);
            ScreenshotProbeTests.Capture(s.Window, $"phone-manifesto-9-diario-{theme}");
            AssertFingerTargets(reopened, "diario: pagina");
            AssertNoTextBeyondTheEdge(s.Window, reopened, "diario: pagina");

            Click(Named<Button>(reopened, "SaveButton"));
            await WaitUntilAsync(() => s.Shell.Today.StackDepth == 1 && !s.Shell.Today.IsNavigating);

            s.Shell.Today.StackDepth.Should().Be(1);
            var notes = await NotesAsync(db, id);
            notes.Should().HaveCount(before + 1);
            notes.Should().Contain(n => n.BodyMd.Contains("passeggiata", StringComparison.Ordinal), "voce salvata");
        }
        finally { Close(s); }
    }

    private static async Task<PhoneDiaryPage> OpenDiaryAsync(Shown s, Guid id)
    {
        await PumpAsync(5);
        await s.Home.Rows.Single(r => r.HabitNodeId == id).QuickActionCommand.ExecuteAsync(null);
        await WaitUntilAsync(() =>
            s.Shell.Today.CurrentPage is PhoneDiaryPage p
            && !s.Shell.Today.IsNavigating
            && p.DataContext is JournalQuickEntryViewModel);
        await PumpAsync();
        return s.Shell.Today.CurrentPage as PhoneDiaryPage
            ?? throw new InvalidOperationException("La pagina del diario non si è aperta.");
    }
}
