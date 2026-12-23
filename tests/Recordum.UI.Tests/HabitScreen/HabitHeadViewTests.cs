using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.VisualTree;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Presentation.ViewModels.HabitScreen;
using Recordum.Presentation.ViewModels.HabitScreen.QuickAdd;
using Recordum.UI.Converters;
using Recordum.UI.Tests.Fixtures;
using Recordum.UI.Views.HabitScreen;
using Recordum.UI.Views.HabitScreen.Head;
using Recordum.UI.Views.HabitScreen.QuickAdd;
using Recordum.UI.Views.HabitScreen.Today;
using Xunit;

namespace Recordum.UI.Tests.HabitScreen;

/// <summary>La testa della schermata dell'abitudine (spec direzione visiva §6.1): nome, un comando, i numeri, i pulsanti
/// delle colonne. DB privato, orologio al 28/10/2026 alle 10:00.</summary>
public class HabitHeadViewTests
{
    private static readonly PrivateDbHost Host = new("recordum-ui-head");
    private const string Color = "#2F8FB0";

    private sealed record Opened(IServiceScope Scope, HabitScreenViewModel Vm, HabitScreenView View, Window Window, Guid Id);

    private static async Task<Guid> CreateAsync(IServiceScope scope, HabitCase @case, string? name = null)
    {
        var sp = scope.ServiceProvider;
        var type = @case switch
        {
            HabitCase.Action => HabitType.Action,
            HabitCase.State => HabitType.State,
            HabitCase.Abstinence => HabitType.Resistance,
            HabitCase.Journal => HabitType.Journal,
            _ => HabitType.Counter,
        };
        var id = await sp.GetRequiredService<IHabitNodeService>().CreateAsync(new HabitNode
        {
            NodeType = NodeType.Habit, HabitType = type, Name = name ?? $"Testa {@case}", Color = Color,
        });
        var metrics = sp.GetRequiredService<IMetricDefinitionService>();
        async Task Metric(string name, MetricType t, int sort, Guid? scale = null) => await metrics.CreateAsync(new MetricDefinition
        {
            HabitNodeId = id, Name = name, Type = t, SortOrder = sort, ScaleTemplateId = scale,
        });
        switch (@case)
        {
            case HabitCase.Measured: await Metric("pagine", MetricType.Integer, 0); break;
            case HabitCase.Series: await Metric("ripetizioni", MetricType.Integer, 0); await Metric("kg", MetricType.Decimal, 1); break;
            case HabitCase.Session:
                await Metric("tempo", MetricType.Seconds, 0);
                await sp.GetRequiredService<IHabitConfigService>().UpsertAsync(id, c => { c.HasIntegratedTimer = true; c.TimerMode = TimerMode.Stopwatch; });
                break;
            case HabitCase.State:
                var scale = (await sp.GetRequiredService<IReferenceDataQueryService>().ListScalesAsync()).First();
                await Metric("umore", MetricType.Integer, 0, scale.Id);
                break;
        }
        return id;
    }

    private static async Task<Opened> OpenAsync(HabitCase @case, double width = 900, Func<IServiceProvider, Guid, Task>? seed = null, string? name = null)
    {
        Host.Clock.Now = new DateTimeOffset(2026, 10, 28, 10, 0, 0, TimeSpan.Zero);
        var scope = Host.Provider.CreateScope();
        await scope.ServiceProvider.GetRequiredService<IAppSettingService>().SetAsync("daily_reset_time", "00:00");
        var id = await CreateAsync(scope, @case, name);
        if (seed is not null) await seed(scope.ServiceProvider, id);
        var vm = scope.ServiceProvider.GetRequiredService<HabitScreenViewModel>();
        await vm.LoadAsync(id);
        var view = new HabitScreenView { DataContext = vm };
        var w = new Window { Width = width, Height = 800, Content = view };
        w.Show();
        PrivateDbHost.Pump();
        return new Opened(scope, vm, view, w, id);
    }

