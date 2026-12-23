using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Presentation.Resources;
using Recordum.Presentation.ViewModels.Goals;
using Recordum.Presentation.ViewModels.HabitEditor;
using Recordum.Presentation.ViewModels.HabitEditor.Sections;
using Recordum.Presentation.ViewModels.HabitScreen.QuickAdd;
using Recordum.UI.Controls;
using Recordum.UI.Tests.Fixtures;
using Recordum.UI.Views.HabitEditor;
using Recordum.UI.Views.HabitEditor.Sections;
using Xunit;
using static Recordum.UI.Tests.HabitEditor.EditorPaneTests;

namespace Recordum.UI.Tests.HabitEditor;

/// <summary>F2b Task 8: le sei sezioni del contenuto di Configura (Metriche, Scale, Cronometro, Tag, Note, Condivisione AI)
/// su DB privato, e la prova A8 con tutte le sezioni aperte.</summary>
public class ContentSectionsTests
{
    private static async Task<T> InScope<T>(Func<IServiceProvider, Task<T>> f)
    {
        using var scope = Host.Provider.CreateScope();
        return await f(scope.ServiceProvider);
    }

    private static Task<HabitConfig?> ConfigAsync(Guid id) =>
        InScope(sp => sp.GetRequiredService<IHabitConfigService>().GetAsync(id).AsTask());

    private static Task<IReadOnlyList<MetricDefinition>> MetricsAsync(Guid id) =>
        InScope(sp => sp.GetRequiredService<IMetricDefinitionService>().ListByHabitAsync(id).AsTask());

    private static Task<Guid> AddMetricAsync(Guid habitId, MetricType type = MetricType.Integer) =>
        InScope(sp => sp.GetRequiredService<IMetricDefinitionService>().CreateAsync(new MetricDefinition
        {
            Id = Guid.NewGuid(), HabitNodeId = habitId, Name = "M", Type = type, SortOrder = 0,
        }).AsTask());

    private static async Task<(Opened O, EditorPane Pane, TSection Section, TView View)> OpenSectionAsync<TSection, TView>(
        Func<HabitEditorViewModel, TSection> pick, string name, HabitType type, Func<Guid, Task>? seed = null)
        where TSection : SectionViewModelBase where TView : Control
    {
        var id = await CreateAsync($"{name}-{Guid.NewGuid():N}", NodeType.Habit, type);
        if (seed is not null) await seed(id);
        var o = await OpenAsync(id);
        var pane = await OpenConfiguraAsync(o);
        var section = pick(o.Vm.Workspace.ActiveSubjectTab!.Screen.Editor);
        section.IsVisible.Should().BeTrue("la sezione si applica a questo tipo");
        section.IsExpanded = true;
        PrivateDbHost.Pump();
        return (o, pane, section, pane.GetVisualDescendants().OfType<TView>().Single());
    }

    [AvaloniaFact]
    public async Task Metrics_add_and_unit_reach_the_db()
    {
        var (o, _, s, v) = await OpenSectionAsync<MetricsSectionViewModel, MetricsSectionView>(e => e.Metrics, "Met", HabitType.Counter);
        try
        {
            Named<Button>(v, "AddMetricButton").Command!.Execute(null);
            await UntilAsync(() => s.Metrics.Count == 1);
            PrivateDbHost.Pump();
            var unit = s.AvailableUnits.First(u => u.Id != s.Metrics[0].UnitOfMeasureId);
            var box = Named<ComboBox>(v, "MetricUnitBox");
            box.PlaceholderText.Should().Be(Strings.HabitBuilder_Field_Unit, "senza unità la casella dice che cosa vi si sceglie");
            box.SelectedItem = unit;
            await UntilAsync(() => MetricsAsync(o.Id).GetAwaiter().GetResult() is [{ } m] && m.UnitOfMeasureId == unit.Id);
            box.SelectedIndex = 0;   // «Nessuna unità»
            await UntilAsync(() => MetricsAsync(o.Id).GetAwaiter().GetResult() is [{ UnitOfMeasureId: null }]);
        }
        finally { o.Window.Close(); }
    }

