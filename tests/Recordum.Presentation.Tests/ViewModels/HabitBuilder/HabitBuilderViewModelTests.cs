using System.Globalization;
using System.Text.Json;
using FluentAssertions;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Enums;
using Recordum.Presentation.Resources;
using Recordum.Presentation.Services;
using Recordum.Presentation.Tests.Fixtures;
using Recordum.Presentation.ViewModels.Goals;
using Recordum.Presentation.ViewModels.HabitBuilder;
using Recordum.Presentation.ViewModels.HabitBuilder.Preview;
using Xunit;

namespace Recordum.Presentation.Tests.ViewModels.HabitBuilder;

[Collection(ProcessGlobalCultureCollection.Name)]
public class HabitBuilderViewModelTests : IDisposable
{
    private readonly CultureInfo? _previousCulture = Strings.Culture;

    // I segmenti di partenza nascono nella lingua dell'app ("Work"/"Lavoro"): senza fissarla queste prove passavano solo in inglese.
    public HabitBuilderViewModelTests() => Strings.Culture = CultureInfo.GetCultureInfo("en-US");

    public void Dispose() => Strings.Culture = _previousCulture;

    private static HabitBuilderViewModel NewSut(
        IComposedHabitService? composed = null,
        IHabitTemplateService? templates = null,
        IReferenceDataQueryService? refData = null,
        IRecentColorStore? recentColors = null)
    {
        var settings = new FakeAppSettingService();
        return new(composed ?? new FakeComposedHabitService(), templates ?? new FakeHabitTemplateService(),
               refData ?? new FakeReferenceData(), new FakeClock(),
               recentColors ?? new RecentColorStore(settings),
               new FavoriteColorStore(settings),
               new FakeScreenColorPicker());
    }

    // Alias for plan compatibility — same as NewSut()
    private static HabitBuilderViewModel CreateVm() => NewSut();

    [Fact]
    public async Task HasUnsavedEdits_follows_what_the_user_changed_after_MarkPristine()
    {
        // TEL5-21: l'Indietro del telefono chiede conferma solo se c'e' qualcosa da perdere.
        var sut = NewSut();
        await sut.InitializeAsync();
        sut.MarkPristine();
        sut.HasUnsavedEdits.Should().BeFalse();

        sut.Name = "Corsa";
        sut.HasUnsavedEdits.Should().BeTrue();

        sut.Name = "  ";
        sut.HasUnsavedEdits.Should().BeFalse("un nome di soli spazi non e' un nome");

        sut.Description = "al parco";
        sut.HasUnsavedEdits.Should().BeTrue();
        sut.Description = null;

        sut.Color = "#123456";
        sut.HasUnsavedEdits.Should().BeTrue();
    }

    [Fact]
    public async Task HasUnsavedEdits_is_false_once_the_habit_is_created()
    {
        var sut = NewSut();
        await sut.InitializeAsync();
        sut.MarkPristine();
        sut.Name = "Corsa";

        await sut.LaunchCommand.ExecuteAsync(null);

        sut.CreatedHabitNodeId.Should().NotBeNull();
        sut.HasUnsavedEdits.Should().BeFalse();
    }

    [Fact]
    public async Task InitializeAsync_loads_recent_colors()
    {
        var store = new RecentColorStore(new FakeAppSettingService());
        await store.AddAsync("#123456");
        var sut = NewSut(recentColors: store);

        await sut.InitializeAsync();

        sut.RecentColors.Should().Contain("#123456");
    }

    [Fact]
    public async Task Launch_records_the_picked_color_as_recent()
    {
        var settings = new FakeAppSettingService();
        var store = new RecentColorStore(settings);
        var sut = NewSut(recentColors: store);
        sut.Name = "Corsa";
        sut.Color = "#abcdef";
        // Use Quantity without unit (now launchable per spec §3.1)
        sut.AddFieldCommand.Execute(FieldNature.Quantity);

        await sut.LaunchCommand.ExecuteAsync(null);

        (await store.GetAsync()).Should().Contain("#abcdef");
    }

    [Fact]
    public async Task Launch_called_twice_creates_a_single_habit()
    {
        // Review Focus 3 (F2b): ExecuteAsync does not consult CanExecute, so a double click that reaches the
        // command twice (in flight, or after the first succeeded) must not create a second habit.
        var composed = new CountingComposedHabitService();
        var sut = NewSut(composed: composed);
        sut.Name = "Corsa";

        await Task.WhenAll(sut.LaunchCommand.ExecuteAsync(null), sut.LaunchCommand.ExecuteAsync(null));
        await sut.LaunchCommand.ExecuteAsync(null);

        composed.Calls.Should().Be(1);
        sut.CreatedHabitNodeId.Should().NotBeNull();
    }

    private sealed class CountingComposedHabitService : IComposedHabitService
    {
        public int Calls { get; private set; }

        public async ValueTask<Guid> CreateComposedHabitAsync(ComposedHabitRequest request, CancellationToken ct = default)
        {
            Calls++;
            await Task.Yield();   // l'altra chiamata entra mentre questa e' ancora in volo
            return request.Node.Id;
        }
    }

    [Fact]
    public async Task Launch_does_not_crash_when_recording_recent_color_fails()
    {
        // Recording the picked color is a best-effort MRU side effect; a transient DB hiccup there
        // must not crash the app or undo the habit that was already created. Regression for B-dbLock.
        var fake = new FakeComposedHabitService();
        var sut = NewSut(composed: fake, recentColors: new ThrowingRecentColorStore());
        sut.Name = "Corsa";
        sut.AddFieldCommand.Execute(FieldNature.Quantity);

        await sut.LaunchCommand.ExecuteAsync(null); // must not throw

        sut.CreatedHabitNodeId.Should().Be(fake.LastRequest!.Node.Id);
    }

    private sealed class ThrowingRecentColorStore : IRecentColorStore
    {
        public ValueTask<IReadOnlyList<string>> GetAsync(CancellationToken ct = default)
            => ValueTask.FromResult<IReadOnlyList<string>>([]);
        public ValueTask AddAsync(string hex, CancellationToken ct = default)
            => throw new InvalidOperationException("database is locked");
    }

    [Fact]
    public void Counter_block_derives_counter_and_locks_palette()
    {
        var vm = CreateVm();
        vm.FieldsAllowed.Should().BeTrue(); // palette enabled on an empty canvas
        vm.CountsOccurrences = true;
        vm.DerivedType.Should().Be(HabitType.Counter);
        vm.CanAddField(FieldNature.Quantity).Should().BeFalse();
        vm.FieldsAllowed.Should().BeFalse(); // bare counter disables the field palette
        vm.Preview!.Recording.Kind.Should().Be(RecordingPreviewKind.Tap);

        vm.CountsOccurrences = false;
        vm.FieldsAllowed.Should().BeTrue(); // re-enabled when the tally block is cleared
    }

    [Fact]
    public void Adding_fields_makes_a_counter_with_series_preview_without_the_tally_block()
    {
        var vm = CreateVm();
        vm.AddFieldCommand.Execute(FieldNature.Quantity);
        vm.AddFieldCommand.Execute(FieldNature.Time);

        vm.Fields.Should().HaveCount(2);               // multiple blocks coexist
        vm.DerivedType.Should().Be(HabitType.Counter); // auto-derived, no tally checkbox needed
        vm.Preview!.Recording.Kind.Should().Be(RecordingPreviewKind.Fields); // rows, not the +1 mock
        vm.Preview.Recording.Fields.Should().HaveCount(2);
    }

    [Fact]
    public void Abstinence_derives_resistance()
    {
        var vm = CreateVm();
        vm.Abstinence = true;
        vm.DerivedType.Should().Be(HabitType.Resistance);

        vm.AddFieldCommand.Execute(FieldNature.Quantity);
        vm.Fields.Should().BeEmpty("da quanto va avanti sta da solo");
        vm.Abstinence = false;
        vm.AddFieldCommand.Execute(FieldNature.Quantity);
        vm.CanEnableAbstinence.Should().BeFalse();
    }

    [Fact]
    public void Quantity_without_unit_is_integer_and_launchable()
    {
        var vm = CreateVm();
        vm.Name = "Lettura";
        vm.AddFieldCommand.Execute(FieldNature.Quantity);
        vm.CanLaunch.Should().BeTrue(); // unità opzionale (spec §3.1)
        vm.Fields[0].MetricType.Should().Be(MetricType.Integer);
        vm.Fields[0].UnitOfMeasureId = Guid.NewGuid();
        vm.Fields[0].MetricType.Should().Be(MetricType.Decimal);
    }

    [Fact]
    public void Counter_with_fields_previews_a_measured_recording()
    {
        var vm = CreateVm();
        vm.AddFieldCommand.Execute(FieldNature.Quantity);
        vm.Preview!.Recording.Kind.Should().Be(RecordingPreviewKind.Fields);
        vm.Preview.Recording.Fields.Should().HaveCount(1);
    }

