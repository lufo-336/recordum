using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Presentation.ViewModels.HabitScreen;
using Recordum.Presentation.ViewModels.HabitScreen.History;
using Recordum.UI.Tests.Fixtures;
using Recordum.UI.Views.HabitScreen;
using Recordum.UI.Views.HabitScreen.History;
using Xunit;

namespace Recordum.UI.Tests.HabitScreen;

/// <summary>La colonna Cronologia (direzione visiva §6.1): periodo, mappa che cambia forma, il giorno con la nota, l'elenco
/// del periodo. DB privato, oggi mercoledì 28/10/2026 alle 10:00, reset a mezzanotte.</summary>
public class CronologiaColumnTests
{
    private static readonly PrivateDbHost Host = new("recordum-ui-cronologia",
        s => s.AddSingleton<Recordum.Presentation.Services.IConfirmationDialog>(new Yes()));

    private sealed class Yes : Recordum.Presentation.Services.IConfirmationDialog
    {
        public Task<bool> ConfirmAsync(string title, string message, string confirmLabel) => Task.FromResult(true);
    }
    private const string Color = "#2F8FB0";
    private static readonly DateTimeOffset Now = new(2026, 10, 28, 10, 0, 0, TimeSpan.Zero);

    private sealed record Opened(IServiceScope Scope, HabitScreenViewModel Vm, HabitScreenView View, Window Window, Guid Id)
    {
        public CronologiaColumnView Column => View.GetVisualDescendants().OfType<CronologiaColumnView>().Single();
        public ICompletionService Completions => Scope.ServiceProvider.GetRequiredService<ICompletionService>();
    }

    private static async Task<Opened> OpenAsync(HabitType type = HabitType.Action, Func<IServiceProvider, Guid, Task>? seed = null,
        DateTimeOffset? createdAt = null)
    {
        Host.Clock.Now = createdAt ?? Now;
        var scope = Host.Provider.CreateScope();
        var sp = scope.ServiceProvider;
        await sp.GetRequiredService<IAppSettingService>().SetAsync("daily_reset_time", "00:00");
        var id = await sp.GetRequiredService<IHabitNodeService>().CreateAsync(new HabitNode
        {
            NodeType = NodeType.Habit, HabitType = type, Name = $"Cronologia {Guid.NewGuid():N}", Color = Color,
        });
        Host.Clock.Now = Now;
        if (seed is not null) await seed(sp, id);
        var vm = sp.GetRequiredService<HabitScreenViewModel>();
        await vm.LoadAsync(id);
        vm.IsCronologiaOpen = true;
        var view = new HabitScreenView { DataContext = vm };
        var w = new Window { Width = 1000, Height = 1400, Content = view };
        w.Show();
        Pump();
        var o = new Opened(scope, vm, view, w, id);
        await UntilAsync(() => Days(o).Count > 0);
        return o;
    }

    private static Task Record(IServiceProvider sp, Guid id, DateTimeOffset at, string? notes = null) =>
        sp.GetRequiredService<ICompletionService>().RecordAsync(new Completion
        {
            HabitNodeId = id, CompletedAt = at.UtcDateTime, CompletedAtMs = at.ToUnixTimeMilliseconds(), Notes = notes,
        }).AsTask();

    private static void Pump() => PrivateDbHost.Pump();

    private static async Task UntilAsync(Func<bool> done)
    {
        for (var i = 0; i < 150 && !done(); i++) { await Task.Delay(20); Pump(); }
        done().Should().BeTrue("la condizione doveva avverarsi entro il tempo");
    }