    private static T Named<T>(Visual root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().Single(c => c.Name == name);

    private static HabitHeadView Head(Opened o) => o.View.GetVisualDescendants().OfType<HabitHeadView>().Single();

    [AvaloniaFact]
    public async Task Name_is_20_semibold_in_the_text_variant()
    {
        var o = await OpenAsync(HabitCase.Action);
        var name = Named<TextBlock>(Head(o), "HabitName");
        name.Text.Should().Be("Testa Action");
        name.FontSize.Should().Be(20);
        name.FontWeight.Should().Be(FontWeight.SemiBold);
        ((ISolidColorBrush)name.Foreground!).Color.Should().Be(
            ((ISolidColorBrush)HabitTextBrushConverter.BrushFor(Color, o.Window.ActualThemeVariant)).Color);
        o.Window.Close();
    }

    [AvaloniaFact]
    public async Task Schedule_and_usual_hour_under_the_name()
    {
        using var _ = TestCulture.Pin();
        var o = await OpenAsync(HabitCase.Action);
        Named<TextBlock>(Head(o), "ScheduleText").Text.Should().Be("Ogni giorno");
        Named<TextBlock>(Head(o), "UsualHour").IsVisible.Should().BeFalse("senza dati non c'è un'ora abituale");
        o.Window.Close();
    }

    /// <summary>Un programma lungo va a capo sotto il nome, e l'ora abituale con lui: nessuno dei due passa sotto il comando.</summary>
    [AvaloniaTheory]
    [InlineData(660)]
    [InlineData(420)]
    public async Task A_long_schedule_wraps_under_the_name(double width)
    {
        using var _ = TestCulture.Pin();
        var o = await OpenAsync(HabitCase.Series, width, async (sp, id) =>
        {
            await sp.GetRequiredService<IHabitConfigService>().UpsertAsync(id, c =>
                (c.ScheduleType, c.ScheduleMonthlyDaysJson) = (ScheduleType.Monthly, "[1,3,5,7,9,11,13,15,17,19,21,23,25,27,29,31]"));
            for (var day = 1; day <= 6; day++)
            {
                var at = new DateTimeOffset(2026, 10, 27, 8, 0, 0, TimeSpan.Zero).AddDays(-day);
                await sp.GetRequiredService<ICompletionService>().RecordAsync(new Completion
                    { HabitNodeId = id, CompletedAt = at.UtcDateTime, CompletedAtMs = at.ToUnixTimeMilliseconds() });
            }
        });
        try
        {
            ScreenshotProbeTests.Capture(o.Window, $"head-long-schedule-{width}");
            var head = Head(o);
            Rect R(Visual c) => new(c.TranslatePoint(default, o.Window)!.Value, c.Bounds.Size);
            var (schedule, hour, name) = (Named<TextBlock>(head, "ScheduleText"), Named<TextBlock>(head, "UsualHour"), Named<StackPanel>(head, "NameBlock"));
            hour.IsVisible.Should().BeTrue("sei registrazioni alla stessa ora");
            foreach (var text in new[] { schedule, hour })
            {
                R(text).Right.Should().BeLessThanOrEqualTo(R(name).Right + 0.5, text.Name);
                text.TextLayout.Width.Should().BeLessThanOrEqualTo(R(name).Width + 0.5, text.Name);
            }
            R(schedule).Intersects(R(hour)).Should().BeFalse();
        }
        finally { o.Window.Close(); }
    }

    [AvaloniaFact]
    public async Task Head_shows_four_figures()
    {
        var o = await OpenAsync(HabitCase.Action);
        Named<ItemsControl>(Head(o), "Figures").ItemCount.Should().Be(4);
        o.Window.Close();
    }

    [AvaloniaFact]
    public async Task Journal_head_shows_three()
    {
        var o = await OpenAsync(HabitCase.Journal);
        Named<ItemsControl>(Head(o), "Figures").ItemCount.Should().Be(3);
        o.Window.Close();
    }

    [AvaloniaTheory]
    [InlineData(HabitCase.Action, typeof(ActionCommandView))]
    [InlineData(HabitCase.CounterTap, typeof(CounterTapCommandView))]
    [InlineData(HabitCase.Measured, typeof(SeriesQuickAddView))]
    [InlineData(HabitCase.Series, typeof(SeriesQuickAddView))]
    [InlineData(HabitCase.Session, typeof(SessionCommandView))]
    [InlineData(HabitCase.State, typeof(StateCommandView))]
    [InlineData(HabitCase.Abstinence, typeof(AbstinenceCommandView))]
    [InlineData(HabitCase.Journal, typeof(JournalCommandView))]
    public async Task One_command_per_case(HabitCase @case, Type expected)
    {
        var o = await OpenAsync(@case);
        o.Vm.Case.Should().Be(@case);
        var host = Named<Border>(Head(o), "CommandHost");
        host.Child.Should().NotBeNull().And.BeOfType(expected);
        o.Window.Close();
    }

    [AvaloniaFact]
    public async Task Other_day_shows_the_day_and_back_to_today()
    {
        using var _ = TestCulture.Pin();
        var o = await OpenAsync(HabitCase.Action);
        var head = Head(o);
        Named<StackPanel>(head, "OtherDayLine").IsVisible.Should().BeFalse();

        await o.Vm.SelectDayAsync(new DateOnly(2026, 10, 27));
        PrivateDbHost.Pump();

        Named<StackPanel>(head, "OtherDayLine").IsVisible.Should().BeTrue();
        Named<TextBlock>(head, "SelectedDayText").Text.Should().Contain("27 ottobre");
        Named<Button>(head, "BackToTodayButton").Command!.Execute(null);
        PrivateDbHost.Pump();
        Named<StackPanel>(head, "OtherDayLine").IsVisible.Should().BeFalse();
        o.Window.Close();
    }

    [AvaloniaFact]
    public async Task Undo_is_hidden_for_abstinence()
    {
        var o = await OpenAsync(HabitCase.Abstinence);
        Named<Button>(Head(o), "UndoButton").IsVisible.Should().BeFalse();
        o.Window.Close();
    }

    [AvaloniaFact]
    public async Task There_is_no_today_strip_nor_chip_bar()
    {
        var o = await OpenAsync(HabitCase.Action);
        o.View.GetVisualDescendants().OfType<TodayStripView>().Should().BeEmpty();
        o.View.GetVisualDescendants().OfType<CheckBox>().Where(c => c.Classes.Contains("segment")).Should().BeEmpty();
        o.Window.Close();
    }

    [AvaloniaFact]
    public async Task Cronologia_has_no_quick_add()
    {
        var o = await OpenAsync(HabitCase.Action);
        o.Vm.IsCronologiaOpen = true;
        PrivateDbHost.Pump();
        var column = Named<Border>(o.View, "CronologiaColumn");
        column.GetVisualDescendants().OfType<ActionCommandView>().Should().BeEmpty();
        column.GetVisualDescendants().OfType<TimerControlView>().Should().BeEmpty();
        o.Window.Close();
    }

    [AvaloniaFact]
    public async Task Narrow_head_has_no_overlap()
    {
        var o = await OpenAsync(HabitCase.Series, width: 480);
        var head = Head(o);
        Rect R(Control c) => new(c.TranslatePoint(new Point(0, 0), o.Window)!.Value, c.Bounds.Size);
        var parts = new Control[] { Named<TextBlock>(head, "HabitName"), Named<Border>(head, "CommandHost"),
            Named<ItemsControl>(head, "Figures"), Named<Panel>(head, "ColumnButtons") };
        for (var i = 0; i < parts.Length; i++)
            for (var j = i + 1; j < parts.Length; j++)
                R(parts[i]).Intersects(R(parts[j])).Should().BeFalse($"{parts[i].Name} e {parts[j].Name} non si sovrappongono");
        R(Named<Border>(head, "CommandHost")).Right.Should().BeLessThanOrEqualTo(480 + 0.5);
        o.Window.Close();
    }

    /// <summary>Un campo solo si registra su una riga, come nel disegno approvato («Le combinazioni»): nome, casella, «Salva».</summary>
    [AvaloniaTheory]
    [InlineData(900)]
    [InlineData(488)]
    public async Task One_field_is_recorded_on_one_line(double width)
    {
        using var _ = TestCulture.Pin();
        var o = await OpenAsync(HabitCase.Measured, width);
        try
        {
            ScreenshotProbeTests.Capture(o.Window, $"head-one-field-{width}");
            Rect R(Visual c) => new(c.TranslatePoint(default, o.Window)!.Value, c.Bounds.Size);
            var command = Named<Border>(Head(o), "CommandHost");
            var (box, save) = (Named<TextBox>(command, "IntegerBox"), Named<Button>(command, "SaveButton"));
            var name = command.GetVisualDescendants().OfType<TextBlock>().Single(t => t is { Text: "pagine", IsEffectivelyVisible: true });
            (R(box).X - R(name).X - name.TextLayout.Width).Should().BeInRange(0, 16, "il nome sta accanto alla sua casella");
            (R(save).X - R(box).Right).Should().BeInRange(4, 24, "«Salva» segue la casella");
            R(save).Center.Y.Should().BeApproximately(R(box).Center.Y, 1.5, "sulla stessa riga");
        }
        finally { o.Window.Close(); }
    }

    /// <summary>Con più campi ogni nome sta più vicino alla sua casella che a quella prima: «ripetizioni [ ] kg» si leggeva come se i kg
    /// fossero l'unità delle ripetizioni. «Salva» chiude la riga; con più registrazioni al giorno, dove vale per tutte, sta sotto.</summary>
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_name_reads_with_its_own_box(bool repeatable)
    {
        using var _ = TestCulture.Pin();
        var o = await OpenAsync(HabitCase.Series, 900,
            async (sp, id) => await sp.GetRequiredService<IHabitConfigService>().UpsertAsync(id, c => c.Repeatable = repeatable));
        try
        {
            ScreenshotProbeTests.Capture(o.Window, $"head-two-fields-{(repeatable ? "repeatable" : "once")}");
            Rect R(Visual c) => new(c.TranslatePoint(default, o.Window)!.Value, c.Bounds.Size);
            var command = Named<Border>(Head(o), "CommandHost");
            TextBlock Name(string text) => command.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == text && t.IsEffectivelyVisible);
            var (reps, kg) = (Named<TextBox>(Cell(command, "ripetizioni"), "IntegerBox"), Named<TextBox>(Cell(command, "kg"), "DecimalBox"));
            var name = Name("kg");
            R(name).Center.Y.Should().BeApproximately(R(reps).Center.Y, 3, "i due campi stanno sulla stessa riga");
            var (before, after) = (R(name).X - R(reps).Right, R(kg).X - R(name).X - name.TextLayout.Width);
            before.Should().BeGreaterThan(2 * after, "«kg» si legge con la casella che lo segue");

            var save = R(Named<Button>(command, "SaveButton"));
            if (repeatable) save.Y.Should().BeGreaterThan(R(kg).Bottom, "«Salva» vale per tutte le serie");
            else save.Center.Y.Should().BeApproximately(R(kg).Center.Y, 1.5, "«Salva» chiude la riga");
        }
        finally { o.Window.Close(); }
    }