    [Fact]
    public async Task SaveAsTemplate_sets_saved_feedback_then_clears_on_change()
    {
        var sut = NewSut();
        sut.Name = "Flessioni";
        sut.AddFieldCommand.Execute(FieldNature.Quantity);
        sut.TemplateSaved.Should().BeFalse();

        await sut.SaveAsTemplateCommand.ExecuteAsync(null);
        sut.TemplateSaved.Should().BeTrue();

        sut.Name = "Flessioni avanti"; // any edit invalidates the "saved" badge
        sut.TemplateSaved.Should().BeFalse();
    }

    [Fact]
    public async Task SaveAsTemplate_is_blocked_while_a_time_field_has_no_unit()
    {
        // R7: a template is a saved composition, and InstantiateAsync materialises it with no gate of
        // its own. Saving one the builder itself refuses to launch just moves the malformed object
        // downstream, where it becomes a habit with a unit-less duration — the very thing CanLaunch
        // exists to prevent. The guard is inside the method too, not only on CanExecute, because
        // ExecuteAsync does not consult CanExecute.
        var fakeTemplates = new FakeHabitTemplateService();
        var sut = NewSut(templates: fakeTemplates);
        await sut.InitializeAsync();
        sut.Name = "Meditazione";
        sut.AddFieldCommand.Execute(FieldNature.Time);

        sut.SaveAsTemplateCommand.CanExecute(null).Should().BeFalse();
        await sut.SaveAsTemplateCommand.ExecuteAsync(null);
        fakeTemplates.Created.Should().BeEmpty();

        sut.Fields[0].UnitOfMeasureId = sut.AvailableTimeUnits.Single(u => u.Code == "minutes").Id;

        sut.SaveAsTemplateCommand.CanExecute(null).Should().BeTrue();
        await sut.SaveAsTemplateCommand.ExecuteAsync(null);
        fakeTemplates.Created.Should().ContainSingle();
    }

    [Fact]
    public void Text_field_blocks_count_and_makes_journal()
    {
        var sut = NewSut();
        sut.AddFieldCommand.Execute(FieldNature.Text);
        sut.CanAddField(FieldNature.Count).Should().BeFalse();
        sut.DerivedType.Should().Be(HabitType.Journal);
    }

    [Fact]
    public async Task Launch_persists_via_composed_service_with_derived_type()
    {
        var fake = new FakeComposedHabitService();
        var sut = NewSut(composed: fake);
        sut.Name = "Bevi acqua";
        sut.AddFieldCommand.Execute(FieldNature.Quantity);
        // Quantity does NOT require unit for CanLaunch (spec §3.1) — launch without setting unit

        await sut.LaunchCommand.ExecuteAsync(null);

        fake.LastRequest.Should().NotBeNull();
        fake.LastRequest!.Node.HabitType.Should().Be(HabitType.Counter);
        fake.LastRequest.Metrics.Should().ContainSingle();
        sut.CreatedHabitNodeId.Should().Be(fake.LastRequest.Node.Id);
    }

    [Fact]
    public async Task Launch_includes_default_config_with_correct_habit_node_id()
    {
        var fake = new FakeComposedHabitService();
        var sut = NewSut(composed: fake);
        sut.Name = "Test Habit";
        sut.AddFieldCommand.Execute(FieldNature.Quantity);

        await sut.LaunchCommand.ExecuteAsync(null);

        fake.LastRequest.Should().NotBeNull();
        fake.LastRequest!.Config.Should().NotBeNull();
        fake.LastRequest.Config!.HabitNodeId.Should().Be(fake.LastRequest.Node.Id);
    }

    [Fact]
    public async Task SaveAsTemplate_creates_custom_template_with_roundtrippable_payload()
    {
        var previousCulture = Strings.Culture;
        try
        {
            Strings.Culture = System.Globalization.CultureInfo.GetCultureInfo("it-IT");
            var fakeTemplates = new FakeHabitTemplateService();
            var sut = NewSut(templates: fakeTemplates);
            sut.Name = "Flessioni";
            sut.AddFieldCommand.Execute(FieldNature.Quantity);

            await sut.SaveAsTemplateCommand.ExecuteAsync(null);

            var saved = fakeTemplates.Created.Single();
            saved.IsOfficial.Should().BeFalse();
            saved.Name.Should().Be("Flessioni");
            saved.PayloadJson.Should().NotBe("{}");

            // Round-trip: the payload must match the shape HabitTemplateService.InstantiateAsync reads
            // (snake_case keys: node.habit_type + metrics[].name/type). Quantity → Counter.
            using var doc = JsonDocument.Parse(saved.PayloadJson);
            var root = doc.RootElement;
            root.GetProperty("node").GetProperty("habit_type").GetString().Should().Be("Counter");
            var metrics = root.GetProperty("metrics");
            metrics.GetArrayLength().Should().Be(1);
            metrics[0].GetProperty("name").GetString().Should().Be(Strings.HabitBuilder_DefaultField_Quantity); // check via parsed JSON (not raw)
            metrics[0].GetProperty("type").GetString().Should().Be("Integer"); // no unit → Integer
        }
        finally
        {
            Strings.Culture = previousCulture;
        }
    }

    [Fact]
    public void Picking_a_unit_changes_metric_type_and_notifies_launch()
    {
        var sut = NewSut();
        sut.Name = "Bevi acqua";
        sut.AddFieldCommand.Execute(FieldNature.Quantity);
        sut.CanLaunch.Should().BeTrue(); // quantity without unit is now launchable
        var fired = false;
        sut.LaunchCommand.CanExecuteChanged += (_, _) => fired = true;

        sut.Fields[0].UnitOfMeasureId = Guid.NewGuid();

        // MetricType changes from Integer to Decimal when unit is set
        sut.Fields[0].MetricType.Should().Be(MetricType.Decimal);
        // CanExecuteChanged was fired (because OnFieldChanged is called)
        fired.Should().BeTrue();
    }

    [Fact]
    public void Picking_a_scale_re_enables_the_launch_command()
    {
        var sut = NewSut();
        sut.Name = "Umore";
        sut.AddFieldCommand.Execute(FieldNature.Scale);
        sut.CanLaunch.Should().BeFalse(); // scale still requires template
        var fired = false;
        sut.LaunchCommand.CanExecuteChanged += (_, _) => fired = true;

        sut.Fields[0].ScaleTemplateId = Guid.NewGuid();

        fired.Should().BeTrue();
        sut.LaunchCommand.CanExecute(null).Should().BeTrue();
    }

    [Fact]
    public void CanEnableCounter_is_false_when_fields_present()
    {
        var sut = NewSut();
        sut.AddFieldCommand.Execute(FieldNature.Quantity);

        sut.CanEnableCounter.Should().BeFalse();
    }

    [Fact]
    public void CanEnableAbstinence_is_false_when_text_field_present()
    {
        var sut = NewSut();
        sut.AddFieldCommand.Execute(FieldNature.Text);

        sut.CanEnableAbstinence.Should().BeFalse();
    }

    [Fact]
    public async Task InitializeAsync_loads_units_and_scales_for_pickers()
    {
        var refData = new FakeReferenceData();
        var sut = NewSut(refData: refData);

        await sut.InitializeAsync();

        sut.AvailableUnits.Skip(1).Should().BeEquivalentTo(refData.Units);
        sut.AvailableScales.Should().BeEquivalentTo(refData.Scales);
    }

    [Fact]
    public async Task The_first_choice_takes_the_unit_away()
    {
        var sut = await InitializedVmAsync();
        sut.AddFieldCommand.Execute(FieldNature.Quantity);
        var field = sut.Fields[0];
        field.UnitOfMeasureId = sut.AvailableUnits.Single(u => u.Code == "l").Id;
        field.MetricType.Should().Be(MetricType.Decimal);

        sut.AvailableUnits[0].Name.Should().Be(Recordum.Presentation.Resources.Strings.Unit_None);
        field.UnitOfMeasureId = sut.AvailableUnits[0].Id;
        field.UnitOfMeasureId.Should().BeNull();
        field.MetricType.Should().Be(MetricType.Integer);
        sut.AvailableTimeUnits.Should().NotContain(u => u.Id == Guid.Empty, "a un tempo l'unità serve");
    }

    [Fact]
    public async Task InitializeAsync_populates_time_units_subset()
    {
        var refData = new FakeReferenceData();
        var sut = NewSut(refData: refData);

        await sut.InitializeAsync();

        sut.AvailableTimeUnits.Select(u => u.Code)
            .Should().BeEquivalentTo(new[] { "hours", "minutes", "seconds" });
    }

    [Fact]
    public async Task Launch_persists_picked_time_unit_on_the_metric()
    {
        var refData = new FakeReferenceData();
        var fake = new FakeComposedHabitService();
        var sut = NewSut(composed: fake, refData: refData);
        await sut.InitializeAsync();
        sut.Name = "Meditazione";
        sut.AddFieldCommand.Execute(FieldNature.Time);
        var minutes = sut.AvailableTimeUnits.Single(u => u.Code == "minutes");
        sut.Fields[0].UnitOfMeasureId = minutes.Id;

        await sut.LaunchCommand.ExecuteAsync(null);

        fake.LastRequest!.Metrics.Single().UnitOfMeasureId.Should().Be(minutes.Id);
    }