    /// <summary>W2V-11: un'unità propria nasceva solo nel creatore, e un errore di battitura restava per sempre.</summary>
    [AvaloniaTheory]
    [InlineData("light")]
    [InlineData("dark")]
    public async Task A_unit_of_ones_own_is_added_and_corrected_in_the_fields(string variant)
    {
        var (wrong, right) = ($"vashe {variant}", $"vasche {variant}");
        var (o, _, s, v) = await OpenSectionAsync<MetricsSectionViewModel, MetricsSectionView>(e => e.Metrics, "Nuoto", HabitType.Counter,
            async id => await AddMetricAsync(id));
        o.Window.RequestedThemeVariant = variant == "dark" ? Avalonia.Styling.ThemeVariant.Dark : Avalonia.Styling.ThemeVariant.Light;
        try
        {
            var box = Named<ChoiceBox>(v, "MetricUnitBox");
            var form = Named<UnitForm>(v, "UnitForm");
            form.IsEffectivelyVisible.Should().BeFalse();
            Named<Button>(v, "EditUnitButton").IsEffectivelyVisible.Should().BeFalse("il campo non ha unità");

            // L'ultima voce dell'elenco apre la scheda, e si scrive subito.
            box.Focus();
            box.IsDropDownOpen = true;
            PrivateDbHost.Pump();
            box.SelectedIndex = box.ItemCount - 1;
            box.IsDropDownOpen = false;
            PrivateDbHost.Pump();
            form.IsEffectivelyVisible.Should().BeTrue();
            box.SelectedItem.Should().BeNull("il campo è ancora senza unità");
            Named<TextBox>(form, "UnitFormName").IsFocused.Should().BeTrue();
            o.Window.KeyTextInput(wrong);
            PrivateDbHost.Pump();
            Named<TextBlock>(form, "UnitFormExample").Text.Should().Contain($"12 {wrong}");
            o.Window.KeyPressQwerty(Avalonia.Input.PhysicalKey.Enter, Avalonia.Input.RawInputModifiers.None);
            await UntilAsync(() => MetricsAsync(o.Id).GetAwaiter().GetResult() is [{ UnitOfMeasureId: { } id }] && id == s.Metrics[0].UnitOfMeasureId);
            PrivateDbHost.Pump();
            form.IsEffectivelyVisible.Should().BeFalse();
            (box.IsFocused, Shown(box)).Should().Be((true, wrong), "il fuoco torna alla casella dell'unità");

            // Esc chiude la scheda e basta.
            var edit = Named<Button>(v, "EditUnitButton");
            edit.IsEffectivelyVisible.Should().BeTrue();
            edit.Command!.Execute(null);
            PrivateDbHost.Pump();
            var name = Named<TextBox>(form, "UnitFormName");
            (name.IsFocused, name.Text).Should().Be((true, wrong));
            o.Window.KeyPressQwerty(Avalonia.Input.PhysicalKey.Escape, Avalonia.Input.RawInputModifiers.None);
            PrivateDbHost.Pump();
            form.IsEffectivelyVisible.Should().BeFalse();
            o.Vm.Workspace.ActiveSubjectTab!.Screen.IsConfiguraOpen.Should().BeTrue();

            edit.Command.Execute(null);
            PrivateDbHost.Pump();
            name.Text = right;
            Named<TextBox>(form, "UnitFormSymbol").Text = "vs";
            PrivateDbHost.Pump();
            form.BringIntoView();
            PrivateDbHost.Pump();
            ScreenshotProbeTests.Capture(o.Window, $"configura-unit-form-{variant}");
            Named<Button>(form, "UnitFormConfirm").Command!.Execute(null);
            await UntilAsync(() => !form.IsEffectivelyVisible && Shown(box) == right);
            var unit = (await InScope(sp => sp.GetRequiredService<IReferenceDataQueryService>().ListUnitsAsync().AsTask())).Single(u => u.Name == right);
            (unit.Id, unit.Symbol).Should().Be((s.Metrics[0].UnitOfMeasureId!.Value, "vs"));

            // La registrazione aperta accanto la chiama col nome nuovo.
            await UntilAsync(() => o.Vm.Workspace.ActiveSubjectTab!.Screen.QuickAdd is CounterSeriesQuickAddViewModel q && q.Series[0].Cells[0].UnitLabel == "vs");
        }
        finally { o.Window.Close(); }

        static string Shown(ChoiceBox box) => string.Join(' ', box.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text));
    }

    [AvaloniaFact]
    public async Task A_field_shows_only_the_boxes_that_mean_something()
    {
        var (o, _, s, v) = await OpenSectionAsync<MetricsSectionViewModel, MetricsSectionView>(e => e.Metrics, "Campi", HabitType.Counter, async id =>
        {
            await AddMetricAsync(id);
            await AddMetricAsync(id, MetricType.Text);
            await InScope(async sp =>
            {
                var mood = (await sp.GetRequiredService<IReferenceDataQueryService>().ListScalesAsync()).First(t => t.Code == "mood-5");
                return await sp.GetRequiredService<IMetricDefinitionService>().CreateAsync(new MetricDefinition
                {
                    Id = Guid.NewGuid(), HabitNodeId = id, Name = "Fatica", Type = MetricType.Decimal, SortOrder = 2, ScaleTemplateId = mood.Id,
                });
            });
        });
        try
        {
            List<bool> Seen(string name) => [.. v.GetVisualDescendants().OfType<Control>().Where(c => c.Name == name).Select(c => c.IsEffectivelyVisible)];
            Seen("MetricTypeBox").Should().Equal(true, true, false);
            Seen("MetricUnitBox").Should().Equal(true, false, false);
            Seen("ScaleLabel").Should().Equal(false, false, true);
            s.Metrics[2].ScaleLabel.Should().StartWith(Strings.Editor_Field_Scale);
            v.GetVisualDescendants().OfType<TextBlock>().Last(t => t.Name == "ScaleLabel").BringIntoView();
            PrivateDbHost.Pump();
            ScreenshotProbeTests.Capture(o.Window, "configura-fields-kinds");
        }
        finally { o.Window.Close(); }
    }

    [AvaloniaFact]
    public async Task Scales_choice_reaches_the_db()
    {
        var (o, _, s, v) = await OpenSectionAsync<ScalesSectionViewModel, ScalesSectionView>(e => e.Scales, "Scl", HabitType.State,
            async id => await AddMetricAsync(id, MetricType.Integer));
        try
        {
            s.AvailableScales.Should().NotBeEmpty();
            var scale = s.AvailableScales.First();
            Named<ComboBox>(v, "ScaleBox").SelectedItem = scale;
            await UntilAsync(() => MetricsAsync(o.Id).GetAwaiter().GetResult() is [{ } m] && m.ScaleTemplateId == scale.Id);
        }
        finally { o.Window.Close(); }
    }

    [AvaloniaFact]
    public async Task Scale_labels_are_a_list_of_fields_one_per_value()
    {
        var (o, _, s, v) = await OpenSectionAsync<ScalesSectionViewModel, ScalesSectionView>(e => e.Scales, "SclLbl", HabitType.State,
            async id => await AddMetricAsync(id, MetricType.Integer));
        try
        {
            var scale = s.AvailableScales.First(t => t.Code == "mood-5");
            Named<ComboBox>(v, "ScaleBox").SelectedItem = scale;
            PrivateDbHost.Pump();
            var boxes = Named<ScaleEditor>(v, "LabelsEditor").GetVisualDescendants().OfType<TextBox>().Where(b => b.Name == "LabelBox").ToList();
            boxes.Should().HaveCount(scale.MaxValue - scale.MinValue + 1);
            boxes.Select(b => b.Text).Should().OnlyContain(t => !string.IsNullOrWhiteSpace(t), "la scala porta le sue etichette");
            Named<ScaleEditor>(v, "LabelsEditor").GetVisualDescendants().OfType<Button>().Where(b => b.Name is "AddButton" or "RemoveButton" or "FillButton").Should().OnlyContain(b => !b.IsEffectivelyVisible,
                "una scala ufficiale e' in sola lettura: niente aggiungi/togli");

            AutomationProperties.GetName(boxes[1]).Should().NotBeNullOrWhiteSpace().And.Contain("2");
            boxes[^1].BringIntoView();
            PrivateDbHost.Pump();
            await Task.Delay(150);
            PrivateDbHost.Pump();
            ScreenshotProbeTests.Capture(o.Window, "scale-labels-editor-configura");
        }
        finally { o.Window.Close(); }
    }

    [AvaloniaFact]
    public async Task Renaming_a_user_scale_updates_the_picker_without_reopening_it()
    {
        var name = $"Fatica-{Guid.NewGuid():N}"[..14];
        var (o, _, s, v) = await OpenSectionAsync<ScalesSectionViewModel, ScalesSectionView>(e => e.Scales, "SclRen", HabitType.State,
            async id => await InScope(async sp =>
            {
                var scaleId = await sp.GetRequiredService<IScaleTemplateService>().CreateAsync(new ScaleDraft(name, 1, 5, ScalePrecision.Integer, []));
                await sp.GetRequiredService<IMetricDefinitionService>().CreateAsync(new MetricDefinition
                {
                    Id = Guid.NewGuid(), HabitNodeId = id, Name = "M", Type = MetricType.Decimal, SortOrder = 0, ScaleTemplateId = scaleId,
                });
                return 0;
            }));
        try
        {
            var box = Named<ComboBox>(v, "ScaleBox");
            await UntilAsync(() => (box.SelectedItem as ScaleTemplate)?.Name == name);
            var count = s.AvailableScales.Count;
            Scales.ScaleFixtures.TypeAndEnter(o.Window, Named<TextBox>(Named<ScaleEditor>(v, "LabelsEditor"), "NameBox"), "Rinominata");
            await UntilAsync(() => ((ScaleTemplate)box.SelectedItem!).Name == "Rinominata");
            PrivateDbHost.Pump();
            s.AvailableScales.Should().HaveCount(count, "il picker non si svuota ne' si ricostruisce (CLAUDE.md 8)");
            box.SelectedItem.Should().NotBeNull();
            box.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text)
                .Should().Contain("Rinominata", "la casella chiusa mostra il nome nuovo");
            (await InScope(sp => sp.GetRequiredService<IReferenceDataQueryService>().ListScalesAsync().AsTask()))
                .Should().Contain(t => t.Name == "Rinominata");
        }
        finally { o.Window.Close(); }
    }

    [AvaloniaFact]
    public async Task Timer_mode_reaches_the_db()
    {
        var (o, _, s, v) = await OpenSectionAsync<TimerSectionViewModel, TimerSectionView>(e => e.Timer, "Tmr", HabitType.Counter);
        try
        {
            var mode = Named<ComboBox>(v, "ModeBox");
            mode.Items.Should().Equal([TimerMode.Stopwatch, TimerMode.Session], "si sceglie solo ciò che il cronometro sa fare");
            v.GetVisualDescendants().OfType<TextBox>().Should().NotContain(t => t.Name == "TargetBox", "l'obiettivo in secondi non lo legge nessuno");

            Named<CheckBox>(v, "IntegratedBox").IsChecked = true;
            await UntilAsync(() => ConfigAsync(o.Id).GetAwaiter().GetResult() is { HasIntegratedTimer: true, TimerMode: TimerMode.Stopwatch });
            mode.SelectedItem.Should().Be(TimerMode.Stopwatch, "la casella dice la modalità appena accesa");

            await s.AddSegmentCommand.ExecuteAsync(null);
            mode.SelectedItem = TimerMode.Session;
            await UntilAsync(() => ConfigAsync(o.Id).GetAwaiter().GetResult() is { HasIntegratedTimer: true, TimerMode: TimerMode.Session });
        }
        finally { o.Window.Close(); }
    }

    [AvaloniaFact]
    public async Task Changing_the_timer_mode_updates_the_Cronologia_stopwatch_on_the_same_screen()
    {
        var (o, _, s, v) = await OpenSectionAsync<TimerSectionViewModel, TimerSectionView>(e => e.Timer, "TmrLive", HabitType.Counter);
        try
        {
            var timer = o.Vm.Workspace.ActiveSubjectTab!.Screen.TimerControl;
            timer.IsApplicable.Should().BeFalse("nessun cronometro integrato all'inizio");
            Named<CheckBox>(v, "IntegratedBox").IsChecked = true;
            await UntilAsync(() => timer.IsApplicable && timer.Mode == TimerMode.Stopwatch);
            await s.AddSegmentCommand.ExecuteAsync(null);
            Named<ComboBox>(v, "ModeBox").SelectedItem = TimerMode.Session;
            await UntilAsync(() => timer.Mode == TimerMode.Session);
        }
        finally { o.Window.Close(); }
    }

    [AvaloniaFact]
    public async Task Registration_repeatable_flip_rebuilds_the_open_quick_add()
    {
        var (o, _, _, v) = await OpenSectionAsync<RegistrationSectionViewModel, RegistrationSectionView>(e => e.Registration, "Rep", HabitType.Counter,
            async id => await AddMetricAsync(id));   // senza metriche il counter e' a tocco singolo: "ripetibile" riguarda le serie
        try
        {
            var screen = o.Vm.Workspace.ActiveSubjectTab!.Screen;
            screen.QuickAdd.Should().BeOfType<CounterSeriesQuickAddViewModel>().Which.IsRepeatable.Should().BeFalse();
            Named<CheckBox>(v, "RepeatableBox").IsChecked = true;
            await UntilAsync(() => screen.QuickAdd is CounterSeriesQuickAddViewModel { IsRepeatable: true });
        }
        finally { o.Window.Close(); }
    }

    [AvaloniaFact]
    public async Task A_tag_can_be_added_and_removed()
    {
        Guid tagId = default;
        var (o, _, _, v) = await OpenSectionAsync<TagsSectionViewModel, TagsSectionView>(e => e.Tags, "Tag", HabitType.Action,
            async _ => tagId = await InScope(sp => sp.GetRequiredService<ITagService>()
                .CreateAsync(new Tag { Id = Guid.NewGuid(), Name = $"t-{Guid.NewGuid():N}" }).AsTask()));
        try
        {
            var chip = v.GetVisualDescendants().OfType<ToggleButton>().Single(t => t.DataContext is TagChipViewModel c && c.Id == tagId);
            chip.Command!.Execute(chip.CommandParameter);
            await UntilAsync(() => InScope(sp => sp.GetRequiredService<ITagService>().ListByHabitAsync(o.Id).AsTask())
                .GetAwaiter().GetResult().Any(t => t.Id == tagId));
            chip.IsChecked.Should().BeTrue();
            chip.Command!.Execute(chip.CommandParameter);
            await UntilAsync(() => InScope(sp => sp.GetRequiredService<ITagService>().ListByHabitAsync(o.Id).AsTask())
                .GetAwaiter().GetResult().All(t => t.Id != tagId));
            chip.IsChecked.Should().BeFalse();
        }
        finally { o.Window.Close(); }
    }

    [AvaloniaFact]
    public async Task Note_marker_colour_reaches_the_db()
    {
        var (o, _, _, v) = await OpenSectionAsync<NotesSectionViewModel, NotesSectionView>(e => e.Notes, "Nts", HabitType.Action);
        try
        {
            Named<ColorSwatchPicker>(v, "NoteColorPicker").Color = "#123456";
            await UntilAsync(() => ConfigAsync(o.Id).GetAwaiter().GetResult() is { NoteMarkerColor: "#123456" });
        }
        finally { o.Window.Close(); }
    }

    /// <summary>L'AI non c'è ancora: Configura non la offre, e un'abitudine nasce e resta senza condividere niente (CLAUDE.md 2.3).</summary>
    [AvaloniaFact]
    public async Task Ai_sharing_is_not_offered_and_stays_off()
    {
        var (o, pane, _, _) = await OpenSectionAsync<NotesSectionViewModel, NotesSectionView>(e => e.Notes, "Ai", HabitType.Action);
        try
        {
            pane.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text)
                .Should().NotContain(t => t != null && t.Contains("AI", StringComparison.Ordinal));
            (await ReadAsync(o.Id)).AiDataSharing.Should().Be(AiDataSharing.None);
        }
        finally { o.Window.Close(); }
    }

    /// <summary>La vista pronta per quando ci sarà: ogni scelta dice che cosa succede ai dati.</summary>
    [AvaloniaFact]
    public void The_AI_options_say_what_happens_to_the_data()
    {
        using var _ = TestCulture.Pin();
        var section = new AiSharingSectionViewModel(Host.Provider.GetRequiredService<IHabitNodeService>());
        var window = new Window { Width = 400, Height = 300, Content = new AiSharingSectionView { DataContext = section } };
        window.Show();
        PrivateDbHost.Pump();
        try
        {
            var box = Named<ComboBox>(window, "AiBox");
            box.SelectedItem.Should().Be(AiDataSharing.None);
            box.SelectedItem = AiDataSharing.ApiAllowed;
            PrivateDbHost.Pump();
            box.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text)
                .Should().Contain("Può essere inviato al servizio AI").And.NotContain("ApiAllowed");
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task Adding_the_first_metric_turns_the_tap_quick_add_into_the_series_one_on_the_open_screen()
    {
        var (o, _, s, v) = await OpenSectionAsync<MetricsSectionViewModel, MetricsSectionView>(e => e.Metrics, "MetQa", HabitType.Counter);
        try
        {
            var screen = o.Vm.Workspace.ActiveSubjectTab!.Screen;
            screen.QuickAdd.Should().BeOfType<CounterTapQuickAddViewModel>();
            Named<Button>(v, "AddMetricButton").Command!.Execute(null);
            await UntilAsync(() => screen.QuickAdd is CounterSeriesQuickAddViewModel);
        }
        finally { o.Window.Close(); }
    }

    [AvaloniaFact]
    public async Task A_scale_choice_on_a_state_habit_rebuilds_the_open_quick_add()
    {
        var (o, _, s, v) = await OpenSectionAsync<ScalesSectionViewModel, ScalesSectionView>(e => e.Scales, "SclQa", HabitType.State,
            async id => await AddMetricAsync(id));
        try
        {
            var screen = o.Vm.Workspace.ActiveSubjectTab!.Screen;
            var before = screen.QuickAdd;
            Named<ComboBox>(v, "ScaleBox").SelectedItem = s.AvailableScales.First();
            await UntilAsync(() => !ReferenceEquals(screen.QuickAdd, before));
        }
        finally { o.Window.Close(); }
    }

    [AvaloniaFact]
    public async Task Adding_a_segment_in_session_mode_updates_the_Cronologia_timer()
    {
        var (o, _, s, v) = await OpenSectionAsync<TimerSectionViewModel, TimerSectionView>(e => e.Timer, "SegQa", HabitType.Counter);
        try
        {
            var timer = o.Vm.Workspace.ActiveSubjectTab!.Screen.TimerControl;
            await s.AddSegmentCommand.ExecuteAsync(null);   // prima: nessun segmento, la modalita' Sessione sarebbe rifiutata
            Named<CheckBox>(v, "IntegratedBox").IsChecked = true;
            Named<ComboBox>(v, "ModeBox").SelectedItem = TimerMode.Session;
            await UntilAsync(() => timer.Mode == TimerMode.Session && timer.Segments.Count == 1);
            await s.AddSegmentCommand.ExecuteAsync(null);
            await UntilAsync(() => timer.Segments.Count == 2);
            await s.RemoveSegmentCommand.ExecuteAsync(s.Segments[0]);
            await UntilAsync(() => timer.Segments.Count == 1);
        }
        finally { o.Window.Close(); }
    }

    /// <summary>DSK-117: il tag appena messo non compariva nel menu «Tag» della Home finché non si riapriva l'app.</summary>
    [AvaloniaFact]
    public async Task A_new_tag_is_at_once_among_the_filters_of_the_home()
    {
        var name = $"casa{Guid.NewGuid():N}"[..12];
        var (o, _, s, _) = await OpenSectionAsync<TagsSectionViewModel, TagsSectionView>(e => e.Tags, "TagHome", HabitType.Action);
        try
        {
            s.NewTag = name;
            await s.AddTagCommand.ExecuteAsync(null);
            await UntilAsync(() => o.Vm.Home.TagOptions.Any(t => t.Name == name));
        }
        finally { o.Window.Close(); }
    }

    [AvaloniaFact]
    public async Task With_every_section_open_at_320_px_nothing_extends_past_the_column_and_the_status_stays_visible()
    {
        foreach (var type in new[] { HabitType.Counter, HabitType.State })
        {
            var id = await CreateAsync($"A8-{Guid.NewGuid():N}", NodeType.Habit, type);
            await AddMetricAsync(id, MetricType.Seconds);
            await InScope(sp => sp.GetRequiredService<ITagService>()
                .CreateAsync(new Tag { Id = Guid.NewGuid(), Name = $"{Guid.NewGuid():N}-tag-con-un-nome-molto-lungo-" + new string('x', 120) }).AsTask());
            var o = await OpenAsync(id);
            try
            {
                o.Window.Width = 600;   // due colonne da 320 non entrano: Configura resta a 320 (decisione 6, A8)
                var pane = await OpenConfiguraAsync(o);
                var editor = o.Vm.Workspace.ActiveSubjectTab!.Screen.Editor;
                var sections = editor.Sections.Where(sec => sec.IsVisible).ToList();
                sections.Should().HaveCountGreaterThan(8);
                foreach (var sec in sections) sec.IsExpanded = true;
                if (type == HabitType.Counter)   // tutto ciò che una scelta fa comparire
                {
                    await editor.Timer.AddSegmentCommand.ExecuteAsync(null);
                    editor.Timer.HasIntegratedTimer = true;
                    editor.Timer.TimerMode = TimerMode.Session;
                    editor.Goal.Period = GoalPeriodChoice.Dates;
                }
                PrivateDbHost.Pump();
                o.Window.UpdateLayout();
                PrivateDbHost.Pump();

                pane.Bounds.Width.Should().BeApproximately(320, 1, "la colonna Configura e' al suo minimo");
                var edge = pane.Bounds.Width + 0.5;
                var offenders = pane.GetVisualDescendants().OfType<Control>()
                    .Where(c => c.IsEffectivelyVisible && c.Bounds.Width > 0)
                    .Where(c => !c.GetVisualAncestors().Any(a => a is TextBox) && c is not ScrollViewer)
                    .Where(c => c.TranslatePoint(new Point(c.Bounds.Width, 0), pane)!.Value.X > edge)
                    .Select(c => $"{c.GetType().Name}#{c.Name} right={c.TranslatePoint(new Point(c.Bounds.Width, 0), pane)!.Value.X:F0}")
                    .ToList();
                offenders.Should().BeEmpty($"A8: con {sections.Count} sezioni aperte ({type}) nessun controllo esce dal bordo destro");

                // A12: con le sezioni vere aperte, lo stato resta fuori dallo scorrimento e in vista.
                var scroll = Named<ScrollViewer>(pane, "SectionsScroll");
                scroll.Extent.Height.Should().BeGreaterThan(scroll.Viewport.Height, "le sezioni aperte scorrono");
                scroll.ScrollToEnd();
                PrivateDbHost.Pump();
                var status = Named<TextBlock>(pane, "StatusText");
                status.GetVisualAncestors().Should().NotContain(scroll);
                status.IsEffectivelyVisible.Should().BeTrue();
                var bottom = status.TranslatePoint(new Point(0, status.Bounds.Height), pane)!.Value.Y;
                bottom.Should().BeLessThanOrEqualTo(pane.Bounds.Height + 0.5).And.BeGreaterThan(pane.Bounds.Height - 40);
            }
            finally { o.Window.Close(); }
        }
    }
}