    private static T Named<T>(Visual root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().Single(c => c.Name == name);

    private static List<Button> Days(Opened o) =>
        [.. o.Column.GetVisualDescendants().OfType<Button>().Where(b => b.Classes.Contains("day") && b.IsEffectivelyVisible)];

    private static Button Day(Opened o, DateOnly d) => Days(o).Single(b => ((HistoryDayCell)b.DataContext!).Date == d);

    private static void Click(Window w, Control c)
    {
        var p = c.TranslatePoint(new Point(c.Bounds.Width / 2, c.Bounds.Height / 2), w)!.Value;
        w.MouseDown(p, MouseButton.Left);
        w.MouseUp(p, MouseButton.Left);
        Pump();
    }

    private static List<HeatGrid> Heat(Opened o) =>
        [.. o.Column.GetVisualDescendants().OfType<HeatGrid>().Where(g => g.IsEffectivelyVisible)];

    [AvaloniaTheory]
    [InlineData("light")]
    [InlineData("dark")]
    public async Task The_year_map_says_the_day_it_is_on_and_shows_the_keyboard(string variant)
    {
        using var culture = TestCulture.Pin();
        var o = await OpenAsync(seed: (sp, id) => Record(sp, id, Now.AddDays(-7)),
            createdAt: new DateTimeOffset(2026, 1, 5, 12, 0, 0, TimeSpan.Zero));
        o.Window.RequestedThemeVariant = variant == "dark" ? Avalonia.Styling.ThemeVariant.Dark : Avalonia.Styling.ThemeVariant.Light;
        var year = Named<RadioButton>(o.Column, "YearPeriod");
        year.IsChecked = true;
        await UntilAsync(() => Heat(o).Any(g => g.Name == "Weeks" && g.Bounds.Width > 0));
        var grid = Named<HeatGrid>(o.Column, "Weeks");

        // UX2A-7: un controllo solo per 365 giorni, muto per il lettore di schermo.
        var peer = Avalonia.Automation.Peers.ControlAutomationPeer.CreatePeerForElement(grid);
        peer.IsControlElement().Should().BeTrue();
        peer.IsKeyboardFocusable().Should().BeTrue();
        peer.GetName().Should().Be("Mappa dei giorni");
        var day = peer.GetProvider<Avalonia.Automation.Provider.IValueProvider>()!;
        day.Value.Should().Be("28 ottobre");
        var said = new List<object?>();
        peer.PropertyChanged += (_, e) => { if (e.Property == Avalonia.Automation.ValuePatternIdentifiers.ValueProperty) said.Add(e.NewValue); };

        grid.Focus(NavigationMethod.Tab);
        Pump();
        o.Window.KeyPressQwerty(PhysicalKey.ArrowLeft, RawInputModifiers.None);
        await UntilAsync(() => o.Vm.SelectedDay == new DateOnly(2026, 10, 21));
        day.Value.Should().Be("21 ottobre · registrato");
        said.Should().Equal("21 ottobre · registrato");
        ScreenshotProbeTests.Capture(o.Window, $"year-map-keyboard-{variant}");
        Avalonia.Controls.Primitives.AdornerLayer.GetAdornerLayer(grid)!.Children
            .Where(a => Avalonia.Controls.Primitives.AdornerLayer.GetAdornedElement(a) == grid).Should().ContainSingle("il fuoco si vede, una volta sola");

        // In una finestra stretta il giorno scelto con le frecce resta in vista.
        o.Window.Width = 620;
        Pump();
        var scroll = Named<ScrollViewer>(o.Column, "HeatmapBlock");
        scroll.Extent.Width.Should().BeGreaterThan(scroll.Viewport.Width + 60);
        for (var i = 0; i < 36; i++) { o.Window.KeyPressQwerty(PhysicalKey.ArrowLeft, RawInputModifiers.None); Pump(); }
        await UntilAsync(() => o.Vm.SelectedDay == new DateOnly(2026, 10, 21).AddDays(-7 * 36));
        var column = grid.Weeks!.ToList().FindIndex(w => w.Any(c => c.IsSelected));
        (column * grid.Pitch).Should().BeInRange(scroll.Offset.X, scroll.Offset.X + scroll.Viewport.Width - grid.Pitch);
        ScreenshotProbeTests.Capture(o.Window, $"year-map-keyboard-narrow-{variant}");

        // Col mouse: il suggerimento dice di che giorno si tratta, non solo «3».
        var hover = new DateOnly(2026, 2, 4);
        var (x, y) = (grid.Weeks!.ToList().FindIndex(w => w.Any(c => c.Date == hover)), 2);
        o.Window.MouseMove(grid.TranslatePoint(new Point((x + 0.5) * grid.Pitch, grid.Top + (y + 0.5) * grid.Pitch), o.Window)!.Value);
        Pump();
        ToolTip.GetTip(grid).Should().Be("4 febbraio");
        o.Window.Close();
    }

    [AvaloniaFact]
    public async Task Heatmap_click_and_arrows_choose_the_day()
    {
        var o = await OpenAsync(seed: (sp, id) => Record(sp, id, Now.AddDays(-3)),
            createdAt: new DateTimeOffset(2026, 1, 5, 12, 0, 0, TimeSpan.Zero));
        Named<RadioButton>(o.Column, "YearPeriod").IsChecked = true;
        await UntilAsync(() => Heat(o).Any(g => g.Name == "Weeks" && g.Bounds.Width > 0));
        var grid = Named<HeatGrid>(o.Column, "Weeks");

        // La cella del 25/10/2026 (domenica): colonna della sua settimana, riga 6.
        var target = new DateOnly(2026, 10, 25);
        var x = grid.Weeks!.ToList().FindIndex(w => w.Any(c => c.Date == target));
        var y = grid.Weeks[x].ToList().FindIndex(c => c.Date == target);
        var p = grid.TranslatePoint(new Point((x + 0.5) * grid.Pitch, grid.Top + (y + 0.5) * grid.Pitch), o.Window)!.Value;
        o.Window.MouseDown(p, MouseButton.Left);
        o.Window.MouseUp(p, MouseButton.Left);
        await UntilAsync(() => o.Vm.SelectedDay == target);
        grid.Weeks[x][y].IsSelected.Should().BeTrue("la cella mostra la selezione");

        o.Window.KeyPressQwerty(PhysicalKey.ArrowLeft, RawInputModifiers.None);
        await UntilAsync(() => o.Vm.SelectedDay == target.AddDays(-7));
        o.Window.KeyPressQwerty(PhysicalKey.ArrowDown, RawInputModifiers.None);
        await UntilAsync(() => o.Vm.SelectedDay == target.AddDays(-6));
        o.Window.Close();
    }

    /// <summary>Il giorno scelto può stare in un altro anno: la prima freccia entra dall'ultimo giorno passato, non dal 31 dicembre che
    /// deve ancora venire (e da cui nessuna freccia portava da qualche parte).</summary>
    [AvaloniaFact]
    public async Task The_first_arrow_enters_a_year_that_has_no_chosen_day()
    {
        var o = await OpenAsync(seed: (sp, id) => Record(sp, id, Now.AddDays(-3)),
            createdAt: new DateTimeOffset(2025, 1, 5, 12, 0, 0, TimeSpan.Zero));
        Named<RadioButton>(o.Column, "YearPeriod").IsChecked = true;
        await UntilAsync(() => Heat(o).Any(g => g.Name == "Weeks" && g.Bounds.Width > 0));
        var grid = Named<HeatGrid>(o.Column, "Weeks");
        async Task Step(string button, int year)
        {
            Click(o.Window, Named<Button>(o.Column, button));
            await UntilAsync(() => o.Vm.Period.From.Year == year && grid.Weeks!.SelectMany(w => w).Any(c => c.InRange && c.Date.Year == year));
            grid.Weeks!.SelectMany(w => w).Should().NotContain(c => c.InRange && c.IsSelected);
            grid.Focus(NavigationMethod.Tab);
            Pump();
        }

        await Step("PreviousButton", 2025);
        o.Window.KeyPressQwerty(PhysicalKey.ArrowLeft, RawInputModifiers.None);
        await UntilAsync(() => o.Vm.SelectedDay == new DateOnly(2025, 12, 31));

        await Step("NextButton", 2026);
        o.Window.KeyPressQwerty(PhysicalKey.ArrowRight, RawInputModifiers.None);
        await UntilAsync(() => o.Vm.SelectedDay == new DateOnly(2026, 10, 28));
        o.Window.Close();
    }

    /// <summary>Pixel della griglia nel colore dell'abitudine (#2F8FB0: il blu stacca dal rosso; le celle vuote sono neutre).</summary>
    private static int HabitPixels(Opened o, Control grid)
    {
        Avalonia.Headless.AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Pump();
        using var frame = o.Window.CaptureRenderedFrame()!;
        using var fb = frame.Lock();
        var r = grid.Bounds.Translate(grid.TranslatePoint(new Point(0, 0), o.Window)!.Value - grid.Bounds.Position);
        var bytes = new byte[fb.RowBytes * fb.Size.Height];
        System.Runtime.InteropServices.Marshal.Copy(fb.Address, bytes, 0, bytes.Length);
        var n = 0;
        // Solo le celle: il testo dei mesi sopra ha bordi colorati (antialias) che si contavano come colore dell'abitudine.
        var top = (grid as HeatGrid)?.Top ?? 0;
        for (var y = (int)(r.Top + top); y < (int)r.Bottom; y++)
            for (var x = (int)r.Left; x < (int)r.Right; x++)
            {
                var i = y * fb.RowBytes + x * 4;   // Bgra o Rgba: conta solo che blu e rosso si stacchino
                if (Math.Abs(bytes[i] - bytes[i + 2]) > 30) n++;
            }
        return n;
    }

    [AvaloniaFact]
    public async Task The_heatmap_redraws_when_the_period_steps()
    {
        // Review dell'onda 2a: Map.Weeks è la stessa collezione svuotata e riempita; HeatGrid ascoltava solo il cambio di
        // proprietà e dopo ‹ disegnava ancora l'anno di prima (e il clic sceglieva un giorno diverso da quello visto).
        var o = await OpenAsync(seed: async (sp, id) =>
        {
            for (var d = 0; d < 20; d++) await Record(sp, id, Now.AddDays(-d).AddHours(-1));
        }, createdAt: new DateTimeOffset(2025, 1, 5, 12, 0, 0, TimeSpan.Zero));
        Named<RadioButton>(o.Column, "YearPeriod").IsChecked = true;
        await UntilAsync(() => Heat(o).Any(g => g.Name == "Weeks" && g.Bounds.Width > 0));
        var grid = Named<HeatGrid>(o.Column, "Weeks");
        await UntilAsync(() => HabitPixels(o, grid) > 0);

        Click(o.Window, Named<Button>(o.Column, "PreviousButton"));
        await UntilAsync(() => o.Vm.Period.From.Year == 2025 && o.Vm.Map.Weeks.Count > 0);
        await UntilAsync(() => HabitPixels(o, grid) == 0);
        o.Window.Close();
    }

    [AvaloniaFact]
    public async Task Changing_habit_saves_the_day_note()
    {
        // Review dell'onda 2a: il blocco del giorno scritto e non salvato si azzerava cliccando un'altra abitudine.
        var o = await OpenAsync();
        var box = Named<TextBox>(o.Column, "DayNoteBox");
        box.Text = "scritta e non salvata";
        Pump();
        var other = await o.Scope.ServiceProvider.GetRequiredService<IHabitNodeService>().CreateAsync(new HabitNode
        {
            NodeType = NodeType.Habit, HabitType = HabitType.Action, Name = $"Altra {Guid.NewGuid():N}", Color = Color,
        });
        await o.Vm.LoadAsync(other);
        Pump();
        var notes = await o.Scope.ServiceProvider.GetRequiredService<INoteService>().ListByHabitAsync(o.Id);
        notes.Should().ContainSingle().Which.BodyMd.Should().Be("scritta e non salvata");
        o.Window.Close();
    }

    [AvaloniaFact]
    public async Task A_day_chosen_on_the_year_map_shows_its_note_rendered_even_from_the_focused_box()
    {
        // GIO-11: con la casella della nota a fuoco, un giorno scelto dalla mappa dell'anno mostrava la sua nota in
        // Markdown grezzo finché la casella non perdeva il fuoco.
        var target = new DateOnly(2026, 10, 25);
        var o = await OpenAsync(seed: (sp, id) => sp.GetRequiredService<INoteService>().CreateAsync(new Note
        {
            HabitNodeId = id, BodyMd = "**forte**", TargetDate = target, UpdatedAtMs = Now.ToUnixTimeMilliseconds(),
        }).AsTask(), createdAt: new DateTimeOffset(2026, 1, 5, 12, 0, 0, TimeSpan.Zero));
        Named<RadioButton>(o.Column, "YearPeriod").IsChecked = true;
        await UntilAsync(() => Heat(o).Any(g => g.Name == "Weeks" && g.Bounds.Width > 0));
        var box = Named<TextBox>(o.Column, "DayNoteBox");
        box.Focus();
        Pump();
        box.IsFocused.Should().BeTrue();

        var grid = Named<HeatGrid>(o.Column, "Weeks");
        var x = grid.Weeks!.ToList().FindIndex(w => w.Any(c => c.Date == target));
        var y = grid.Weeks[x].ToList().FindIndex(c => c.Date == target);
        var p = grid.TranslatePoint(new Point((x + 0.5) * grid.Pitch, grid.Top + (y + 0.5) * grid.Pitch), o.Window)!.Value;
        o.Window.MouseDown(p, MouseButton.Left);
        o.Window.MouseUp(p, MouseButton.Left);
        await UntilAsync(() => o.Vm.SelectedDay == target && o.Vm.DayNote.Text == "**forte**");
        Pump();

        box.IsVisible.Should().BeFalse("la nota del giorno nuovo si legge resa, non in Markdown");
        Named<Border>(o.Column, "DayNoteRenderedHost").IsVisible.Should().BeTrue();
        box.IsFocused.Should().BeFalse("una casella nascosta non deve ricevere quello che si scrive");
        o.Window.Close();
    }

    [AvaloniaFact]
    public async Task A_closed_cronologia_is_collected()
    {
        // Review dell'onda 2a: DayBlockView e PeriodListView restavano iscritte ai Records della schermata, che vive più della
        // colonna: ogni chiusura lasciava in memoria l'albero intero (mappa, elenco).
        var o = await OpenAsync(seed: (sp, id) => Record(sp, id, Now.AddHours(-1)));
        var weak = Detach(o);
        for (var i = 0; i < 5 && weak.IsAlive; i++)
        {
            await Task.Delay(20);
            Pump();
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }
        weak.IsAlive.Should().BeFalse("chiusa la colonna, la sua vista non è più raggiungibile");
        o.Window.Close();
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static WeakReference Detach(Opened o)
    {
        var weak = new WeakReference(o.Column);
        o.Vm.IsCronologiaOpen = false;
        Pump();
        return weak;
    }

    [AvaloniaFact]
    public async Task A_long_period_list_is_virtualized_and_scrolls_to_the_oldest()
    {
        var o = await OpenAsync(seed: async (sp, id) =>
        {
            // Quella di oggi (d = 0) sta nel blocco del giorno scelto, non nell'elenco (B1): ne restano 300.
            for (var d = 0; d <= 300; d++) await Record(sp, id, Now.AddDays(-d).AddHours(-1));
        }, createdAt: new DateTimeOffset(2025, 12, 1, 12, 0, 0, TimeSpan.Zero));
        Named<RadioButton>(o.Column, "AllPeriod").IsChecked = true;
        var rows = o.Vm.PeriodRecords.Records.Rows;
        await UntilAsync(() => rows.Count == 300);
        Pump();
        bool Realized(Recordum.Presentation.ViewModels.HabitScreen.CompletionRowViewModel row) =>
            Named<Border>(o.Column, "ListHost").GetVisualDescendants().OfType<Control>().Any(c => c.DataContext == row && c.Name == "DeleteButton");
        Named<Border>(o.Column, "ListHost").GetVisualDescendants().OfType<Button>().Count(b => b.Name == "DeleteButton")
            .Should().BeLessThan(100, "le righe fuori vista non si costruiscono");
        Realized(rows[^1]).Should().BeFalse();

        var scroll = o.Column.GetVisualDescendants().OfType<ScrollViewer>().First();
        for (var i = 0; i < 20 && !Realized(rows[^1]); i++) { scroll.ScrollToEnd(); await Task.Delay(20); Pump(); }
        Realized(rows[^1]).Should().BeTrue("in fondo alla colonna c'è la registrazione più vecchia");
        o.Window.Close();
    }

    private static Color Resource(Opened o, string key) =>
        ((ISolidColorBrush)Application.Current!.FindResource(o.Window.ActualThemeVariant, key)!).Color;

    [AvaloniaFact]
    public async Task Period_bar_switches_the_map_shape()
    {
        var o = await OpenAsync(seed: (sp, id) => Record(sp, id, new DateTimeOffset(2025, 6, 1, 12, 0, 0, TimeSpan.Zero)),
            createdAt: new DateTimeOffset(2025, 5, 1, 12, 0, 0, TimeSpan.Zero));
        Days(o).Should().HaveCount(42, "il mese è una griglia 7×6");

        Named<RadioButton>(o.Column, "WeekPeriod").IsChecked = true;
        await UntilAsync(() => Days(o).Count == 7);

        Named<RadioButton>(o.Column, "YearPeriod").IsChecked = true;
        // Lo ScrollViewer era nascosto: il suo contenuto entra nell'albero visuale al primo layout dopo.
        await UntilAsync(() => Heat(o).Any(g => g.Name == "Weeks" && g.Bounds.Width > 0));
        Days(o).Should().BeEmpty();
        var weeks = Named<HeatGrid>(o.Column, "Weeks");
        weeks.Weeks!.Count.Should().BeGreaterThanOrEqualTo(52, "l'anno è a colonne di settimana");
        weeks.Bounds.Width.Should().Be(weeks.Weeks.Count * weeks.Pitch, "una colonna disegnata per settimana");
        // B8 (scelta dell'autore, variante A): i mesi sopra le colonne e le celle allargate fino al bordo della colonna.
        weeks.Pitch.Should().BeGreaterThan(HeatGrid.Cell + HeatGrid.Gap, "a questa larghezza le celle si allargano");
        var host = weeks.FindAncestorOfType<ScrollViewer>()!;
        weeks.Bounds.Width.Should().BeGreaterThan(host.Bounds.Width - weeks.Pitch, "la mappa arriva al bordo")
            .And.BeLessThanOrEqualTo(host.Bounds.Width, "e non lo passa: niente scorrimento");
        weeks.Months.Select(m => m.Text).Should().HaveCount(12, "un'etichetta per mese dell'anno");
        weeks.Top.Should().BeGreaterThan(0, "le etichette stanno sopra le celle");

        Named<RadioButton>(o.Column, "AllPeriod").IsChecked = true;
        await UntilAsync(() => Named<ItemsControl>(o.Column, "Years").IsVisible && Heat(o).Any(g => g.Classes.Contains("year")));
        var years = Named<ItemsControl>(o.Column, "Years");
        years.ItemCount.Should().Be(2, "dati dal 2025 al 2026: un blocco per anno");
        ((HistoryYear)years.Items[0]!).Year.Should().Be(2026, "dal più recente");
        o.Window.Close();
    }

    [AvaloniaFact]
    public async Task Month_day_numbers_are_12px_and_centered()
    {
        var o = await OpenAsync();
        var number = Day(o, new DateOnly(2026, 10, 15)).GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "DayNumber");
        number.Text.Should().Be("15");
        number.FontSize.Should().Be(12);
        number.HorizontalAlignment.Should().Be(HorizontalAlignment.Center);
        number.VerticalAlignment.Should().Be(VerticalAlignment.Center);
        o.Window.Close();
    }

    // Visto nell'app: la griglia arrotonda la larghezza di ogni colonna e sette arrotondamenti insieme uscivano dal
    // riquadro, che tagliava gli angoli della domenica.
    [AvaloniaFact]
    public async Task Seven_days_fit_the_map_at_every_width()
    {
        var o = await OpenAsync();
        for (var width = 1000; width < 1014; width++)
        {
            o.Window.Width = width;
            Pump();
            var days = Days(o);
            var map = Named<ItemsControl>(o.Column, "Days");
            double Left(Control c) => c.TranslatePoint(default, map)!.Value.X;
            var row = days.Take(7).ToList();
            var sunday = Left(row[6]) + row[6].Bounds.Width + row[6].Margin.Right;
            sunday.Should().BeApproximately(map.Bounds.Width, 0.51, $"finestra {width}: la domenica finisce dove finisce la mappa");
            row.Select(d => d.Bounds.Width).Should().OnlyContain(w => Math.Abs(w - row[0].Bounds.Width) <= 1.01,
                $"finestra {width}: colonne larghe uguali, al più di un pixel");

            var names = Named<ItemsControl>(o.Column, "WeekdayHeaders").GetVisualDescendants().OfType<TextBlock>().ToList();
            for (var i = 0; i < 7; i++)
                (Left(names[i]) + names[i].Bounds.Width / 2).Should()
                    .BeApproximately(Left(row[i]) + row[i].Bounds.Width / 2, 1.01, $"finestra {width}: il nome sta sopra il suo giorno");
        }
        o.Window.Close();
    }

    [AvaloniaFact]
    public async Task Out_of_month_differs_from_empty()
    {
        var o = await OpenAsync();
        Border Background(DateOnly d) => Day(o, d).GetVisualDescendants().OfType<Border>().Single(b => b.Name == "CellBackground");

        // Ottobre 2026 comincia di giovedì: lunedì 28 settembre è fuori dal mese.
        Background(new DateOnly(2026, 9, 28)).IsVisible.Should().BeFalse("fuori dal mese c'è solo il numero, senza cella");
        Day(o, new DateOnly(2026, 9, 28)).GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "DayNumber")
            .Foreground.Should().BeAssignableTo<ISolidColorBrush>().Which.Color.Should().Be(Resource(o, "Brush.TextFaint"));

        var empty = Background(new DateOnly(2026, 10, 5));
        empty.IsVisible.Should().BeTrue();
        ((ISolidColorBrush)empty.Background!).Color.Should().Be(Resource(o, "Brush.Cell"), "un giorno vuoto del mese ha la sua cella");
        o.Window.Close();
    }