    [Fact]
    public async Task Template_payload_writes_unit_code_for_quantity_field()
    {
        var refData = new FakeReferenceData();
        var fakeTemplates = new FakeHabitTemplateService();
        var sut = NewSut(templates: fakeTemplates, refData: refData);
        await sut.InitializeAsync();
        sut.Name = "Bevi acqua";
        sut.AddFieldCommand.Execute(FieldNature.Quantity);
        sut.Fields[0].UnitOfMeasureId = refData.Units[0].Id;

        await sut.SaveAsTemplateCommand.ExecuteAsync(null);

        var saved = fakeTemplates.Created.Single();
        using var doc = JsonDocument.Parse(saved.PayloadJson);
        var metric = doc.RootElement.GetProperty("metrics")[0];
        metric.GetProperty("unit").GetString().Should().Be(refData.Units[0].Code);
    }

    [Fact]
    public async Task Template_payload_writes_scale_code_for_scale_field()
    {
        var refData = new FakeReferenceData();
        var fakeTemplates = new FakeHabitTemplateService();
        var sut = NewSut(templates: fakeTemplates, refData: refData);
        await sut.InitializeAsync();
        sut.Name = "Umore";
        sut.AddFieldCommand.Execute(FieldNature.Scale);
        sut.Fields[0].ScaleTemplateId = refData.Scales[0].Id;

        await sut.SaveAsTemplateCommand.ExecuteAsync(null);

        var saved = fakeTemplates.Created.Single();
        using var doc = JsonDocument.Parse(saved.PayloadJson);
        var metric = doc.RootElement.GetProperty("metrics")[0];
        metric.GetProperty("scale_code").GetString().Should().Be(refData.Scales[0].Code);
    }

    [Fact]
    public void Repeatable_flows_into_the_launched_config_and_template_payload()
    {
        var vm = CreateVm();
        vm.Name = "Sonno";
        vm.Repeatable = true;

        var request = vm.BuildRequestForTest();
        request.Config!.Repeatable.Should().BeTrue();
    }

    [Fact]
    public async Task Repeatable_writes_into_the_template_payload_when_true()
    {
        // Updated by Task 3 (wave 2.4): this test used to assert a root-level "repeatable" key, which
        // is exactly the pre-existing bug the task fixes — HabitTemplateService only ever read
        // config.repeatable, so a template saved under the old shape silently lost the flag on
        // re-instantiation. The assertion now matches the shape the service actually reads.
        var fakeTemplates = new FakeHabitTemplateService();
        var sut = NewSut(templates: fakeTemplates);
        sut.Name = "Sonno";
        sut.AddFieldCommand.Execute(FieldNature.Quantity);
        sut.Repeatable = true;

        await sut.SaveAsTemplateCommand.ExecuteAsync(null);

        var saved = fakeTemplates.Created.Single();
        using var doc = JsonDocument.Parse(saved.PayloadJson);
        doc.RootElement.GetProperty("config").GetProperty("repeatable").GetBoolean().Should().BeTrue();
    }

    [Fact]
    public async Task SaveAsTemplate_nests_repeatable_under_config_so_instantiation_reads_it()
    {
        var fakeTemplates = new FakeHabitTemplateService();
        var sut = NewSut(templates: fakeTemplates);
        sut.Name = "Sonno";
        sut.CountsOccurrences = true;
        sut.Repeatable = true;

        await sut.SaveAsTemplateCommand.ExecuteAsync(null);

        var json = fakeTemplates.Created.Single().PayloadJson;
        using var doc = JsonDocument.Parse(json);
        doc.RootElement.GetProperty("config").GetProperty("repeatable").GetBoolean().Should().BeTrue();
        doc.RootElement.TryGetProperty("repeatable", out _).Should().BeFalse("il servizio legge solo config.repeatable");
    }

    [Fact]
    public async Task SaveAsTemplate_writes_the_journal_gesture_for_a_journal_composition()
    {
        var fakeTemplates = new FakeHabitTemplateService();
        var sut = NewSut(templates: fakeTemplates);
        sut.Name = "Diario alimentare";
        sut.AddFieldCommand.Execute(FieldNature.Text);          // una composizione di solo testo -> Journal
        sut.JournalGesture = JournalPrimaryGesture.QuickNote;

        await sut.SaveAsTemplateCommand.ExecuteAsync(null);

        var json = fakeTemplates.Created.Single().PayloadJson;
        using var doc = JsonDocument.Parse(json);
        doc.RootElement.GetProperty("ui_prefs").GetProperty("journal_gesture").GetString().Should().Be("QuickNote");
    }

    [Fact]
    public async Task SaveAsTemplate_sets_saved_feedback_then_clears_on_journal_gesture_change()
    {
        // JournalGesture writes into ui_prefs (a real payload field), so it must invalidate the
        // "Saved" badge on change just like Repeatable/Color/Icon do — otherwise the badge lies
        // about a composition that no longer matches what was saved.
        var sut = NewSut();
        sut.Name = "Diario alimentare";
        sut.AddFieldCommand.Execute(FieldNature.Text); // -> Journal
        sut.JournalGesture = JournalPrimaryGesture.QuickNote;

        await sut.SaveAsTemplateCommand.ExecuteAsync(null);
        sut.TemplateSaved.Should().BeTrue();

        sut.JournalGesture = JournalPrimaryGesture.Diary;
        sut.TemplateSaved.Should().BeFalse();
    }

    [Fact]
    public async Task Launch_applies_the_journal_gesture_to_the_created_habit()
    {
        // I3: the gesture knob previously only ever flowed into a SAVED TEMPLATE's payload — Lancia
        // itself ignored it, so composing a text-only habit, picking "Quick note with photo" and
        // clicking Lancia still produced the Markdown editor. It now travels INSIDE the request
        // (W24-R1) instead of being written after the dialog has already closed; that the service then
        // persists it is covered on the Data side (ComposedHabitServiceTests) and end to end by
        // BuilderTemplateRoundTripE2ETests.
        var fake = new FakeComposedHabitService();
        var sut = NewSut(composed: fake);
        sut.Name = "Diario alimentare";
        sut.AddFieldCommand.Execute(FieldNature.Text); // -> Journal
        sut.JournalGesture = JournalPrimaryGesture.QuickNote;

        await sut.LaunchCommand.ExecuteAsync(null);

        sut.CreatedHabitNodeId.Should().NotBeNull();
        fake.LastRequest!.UiPrefs!.JournalGesture.Should().Be(JournalPrimaryGesture.QuickNote);
    }

    [Fact]
    public async Task Launch_does_not_touch_ui_prefs_for_a_non_journal_habit()
    {
        // A habit that declares no presentation preference must leave ui_prefs_json NULL, i.e. "use
        // the type's default" (governance §6) — the request carries no UiPrefs at all rather than an
        // empty object that would still be serialized onto the node.
        var fake = new FakeComposedHabitService();
        var sut = NewSut(composed: fake);
        sut.Name = "Bevi acqua";
        sut.AddFieldCommand.Execute(FieldNature.Quantity); // -> Counter

        await sut.LaunchCommand.ExecuteAsync(null);

        fake.LastRequest!.UiPrefs.Should().BeNull();
    }

    [Fact]
    public void Journal_gesture_knob_is_offered_only_for_journal_compositions()
    {
        var sut = CreateVm();
        sut.CountsOccurrences = true;               // -> Counter
        sut.ShowJournalGesture.Should().BeFalse();

        sut.CountsOccurrences = false;
        sut.AddFieldCommand.Execute(FieldNature.Text);             // -> Journal
        sut.ShowJournalGesture.Should().BeTrue();
    }

    [Fact]
    public async Task Repeatable_is_omitted_from_the_template_payload_when_false()
    {
        // Byte-stability: old payloads (saved before this task) must round-trip unchanged —
        // Repeatable defaults false and WhenWritingNull drops it, same as CountsOccurrences.
        var fakeTemplates = new FakeHabitTemplateService();
        var sut = NewSut(templates: fakeTemplates);
        sut.Name = "Sonno";
        sut.AddFieldCommand.Execute(FieldNature.Quantity);

        await sut.SaveAsTemplateCommand.ExecuteAsync(null);

        var saved = fakeTemplates.Created.Single();
        using var doc = JsonDocument.Parse(saved.PayloadJson);
        doc.RootElement.TryGetProperty("repeatable", out _).Should().BeFalse();
    }

    [Fact]
    public void A_time_field_without_a_unit_blocks_launch()
    {
        // A duration with no unit has nothing to render its totals in: the day total, the goal and
        // the export all fall back to raw seconds. The unit is required at creation, mirroring the
        // rule a Scale field already enforces.
        var sut = NewSut();
        sut.Name = "Meditazione";
        sut.AddFieldCommand.Execute(FieldNature.Time);

        sut.CanLaunch.Should().BeFalse();
    }

