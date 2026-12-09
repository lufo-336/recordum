using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Input.TextInput;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Styling;
using Avalonia.VisualTree;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Presentation.ViewModels;
using Recordum.Presentation.ViewModels.HabitScreen;
using Recordum.Presentation.ViewModels.Timer;
using Recordum.Presentation.ViewModels.Workspace;
using Recordum.UI.Bootstrap;
using Recordum.UI.Phone;
using Recordum.UI.Tests.Fixtures;
using Recordum.UI.Views.HabitScreen;
using Recordum.UI.Views.HabitScreen.Head;
using Xunit;

namespace Recordum.UI.Tests.Phone;

/// <summary>Onda 5, Task 3: il tocco sulla riga apre il foglio del valore o dello Stato restando sulla Home; i fogli
/// scrivono sul giorno che mostrano; i comandi del telefono prendono tutta la larghezza (fogli.html schermo 2,
/// cornice.html schermo 2).</summary>
public class PhoneMeasuredAndStateSheetTests
{
    public enum SheetCase { Measured, State }

    private sealed record Shown(Window Window, PhoneShell Shell, HomeViewModel Home, PrivateDbHost Db);

    private static PrivateDbHost NewDb() => new("phonesheet", s => s.AddRecordumPhoneShell());

    // La cornice senza scopes, come chiede il piano: il foglio dalla Home deve bastare con ISubjectScreenFactory.
    private static async Task<Shown> ShowAsync(PrivateDbHost db, double height = 780)
    {
        var home = db.Provider.GetRequiredService<HomeViewModel>();
        var timer = db.Provider.GetRequiredService<TimerStatusBarViewModel>();
        var shell = new PhoneShell(home, timer, db.Provider.GetRequiredService<ISubjectScreenFactory>());
        var window = new Window { Width = 360, Height = height, Content = shell };
        window.Show();
        await home.LoadCommand.ExecuteAsync(null);
        PrivateDbHost.Pump();
        return new Shown(window, shell, home, db);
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

    private static T Named<T>(Visual root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().Single(x => x.Name == name);

    private static async Task<Guid> SeedAsync(PrivateDbHost db, SheetCase c)
    {
        using var scope = db.Provider.CreateScope();
        var sp = scope.ServiceProvider;
        await sp.GetRequiredService<IAppSettingService>().SetAsync("daily_reset_time", "00:00");
        if (c == SheetCase.State) return await HabitCaseSeeds.SeedAsync(sp, HabitCase.State);

        // "Lettura": contatore con un valore decimale, non ripetibile (fogli.html schermo 2).
        var id = await sp.GetRequiredService<IHabitNodeService>().CreateAsync(new HabitNode
        {
            NodeType = NodeType.Habit, HabitType = HabitType.Counter, Name = "Lettura", Color = "#2F6FB0",
        });
        await sp.GetRequiredService<IMetricDefinitionService>().CreateAsync(new MetricDefinition
        {
            HabitNodeId = id, Name = "minuti", Type = MetricType.Decimal, SortOrder = 0,
        });
        await sp.GetRequiredService<IHabitConfigService>().UpsertAsync(id, x => x.Repeatable = false);
        return id;
    }

    private static async Task<IReadOnlyList<Completion>> CompletionsAsync(PrivateDbHost db, Guid id)
    {
        using var scope = db.Provider.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<ICompletionService>().ListByHabitAsync(id);
    }

    private static async Task OpenFromHomeAsync(Shown s, Guid id)
    {
        await s.Home.Rows.Single(r => r.HabitNodeId == id).QuickActionCommand.ExecuteAsync(null);
        await WaitUntilAsync(() => s.Shell.Sheet.IsOpen && SheetContent(s) is PhoneMeasuredSheet or PhoneStateSheet);
        await PumpAsync();
    }

    private static Control? SheetContent(Shown s) =>
        s.Shell.Sheet.GetVisualDescendants().OfType<Control>().FirstOrDefault(c => c is PhoneMeasuredSheet or PhoneStateSheet);

    private static Type SheetType(SheetCase c) => c == SheetCase.Measured ? typeof(PhoneMeasuredSheet) : typeof(PhoneStateSheet);

    [AvaloniaTheory]
    [InlineData(SheetCase.Measured)]
    [InlineData(SheetCase.State)]
    public async Task A_tap_on_the_row_opens_the_sheet_and_stays_on_the_home(SheetCase c)
    {
        using var _ = TestCulture.Pin();
        var db = NewDb();
        var id = await SeedAsync(db, c);
        var s = await ShowAsync(db);
        try
        {
            await OpenFromHomeAsync(s, id);

            s.Shell.Sheet.IsOpen.Should().BeTrue();
            SheetContent(s).Should().NotBeNull().And.BeOfType(SheetType(c));
            s.Shell.Today.StackDepth.Should().Be(1, "il foglio si apre sopra la Home, senza spingere la pagina");
            ReferenceEquals(s.Shell.Tabs.SelectedPage, s.Shell.Today).Should().BeTrue();
        }
        finally { s.Window.Close(); s.Shell.Dispose(); }
    }

    [AvaloniaTheory]
    [InlineData(SheetCase.Measured)]
    [InlineData(SheetCase.State)]
    public async Task The_record_button_of_the_habit_page_opens_the_same_sheet(SheetCase c)
    {
        using var _ = TestCulture.Pin();
        var db = NewDb();
        var id = await SeedAsync(db, c);
        var s = await ShowAsync(db);
        try
        {
            var row = s.Home.Rows.Single(r => r.HabitNodeId == id);
            var page = await s.Shell.PushHabitAsync(id, row.Name, null);
            page.Should().NotBeNull();
            await PumpAsync();
            var view = page!.Content.Should().BeOfType<PhoneHabitView>().Subject;

            view.FindControl<Button>("RecordButton")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await WaitUntilAsync(() => SheetContent(s) is not null);

            SheetContent(s).Should().NotBeNull().And.BeOfType(SheetType(c));
            SheetContent(s)!.DataContext.Should().BeSameAs(page.Subject.Screen.QuickAdd, "da PhoneHabitPage si riusa lo schermo già carico");
        }
        finally { s.Window.Close(); s.Shell.Dispose(); }
    }

    [AvaloniaFact]
    public async Task The_value_sheet_focuses_a_numeric_box_records_value_and_note_and_closes()
    {
        using var _ = TestCulture.Pin(); // it-IT: la virgola è il separatore dei decimali
        var db = NewDb();
        var id = await SeedAsync(db, SheetCase.Measured);
        var s = await ShowAsync(db);
        try
        {
            await OpenFromHomeAsync(s, id);
            var sheet = SheetContent(s).Should().BeOfType<PhoneMeasuredSheet>().Subject;
            var value = Named<TextBox>(sheet, "ValueBox");
            value.IsFocused.Should().BeTrue("il valore si scrive subito, senza un tocco in più");
            TextInputOptions.GetContentType(value).Should().Be(TextInputContentType.Number);
            Named<Control>(sheet, "DayChip").IsEffectivelyVisible.Should().BeTrue("il foglio dice su che giorno scrive");

            value.Text = "35,5";
            Named<TextBox>(sheet, "NoteBox").Text = "capitolo 3";
            await PumpAsync(5);
            Named<Button>(sheet, "SaveButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await WaitUntilAsync(() => !s.Shell.Sheet.IsOpen);

            s.Shell.Sheet.IsOpen.Should().BeFalse();
            var saved = (await CompletionsAsync(db, id)).Should().ContainSingle().Subject;
            saved.Values.Should().ContainSingle().Which.ValueDecimal.Should().Be(35.5m);
            saved.Notes.Should().Be("capitolo 3");
            saved.IsRetroactive.Should().BeFalse();
            s.Shell.Today.StackDepth.Should().Be(1);
        }
        finally { s.Window.Close(); s.Shell.Dispose(); }
    }

    [AvaloniaFact]
    public async Task Another_day_chosen_inside_the_sheet_shows_the_day_and_records_retroactively()
    {
        using var _ = TestCulture.Pin();
        var db = NewDb();
        var id = await SeedAsync(db, SheetCase.Measured);
        var s = await ShowAsync(db);
        try
        {
            await OpenFromHomeAsync(s, id);
            var sheet = SheetContent(s)!;
            var chipBefore = Named<Control>(sheet, "DayChip");
            chipBefore.Classes.Should().NotContain("other", "oggi non è un avviso");

            Named<Button>(sheet, "OtherDayButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await PumpAsync(5);
            var calendar = Named<Calendar>(sheet, "DayCalendar");
            calendar.IsEffectivelyVisible.Should().BeTrue("il selettore si apre dentro il foglio");
            s.Shell.Today.StackDepth.Should().Be(1);
            var yesterday = db.Clock.Now.UtcDateTime.Date.AddDays(-1);
            calendar.SelectedDate = yesterday;
            await PumpAsync();

            var chip = Named<Control>(SheetContent(s)!, "DayChip");
            chip.Classes.Should().Contain("other", "un giorno passato è la pillola d'avviso");
            Named<TextBox>(SheetContent(s)!, "ValueBox").Text = "12";
            await PumpAsync(5);
            Named<Button>(SheetContent(s)!, "SaveButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await WaitUntilAsync(() => !s.Shell.Sheet.IsOpen);

            var saved = (await CompletionsAsync(db, id)).Should().ContainSingle().Subject;
            saved.IsRetroactive.Should().BeTrue();
            saved.CompletedAt.Date.Should().Be(yesterday);
        }
        finally { s.Window.Close(); s.Shell.Dispose(); }
    }

    [AvaloniaFact]
    public async Task A_tap_on_a_state_step_records_it_with_the_note_and_closes()
    {
        using var _ = TestCulture.Pin();
        var db = NewDb();
        var id = await SeedAsync(db, SheetCase.State);
        var before = (await CompletionsAsync(db, id)).Select(c => c.Id).ToHashSet();
        var s = await ShowAsync(db);
        try
        {
            await OpenFromHomeAsync(s, id);
            var sheet = SheetContent(s).Should().BeOfType<PhoneStateSheet>().Subject;
            var steps = sheet.GetVisualDescendants().OfType<Button>().Where(b => b.Name == "StepButton").ToList();
            steps.Should().HaveCount(5);
            steps.Should().OnlyContain(b => b.Bounds.Height >= 44, "scaglioni da dito");
            Named<TextBox>(sheet, "NoteBox").Text = "sereno";
            await PumpAsync(5);

            steps[3].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await WaitUntilAsync(() => !s.Shell.Sheet.IsOpen);

            s.Shell.Sheet.IsOpen.Should().BeFalse("un tocco sullo scaglione salva e chiude");
            var added = (await CompletionsAsync(db, id)).Where(x => !before.Contains(x.Id)).Should().ContainSingle().Subject;
            added.Notes.Should().Be("sereno");
            added.Values.Should().ContainSingle().Which.ValueDecimal.Should().Be(4m);

            // Riaperto, il foglio accende lo scaglione registrato in quel giorno (e solo quello).
            await OpenFromHomeAsync(s, id);
            var lit = SheetContent(s)!.GetVisualDescendants().OfType<Button>().Where(b => b.Name == "StepButton").ToList();
            lit.Select(b => b.Classes.Contains("on")).Should().Equal(false, false, false, true, false);
        }
        finally { s.Window.Close(); s.Shell.Dispose(); }
    }

    // Review del Task 3: un testo che non è un numero non registra il valore scritto prima.
    [AvaloniaFact]
    public async Task A_rejected_value_is_not_recorded_as_the_previous_one()
    {
        using var _ = TestCulture.Pin();
        var db = NewDb();
        var id = await SeedAsync(db, SheetCase.Measured);
        var s = await ShowAsync(db);
        try
        {
            await OpenFromHomeAsync(s, id);
            var value = Named<TextBox>(SheetContent(s)!, "ValueBox");
            value.Text = "35";
            await PumpAsync(5);
            value.Text = "35a";
            await PumpAsync(5);

            Named<Button>(SheetContent(s)!, "SaveButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await PumpAsync();

            (await CompletionsAsync(db, id)).Should().BeEmpty();
            s.Shell.Sheet.IsOpen.Should().BeTrue("niente è stato registrato: il foglio resta col suo messaggio");
            Named<TextBlock>(SheetContent(s)!, "Error").IsEffectivelyVisible.Should().BeTrue();
        }
        finally { s.Window.Close(); s.Shell.Dispose(); }
    }

    // Misurato nella review del Task 3: in it-IT "35.5" diventava 355 (punto = migliaia). La tastiera numerica di Android
    // può dare il punto: nella casella grande punto e virgola sono entrambi il decimale.
    [AvaloniaTheory]
    [InlineData("35.5")]
    [InlineData("35,5")]
    public async Task The_value_box_takes_point_or_comma_as_decimal(string typed)
    {
        using var _ = TestCulture.Pin();
        var db = NewDb();
        var id = await SeedAsync(db, SheetCase.Measured);
        var s = await ShowAsync(db);
        try
        {
            await OpenFromHomeAsync(s, id);
            Named<TextBox>(SheetContent(s)!, "ValueBox").Text = typed;
            await PumpAsync(5);
            Named<Button>(SheetContent(s)!, "SaveButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await WaitUntilAsync(() => !s.Shell.Sheet.IsOpen);

            (await CompletionsAsync(db, id)).Should().ContainSingle()
                .Which.Values.Should().ContainSingle().Which.ValueDecimal.Should().Be(35.5m);
        }
        finally { s.Window.Close(); s.Shell.Dispose(); }
    }

    // Review del Task 3: una durata sta nelle celle sotto; il suo cronometro deve rispondere e la riga stare nel foglio.
    [AvaloniaFact]
    public async Task A_duration_cell_has_its_chrono_and_fits_the_sheet()
    {
        using var _ = TestCulture.Pin();
        var db = NewDb();
        Guid id;
        using (var scope = db.Provider.CreateScope())
        {
            var sp = scope.ServiceProvider;
            await sp.GetRequiredService<IAppSettingService>().SetAsync("daily_reset_time", "00:00");
            id = await sp.GetRequiredService<IHabitNodeService>().CreateAsync(new HabitNode
            {
                NodeType = NodeType.Habit, HabitType = HabitType.Counter, Name = "Corsa", Color = "#2F6FB0",
            });
            var metrics = sp.GetRequiredService<IMetricDefinitionService>();
            // Un solo campo, una durata: è "misurato" (HabitCase), ma non va nella casella grande.
            await metrics.CreateAsync(new MetricDefinition { HabitNodeId = id, Name = "tempo impiegato", Type = MetricType.Seconds, SortOrder = 0 });
            await sp.GetRequiredService<IHabitConfigService>().UpsertAsync(id, x => x.Repeatable = false);
        }
        var s = await ShowAsync(db);
        try
        {
            await OpenFromHomeAsync(s, id);
            var sheet = SheetContent(s).Should().BeOfType<PhoneMeasuredSheet>().Subject;
            var cell = sheet.GetVisualDescendants().OfType<Recordum.UI.Views.HabitScreen.QuickAdd.MetricCellView>().Should().ContainSingle().Subject;
            cell.Host.Should().BeSameAs(sheet.DataContext, "il cronometro della cella è quello del quick-add");
            foreach (var v in cell.GetVisualDescendants().OfType<Control>().Where(c => c.IsEffectivelyVisible && c.Bounds.Width > 0))
            {
                var right = v.TranslatePoint(new Point(v.Bounds.Width, 0), s.Window)!.Value.X;
                right.Should().BeLessThanOrEqualTo(360.5, $"{v.GetType().Name} ({v.Name}) sta nello schermo");
            }
        }
        finally { s.Window.Close(); s.Shell.Dispose(); }
    }

    // Review del Task 3: un caso senza foglio suo (qui uno Stato senza scaglioni; la serie ha il suo dal Task 4) dalla
    // Home apre la pagina come prima, non il comando generico in un foglio che non chiude e non dice il giorno.
    [AvaloniaFact]
    public async Task A_case_without_its_own_sheet_opens_the_page_from_the_home()
    {
        using var _ = TestCulture.Pin();
        var db = NewDb();
        Guid id;
        using (var scope = db.Provider.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<IAppSettingService>().SetAsync("daily_reset_time", "00:00");
            id = await scope.ServiceProvider.GetRequiredService<IHabitNodeService>().CreateAsync(new HabitNode
            {
                NodeType = NodeType.Habit, HabitType = HabitType.State, Name = "Energia", Color = "#2F6FB0",
            });
            await scope.ServiceProvider.GetRequiredService<IMetricDefinitionService>().CreateAsync(new MetricDefinition
            {
                HabitNodeId = id, Name = "energia", Type = MetricType.Integer, SortOrder = 0,
            });
        }
        var s = await ShowAsync(db);
        try
        {
            await s.Home.Rows.Single(r => r.HabitNodeId == id).QuickActionCommand.ExecuteAsync(null);
            await WaitUntilAsync(() => s.Shell.Today.StackDepth == 2 && !s.Shell.Today.IsNavigating);
            await PumpAsync();

            s.Shell.Today.StackDepth.Should().Be(2);
            s.Shell.Sheet.IsOpen.Should().BeFalse();
        }
        finally { s.Window.Close(); s.Shell.Dispose(); }
    }

    // Review del Task 3: su uno schermo basso (o con la tastiera aperta) il foglio scorre e non esce dall'alto.
    [AvaloniaFact]
    public async Task On_a_short_screen_the_sheet_scrolls_instead_of_leaving_the_top()
    {
        using var _ = TestCulture.Pin();
        var db = NewDb();
        var id = await SeedAsync(db, SheetCase.State);
        var s = await ShowAsync(db, height: 360);
        try
        {
            await OpenFromHomeAsync(s, id);
            var sheet = SheetContent(s)!;
            var title = Named<TextBlock>(sheet, "TitleText");
            title.TranslatePoint(new Point(0, 0), s.Window)!.Value.Y.Should().BeGreaterThanOrEqualTo(-0.5);
            var scroll = Named<ScrollViewer>(sheet, "SheetScroll");
            scroll.Extent.Height.Should().BeGreaterThan(scroll.Viewport.Height, "il resto si raggiunge scorrendo");
        }
        finally { s.Window.Close(); s.Shell.Dispose(); }
    }

    // Review del Task 3: in tema scuro Brush.OnAccent è quasi nero; sul colore pieno dell'abitudine il testo deve
    // contrastare (≥ 4,5:1) in chiaro e in scuro, con un colore scuro e uno chiaro.
    [AvaloniaTheory]
    [InlineData("light", "#2F6FB0")]
    [InlineData("dark", "#2F6FB0")]
    [InlineData("light", "#F2D24B")]
    [InlineData("dark", "#F2D24B")]
    public async Task The_record_button_text_contrasts_with_the_habit_color(string theme, string color)
    {
        using var _ = TestCulture.Pin();
        var app = Application.Current!;
        var before = app.RequestedThemeVariant;
        app.RequestedThemeVariant = theme == "dark" ? ThemeVariant.Dark : ThemeVariant.Light;
        var db = NewDb();
        var id = await SeedAsync(db, SheetCase.Measured);
        using (var scope = db.Provider.CreateScope())
            await scope.ServiceProvider.GetRequiredService<IHabitNodeService>().UpdateAsync(id, n => n.Color = color);
        var s = await ShowAsync(db);
        try
        {
            await OpenFromHomeAsync(s, id);
            var save = Named<Button>(SheetContent(s)!, "SaveButton");
            var fg = ((Avalonia.Media.ISolidColorBrush)save.Foreground!).Color;
            var bg = ((Avalonia.Media.ISolidColorBrush)save.Background!).Color;
            Contrast(fg, bg).Should().BeGreaterThanOrEqualTo(4.5, $"testo {fg} su {bg}");
        }
        finally { s.Window.Close(); s.Shell.Dispose(); app.RequestedThemeVariant = before; }
    }

    private static double Contrast(Avalonia.Media.Color a, Avalonia.Media.Color b)
    {
        static double L(Avalonia.Media.Color c)
        {
            static double Ch(byte v) { var x = v / 255.0; return x <= 0.03928 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4); }
            return 0.2126 * Ch(c.R) + 0.7152 * Ch(c.G) + 0.0722 * Ch(c.B);
        }
        var (la, lb) = (L(a), L(b));
        return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
    }

    // Difetto di coda dell'onda 4: sul telefono "Inizia", "+ a mano" e "+1" restavano stretti a destra.
    [AvaloniaTheory]
    [InlineData(HabitCase.Session, "StartButton")]
    [InlineData(HabitCase.Session, "ManualButton")]
    [InlineData(HabitCase.CounterTap, "RecordButton")]
    public async Task On_the_phone_the_commands_take_the_whole_width(HabitCase c, string button)
    {
        using var _ = TestCulture.Pin();
        var db = NewDb();
        using (var scope = db.Provider.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<IAppSettingService>().SetAsync("daily_reset_time", "00:00");
            await HabitCaseSeeds.SeedAsync(scope.ServiceProvider, c);
        }
        var s = await ShowAsync(db);
        try
        {
            var row = s.Home.Rows.Single(r => !r.IsGroup);
            var page = await s.Shell.PushHabitAsync(row.HabitNodeId, row.Name, null);
            await PumpAsync();
            var view = page!.Content.Should().BeOfType<PhoneHabitView>().Subject;
            // Il pulsante in basso della pagina (il +1 del contatore a tocco si chiama anch'esso RecordButton).
            view.FindControl<Button>("RecordButton")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await WaitUntilAsync(() => s.Shell.Sheet.IsOpen);
            await PumpAsync();

            var scopeCtl = s.Shell.Sheet.GetVisualDescendants().OfType<HabitCommandScope>().Single();
            var target = scopeCtl.GetVisualDescendants().OfType<Control>().First(x => x.Name == button && x.IsEffectivelyVisible);
            // "+1" divide la riga col "−" (e col conteggio): prende tutto lo spazio che resta fino al bordo destro.
            var inner = scopeCtl.Bounds.Width - scopeCtl.Padding.Left - scopeCtl.Padding.Right;
            var right = target.TranslatePoint(new Point(target.Bounds.Width, 0), scopeCtl)!.Value.X;
            right.Should().BeApproximately(scopeCtl.Bounds.Width - scopeCtl.Padding.Right, 2, $"{button} arriva al bordo destro");
            target.Bounds.Width.Should().BeGreaterThanOrEqualTo(button == "RecordButton" ? inner * 0.6 : inner - 2,
                $"{button} prende la larghezza del foglio");
        }
        finally { s.Window.Close(); s.Shell.Dispose(); }
    }

    // Il computer (CommandAlignment Right, niente Touch) resta com'era: comandi stretti e a destra.
    [AvaloniaTheory]
    [InlineData(HabitCase.Session, "StartButton")]
    [InlineData(HabitCase.CounterTap, "RecordButton")]
    public async Task On_the_computer_the_commands_stay_narrow_on_the_right(HabitCase c, string button)
    {
        using var _ = TestCulture.Pin();
        var db = new PrivateDbHost("desksheet");
        Guid id;
        using (var scope = db.Provider.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<IAppSettingService>().SetAsync("daily_reset_time", "00:00");
            id = await HabitCaseSeeds.SeedAsync(scope.ServiceProvider, c);
        }
        var subject = db.Provider.GetRequiredService<ISubjectScreenFactory>().Create();
        await subject.Screen.LoadAsync(id);
        var cmd = HeadCommandTemplate.Build(subject.Screen)!;
        var scopeCtl = new HabitCommandScope { DataContext = subject.Screen, Content = cmd, Width = 360 };
        var window = new Window { Width = 400, Height = 300, Content = scopeCtl };
        window.Show();
        try
        {
            await PumpAsync();
            var target = scopeCtl.GetVisualDescendants().OfType<Control>().First(x => x.Name == button && x.IsEffectivelyVisible);
            target.Bounds.Width.Should().BeLessThan(200);
            var right = target.TranslatePoint(new Point(target.Bounds.Width, 0), scopeCtl)!.Value.X;
            right.Should().BeApproximately(scopeCtl.Bounds.Width, 2, "a destra, come prima");
        }
        finally { window.Close(); subject.Scope.Dispose(); }
    }

    [AvaloniaTheory]
    [InlineData(SheetCase.Measured, "light")]
    [InlineData(SheetCase.Measured, "dark")]
    [InlineData(SheetCase.State, "light")]
    [InlineData(SheetCase.State, "dark")]
    public async Task Phone_sheet_png(SheetCase c, string theme)
    {
        using var _ = TestCulture.Pin();
        var app = Application.Current!;
        var before = app.RequestedThemeVariant;
        app.RequestedThemeVariant = theme == "dark" ? ThemeVariant.Dark : ThemeVariant.Light;
        var db = NewDb();
        var id = await SeedAsync(db, c);
        var s = await ShowAsync(db);
        try
        {
            await OpenFromHomeAsync(s, id);
            var sheet = SheetContent(s)!;
            sheet.Bounds.Width.Should().BeGreaterThanOrEqualTo(300);
            var origin = sheet.TranslatePoint(new Point(0, 0), s.Window)!.Value;
            (origin.Y + sheet.Bounds.Height).Should().BeLessThanOrEqualTo(780.5, "il foglio sta tutto nello schermo");
            var save = c == SheetCase.Measured
                ? (Control)Named<Button>(sheet, "SaveButton")
                : sheet.GetVisualDescendants().OfType<Button>().Last(b => b.Name == "StepButton");
            save.IsEffectivelyVisible.Should().BeTrue();
            if (c == SheetCase.Measured)
            {
                // Pieno del colore dell'abitudine col testo che contrasta (la classe "record" imponeva il testo colorato).
                var b = (Button)save;
                Contrast(((Avalonia.Media.ISolidColorBrush)b.Foreground!).Color, ((Avalonia.Media.ISolidColorBrush)b.Background!).Color)
                    .Should().BeGreaterThanOrEqualTo(4.5);
            }

            ScreenshotProbeTests.Capture(s.Window, $"phone-sheet-{c.ToString().ToLowerInvariant()}-{theme}");
        }
        finally
        {
            s.Window.Close();
            s.Shell.Dispose();
            app.RequestedThemeVariant = before;
        }
    }
}