    [AvaloniaFact]
    public async Task Selected_is_not_completed()
    {
        var o = await OpenAsync();
        var day = new DateOnly(2026, 10, 20);
        var before = ((ISolidColorBrush)Day(o, day).GetVisualDescendants().OfType<Border>().Single(b => b.Name == "CellBackground").Background!).Color;

        Click(o.Window, Day(o, day));
        await UntilAsync(() => ((HistoryDayCell)Day(o, day).DataContext!).IsSelected);

        var button = Day(o, day);
        ((ISolidColorBrush)button.BorderBrush!).Color.Should().Be(Resource(o, "Brush.Ink"), "la selezione è un bordo d'inchiostro");
        button.BorderThickness.Should().Be(new Thickness(2));
        ((ISolidColorBrush)button.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "CellBackground").Background!).Color
            .Should().Be(before, "la selezione non riempie la cella: non sembra un completamento");
        o.Window.Close();
    }

    [AvaloniaFact]
    public async Task Clicking_a_day_selects_it_for_recording()
    {
        using var _ = TestCulture.Pin();
        var o = await OpenAsync();
        Click(o.Window, Day(o, new DateOnly(2026, 10, 27)));
        await UntilAsync(() => o.Vm.SelectedDay == new DateOnly(2026, 10, 27));
        Named<TextBlock>(o.View, "SelectedDayText").Text.Should().Be("per martedì 27 ottobre");
        Named<TextBlock>(o.Column, "DayHeading").Text.Should().Be("martedì 27 ottobre");
        o.Window.Close();
    }

    [AvaloniaFact]
    public async Task Day_note_is_serif_with_a_dashed_frame()
    {
        var o = await OpenAsync();
        var box = Named<TextBox>(o.Column, "DayNoteBox");
        box.FontFamily.Should().Be(Application.Current!.FindResource("Font.Serif"));
        box.FontSize.Should().Be(14);
        ((Visual)box.Parent!).GetVisualChildren().OfType<Rectangle>().Single().StrokeDashArray.Should().NotBeNullOrEmpty();
        Named<Button>(o.Column, "DayNoteSaveButton").IsVisible.Should().BeFalse("senza modifiche non c'è niente da salvare");

        box.Text = "una nota";
        Pump();
        Named<Button>(o.Column, "DayNoteSaveButton").IsVisible.Should().BeTrue();
        o.Window.Close();
    }

    [AvaloniaFact]
    public async Task Delete_a_record_from_the_day()
    {
        var o = await OpenAsync(seed: (sp, id) => Record(sp, id, Now.AddHours(-1)));
        var host = Named<Border>(o.Column, "RecordsHost");
        await UntilAsync(() => host.GetVisualDescendants().OfType<Button>().Any(b => b.Name == "DeleteButton"));
        Click(o.Window, host.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "DeleteButton"));
        await UntilAsync(() => o.Completions.ListByHabitAsync(o.Id).AsTask().Result.Count == 0);
        o.Window.Close();
    }

    [AvaloniaFact]
    public async Task Journal_history_is_rendered()
    {
        var o = await OpenAsync(HabitType.Journal, (sp, id) => sp.GetRequiredService<IDiaryService>()
            .SaveEntryAsync(id, new DateOnly(2026, 10, 27), new Recordum.Core.Models.DiaryEntryDraft("## Al lago\n**fredda**", [], [])).AsTask());
        var list = Named<Border>(o.Column, "ListHost");
        await UntilAsync(() => list.GetVisualDescendants().OfType<Recordum.UI.Controls.DiaryEditor>().Any());
        list.GetVisualDescendants().OfType<Recordum.UI.Controls.DiaryEditor>().Should().OnlyContain(e => e.IsReadOnly);
        o.Column.GetVisualDescendants().OfType<TextBlock>()
            .Should().NotContain(t => t.Text != null && (t.Text.Contains("##") || t.Text.Contains("**")), "la voce è resa, non il Markdown grezzo");
        o.Window.Close();
    }

    [AvaloniaFact]
    public async Task With_notes_filter()
    {
        var o = await OpenAsync(seed: async (sp, id) =>
        {
            await Record(sp, id, Now.AddDays(-2), "corsa al parco");
            await Record(sp, id, Now.AddDays(-3));
        });
        var rows = o.Vm.PeriodRecords.Records.Rows;
        await UntilAsync(() => rows.Count == 2);
        Named<RadioButton>(o.Column, "FilterWithNotes").IsChecked = true;
        Pump();
        rows.Should().ContainSingle().Which.Preview.Should().Be("corsa al parco");
        Named<RadioButton>(o.Column, "FilterAll").IsChecked = true;
        Pump();
        rows.Should().HaveCount(2);
        o.Window.Close();
    }

    [AvaloniaFact]
    public async Task With_notes_and_none_says_so()
    {
        // Review dell'onda 2a: "Con note" senza note lasciava l'elenco bianco (IsEmpty non era notificato).
        var o = await OpenAsync(seed: (sp, id) => Record(sp, id, Now.AddDays(-2)));
        await UntilAsync(() => o.Vm.PeriodRecords.Records.Rows.Count == 1);
        Named<RadioButton>(o.Column, "FilterWithNotes").IsChecked = true;
        Pump();
        Named<TextBlock>(o.Column, "ListNoNotes").IsEffectivelyVisible.Should().BeTrue();
        Named<TextBlock>(o.Column, "ListEmpty").IsEffectivelyVisible.Should().BeFalse("le registrazioni ci sono, senza note");
        Named<RadioButton>(o.Column, "FilterAll").IsChecked = true;
        Pump();
        Named<TextBlock>(o.Column, "ListNoNotes").IsEffectivelyVisible.Should().BeFalse();
        o.Window.Close();
    }

    [AvaloniaFact]
    public async Task Next_is_disabled_on_the_current_period()
    {
        var o = await OpenAsync();
        Named<Button>(o.Column, "NextButton").IsEffectivelyEnabled.Should().BeFalse("il periodo che contiene oggi è l'ultimo");
        Click(o.Window, Named<Button>(o.Column, "PreviousButton"));
        await UntilAsync(() => Named<Button>(o.Column, "NextButton").IsEffectivelyEnabled);
        o.Window.Close();
    }
}