    [Fact]
    public void Schedule_brick_writes_specific_days_into_the_launched_config()
    {
        // Onda 2.5 T3: the Schedule brick is a view over the draft, applied by BuildConfig — this
        // is the host-side half of ScheduleBrickViewModelTests.ApplyTo_writes_specific_days_...
        var vm = CreateVm();
        vm.Name = "Allenamento";
        vm.Schedule.ScheduleType = ScheduleType.SpecificDays;
        vm.Schedule.Days.Single(d => d.DayKey == "Mon").IsSelected = true;
        vm.Schedule.Days.Single(d => d.DayKey == "Fri").IsSelected = true;

        var request = vm.BuildRequestForTest();

        request.Config!.ScheduleDaysJson.Should().Be("[\"Mon\",\"Fri\"]");
    }

    [Fact]
    public async Task Schedule_brick_changes_clear_the_saved_template_badge()
    {
        // Onda 2.5 T3: HabitBuilderViewModel wires Schedule.Changed => TemplateSaved = false in its
        // constructor — this is a task constraint (BuildConfig applies Schedule to the launched
        // HabitConfig) with no dedicated test of its own until now, same as the other draft-mutation
        // sites already covered above (Name/Repeatable/JournalGesture).
        var fakeTemplates = new FakeHabitTemplateService();
        var sut = NewSut(templates: fakeTemplates);
        sut.Name = "Meditazione";
        sut.AddFieldCommand.Execute(FieldNature.Quantity);

        await sut.SaveAsTemplateCommand.ExecuteAsync(null);
        sut.TemplateSaved.Should().BeTrue();

        sut.Schedule.StreakRecovery = StreakRecovery.None;

        sut.TemplateSaved.Should().BeFalse();
    }

    [Fact]
    public void GoalBrick_becomes_available_for_a_quantity_field_counter()
    {
        // Onda 2.5 T4: IsAvailable = DerivedType == Counter, recalculated by Recompute().
        var sut = CreateVm();
        sut.GoalBrick.IsAvailable.Should().BeFalse(); // empty canvas -> Action, not yet available

        sut.AddFieldCommand.Execute(FieldNature.Quantity);

        sut.DerivedType.Should().Be(HabitType.Counter);
        sut.GoalBrick.IsAvailable.Should().BeTrue();
    }

    [Fact]
    public void GoalBrick_is_available_for_a_bare_tap_counter()
    {
        // Water intake precedent: a tap counter (CountsOccurrences) has no metric field of its own
        // but is still a Counter, and can still carry a goal.
        var sut = CreateVm();
        sut.CountsOccurrences = true;

        sut.GoalBrick.IsAvailable.Should().BeTrue();
    }

    [Fact]
    public void GoalBrick_is_forced_off_when_the_composition_stops_supporting_it()
    {
        // The brick switches itself off (never an orphaned goal in the draft) when the composition
        // no longer derives Counter — e.g. switching the tap counter to Abstinence.
        var sut = CreateVm();
        sut.CountsOccurrences = true; // -> Counter, tap counter
        sut.GoalBrick.HasGoal = true;
        sut.GoalBrick.Target = 3m;

        sut.CountsOccurrences = false;
        sut.Abstinence = true; // -> Resistance

        sut.DerivedType.Should().Be(HabitType.Resistance);
        sut.GoalBrick.IsAvailable.Should().BeFalse();
        sut.GoalBrick.HasGoal.Should().BeFalse();
    }

    [Fact]
    public void An_incomplete_goal_blocks_CanLaunch()
    {
        var sut = CreateVm();
        sut.Name = "Bevi acqua";
        sut.AddFieldCommand.Execute(FieldNature.Quantity);
        sut.GoalBrick.HasGoal = true; // target left null

        sut.CanLaunch.Should().BeFalse();

        sut.GoalBrick.Target = 2m;
        sut.CanLaunch.Should().BeTrue();

        sut.GoalBrick.Target = 0m; // not positive -> still blocked
        sut.CanLaunch.Should().BeFalse();
    }

    [Fact]
    public async Task Launch_is_blocked_internally_when_the_goal_is_incomplete()
    {
        // ExecuteAsync does not consult CanExecute (R7 precedent) — the guard must live inside
        // LaunchAsync too, not only on the greyed-out button.
        var fake = new FakeComposedHabitService();
        var sut = NewSut(composed: fake);
        sut.Name = "Bevi acqua";
        sut.AddFieldCommand.Execute(FieldNature.Quantity);
        sut.GoalBrick.HasGoal = true;

        await sut.LaunchCommand.ExecuteAsync(null);

        fake.LastRequest.Should().BeNull();
        sut.CreatedHabitNodeId.Should().BeNull();
    }

    [Fact]
    public async Task Launch_persists_a_complete_goal_bound_to_the_habit_name_and_first_metric()
    {
        var fake = new FakeComposedHabitService();
        var sut = NewSut(composed: fake);
        sut.Name = "Bevi acqua";
        sut.AddFieldCommand.Execute(FieldNature.Quantity);
        sut.GoalBrick.HasGoal = true;
        sut.GoalBrick.Target = 2m;

        await sut.LaunchCommand.ExecuteAsync(null);

        fake.LastRequest.Should().NotBeNull();
        fake.LastRequest!.Goal.Should().NotBeNull();
        fake.LastRequest.Goal!.Name.Should().Be("Bevi acqua");
        fake.LastRequest.Goal.HabitNodeId.Should().Be(fake.LastRequest.Node.Id);
        fake.LastRequest.Goal.ElementId.Should().Be(fake.LastRequest.Metrics.Single().Id);
        fake.LastRequest.Goal.TargetValue.Should().Be(2m);
    }

    /// <summary>Contava il primo campo qualunque fosse: di «peso» o «fatica» il totale di un giorno non vuol dire niente.</summary>
    [Fact]
    public async Task The_goal_counts_the_first_field_that_adds_up()
    {
        var fake = new FakeComposedHabitService();
        var sut = NewSut(composed: fake);
        await sut.InitializeAsync();
        sut.Name = "Panca";
        sut.AddFieldCommand.Execute(FieldNature.Scale);
        sut.Fields[0].ScaleTemplateId = sut.AvailableScales[0].Id;
        sut.AddFieldCommand.Execute(FieldNature.Quantity);
        sut.Fields[1].Name = "Ripetizioni";
        sut.GoalBrick.HasGoal = true;
        sut.GoalBrick.Target = 30m;
        sut.GoalBrick.TargetUnit.Should().Be("Ripetizioni");

        await sut.LaunchCommand.ExecuteAsync(null);
        fake.LastRequest!.Goal!.ElementId.Should().Be(fake.LastRequest.Metrics[1].Id);
    }

    [Fact]
    public void Without_a_field_that_adds_up_the_goal_counts_the_times()
    {
        var sut = CreateVm();
        sut.Name = "Bevi acqua";
        sut.CountsOccurrences = true;
        sut.GoalBrick.HasGoal = true;
        sut.GoalBrick.Target = 8m;
        sut.GoalBrick.TargetUnit.Should().Be(Recordum.Presentation.Resources.Strings.Editor_Goal_Time_Many);
        sut.BuildRequestForTest().Goal!.ElementId.Should().BeNull();
    }

    /// <summary>Come in Configura: «a intervalli» senza un segmento non ha niente da scorrere.</summary>
    [Fact]
    public void Intervals_need_a_segment_and_say_so()
    {
        var sut = CreateVm();
        sut.Name = "Tabata";
        sut.AddFieldCommand.Execute(FieldNature.Quantity);
        sut.SessionBrick.HasSession = true;
        sut.CanLaunch.Should().BeTrue("nasce con Lavoro e Riposo");
        foreach (var s in sut.SessionBrick.Segments) s.Name = " ";
        sut.CanLaunch.Should().BeFalse();
        sut.LaunchBlockedReason.Should().Be(Recordum.Presentation.Resources.Strings.Editor_Error_SessionRequiresSegment);
        sut.SessionBrick.Segments[0].Name = "Scatto";
        sut.CanLaunch.Should().BeTrue();
    }

    [Fact]
    public async Task Launch_omits_the_goal_when_the_brick_is_off()
    {
        var fake = new FakeComposedHabitService();
        var sut = NewSut(composed: fake);
        sut.Name = "Bevi acqua";
        sut.AddFieldCommand.Execute(FieldNature.Quantity);

        await sut.LaunchCommand.ExecuteAsync(null);

        fake.LastRequest!.Goal.Should().BeNull();
    }

    [Fact]
    public async Task GoalBrick_changes_clear_the_saved_template_badge_and_launch_state()
    {
        var fakeTemplates = new FakeHabitTemplateService();
        var sut = NewSut(templates: fakeTemplates);
        sut.Name = "Bevi acqua";
        sut.AddFieldCommand.Execute(FieldNature.Quantity);

        await sut.SaveAsTemplateCommand.ExecuteAsync(null);
        sut.TemplateSaved.Should().BeTrue();

        var fired = false;
        sut.LaunchCommand.CanExecuteChanged += (_, _) => fired = true;

        sut.GoalBrick.HasGoal = true;

        sut.TemplateSaved.Should().BeFalse();
        fired.Should().BeTrue(); // CanLaunch now depends on the (incomplete) goal
    }