    private static MetricCellView Cell(Visual root, string name) =>
        root.GetVisualDescendants().OfType<MetricCellView>().Single(c => c.IsEffectivelyVisible && ((SeriesCellViewModel)c.DataContext!).Name == name);

    /// <summary>Con tre campi, o con tante serie, la registrazione va a capo: caselle, «Salva» e «per un altro giorno» restano nella
    /// finestra, e al nome resta il suo posto.</summary>
    [AvaloniaTheory]
    [InlineData(1200, 1)]
    [InlineData(900, 1)]
    [InlineData(740, 1)]
    [InlineData(660, 1)]
    [InlineData(500, 1)]
    [InlineData(1200, 12)]
    [InlineData(900, 12)]
    [InlineData(740, 12)]
    [InlineData(660, 12)]
    [InlineData(500, 12)]
    public async Task A_long_recording_wraps_inside_the_window(double width, int series)
    {
        using var _ = TestCulture.Pin();
        var o = await OpenAsync(HabitCase.Series, width, async (sp, id) =>
        {
            var scale = (await sp.GetRequiredService<IReferenceDataQueryService>().ListScalesAsync()).First();
            await sp.GetRequiredService<IMetricDefinitionService>().CreateAsync(new MetricDefinition
            {
                HabitNodeId = id, Name = "fatica", Type = MetricType.Integer, SortOrder = 2, ScaleTemplateId = scale.Id,
            });
            if (series > 1) await sp.GetRequiredService<IHabitConfigService>().UpsertAsync(id, c => c.Repeatable = true);
        });
        try
        {
            var quickAdd = o.Vm.QuickAdd.Should().BeOfType<CounterSeriesQuickAddViewModel>().Subject;
            for (var i = 1; i < series; i++) quickAdd.AddSeriesCommand.Execute(null);
            PrivateDbHost.Pump();
            ScreenshotProbeTests.Capture(o.Window, $"head-long-recording-{width}-{series}");

            var head = Head(o);
            Rect R(Visual c) => new(c.TranslatePoint(default, o.Window)!.Value, c.Bounds.Size);
            var parts = Named<StackPanel>(head, "CommandBlock").GetVisualDescendants().OfType<Control>()
                .Where(c => c.IsEffectivelyVisible && c is Button or TextBox or Slider or TextBlock).ToList();
            parts.OfType<MetricCellView>().Should().BeEmpty();
            parts.OfType<Slider>().Should().ContainSingle("il terzo campo è una scala");
            foreach (var part in parts)
                R(part).Right.Should().BeLessThanOrEqualTo(width - 15, $"{part.GetType().Name} {part.Name} resta nella finestra");
            R(Named<StackPanel>(head, "NameBlock")).Width.Should().BeGreaterThanOrEqualTo(199, "il nome si legge");
            R(Named<Button>(head, "SaveButton")).Y.Should().BeGreaterThanOrEqualTo(parts.OfType<Slider>().Max(s => R(s).Bottom), "«Salva» sta sotto una scala, non al suo fianco");
        }
        finally { o.Window.Close(); }
    }