    [Fact]
    public async Task Picking_a_time_unit_re_enables_the_launch_command()
    {
        var sut = NewSut();
        await sut.InitializeAsync();
        sut.Name = "Meditazione";
        sut.AddFieldCommand.Execute(FieldNature.Time);
        sut.CanLaunch.Should().BeFalse();
        var fired = false;
        sut.LaunchCommand.CanExecuteChanged += (_, _) => fired = true;

        sut.Fields[0].UnitOfMeasureId = sut.AvailableTimeUnits.Single(u => u.Code == "minutes").Id;

        fired.Should().BeTrue();
        sut.CanLaunch.Should().BeTrue();
        sut.LaunchCommand.CanExecute(null).Should().BeTrue();
    }

    [Fact]
    public void SessionBrick_is_available_for_a_quantity_field_counter_but_not_for_a_tap_counter()
    {
        // Onda 2.5 T5: IsAvailable = DerivedType == Counter && !CountsOccurrences — the session needs
        // fields to record per segment (Workout log is the precedent); a bare tap counter has none.
        var sut = CreateVm();
        sut.SessionBrick.IsAvailable.Should().BeFalse(); // empty canvas -> Action, not yet available

        sut.AddFieldCommand.Execute(FieldNature.Quantity);
        sut.SessionBrick.IsAvailable.Should().BeTrue();

        sut.RemoveFieldCommand.Execute(sut.Fields[0]);
        sut.CountsOccurrences = true; // bare tap counter -> still Counter, but no fields to segment
        sut.SessionBrick.IsAvailable.Should().BeFalse();
    }

    [Fact]
    public void SessionBrick_is_forced_off_when_the_composition_stops_supporting_it()
    {
        var sut = CreateVm();
        sut.AddFieldCommand.Execute(FieldNature.Quantity);
        sut.SessionBrick.HasSession = true;
        sut.SessionBrick.Segments.Should().NotBeEmpty();

        sut.RemoveFieldCommand.Execute(sut.Fields[0]);
        sut.Abstinence = true; // -> Resistance

        sut.DerivedType.Should().Be(HabitType.Resistance);
        sut.SessionBrick.IsAvailable.Should().BeFalse();
        sut.SessionBrick.HasSession.Should().BeFalse();
        sut.SessionBrick.Segments.Should().BeEmpty();
    }

    [Fact]
    public async Task Launch_persists_segments_and_timer_flags_when_the_session_brick_is_on()
    {
        var fake = new FakeComposedHabitService();
        var sut = NewSut(composed: fake);
        sut.Name = "Workout";
        sut.AddFieldCommand.Execute(FieldNature.Quantity);
        sut.SessionBrick.HasSession = true;

        await sut.LaunchCommand.ExecuteAsync(null);

        fake.LastRequest.Should().NotBeNull();
        fake.LastRequest!.Segments.Should().NotBeNull();
        fake.LastRequest.Segments!.Select(s => (s.Name, s.IsRest, s.SortOrder)).Should()
            .Equal(("Work", false, 0), ("Rest", true, 1));
        fake.LastRequest.Segments!.All(s => s.HabitNodeId == fake.LastRequest.Node.Id).Should().BeTrue();
        fake.LastRequest.Config!.HasIntegratedTimer.Should().BeTrue();
        fake.LastRequest.Config.TimerMode.Should().Be(TimerMode.Session);
        fake.LastRequest.Config.SessionBaseTimer.Should().BeTrue();
    }

    [Fact]
    public async Task Launch_omits_segments_and_timer_flags_when_the_session_brick_is_off()
    {
        var fake = new FakeComposedHabitService();
        var sut = NewSut(composed: fake);
        sut.Name = "Corsa";
        sut.AddFieldCommand.Execute(FieldNature.Quantity);

        await sut.LaunchCommand.ExecuteAsync(null);

        fake.LastRequest!.Segments.Should().BeNull();
        fake.LastRequest.Config!.HasIntegratedTimer.Should().BeFalse();
        fake.LastRequest.Config.TimerMode.Should().BeNull();
        fake.LastRequest.Config.SessionBaseTimer.Should().BeFalse();
    }

    // ===== Onda 2.5 T6 — serie nominate nel mattone Ripetibile =====

    [Fact]
    public void Series_labels_reach_the_config_as_a_json_array()
    {
        var sut = CreateVm();
        sut.AddFieldCommand.Execute(FieldNature.Quantity);
        sut.Repeatable = true;
        sut.AddSeriesLabelCommand.Execute(null);
        sut.SeriesLabels[0].Name = "Notte";
        sut.AddSeriesLabelCommand.Execute(null);
        sut.SeriesLabels[1].Name = "Riposino";

        sut.BuildRequestForTest().Config!.SeriesLabelsJson.Should().Be("""["Notte","Riposino"]""");
    }

    [Fact]
    public void Series_labels_are_null_when_none_are_named()
    {
        var sut = CreateVm();
        sut.AddFieldCommand.Execute(FieldNature.Quantity);
        sut.Repeatable = true;
        sut.AddSeriesLabelCommand.Execute(null); // added but left blank

        sut.BuildRequestForTest().Config!.SeriesLabelsJson.Should().BeNull();
    }

    [Fact]
    public void Series_labels_do_not_travel_without_the_repeatable_flag()
    {
        // The labels name the entries of a repeatable habit; on a non-repeatable one there is a single
        // entry a day and nothing to name, so they stay out of the config even if the list is filled.
        var sut = CreateVm();
        sut.AddFieldCommand.Execute(FieldNature.Quantity);
        sut.Repeatable = true;
        sut.AddSeriesLabelCommand.Execute(null);
        sut.SeriesLabels[0].Name = "Notte";
        sut.Repeatable = false;

        sut.BuildRequestForTest().Config!.SeriesLabelsJson.Should().BeNull();
    }

    [Fact]
    public void Blank_series_labels_are_dropped_and_names_are_trimmed()
    {
        var sut = CreateVm();
        sut.AddFieldCommand.Execute(FieldNature.Quantity);
        sut.Repeatable = true;
        sut.AddSeriesLabelCommand.Execute(null);
        sut.SeriesLabels[0].Name = "  Notte  ";
        sut.AddSeriesLabelCommand.Execute(null);
        sut.SeriesLabels[1].Name = "   ";

        sut.BuildRequestForTest().Config!.SeriesLabelsJson.Should().Be("""["Notte"]""");
    }

    [Fact]
    public void Removing_a_series_label_takes_it_out_of_the_config()
    {
        var sut = CreateVm();
        sut.AddFieldCommand.Execute(FieldNature.Quantity);
        sut.Repeatable = true;
        sut.AddSeriesLabelCommand.Execute(null);
        sut.SeriesLabels[0].Name = "Notte";
        sut.AddSeriesLabelCommand.Execute(null);
        sut.SeriesLabels[1].Name = "Riposino";

        sut.RemoveSeriesLabelCommand.Execute(sut.SeriesLabels[0]);

        sut.BuildRequestForTest().Config!.SeriesLabelsJson.Should().Be("""["Riposino"]""");
    }

    [Fact]
    public void Editing_a_series_label_clears_the_saved_template_badge()
    {
        var sut = CreateVm();
        sut.Repeatable = true;
        sut.AddSeriesLabelCommand.Execute(null);
        sut.TemplateSaved = true;

        sut.SeriesLabels[0].Name = "Notte";

        sut.TemplateSaved.Should().BeFalse();
    }

    [Fact]
    public void Adding_a_series_label_clears_the_saved_template_badge()
    {
        var sut = CreateVm();
        sut.Repeatable = true;
        sut.TemplateSaved = true;

        sut.AddSeriesLabelCommand.Execute(null);

        sut.TemplateSaved.Should().BeFalse();
    }

    // ===== Review di branch 2.5 — regressioni dei sei findings =====

    [Theory]
    [InlineData(ScheduleType.WeeklyX)]
    [InlineData(ScheduleType.EveryXDays)]
    public void A_numeric_schedule_without_its_number_cannot_launch(ScheduleType type)
    {
        // F2: ComposedHabitService scrive la config direttamente sul DbSet, saltando
        // ValidateCrossFields — il builder era l'unico writer senza guard, e creava abitudini che
        // ogni modifica successiva in Configura (e ogni istanziazione da template) faceva esplodere.
        var sut = CreateVm();
        sut.Name = "Palestra";
        sut.AddFieldCommand.Execute(FieldNature.Quantity);
        sut.CanLaunch.Should().BeTrue();

        sut.Schedule.ScheduleType = type;

        sut.CanLaunch.Should().BeFalse("il numero manca");
        sut.LaunchCommand.CanExecute(null).Should().BeFalse();

        if (type == ScheduleType.WeeklyX) sut.Schedule.WeeklyTarget = 0;
        else sut.Schedule.EveryXDays = 0;
        sut.CanLaunch.Should().BeFalse("zero non è un programma valido");

        if (type == ScheduleType.WeeklyX) sut.Schedule.WeeklyTarget = 3;
        else sut.Schedule.EveryXDays = 3;
        sut.CanLaunch.Should().BeTrue();
    }