    /// <summary>La finestra al minimo lascia 488 px alla scheda, 368 con l'elenco al massimo: ci stanno anche una scala, un tempo col
    /// cronometro acceso e nomi lunghi, dentro una serie con la sua «×».</summary>
    [AvaloniaTheory]
    [InlineData(700)]
    [InlineData(640)]
    [InlineData(488)]
    [InlineData(420)]
    [InlineData(368)]
    public async Task The_widest_fields_stay_in_the_narrowest_tab(double width)
    {
        using var _ = TestCulture.Pin();
        var o = await OpenAsync(HabitCase.Series, width, async (sp, id) =>
        {
            var (scales, fields) = (sp.GetRequiredService<IReferenceDataQueryService>(), sp.GetRequiredService<IMetricDefinitionService>());
            await fields.CreateAsync(new MetricDefinition { HabitNodeId = id, Name = "Tempo di recupero", Type = MetricType.Seconds, SortOrder = 2 });
            await fields.CreateAsync(new MetricDefinition
            {
                HabitNodeId = id, Name = "Fatica percepita alla fine", Type = MetricType.Integer, SortOrder = 3, ScaleTemplateId = (await scales.ListScalesAsync()).First().Id,
            });
            await sp.GetRequiredService<IHabitConfigService>().UpsertAsync(id, c =>
            {
                c.Repeatable = true;
                (c.ScheduleType, c.ScheduleDaysJson) = (ScheduleType.SpecificDays, """["Mon","Tue","Wed","Thu","Fri","Sat"]""");
            });
        });
        try
        {
            var quickAdd = o.Vm.QuickAdd.Should().BeOfType<CounterSeriesQuickAddViewModel>().Subject;
            quickAdd.ToggleChronoCommand.Execute(quickAdd.Series[0].Cells.Single(c => c.IsDuration));
            PrivateDbHost.Pump();
            ScreenshotProbeTests.Capture(o.Window, $"head-widest-fields-{width}");

            Rect R(Visual c) => new(c.TranslatePoint(default, o.Window)!.Value, c.Bounds.Size);
            Named<StackPanel>(Head(o), "CommandBlock").GetVisualDescendants().OfType<Control>()
                .Where(c => c.IsEffectivelyVisible && c is Button or TextBox or Slider or ComboBox or TextBlock && (R(c).Right > width - 15 || R(c).X < 0))
                .Select(c => $"{c.GetType().Name} {c.Name} {(c as TextBlock)?.Text} {R(c).Right}").Should().BeEmpty($"a {width} px tutto sta nella finestra");
        }
        finally { o.Window.Close(); }
    }