    [Fact]
    public void Specific_days_with_no_day_ticked_cannot_launch()
    {
        // F3: il fallimento più silenzioso dei tre — nessuna eccezione, ma
        // ScheduleEvaluator.MatchesDayMask(null) è false per ogni data: l'abitudine non scade mai e
        // la streak resta a zero per sempre.
        var sut = CreateVm();
        sut.Name = "Palestra";
        sut.AddFieldCommand.Execute(FieldNature.Quantity);

        sut.Schedule.ScheduleType = ScheduleType.SpecificDays;
        sut.CanLaunch.Should().BeFalse();

        sut.Schedule.Days.Single(d => d.DayKey == "Wed").IsSelected = true;
        sut.CanLaunch.Should().BeTrue();

        sut.Schedule.Days.Single(d => d.DayKey == "Wed").IsSelected = false;
        sut.CanLaunch.Should().BeFalse("togliere l'ultimo giorno ri-blocca il lancio");
    }

    [Fact]
    public async Task A_launched_goal_is_for_each_day_and_carries_what_its_period_asks()
    {
        // F1: Fixed/Rolling pretendono period_start/period_end o rolling_days (ck_goal_period_consistency).
        var fake = new FakeComposedHabitService();
        var sut = NewSut(composed: fake);
        sut.Name = "Acqua";
        sut.AddFieldCommand.Execute(FieldNature.Quantity);
        sut.GoalBrick.HasGoal = true;
        sut.GoalBrick.Target = 2m;

        await sut.LaunchCommand.ExecuteAsync(null);

        fake.LastRequest!.Goal!.PeriodType.Should().Be(GoalPeriodType.Rolling);
        fake.LastRequest.Goal.RollingDays.Should().Be(1);
        fake.LastRequest.Goal.PeriodStart.Should().BeNull();
        fake.LastRequest.Goal.PeriodEnd.Should().BeNull();
    }

    [Fact]
    public async Task Removing_a_field_closes_the_micro_form_opened_for_it()
    {
        // F6: il form restava aperto puntando a un VM staccato — confermarlo scriveva l'unità su
        // nessuno e lasciava una definizione staged in tutti i picker per il resto della sessione.
        var sut = await InitializedVmAsync();
        sut.AddFieldCommand.Execute(FieldNature.Quantity);
        var field = sut.Fields.Single();
        sut.BeginAddCustomUnit(field);
        sut.UnitForm.Should().NotBeNull();

        sut.RemoveFieldCommand.Execute(field);

        sut.UnitForm.Should().BeNull();
        sut.ConfirmCustomUnitCommand.Execute(null); // non deve mettere in scena nulla
        sut.StagedUnits.Should().BeEmpty();
        sut.AvailableUnits.Should().NotContain(u => u.Code == "tazze");
    }

    // ===== Onda 2.5 T7 — unità e scale custom staged nei picker =====

    private static async Task<HabitBuilderViewModel> InitializedVmAsync()
    {
        var sut = NewSut();
        await sut.InitializeAsync();
        return sut;
    }

    [Fact]
    public async Task Confirming_the_unit_form_stages_the_unit_and_selects_it_on_the_field()
    {
        var sut = await InitializedVmAsync();
        sut.AddFieldCommand.Execute(FieldNature.Quantity);
        var field = sut.Fields.Single();

        sut.BeginAddCustomUnit(field);
        sut.UnitForm!.Name = "Tazze";
        sut.ConfirmCustomUnitCommand.Execute(null);

        var staged = sut.StagedUnits.Single();
        staged.Code.Should().Be("tazze");
        staged.Name.Should().Be("Tazze");
        staged.IsOfficial.Should().BeFalse();
        field.UnitOfMeasureId.Should().Be(staged.Id);
        sut.AvailableUnits.Should().Contain(staged);
        sut.UnitForm.Should().BeNull(); // the micro-form closes on confirm
    }

    [Fact]
    public async Task A_staged_unit_code_never_collides_with_an_existing_one()
    {
        var sut = await InitializedVmAsync();
        sut.AddFieldCommand.Execute(FieldNature.Quantity);

        sut.BeginAddCustomUnit(sut.Fields[0]);
        sut.UnitForm!.Name = "Cup (big)";
        sut.ConfirmCustomUnitCommand.Execute(null);
        sut.BeginAddCustomUnit(sut.Fields[0]);
        sut.UnitForm!.Name = "Cup big"; // another name, the same code
        sut.ConfirmCustomUnitCommand.Execute(null);

        sut.StagedUnits.Select(u => u.Code).Should().Equal("cup-big", "cup-big-2");
    }

    /// <summary>W2V-13: «Facciate» creata due volte dava due voci uguali, e la seconda si leggeva «facciate-2».</summary>
    [Fact]
    public async Task A_unit_already_in_the_list_is_not_created_twice()
    {
        var sut = await InitializedVmAsync();
        sut.AddFieldCommand.Execute(FieldNature.Quantity);
        sut.BeginAddCustomUnit(sut.Fields[0]);
        sut.UnitForm!.Name = "Cups";
        sut.ConfirmCustomUnitCommand.Execute(null);

        sut.BeginAddCustomUnit(sut.Fields[0]);
        sut.UnitForm!.Name = " cups ";
        sut.UnitForm.Error.Should().NotBeNullOrEmpty();
        sut.ConfirmCustomUnitCommand.Execute(null);

        sut.StagedUnits.Should().ContainSingle();
        sut.UnitForm.Should().NotBeNull("resta aperta, col perché");
    }

    [Fact]
    public async Task An_incomplete_unit_form_confirms_nothing()
    {
        // R7 precedent: the greyed-out button is not the guard — the command body has to refuse too.
        var sut = await InitializedVmAsync();
        sut.AddFieldCommand.Execute(FieldNature.Quantity);
        sut.BeginAddCustomUnit(sut.Fields[0]);

        sut.ConfirmCustomUnitCommand.Execute(null); // name still blank

        sut.StagedUnits.Should().BeEmpty();
        sut.UnitForm.Should().NotBeNull(); // still open, waiting for a name
    }

    [Fact]
    public async Task Cancelling_the_unit_form_stages_nothing()
    {
        var sut = await InitializedVmAsync();
        sut.AddFieldCommand.Execute(FieldNature.Quantity);
        sut.BeginAddCustomUnit(sut.Fields[0]);
        sut.UnitForm!.Name = "Tazze";

        sut.CancelCustomFormCommand.Execute(null);

        sut.UnitForm.Should().BeNull();
        sut.StagedUnits.Should().BeEmpty();
        sut.Fields[0].UnitOfMeasureId.Should().BeNull();
    }

    [Fact]
    public async Task A_staged_unit_stays_out_of_the_time_unit_picker()
    {
        // The time units are closed in Core (SecondsDisplay.TimeUnitCodes) — a custom unit cannot
        // become an hours/minutes/seconds option, or the duration formatters would not know it.
        var sut = await InitializedVmAsync();
        sut.AddFieldCommand.Execute(FieldNature.Quantity);
        sut.BeginAddCustomUnit(sut.Fields[0]);
        sut.UnitForm!.Name = "Tazze";
        sut.ConfirmCustomUnitCommand.Execute(null);

        sut.AvailableTimeUnits.Should().NotContain(u => u.Code == "tazze");
    }

    [Fact]
    public async Task A_staged_unit_referenced_by_a_field_reaches_the_request()
    {
        var sut = await InitializedVmAsync();
        sut.Name = "Tè";
        sut.AddFieldCommand.Execute(FieldNature.Quantity);
        sut.BeginAddCustomUnit(sut.Fields[0]);
        sut.UnitForm!.Name = "Tazze";
        sut.ConfirmCustomUnitCommand.Execute(null);

        var request = sut.BuildRequestForTest();

        request.NewUnits!.Single().Code.Should().Be("tazze");
        request.Metrics.Single().UnitOfMeasureId.Should().Be(request.NewUnits.Single().Id);
    }

    [Fact]
    public async Task Unreferenced_staged_definitions_do_not_reach_the_request()
    {
        var sut = await InitializedVmAsync();
        sut.Name = "Tè";
        sut.AddFieldCommand.Execute(FieldNature.Quantity);
        var field = sut.Fields.Single();
        sut.BeginAddCustomUnit(field);
        sut.UnitForm!.Name = "Tazze";
        sut.ConfirmCustomUnitCommand.Execute(null);
        sut.RemoveFieldCommand.Execute(field);            // the field goes, the staged unit stays in the draft
        sut.AddFieldCommand.Execute(FieldNature.Quantity); // a new field, with no unit

        sut.BuildRequestForTest().NewUnits.Should().BeNullOrEmpty();
    }

    [Fact]
    public async Task A_metric_on_a_staged_scale_carries_its_names_as_anchors()
    {
        var sut = await InitializedVmAsync();
        sut.Name = "Energia";
        sut.AddFieldCommand.Execute(FieldNature.Scale);
        sut.BeginAddCustomScale(sut.Fields[0]);
        sut.ScaleForm!.Name = "Energia";
        FillMarks(sut.ScaleForm, "Bassa", "Media", "Alta");
        sut.ConfirmCustomScaleCommand.Execute(null);

        var request = sut.BuildRequestForTest();

        var scale = request.NewScales!.Single();
        scale.Anchors.Select(a => a.Label).Should().Equal("Bassa", "Media", "Alta");
        scale.Code.Should().Be("energia");
        scale.MinValue.Should().Be(1);
        scale.MaxValue.Should().Be(3);
        scale.IsOfficial.Should().BeFalse();
    }

    [Fact]
    public async Task Staging_a_definition_clears_the_saved_template_badge()
    {
        var sut = await InitializedVmAsync();
        sut.AddFieldCommand.Execute(FieldNature.Quantity);
        sut.BeginAddCustomUnit(sut.Fields[0]);
        sut.UnitForm!.Name = "Tazze";
        sut.TemplateSaved = true;

        sut.ConfirmCustomUnitCommand.Execute(null);

        sut.TemplateSaved.Should().BeFalse();
    }

    // ===== Onda 2.5 T8 — payload template v2 (scrittore) =====

    private static JsonElement PayloadOf(HabitBuilderViewModel sut) =>
        JsonDocument.Parse(sut.BuildTemplatePayloadJsonForTest()).RootElement;

    [Fact]
    public async Task The_payload_always_declares_the_schedule_even_at_its_defaults()
    {
        // The seeds declare Daily/Daily/GraceDay explicitly; the parity guard (T10) compares the two
        // payloads, so the builder has to say it out loud rather than rely on the reader's fallbacks —
        // which for StreakRecovery is None, not GraceDay.
        var sut = await InitializedVmAsync();
        sut.Name = "Corsa";
        sut.AddFieldCommand.Execute(FieldNature.Quantity);

        var config = PayloadOf(sut).GetProperty("config");

        config.GetProperty("schedule_type").GetString().Should().Be("Daily");
        config.GetProperty("streak_mode").GetString().Should().Be("Daily");
        config.GetProperty("streak_recovery").GetString().Should().Be("GraceDay");
    }

    [Fact]
    public async Task The_payload_carries_the_schedule_brick_choices()
    {
        var sut = await InitializedVmAsync();
        sut.Name = "Palestra";
        sut.AddFieldCommand.Execute(FieldNature.Quantity);
        sut.Schedule.ScheduleType = ScheduleType.SpecificDays;
        sut.Schedule.Days.Single(d => d.DayKey == "Mon").IsSelected = true;
        sut.Schedule.Days.Single(d => d.DayKey == "Fri").IsSelected = true;
        sut.Schedule.StreakMode = StreakMode.Weekly;
        sut.Schedule.StreakRecovery = StreakRecovery.None;

        var config = PayloadOf(sut).GetProperty("config");

        config.GetProperty("schedule_type").GetString().Should().Be("SpecificDays");
        config.GetProperty("schedule_days_json").GetString().Should().Be("""["Mon","Fri"]""");
        config.GetProperty("streak_mode").GetString().Should().Be("Weekly");
        config.GetProperty("streak_recovery").GetString().Should().Be("None");
    }

    [Fact]
    public async Task The_payload_carries_repeatable_and_its_series_labels()
    {
        var sut = await InitializedVmAsync();
        sut.Name = "Sonno";
        sut.AddFieldCommand.Execute(FieldNature.Quantity);
        sut.Repeatable = true;
        sut.AddSeriesLabelCommand.Execute(null);
        sut.SeriesLabels[0].Name = "Notte";
        sut.AddSeriesLabelCommand.Execute(null);
        sut.SeriesLabels[1].Name = "Riposino";

        var config = PayloadOf(sut).GetProperty("config");

        config.GetProperty("repeatable").GetBoolean().Should().BeTrue();
        config.GetProperty("series_labels").EnumerateArray().Select(l => l.GetString())
            .Should().Equal("Notte", "Riposino");
    }

    /// <summary>Un modello a intervalli senza segmenti (da Configura si potevano togliere tutti) accenderebbe un mattone vuoto,
    /// e il creatore non si lascerebbe più confermare.</summary>
    [Theory]
    [InlineData("", false)]
    [InlineData(""","segments":[{"name":" ","sort_order":0}]""", false)]
    [InlineData(""","segments":[{"name":"Scatto","sort_order":0}]""", true)]
    public async Task A_template_with_no_named_segment_loads_without_intervals(string segments, bool lit)
    {
        var templates = new FakeHabitTemplateService();
        var id = await templates.CreateAsync(new Recordum.Core.Models.HabitTemplate
        {
            Name = "Vuoto",
            PayloadJson = """{"node":{"name":"Vuoto","habit_type":"Counter"},"metrics":[{"name":"Rip","type":"Integer"}],"config":{"has_integrated_timer":true,"timer_mode":"Session"}""" + segments + "}",
        });
        var sut = NewSut(templates: templates);
        await sut.LoadTemplateAsync(id);

        sut.Fields.Should().ContainSingle("il modello si è letto");
        sut.SessionBrick.HasSession.Should().Be(lit);
        sut.LaunchBlockedReason.Should().BeNull();
    }

    [Fact]
    public async Task The_payload_carries_the_session_brick_as_timer_flags_and_segments()
    {
        var sut = await InitializedVmAsync();
        sut.Name = "Workout";
        sut.AddFieldCommand.Execute(FieldNature.Quantity);
        sut.SessionBrick.HasSession = true;

        var payload = PayloadOf(sut);

        payload.GetProperty("config").GetProperty("has_integrated_timer").GetBoolean().Should().BeTrue();
        payload.GetProperty("config").GetProperty("timer_mode").GetString().Should().Be("Session");
        payload.GetProperty("segments").EnumerateArray()
            .Select(s => (s.GetProperty("name").GetString(), s.GetProperty("is_rest").GetBoolean(),
                          s.GetProperty("sort_order").GetInt32()))
            .Should().Equal(("Work", false, 0), ("Rest", true, 1));
    }

    [Fact]
    public async Task The_payload_omits_the_timer_flags_without_a_session()
    {
        var sut = await InitializedVmAsync();
        sut.Name = "Corsa";
        sut.AddFieldCommand.Execute(FieldNature.Quantity);

        var config = PayloadOf(sut).GetProperty("config");

        config.TryGetProperty("has_integrated_timer", out _).Should().BeFalse();
        config.TryGetProperty("timer_mode", out _).Should().BeFalse();
    }

    [Fact]
    public async Task The_payload_carries_the_goal_with_the_unit_of_its_metric()
    {
        var sut = await InitializedVmAsync();
        sut.Name = "Acqua";
        sut.AddFieldCommand.Execute(FieldNature.Quantity);
        sut.Fields[0].UnitOfMeasureId = sut.AvailableUnits.Single(u => u.Code == "l").Id;
        sut.GoalBrick.HasGoal = true;
        sut.GoalBrick.Target = 2m;

        var goal = PayloadOf(sut).GetProperty("goal");

        goal.GetProperty("target").GetDecimal().Should().Be(2m);
        goal.GetProperty("period_type").GetString().Should().Be("Rolling");
        goal.GetProperty("rolling_days").GetInt32().Should().Be(1);
        goal.GetProperty("unit").GetString().Should().Be("l");
    }

    [Fact]
    public async Task The_payload_embeds_the_staged_definitions_a_metric_points_at()
    {
        var sut = await InitializedVmAsync();
        sut.Name = "Tè";
        sut.AddFieldCommand.Execute(FieldNature.Quantity);
        sut.BeginAddCustomUnit(sut.Fields[0]);
        sut.UnitForm!.Name = "Tazze";
        sut.UnitForm.Symbol = "tz";
        sut.ConfirmCustomUnitCommand.Execute(null);
        sut.AddFieldCommand.Execute(FieldNature.Scale);
        sut.BeginAddCustomScale(sut.Fields[1]);
        sut.ScaleForm!.Name = "Energia";
        FillMarks(sut.ScaleForm, "Bassa", "Media", "Alta");
        sut.ConfirmCustomScaleCommand.Execute(null);

        var payload = PayloadOf(sut);

        var unit = payload.GetProperty("units").EnumerateArray().Single();
        unit.GetProperty("code").GetString().Should().Be("tazze");
        unit.GetProperty("name").GetString().Should().Be("Tazze");
        unit.GetProperty("symbol").GetString().Should().Be("tz");
        var scale = payload.GetProperty("scales").EnumerateArray().Single();
        scale.GetProperty("code").GetString().Should().Be("energia");
        scale.GetProperty("max_value").GetInt32().Should().Be(3);
        scale.GetProperty("anchors").EnumerateArray().Select(a => a.GetProperty("label").GetString())
            .Should().Equal("Bassa", "Media", "Alta");
        scale.GetProperty("precision").GetString().Should().Be("Integer");

        // The metrics join by code, exactly as the reader resolves them.
        payload.GetProperty("metrics").EnumerateArray().ElementAt(0)
            .GetProperty("unit").GetString().Should().Be("tazze");
        payload.GetProperty("metrics").EnumerateArray().ElementAt(1)
            .GetProperty("scale_code").GetString().Should().Be("energia");
    }