    /// <summary>Ogni comando sta nella sua metà della riga o va sotto il nome: mai fuori dalla finestra, alle larghezze di una colonna.</summary>
    [AvaloniaTheory]
    [InlineData(HabitCase.Action)]
    [InlineData(HabitCase.CounterTap)]
    [InlineData(HabitCase.Measured)]
    [InlineData(HabitCase.Series)]
    [InlineData(HabitCase.Session)]
    [InlineData(HabitCase.State)]
    [InlineData(HabitCase.Abstinence)]
    [InlineData(HabitCase.Journal)]
    public async Task Every_command_stays_in_the_window_at_every_width(HabitCase @case)
    {
        using var _ = TestCulture.Pin();
        var o = await OpenAsync(@case, 1200);
        try
        {
            var head = Head(o);
            Rect R(Visual c) => new(c.TranslatePoint(default, o.Window)!.Value, c.Bounds.Size);
            foreach (var width in new double[] { 1200, 900, 800, 740, 720, 700, 660, 640, 600, 480, 420 })
            {
                o.Window.Width = width;
                PrivateDbHost.Pump();
                var out_ = Named<StackPanel>(head, "CommandBlock").GetVisualDescendants().OfType<Control>()
                    .Where(c => c.IsEffectivelyVisible && c is Button or TextBox or Slider or TextBlock && R(c).Right > width - 15)
                    .Select(c => $"{c.GetType().Name} {c.Name} {R(c).Right}");
                out_.Should().BeEmpty($"a {width} px tutto sta nella finestra");
                R(Named<StackPanel>(head, "NameBlock")).Width.Should().BeGreaterThanOrEqualTo(199, $"a {width} px il nome si legge");
            }
        }
        finally { o.Window.Close(); }
    }