    [Fact]
    public async Task The_payload_omits_staged_definitions_no_metric_points_at()
    {
        var sut = await InitializedVmAsync();
        sut.Name = "Tè";
        sut.AddFieldCommand.Execute(FieldNature.Quantity);
        var field = sut.Fields.Single();
        sut.BeginAddCustomUnit(field);
        sut.UnitForm!.Name = "Tazze";
        sut.ConfirmCustomUnitCommand.Execute(null);
        sut.RemoveFieldCommand.Execute(field);

        PayloadOf(sut).TryGetProperty("units", out _).Should().BeFalse();
    }

    [Fact]
    public async Task Staging_a_scale_satisfies_the_launch_gate()
    {
        // A Scale field with no scale blocks Launch; picking the freshly staged one has to unblock it
        // immediately (the gate watches ScaleTemplateId).
        var sut = await InitializedVmAsync();
        sut.Name = "Energia";
        sut.AddFieldCommand.Execute(FieldNature.Scale);
        sut.CanLaunch.Should().BeFalse();

        sut.BeginAddCustomScale(sut.Fields[0]);
        sut.ScaleForm!.Name = "Energia";
        FillMarks(sut.ScaleForm, "Bassa", "Alta");
        sut.ConfirmCustomScaleCommand.Execute(null);

        sut.CanLaunch.Should().BeTrue();
        sut.LaunchCommand.CanExecute(null).Should().BeTrue();
    }

    [Fact]
    public void Builder_tiles_have_no_plus_in_the_title()
    {
        var prev = Strings.Culture;
        try
        {
            foreach (var culture in new[] { "en-US", "it-IT" })
            {
                Strings.Culture = System.Globalization.CultureInfo.GetCultureInfo(culture);
                Strings.HabitBuilder_AddQuantity.Should().NotStartWith("+");
                Strings.HabitBuilder_AddTime.Should().NotStartWith("+");
                Strings.HabitBuilder_AddScale.Should().NotStartWith("+");
                Strings.HabitBuilder_AddText.Should().NotStartWith("+");
            }
        }
        finally
        {
            Strings.Culture = prev;
        }
    }

    /// <summary>Un nome per ogni valore da 1 a n (la forma di una scala "a gradini").</summary>
    private static void FillMarks(Recordum.Presentation.ViewModels.Scales.ScaleEditorViewModel form, params string[] names)
    {
        form.MinValue = 1;
        form.MaxValue = names.Length;
        foreach (var n in names)
        {
            form.AddRowCommand.Execute(null);
            form.Rows[^1].Label = n;
        }
    }

    [Fact]
    public void Switching_to_free_with_incomplete_goal_does_not_block_launch()
    {
        var sut = CreateVm();
        sut.Name = "Gioco";
        sut.CountsOccurrences = true;
        sut.GoalBrick.HasGoal = true; // target assente
        sut.SetInputRejected(BuilderNumberInput.Tolerance, true);
        sut.CanLaunch.Should().BeFalse();

        sut.Schedule.ScheduleType = ScheduleType.Free;

        sut.CanLaunch.Should().BeTrue();
        sut.LaunchBlockedReason.Should().BeNull();
        sut.LaunchCommand.CanExecute(null).Should().BeTrue();
    }

    [Fact]
    public async Task Free_schedule_hides_goal_and_streak_and_drops_them_from_payload()
    {
        var sut = await InitializedVmAsync();
        sut.Name = "Gioco";
        sut.CountsOccurrences = true;
        sut.GoalBrick.IsAvailable.Should().BeTrue();
        sut.GoalBrick.HasGoal = true;
        sut.GoalBrick.Target = 5m;
        (sut.GoalBrick.Period, sut.GoalBrick.Days) = (GoalPeriodChoice.LastDays, 7);
        sut.Schedule.StreakMode = StreakMode.Weekly;
        sut.Schedule.StreakRecovery = StreakRecovery.Manual;
        sut.Schedule.StreakToleranceMinutes = 90;
        sut.ShowStreak.Should().BeTrue();

        sut.Schedule.ScheduleType = ScheduleType.Free;

        sut.GoalBrick.IsAvailable.Should().BeFalse();
        sut.GoalBrick.HasGoal.Should().BeFalse();
        sut.ShowStreak.Should().BeFalse();

        var request = sut.BuildRequestForTest();
        request.Goal.Should().BeNull();
        request.Config!.ScheduleType.Should().Be(ScheduleType.Free);
        request.Config.StreakToleranceMinutes.Should().BeNull();

        using var doc = JsonDocument.Parse(sut.BuildTemplatePayloadJsonForTest());
        doc.RootElement.TryGetProperty("goal", out _).Should().BeFalse();
        var cfg = doc.RootElement.GetProperty("config");
        cfg.GetProperty("schedule_type").GetString().Should().Be("Free");
        cfg.TryGetProperty("streak_mode", out _).Should().BeFalse();
        cfg.TryGetProperty("streak_recovery", out _).Should().BeFalse();
        cfg.TryGetProperty("streak_tolerance_minutes", out _).Should().BeFalse();
    }

    [Fact]
    public void Sessions_choice_builds_counter_with_stopwatch_and_no_time_field()
    {
        var sut = CreateVm();
        sut.Name = "Meditazione";

        sut.CounterModeOptions.Select(o => o.Mode).Should().Equal(
            CounterCountingMode.Times,
            CounterCountingMode.Sessions,
            CounterCountingMode.Values);

        sut.CounterMode = CounterCountingMode.Sessions;

        sut.Sessions.Should().BeTrue();
        sut.CountsOccurrences.Should().BeFalse();
        sut.DerivedType.Should().Be(HabitType.Counter);
        sut.FieldsAllowed.Should().BeTrue("campi aggiuntivi Quantity/Scale restano ammessi");
        sut.CanAddField(FieldNature.Quantity).Should().BeTrue();
        sut.CanAddField(FieldNature.Scale).Should().BeTrue();
        sut.CanAddField(FieldNature.Time).Should().BeFalse();
        sut.TimeTile.IsEnabled.Should().BeFalse();
        sut.TimeTile.Hint.Should().Be(Strings.HabitBuilder_Field_TimeInSessions_Hint);
        sut.TextTile.IsEnabled.Should().BeFalse();
        sut.TextTile.Hint.Should().Be(Strings.HabitBuilder_Tile_Disabled_TextInSessions, "non c'è nessun altro campo da togliere");
        sut.SessionBrick.IsAvailable.Should().BeFalse();
        sut.SessionBrick.HasSession.Should().BeFalse();

        // Ammette campi aggiuntivi (es. intensità/ripetizioni) mantenendo il tipo contatore a sessioni.
        sut.AddFieldCommand.Execute(FieldNature.Quantity);
        sut.Fields.Should().ContainSingle().Which.Nature.Should().Be(FieldNature.Quantity);
        sut.DerivedType.Should().Be(HabitType.Counter);

        var req = sut.BuildRequestForTest();
        req.Node.HabitType.Should().Be(HabitType.Counter);
        req.Config!.HasIntegratedTimer.Should().BeTrue();
        req.Config.TimerMode.Should().Be(TimerMode.Stopwatch);
    }

    [Fact]
    public void Count_how_is_offered_before_any_counter_choice()
    {
        var sut = CreateVm();

        sut.DerivedType.Should().Be(HabitType.Action);
        sut.ShowCountHow.Should().BeTrue();
        sut.IsCountTimes.Should().BeFalse();
        sut.IsCountSessions.Should().BeFalse();
        sut.IsCountValues.Should().BeFalse();
        sut.ShowCountValuesHint.Should().BeFalse();

        sut.IsCountSessions = true;

        sut.DerivedType.Should().Be(HabitType.Counter);
        sut.Sessions.Should().BeTrue();
        sut.CountsOccurrences.Should().BeFalse();
        sut.IsCountSessions.Should().BeTrue();
        sut.IsCountTimes.Should().BeFalse();
        sut.IsCountValues.Should().BeFalse();
    }

    [Fact]
    public void Count_how_is_hidden_for_abstinence_and_journal()
    {
        var sut = CreateVm();
        sut.ShowCountHow.Should().BeTrue();

        sut.Abstinence = true;
        sut.DerivedType.Should().Be(HabitType.Resistance);
        sut.ShowCountHow.Should().BeFalse();

        sut.Abstinence = false;
        sut.ShowCountHow.Should().BeTrue();

        sut.AddFieldCommand.Execute(FieldNature.Text);
        sut.DerivedType.Should().Be(HabitType.Journal);
        sut.ShowCountHow.Should().BeFalse();
    }

    [Fact]
    public void Values_without_measured_field_shows_hint_and_stays_action()
    {
        var sut = CreateVm();
        sut.ShowCountValuesHint.Should().BeFalse();

        sut.IsCountValues = true;

        sut.DerivedType.Should().Be(HabitType.Action);
        sut.IsCountValues.Should().BeFalse();
        sut.ShowCountValuesHint.Should().BeTrue();

        sut.AddFieldCommand.Execute(FieldNature.Quantity);

        sut.DerivedType.Should().Be(HabitType.Counter);
        sut.IsCountValues.Should().BeTrue();
        sut.ShowCountValuesHint.Should().BeFalse();
    }
}