    /// <summary>Un nome lungo va a capo e poi si accorcia: non passa mai sopra il comando che gli sta accanto.</summary>
    [AvaloniaTheory]
    [InlineData(HabitCase.State, 760)]
    [InlineData(HabitCase.Series, 660)]
    [InlineData(HabitCase.Action, 660)]
    [InlineData(HabitCase.Action, 420)]
    public async Task A_long_name_never_covers_the_command(HabitCase @case, double width)
    {
        using var _ = TestCulture.Pin();
        var o = await OpenAsync(@case, width, name: "Allenamento della mattina in palestra con Giulia, prima del lavoro e senza musica nelle orecchie");
        try
        {
            ScreenshotProbeTests.Capture(o.Window, $"head-long-name-{@case}-{width}");
            var head = Head(o);
            Rect R(Visual c) => new(c.TranslatePoint(default, o.Window)!.Value, c.Bounds.Size);
            var name = Named<TextBlock>(head, "HabitName");
            R(name).Intersects(R(Named<Border>(head, "CommandHost"))).Should().BeFalse("nome e comando non si coprono");
            R(name).Right.Should().BeLessThanOrEqualTo(width - 15, "sta nella finestra");
            name.TextLayout.TextLines.Should().HaveCount(2, "due righe, poi si accorcia");
        }
        finally { o.Window.Close(); }
    }

    [AvaloniaFact]
    public async Task Column_buttons_use_lucide_icons()
    {
        var o = await OpenAsync(HabitCase.Journal);
        var buttons = Named<Panel>(Head(o), "ColumnButtons").GetVisualDescendants().OfType<ToggleButton>().Where(b => b.IsVisible).ToList();
        buttons.Select(b => b.Name).Should().Equal("ChipDiario", "ChipCronologia", "ChipDettaglio", "ChipConfigura");   // un diario non ha Note (Task 13)
        buttons.Should().OnlyContain(b => b.GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Path>().Any());
        o.View.GetVisualDescendants().OfType<TextBlock>().Should().NotContain(t => t.Text != null && t.Text.Contains('✎'));
        o.Window.Close();
    }

    [AvaloniaFact]
    public async Task Column_buttons_toggle_their_columns()
    {
        var o = await OpenAsync(HabitCase.Action);
        var note = Named<ToggleButton>(Head(o), "ChipNote");
        note.IsChecked = true;
        PrivateDbHost.Pump();
        o.Vm.IsNoteOpen.Should().BeTrue();
        o.Window.Close();
    }

    [AvaloniaFact]
    public async Task Action_command_stays_right_aligned_at_1000px()
    {
        var o = await OpenAsync(HabitCase.Action, width: 1000);
        try
        {
            var head = Head(o);
            var host = Named<Border>(head, "CommandHost");
            var actionView = host.Child.Should().BeOfType<ActionCommandView>().Subject;
            var btn = Named<ToggleButton>(actionView, "RecordButton");

            var btnRight = btn.TranslatePoint(new Point(btn.Bounds.Width, 0), head)!.Value.X;
            var hostRight = host.TranslatePoint(new Point(host.Bounds.Width, 0), head)!.Value.X;
            Math.Abs(btnRight - hostRight).Should().BeLessThanOrEqualTo(1.0);
            btn.Bounds.Width.Should().BeLessThan(head.Bounds.Width / 2);
        }
        finally { o.Window.Close(); }
    }
}
