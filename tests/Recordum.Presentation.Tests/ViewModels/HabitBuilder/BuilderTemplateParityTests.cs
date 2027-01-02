using System.Globalization;
using System.Text.RegularExpressions;
using FluentAssertions;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Content;
using Recordum.Core.Enums;
using Recordum.Core.Errors;
using Recordum.Core.Models;
using Recordum.Core.Services;
using Recordum.Core.Templates;
using Recordum.Data.SeedData;
using Recordum.Presentation.Resources;
using Recordum.Presentation.Services;
using Recordum.Presentation.Tests.Fixtures;
using Recordum.Presentation.ViewModels.Goals;
using Recordum.Presentation.ViewModels.HabitBuilder;
using Xunit;

namespace Recordum.Presentation.Tests.ViewModels.HabitBuilder;

/// <summary>Il principio 8: un modello è una composizione salvata. Tutto ciò che un modello ufficiale contiene, chi usa l'app lo deve poter comporre nel creatore;
/// e ciò che un modello porta, il creatore lo ripete intero anche quando non lo sa mostrare.</summary>
[Collection(ProcessGlobalCultureCollection.Name)]
public partial class BuilderTemplateParityTests : IDisposable
{
    private readonly CultureInfo? _previousCulture = Strings.Culture;

    // Gli intervalli di partenza nascono nella lingua dell'app ("Work"/"Lavoro"): senza fissarla queste prove passavano solo in inglese.
    public BuilderTemplateParityTests() => Strings.Culture = CultureInfo.GetCultureInfo("en-US");

    public void Dispose() => Strings.Culture = _previousCulture;

    /// <summary>Come ogni modello ufficiale si compone a mano: lo dice una persona, perché la promessa è «questo lo potevi fare tu».</summary>
    private static readonly Dictionary<string, Action<HabitBuilderViewModel>> FixtureBuilders = new(StringComparer.Ordinal)
    {
        ["Morning routine"] = vm =>
        {
            vm.Name = "Morning routine";
            vm.Color = "#f5a623";
        },
        ["Daily journal"] = vm =>
        {
            vm.Name = "Daily journal";
            vm.Color = "#4a90e2";
            AddField(vm, FieldNature.Text, "Entry");
            vm.JournalGesture = JournalPrimaryGesture.Diary;
        },
        ["Sleep tracker"] = vm =>
        {
            vm.Name = "Sleep tracker";
            vm.Color = "#7b68ee";
            AddField(vm, FieldNature.Quantity, "Hours slept", unit: "hours");
            AddField(vm, FieldNature.Scale, "Sleep quality", scale: "sleep-quality");
            vm.Repeatable = true;
            AddSeriesLabel(vm, "Night");
            AddSeriesLabel(vm, "Nap");
        },
        ["Stop smoking"] = vm =>
        {
            vm.Name = "Stop smoking";
            vm.Color = "#27ae60";
            vm.Abstinence = true;
            vm.Schedule.StreakRecovery = StreakRecovery.None;
        },
        ["Mood tracker"] = vm =>
        {
            vm.Name = "Mood tracker";
            vm.Color = "#f39c12";
            AddField(vm, FieldNature.Scale, "Mood", scale: "mood-5");
        },
        ["Food diary"] = vm =>
        {
            vm.Name = "Food diary";
            vm.Color = "#e67e22";
            AddField(vm, FieldNature.Text, "Meal");
            vm.Repeatable = true;
            vm.JournalGesture = JournalPrimaryGesture.QuickNote;
        },
    };

    /// <summary>Ciò che il creatore di oggi non sa ancora comporre, e perché. L'elenco può solo accorciarsi: col creatore nuovo (passo 2) si svuota.</summary>
    private static readonly Dictionary<string, Predicate<TemplatePayload>> NotYet = new(StringComparer.Ordinal)
    {
        ["Workout log"] = p => p.Blocks.Count == 2,
        ["Water intake"] = p => p.Node.Elements.Any(e => e is { IsCounted: true, Step: not 1 }),
    };

    [Fact]
    public void Every_official_template_can_be_composed_or_says_why_not()
    {
        NotYet.Count.Should().BeLessThanOrEqualTo(2);
        HabitTemplateSeed.All.Select(t => t.Name).Should().BeEquivalentTo([.. FixtureBuilders.Keys, .. NotYet.Keys], "un modello nuovo vuole la sua ricetta, o il mattone che gli manca");
        foreach (var (name, reason) in NotYet) reason(Saved(Seed(name))).Should().BeTrue($"«{name}» non ha più quel motivo: scrivi la ricetta");
    }

    public static TheoryData<string> OfficialTemplateNames() => new(HabitTemplateSeed.All.Select(t => t.Name));

    public static TheoryData<string> Composable() => new(FixtureBuilders.Keys);

    [Theory]
    [MemberData(nameof(Composable))]
    public void The_builder_composes_it(string name) => Meaning(BuildFixture(name).BuildTemplatePayloadJsonForTest()).Should().Be(Meaning(Seed(name).PayloadJson));

    /// <summary>Anche quelli che non sa comporre: caricati e risalvati sono gli stessi, blocchi compresi.</summary>
    [Theory]
    [MemberData(nameof(OfficialTemplateNames))]
    public async Task Loaded_and_saved_again_it_is_the_same(string name)
    {
        var vm = await LoadAsync(Seed(name));

        vm.CanLaunch.Should().BeTrue(vm.LaunchBlockedReason);
        Meaning(vm.BuildTemplatePayloadJsonForTest()).Should().Be(Meaning(Seed(name).PayloadJson));
        Saved(vm).Blocks.Select(b => b.Id).Should().Equal(Saved(Seed(name)).Blocks.Select(b => b.Id), "un blocco è proprio quello");
        vm.BuildRequestForTest().Content.Loose.Select(e => e.Id).Should().NotIntersectWith(Saved(Seed(name)).Node.Elements.Select(e => e.Id), "gli elementi sciolti sono dell'abitudine");
    }

    private static HabitTemplate Seed(string name) => HabitTemplateSeed.All.Single(t => t.Name == name);

    private static TemplatePayload Saved(HabitTemplate template) => TemplatePayloadJson.Read(template.PayloadJson);

    private static TemplatePayload Saved(HabitBuilderViewModel vm) => TemplatePayloadJson.Read(vm.BuildTemplatePayloadJsonForTest());

    /// <summary>Il testo del modello con gli id chiamati in ordine di apparizione: due composizioni uguali fatte in momenti diversi ne hanno di diversi.</summary>
    private static string Meaning(string payloadJson)
    {
        var seen = new List<string>();
        return AnId().Replace(payloadJson, m =>
        {
            if (!seen.Contains(m.Value)) seen.Add(m.Value);
            return $"#{seen.IndexOf(m.Value)}";
        });
    }

    [GeneratedRegex("[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}")]
    private static partial Regex AnId();

    // ===== tutto insieme =====

    /// <summary>Ogni mattone con un valore diverso da quello di partenza.</summary>
    private static HabitBuilderViewModel Everything(FakeHabitTemplateService? templates = null)
    {
        var vm = NewVm(templates);
        vm.Name = "Tutto insieme";
        (vm.Color, vm.Icon, vm.Description) = ("#123456", "star", "Con la mia descrizione");
        AddField(vm, FieldNature.Quantity, "Tazze");
        vm.BeginAddCustomUnit(vm.Fields[0]);
        vm.UnitForm!.Name = "Tazze";
        vm.ConfirmCustomUnitCommand.Execute(null);
        AddField(vm, FieldNature.Scale, "Energia");
        vm.BeginAddCustomScale(vm.Fields[1]);
        vm.ScaleForm!.Name = "Energia";
        FillSparseDecimalScale(vm.ScaleForm);
        vm.ConfirmCustomScaleCommand.Execute(null);
        AddField(vm, FieldNature.Time, "Durata", unit: "minutes");
        vm.Repeatable = true;
        AddSeriesLabel(vm, "Mattina");
        AddSeriesLabel(vm, "Sera");
        vm.Schedule.ScheduleType = ScheduleType.SpecificDays;
        foreach (var key in new[] { "Mon", "Wed", "Fri" }) vm.Schedule.Days.Single(d => d.DayKey == key).IsSelected = true;
        (vm.Schedule.StreakMode, vm.Schedule.StreakRecovery, vm.Schedule.StreakToleranceMinutes) = (StreakMode.Weekly, StreakRecovery.Manual, 90);
        vm.SessionBrick.HasSession = true;
        vm.SessionBrick.Segments.Add(new SegmentRowViewModel { Name = "Cooldown" });
        (vm.GoalBrick.HasGoal, vm.GoalBrick.Target, vm.GoalBrick.Name) = (true, 5m, "Tazze della settimana");
        (vm.GoalBrick.Period, vm.GoalBrick.Days) = (GoalPeriodChoice.LastDays, 14);
        return vm;
    }

    [Fact]
    public void Every_brick_reaches_the_habit_and_the_template_alike()
    {
        var vm = Everything();

        var request = vm.BuildRequestForTest();
        var (unit, scale) = (request.NewUnits!.Single(), request.NewScales!.Single());
        var minutes = UnitOfMeasureSeed.All.Single(u => u.Code == "minutes").Id;
        var rounds = request.Content.Blocks.Single();
        (rounds.Name, rounds.Repeat, rounds.SortOrder).Should().Be(("Round", BlockRepeat.Free, 0));
        rounds.Elements.Select(e => (e.Name, e.Kind, e.SortOrder)).Should().Equal(("Work", ElementKind.Time, 0), ("Rest", ElementKind.Time, 1), ("Cooldown", ElementKind.Time, 2));
        request.Content.Loose.Select(e => (e.Name, e.Kind, e.SortOrder, e.UnitId, e.UnitNature, e.ScaleId, e.HasDecimals, e.IsCounted)).Should().Equal(
            ("Tazze", ElementKind.Quantity, 1, unit.Id, MeasureNature.Adds, null, true, false),
            ("Energia", ElementKind.Rating, 2, null, null, scale.Id, false, false),
            ("Durata", ElementKind.Time, 3, minutes, MeasureNature.Adds, null, false, false));
        (unit.Code, scale.Code, scale.Precision).Should().Be(("tazze", "energia", ScalePrecision.Decimal));
        scale.Anchors.OrderBy(a => a.Value).Select(a => (a.Value, a.Label)).Should().Equal((0, "Bassa"), (5, "Media"), (10, "Alta"));
        var c = request.Config!;
        (c.ScheduleType, c.ScheduleDaysJson, c.StreakMode, c.StreakRecovery, c.StreakToleranceMinutes, c.Repeatable, c.SeriesLabelsJson)
            .Should().Be((ScheduleType.SpecificDays, """["Mon","Wed","Fri"]""", StreakMode.Weekly, StreakRecovery.Manual, 90, true, """["Mattina","Sera"]"""));
        var g = request.Goal!;
        (g.Name, g.TargetValue, g.PeriodType, g.RollingDays, g.ElementId, g.BlockId).Should().Be(("Tazze della settimana", 5m, GoalPeriodType.Rolling, 14, vm.Fields[0].Id, null));

        // Il modello dice le stesse cose, coi nomi al posto degli id.
        var saved = Saved(vm);
        var units = new Dictionary<string, UnitOfMeasure> { ["tazze"] = unit, ["minutes"] = UnitOfMeasureSeed.All.Single(u => u.Code == "minutes") };
        saved.ContentOf(saved.Node, code => units[code], code => code == "energia" ? scale.Id : null).Should().BeEquivalentTo(request.Content, o => o.WithStrictOrdering());
        saved.Units.Should().Equal(new TemplateUnit("tazze", "Tazze", null, MeasureNature.Adds));
        saved.Scales.Single().Should().BeEquivalentTo(new TemplateScale("energia", "Energia", 0, 10, ScalePrecision.Decimal, [new(0, "Bassa"), new(5, "Media"), new(10, "Alta")]), o => o.WithStrictOrdering());
        saved.Node.Rules.Should().BeEquivalentTo(new TemplateRules
        {
            ScheduleType = ScheduleType.SpecificDays, ScheduleDaysJson = """["Mon","Wed","Fri"]""", StreakMode = StreakMode.Weekly, StreakRecovery = StreakRecovery.Manual,
            StreakToleranceMinutes = 90, Repeatable = true, SeriesLabels = ["Mattina", "Sera"],
        });
        saved.Node.Goal.Should().Be(new TemplateGoal { Name = "Tazze della settimana", Target = 5, Period = GoalPeriodType.Rolling, RollingDays = 14, ElementId = vm.Fields[0].Id });
        (saved.Node.Name, saved.Node.Color, saved.Node.Icon, saved.Node.Prefs).Should().Be(("Tutto insieme", "#123456", "star", null));
    }

    [Fact]
    public async Task Loading_then_saving_as_template_round_trips()
    {
        var templates = new FakeHabitTemplateService();
        var first = Everything(templates);
        await first.SaveAsTemplateCommand.ExecuteAsync(null);
        var saved = templates.Created.Single();

        var second = NewVm(templates);
        await second.LoadTemplateAsync(saved.Id);

        Meaning(second.BuildTemplatePayloadJsonForTest()).Should().Be(Meaning(saved.PayloadJson));
        second.Description.Should().Be("Con la mia descrizione");
        second.SessionBrick.Segments.Select(x => x.Name).Should().Equal("Work", "Rest", "Cooldown");
        var (a, b) = (first.BuildRequestForTest(), second.BuildRequestForTest());
        b.Content.Blocks.Single().Id.Should().Be(a.Content.Blocks.Single().Id, "l'abitudine e il suo modello usano lo stesso blocco");
        b.Content.Loose[0].UnitId.Should().Be(b.NewUnits!.Single().Id, "l'unità inventata si prepara di nuovo");
        b.Goal!.ElementId.Should().Be(b.Content.Loose[0].Id);
    }

    /// <summary>Principio 8, fixture "scala a decimali con scaglioni sparsi": cio' che il creatore sa fare (estremi, precisione,
    /// scaglioni solo dove servono) un modello salvato lo ripete.</summary>
    internal static void FillSparseDecimalScale(Recordum.Presentation.ViewModels.Scales.ScaleEditorViewModel form)
    {
        form.MinValue = 0;
        form.MaxValue = 10;
        form.Precision = ScalePrecision.Decimal;
        foreach (var (value, label) in new[] { (0, "Bassa"), (5, "Media"), (10, "Alta") })
        {
            form.AddRowCommand.Execute(null);
            form.Rows[^1].Value = value;
            form.Rows[^1].Label = label;
        }
    }

    [Fact]
    public void A_plain_composition_writes_none_of_the_optional_brick_keys()
    {
        var vm = NewVm();
        vm.Name = "Semplice";
        AddField(vm, FieldNature.Quantity, "Amount");
        (vm.GoalBrick.HasGoal, vm.GoalBrick.Target, vm.GoalBrick.Period) = (true, 3m, GoalPeriodChoice.AllTime);

        Meaning(vm.BuildTemplatePayloadJsonForTest()).Should().Be(
            """{"version":3,"node":{"name":"Semplice","color":"#808080","elements":[{"id":"#0","kind":"Quantity","sort_order":0,"name":"Amount"}],"blocks":[]"""
            + ""","rules":{"schedule_type":"Daily","streak_mode":"Daily","streak_recovery":"GraceDay"},"goal":{"target":3,"period":"Open","element_id":"#0"}},"blocks":[],"units":[],"scales":[]}""");
    }

    /// <summary>L'obiettivo dice che cosa conta: il primo campo che si somma, o le volte.</summary>
    [Fact]
    public void A_goal_says_what_it_counts()
    {
        var vm = NewVm();
        vm.Name = "Panca";
        AddField(vm, FieldNature.Quantity, "Peso", unit: "kg");
        AddField(vm, FieldNature.Quantity, "Ripetizioni");
        (vm.GoalBrick.HasGoal, vm.GoalBrick.Target) = (true, 30m);
        Saved(vm).Node.Goal!.ElementId.Should().Be(vm.Fields[1].Id);

        vm.RemoveFieldCommand.Execute(vm.Fields[1]);
        Saved(vm).Node.Goal!.ElementId.Should().BeNull("resta solo un peso, che non si somma: conta le volte");
    }

    [Fact]
    public void Rolling_goal_needs_its_days()
    {
        var vm = NewVm();
        vm.Name = "Acqua";
        AddField(vm, FieldNature.Quantity, "Amount");
        vm.GoalBrick.HasGoal = true;
        vm.GoalBrick.Target = 2m;
        vm.CanLaunch.Should().BeTrue();

        (vm.GoalBrick.Period, vm.GoalBrick.Days) = (GoalPeriodChoice.LastDays, null);
        vm.CanLaunch.Should().BeFalse("Rolling with no days violates ck_goal_period_consistency");
        vm.GoalBrick.Days = 0;
        vm.CanLaunch.Should().BeFalse();
        vm.GoalBrick.Days = 7;
        vm.CanLaunch.Should().BeTrue();
        vm.SaveAsTemplateCommand.CanExecute(null).Should().BeTrue();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1441)]
    public void A_streak_tolerance_out_of_range_blocks_launch(int minutes)
    {
        var vm = NewVm();
        vm.Name = "Corsa";
        vm.Schedule.StreakToleranceMinutes = minutes;
        vm.CanLaunch.Should().BeFalse();
        vm.Schedule.StreakToleranceMinutes = 1440;
        vm.CanLaunch.Should().BeTrue();
    }

    // ===== il creatore si carica da un modello =====

    [Fact]
    public async Task An_official_template_loads_in_the_interface_language()
    {
        Strings.Culture = CultureInfo.GetCultureInfo("it-IT");

        var sleep = (await LoadAsync(Seed("Sleep tracker"))).BuildRequestForTest();
        (sleep.Node.Name, sleep.Node.Description).Should().Be(("Monitor del sonno", "Ogni mattina segna quante ore hai dormito e quanto bene."));
        sleep.Content.Loose.Select(e => e.Name).Should().Equal("Ore dormite", "Qualità del sonno");
        sleep.Config!.SeriesLabelsJson.Should().Be("""["Notte","Pisolino"]""");

        var workout = (await LoadAsync(Seed("Workout log"))).BuildRequestForTest();
        workout.Node.Description.Should().Be("Cronometra gli allenamenti in palestra, divisi in lavoro e riposo, con ripetizioni e peso.");
        workout.Content.Blocks.Select(b => $"{b.Name}: {string.Join(", ", b.Elements.Select(e => e.Name))}").Should().Equal("Giro: Lavoro, Riposo", "Serie: Ripetizioni, Peso");
    }

    [Fact]
    public async Task A_user_template_loads_as_written()
    {
        // Stesso nome e stessi testi di un ufficiale, ma è dell'utente (Id suo): in italiano resta com'è scritto.
        Strings.Culture = CultureInfo.GetCultureInfo("it-IT");
        var mine = UserTemplate(Seed("Workout log").PayloadJson);
        (mine.Name, mine.Description) = ("Workout log", "My own words");

        var r = (await LoadAsync(mine)).BuildRequestForTest();

        (r.Node.Name, r.Node.Description, r.Node.Color).Should().Be(("Workout log", "My own words", "#e85d4a"));
        r.Content.Blocks.Select(b => $"{b.Name}: {string.Join(", ", b.Elements.Select(e => e.Name))}").Should().Equal("Round: Work, Rest", "Sets: Reps, Weight");
    }

    private static TemplatePayload Composed(TemplateNode node, params TemplateBlock[] blocks) => new() { Node = node, Blocks = blocks };

    private static TemplateElement Quantity(string? name, int place = 0, string? unit = null) => new(Guid.NewGuid(), ElementKind.Quantity, place) { Name = name, Unit = unit };

    private static TemplateElement Time(string? name, int place = 0, string? unit = null) => new(Guid.NewGuid(), ElementKind.Time, place) { Name = name, Unit = unit };

    private static TemplateElement Rating(string? name, int place = 0, string scale = "mood-5") => new(Guid.NewGuid(), ElementKind.Rating, place) { Name = name, Scale = scale };

    private static TemplateElement Written(string? name, int place = 0) => new(Guid.NewGuid(), ElementKind.Text, place) { Name = name };

    private static TemplateBlock Block(string name, params TemplateElement[] elements) => new(Guid.NewGuid(), name, BlockRepeat.Free, null, elements);

    private static async Task<HabitBuilderViewModel> LoadAsync(HabitTemplate template)
    {
        var vm = NewVm(StoreWith(template));
        await vm.LoadTemplateAsync(template.Id);
        return vm;
    }

    /// <summary>«Personalizza…» su un modello dell'utente, che si può creare così com'è.</summary>
    private static async Task<HabitBuilderViewModel> CustomizeAsync(TemplateNode node, params TemplateBlock[] blocks)
    {
        var vm = await LoadAsync(UserTemplate(TemplatePayloadJson.Write(Composed(node, blocks))));
        vm.CanLaunch.Should().BeTrue(vm.LaunchBlockedReason);
        return vm;
    }

    // ---- composizioni che solo i dati nuovi sanno fare ----

    private static readonly TemplateBlock Rounds = Block("Giro", Time("Lavoro", 0, "minutes"), Time("Riposo", 1)), Sets = Block("Serie", Quantity("Ripetizioni"), Quantity("Peso", 1, "kg"));

    private static readonly HabitUiPrefs s_diary = new() { JournalGesture = JournalPrimaryGesture.Diary };

    private static readonly Dictionary<string, (TemplatePayload Payload, string Type, string Brought)> Compositions = new()
    {
        ["niente"] = (Composed(new() { Name = "Mio" }), "Action", ""),
        ["+1"] = (Composed(new() { Name = "Mio", Elements = [Quantity(null) with { IsCounted = true, Step = 1 }] }), "Counter", ""),
        ["+5"] = (Composed(new() { Name = "Mio", Elements = [Quantity(null) with { IsCounted = true, Step = 5 }] }), "Counter", ""),
        ["si conta, con un nome"] = (Composed(new() { Name = "Mio", Elements = [Quantity("Acqua", 0, "l") with { IsCounted = true, Step = 0.25m, HasDecimals = true }] }), "Counter", ""),
        ["interi con un'unità"] = (Composed(new() { Name = "Mio", Elements = [Quantity("Pagine", 0, "pages")] }), "Counter", ""),
        ["senza nome"] = (Composed(new() { Name = "Mio", Elements = [Quantity(null), Rating(null, 1)] }), "Counter", ""),
        ["un voto col cursore"] = (Composed(new() { Name = "Mio", Elements = [Rating("Umore") with { Look = ElementLook.Slider }] }), "State", ""),
        ["sessione"] = (Composed(new() { Name = "Mio", Elements = [Time(null), Quantity("Pagine", 1)] }), "Counter", ""),
        ["sessione dopo i campi"] = (Composed(new() { Name = "Mio", Elements = [Quantity("Pagine"), Time(null, 1)] }), "Counter", ""),
        ["sessione con un tempo"] = (Composed(new() { Name = "Mio", Elements = [Time(null), Time("Riscaldamento", 1, "minutes")] }), "Counter", "Timer"),
        ["due sessioni"] = (Composed(new() { Name = "Mio", Elements = [Time(null), Time(null, 1)] }), "Counter", "Tempo"),
        ["due sessioni e un tempo"] = (Composed(new() { Name = "Mio", Elements = [Time(null), Time(null, 1), Time("Pausa", 2, "minutes")] }), "Counter", "Tempo, Timer"),
        ["testo"] = (Composed(new() { Name = "Mio", Elements = [Written("Voce")], Prefs = s_diary }), "Journal", ""),
        ["due testi"] = (Composed(new() { Name = "Mio", Elements = [Written("Bene"), Written("Male", 1)], Prefs = s_diary }), "Journal", "Bene, Male"),
        ["voto e testo"] = (Composed(new() { Name = "Mio", Elements = [Written("Perché"), Rating("Umore", 1)] }), "Counter", "Perché"),
        ["soli intervalli"] = (Composed(new() { Name = "Mio", Blocks = [new(Rounds.Id, 0)] }, Rounds), "Counter", "Giro"),
        ["intervalli e un campo"] = (Composed(new() { Name = "Mio", Elements = [Quantity("Fatica", 1)], Blocks = [new(Rounds.Id, 0)] }, Rounds), "Counter", ""),
        ["intervalli e sessione"] = (Composed(new() { Name = "Mio", Elements = [Time(null)], Blocks = [new(Rounds.Id, 1)] }, Rounds), "Counter", "Giro"),
        ["intervalli, sessione e un tempo"] = (Composed(new() { Name = "Mio", Elements = [Time(null), Time("Pausa", 1, "minutes")], Blocks = [new(Rounds.Id, 2)] }, Rounds), "Counter", "Timer"),
        ["serie"] = (Composed(new() { Name = "Mio", Blocks = [new(Sets.Id, 0)] }, Sets), "Counter", "Serie"),
        ["serie fra due campi"] = (Composed(new() { Name = "Mio", Elements = [Quantity("Prima"), Quantity("Dopo", 2)], Blocks = [new(Sets.Id, 1)] }, Sets), "Counter", "Serie"),
        ["da quanto va avanti"] = (Composed(new() { Name = "Mio", Elements = [new TemplateElement(Guid.NewGuid(), ElementKind.Elapsed, 0)] }), "Resistance", ""),
    };

    public static TheoryData<string> CompositionNames() => new(Compositions.Keys);

    /// <summary>Quello che il creatore di oggi non sa mostrare lo ripete uguale e lo dice: mai un modello che torna a metà.</summary>
    [Theory]
    [MemberData(nameof(CompositionNames))]
    public async Task Whatever_a_template_contains_comes_back_whole(string name)
    {
        Strings.Culture = CultureInfo.GetCultureInfo("it-IT");
        var (payload, type, brought) = Compositions[name];
        payload = payload with { Node = payload.Node with { Color = "#112233", Rules = new() { Repeatable = true } } };

        var vm = await CustomizeAsync(payload.Node, [.. payload.Blocks]);

        Meaning(vm.BuildTemplatePayloadJsonForTest()).Should().Be(Meaning(TemplatePayloadJson.Write(payload)));
        vm.DerivedType.ToString().Should().Be(type);
        vm.BroughtByTemplate.Should().Be(brought.Length == 0 ? null : $"Dal modello arrivano anche: {brought}. Si cambiano in Configura.");
        ContentRules.Problems(vm.BuildRequestForTest().Content).Should().BeEmpty();
    }

    [Fact]
    public async Task Intervals_changed_here_become_another_block()
    {
        var vm = await CustomizeAsync(new TemplateNode { Name = "Mio", Elements = [Quantity("Fatica")], Blocks = [new(Rounds.Id, 1)] }, Rounds);
        vm.SessionBrick.Segments.Select(s => s.Name).Should().Equal("Lavoro", "Riposo");
        BlockSpec Made() => vm.BuildRequestForTest().Content.Blocks.Single();
        Made().Id.Should().Be(Rounds.Id);

        vm.SessionBrick.Segments[1].Name = "Recupero";

        var made = Made();
        made.Id.Should().NotBe(Rounds.Id, "cambiare quello lo cambierebbe in tutte le abitudini che lo usano");
        made.Id.Should().Be(Made().Id, "ma finché il creatore è aperto è sempre lo stesso");
        (made.Name, made.Repeat, made.SortOrder).Should().Be(("Giro", BlockRepeat.Free, 1));
        made.Elements.Select(e => (e.Name, HasUnit: e.UnitId is not null)).Should().Equal(("Lavoro", true), ("Recupero", false));
        made.Elements.Select(e => e.Id).Should().NotIntersectWith(Rounds.Elements.Select(e => e.Id));

        vm.SessionBrick.Segments[1].Name = "Riposo";
        Made().Id.Should().Be(Rounds.Id, "rimessi com'erano sono quelli di prima");
    }

    /// <summary>I blocchi di un modello non si toccano da qui, ma si vedono: nell'anteprima e fra ciò che si compila.</summary>
    [Fact]
    public async Task The_fields_of_a_block_show_in_the_preview()
    {
        var vm = await LoadAsync(Seed("Workout log"));

        vm.Fields.Should().BeEmpty();
        vm.Preview!.Recording.Fields.Select(f => (f.Name, f.Unit)).Should().Equal(("Reps", null), ("Weight", "kg"));
        vm.Preview.Recording.SegmentNames.Should().Equal("Work", "Rest");
        vm.BroughtByTemplate.Should().Be("The template also brings: Sets. You change these in Configure.");
        vm.CanEnableCounter.Should().BeFalse();
        vm.CanAddField(FieldNature.Text).Should().BeFalse("accanto a un blocco un testo non farebbe un diario");
        vm.SeveralPerDay.Should().BeTrue("le serie si ripetono");

        AddField(vm, FieldNature.Quantity, "Fatica");
        vm.BuildRequestForTest().Content.Loose.Single().SortOrder.Should().Be(2, "ciò che si aggiunge va in fondo");
    }

    /// <summary>Ciò che non è un campo da compilare non si vede come tale: il tempo della sessione e il conto.</summary>
    [Theory]
    [InlineData("+5", "", "")]
    [InlineData("sessione", "Pagine", "Pagine")]
    [InlineData("sessione con un tempo", "Riscaldamento", "Riscaldamento")]
    public async Task Only_what_is_filled_in_is_a_field(string composition, string fields, string previewed)
    {
        var vm = await CustomizeAsync(Compositions[composition].Payload.Node);

        string.Join(", ", vm.Fields.Select(f => f.Name)).Should().Be(fields);
        string.Join(", ", vm.Preview!.Recording.Fields.Select(f => f.Name)).Should().Be(previewed);
        vm.CountsOccurrences.Should().Be(composition == "+5");
    }

    [Fact]
    public async Task A_field_given_another_unit_counts_in_decimals()
    {
        var vm = await CustomizeAsync(Compositions["interi con un'unità"].Payload.Node);
        vm.Fields[0].HasDecimals.Should().BeFalse("nel modello le pagine sono intere");

        vm.Fields[0].UnitOfMeasureId = UnitOfMeasureSeed.All.Single(u => u.Code == "km").Id;

        vm.BuildRequestForTest().Content.Loose.Single().HasDecimals.Should().BeTrue("2,5 km si devono poter scrivere");
    }

    [Fact]
    public async Task What_was_counted_keeps_counting()
    {
        async Task<Goal?> GoalAsync(TemplateGoal goal) => (await CustomizeAsync(new TemplateNode { Name = "Mio", Elements = [s_pages], Blocks = [new(Sets.Id, 1)], Goal = goal }, Sets)).BuildRequestForTest().Goal;

        (await GoalAsync(new() { Target = 3, ElementId = Sets.Elements[1].Id }))!.ElementId.Should().Be(Sets.Elements[1].Id, "un valore di un blocco");
        var rounds = (await GoalAsync(new() { Target = 50, BlockId = Sets.Id }))!;
        (rounds.ElementId, rounds.BlockId).Should().Be((null, Sets.Id));
        var times = (await GoalAsync(new() { Target = 8 }))!;
        (times.ElementId, times.BlockId).Should().Be((null, null));
        (await GoalAsync(new() { Target = 8, ElementId = Guid.NewGuid() })).Should().BeNull("conta qualcosa che non c'è: niente obiettivo, piuttosto che un altro");

        var vm = await CustomizeAsync(new TemplateNode { Name = "Mio", Blocks = [new(Sets.Id, 0)], Goal = new() { Target = 50, BlockId = Sets.Id } }, Sets);
        vm.GoalBrick.TargetUnit.Should().Be("Serie");
        Saved(vm).Node.Goal.Should().Be(new TemplateGoal { Target = 50, BlockId = Sets.Id });
    }

    private static readonly TemplateElement s_pages = Quantity("Pagine");

    [Fact]
    public async Task A_fixed_goal_loads_as_all_time_keeping_target_and_name()
    {
        var vm = await CustomizeAsync(new TemplateNode { Name = "Acqua", Elements = [s_pages], Goal = new() { Name = "Estate", Target = 3, Period = GoalPeriodType.Fixed, ElementId = s_pages.Id } });

        (vm.GoalBrick.HasGoal, vm.GoalBrick.Period, vm.GoalBrick.Target, vm.GoalBrick.Name).Should().Be((true, GoalPeriodChoice.AllTime, 3m, "Estate"));
    }

    [Fact]
    public async Task A_rolling_goal_without_days_loads_incomplete_and_blocks_launch()
    {
        var vm = await LoadAsync(UserTemplate(TemplatePayloadJson.Write(Composed(new() { Name = "Acqua", Elements = [s_pages], Goal = new() { Target = 3, Period = GoalPeriodType.Rolling } }))));

        (vm.GoalBrick.Period, vm.GoalBrick.Days).Should().Be((GoalPeriodChoice.LastDays, null));
        vm.CanLaunch.Should().BeFalse();
        vm.LaunchBlockedReason.Should().Be(string.Format(CultureInfo.CurrentCulture, Strings.HabitBuilder_Blocked_RollingDays, Strings.Editor_Goal_HowManyDays));
    }

    [Fact]
    public async Task A_unit_or_scale_the_catalogue_does_not_know_leaves_the_field_incomplete()
    {
        var vm = await LoadAsync(UserTemplate(TemplatePayloadJson.Write(Composed(new() { Name = "Mix", Elements = [Time("Durata", 0, "fortnights"), Rating("Umore", 1, "nope")] }))));

        vm.Fields.Select(f => f.Nature).Should().Equal(FieldNature.Time, FieldNature.Scale);
        vm.Fields.Should().OnlyContain(f => f.UnitOfMeasureId == null && f.ScaleTemplateId == null);
        vm.Sessions.Should().BeFalse("un tempo a cui manca l'unità è un campo da completare, non una sessione");
        vm.Preview!.Recording.Fields.Should().HaveCount(2);
        vm.CanLaunch.Should().BeFalse();
    }

    /// <summary>InstantiateAsync, senza regole, lascia il recupero a «nessuno»: il creatore fa lo stesso, invece di tenere il suo giorno di grazia.</summary>
    [Fact]
    public async Task Without_rules_it_takes_the_ones_InstantiateAsync_would()
    {
        var vm = await CustomizeAsync(new TemplateNode { Name = "Vecchio" });

        (vm.Schedule.ScheduleType, vm.Schedule.StreakRecovery, vm.Repeatable).Should().Be((ScheduleType.Daily, StreakRecovery.None, false));
    }

    [Fact]
    public async Task Loading_what_is_not_there_or_cannot_be_read_says_so()
    {
        var old = UserTemplate("""{"node":{"name":"Acqua","habit_type":"Counter"},"metrics":[]}""");

        await NewVm().Invoking(vm => vm.LoadTemplateAsync(Guid.NewGuid())).Should().ThrowAsync<HabitTemplateNotFoundException>();
        await NewVm(StoreWith(old)).Invoking(vm => vm.LoadTemplateAsync(old.Id)).Should().ThrowAsync<NotSupportedException>();
    }

    [Fact]
    public async Task Sessions_counter_template_with_free_schedule_survives_round_trip()
    {
        var source = NewVm();
        source.Name = "Mio";
        source.CounterMode = CounterCountingMode.Sessions;
        source.Schedule.ScheduleType = ScheduleType.Free;
        AddField(source, FieldNature.Quantity, "Pagine");
        var template = UserTemplate(source.BuildTemplatePayloadJsonForTest());

        var reloaded = await LoadAsync(template);

        (reloaded.CounterMode, reloaded.Sessions, reloaded.CountsOccurrences, reloaded.DerivedType).Should().Be((CounterCountingMode.Sessions, true, false, HabitType.Counter));
        reloaded.Schedule.ScheduleType.Should().Be(ScheduleType.Free);
        reloaded.SessionBrick.IsAvailable.Should().BeFalse();
        reloaded.TimeTile.IsEnabled.Should().BeFalse();
        reloaded.Fields.Select(f => f.Nature).Should().Equal(FieldNature.Quantity);
        Meaning(reloaded.BuildTemplatePayloadJsonForTest()).Should().Be(Meaning(template.PayloadJson));
    }

    [Fact]
    public async Task Days_of_the_month_survive_the_round_trip()
    {
        var source = NewVm();
        source.Name = "Mio";
        source.Schedule.ScheduleType = ScheduleType.Monthly;
        source.Schedule.MonthDays[0].IsSelected = true;
        source.Schedule.MonthDays[14].IsSelected = true;
        var template = UserTemplate(source.BuildTemplatePayloadJsonForTest());

        var reloaded = await LoadAsync(template);

        reloaded.CanLaunch.Should().BeTrue();
        var config = reloaded.BuildRequestForTest().Config!;
        (config.ScheduleType, config.ScheduleMonthlyDaysJson).Should().Be((ScheduleType.Monthly, "[1,15]"));
        reloaded.BuildTemplatePayloadJsonForTest().Should().Be(template.PayloadJson);
    }

    /// <summary>Configura non dà a un'astinenza né un programma né giorni di fila: nemmeno il creatore, e non si blocca su ciò che
    /// non si vede.</summary>
    [Fact]
    public void An_abstinence_has_no_schedule_to_choose()
    {
        var vm = NewVm();
        vm.Name = "Fumo";
        vm.Schedule.ScheduleType = ScheduleType.Monthly;   // senza un giorno: da solo ferma la creazione
        vm.CanLaunch.Should().BeFalse();

        vm.Abstinence = true;

        vm.ShowsSchedule.Should().BeFalse();
        vm.CanLaunch.Should().BeTrue();
        vm.BuildRequestForTest().Config!.ScheduleType.Should().Be(ScheduleType.Daily);

        vm.Abstinence = false;
        vm.ShowsSchedule.Should().BeTrue();
        vm.CanLaunch.Should().BeFalse("la scelta di prima è rimasta, coi giorni ancora da dire");
    }

    // ===== «Personalizza…» su un modello salvato da un'abitudine =====

    private static TemplateNode SavedRun()
    {
        var (time, distance) = (Time("Durata", 1, "minutes"), Quantity("Distanza", 2, "km") with { HasDecimals = true });
        return new TemplateNode
        {
            Name = "Mio", Color = "#112233", ResetTime = new TimeOnly(4, 30), Elements = [Time(null), time, distance],
            Rules = new() { NoteMarkerColor = "#00aa55" }, Prefs = new() { KeyFigure = "counterTotal", Strip = HomeStrip.None },
            Goal = new() { Target = 20, Period = GoalPeriodType.Rolling, RollingDays = 7, ElementId = distance.Id },
        };
    }

    /// <summary>Il creatore non mostra tutto ciò che Configura sa cambiare: quello che il modello porta passa intatto, e lo dice.</summary>
    [Fact]
    public async Task Customizing_keeps_what_the_creator_does_not_show_and_says_so()
    {
        Strings.Culture = CultureInfo.GetCultureInfo("it-IT");
        var vm = await CustomizeAsync(SavedRun());

        var r = vm.BuildRequestForTest();
        r.Node.ResetTime.Should().Be(new TimeOnly(4, 30));
        r.Content.Loose.Select(e => e.Name).Should().Equal(null, "Durata", "Distanza");
        r.Config!.NoteMarkerColor.Should().Be("#00aa55");
        (r.UiPrefs!.KeyFigure, r.UiPrefs.Strip, r.UiPrefs.JournalGesture).Should().Be(("counterTotal", HomeStrip.None, null));
        r.Goal!.ElementId.Should().Be(r.Content.Loose[2].Id, "l'obiettivo era sui chilometri");
        vm.GoalBrick.TargetUnit.Should().Be("km");
        vm.Preview!.HomeRow.Counts.Should().BeEmpty("la riga di quel modello non ha la striscia: l'anteprima dice ciò che si crea");
        vm.BroughtByTemplate.Should().Be("Dal modello arrivano anche: Inizio della giornata, Timer, Riga Home, Note. Si cambiano in Configura.");
        Meaning(vm.BuildTemplatePayloadJsonForTest()).Should().Be(Meaning(TemplatePayloadJson.Write(Composed(SavedRun()))));

        NewVm().BroughtByTemplate.Should().BeNull("un creatore vuoto non porta niente di nascosto");
    }

    /// <summary>Un cronometro accanto al campo Tempo, senza quel campo, diventerebbe «conta le sessioni»: nessuno l'ha chiesto. E gli intervalli accesi qui
    /// prendono il suo posto: con tutti e due, quelli non si vedrebbero.</summary>
    [Fact]
    public async Task The_timer_of_a_template_goes_with_the_fields_that_held_it()
    {
        Strings.Culture = CultureInfo.GetCultureInfo("it-IT");
        var vm = await CustomizeAsync(SavedRun());
        vm.SessionBrick.HasSession = true;
        vm.BuildRequestForTest().Content.Loose.Select(e => e.Name).Should().Equal("Durata", "Distanza");
        vm.SessionBrick.HasSession = false;

        vm.RemoveFieldCommand.Execute(vm.Fields[0]);

        vm.DerivedType.Should().Be(HabitType.Counter);
        vm.BuildRequestForTest().Content.Loose.Select(e => e.Name).Should().Equal("Distanza");
        vm.BroughtByTemplate.Should().Be("Dal modello arrivano anche: Inizio della giornata, Riga Home, Note. Si cambiano in Configura.");
    }

    /// <summary>Spenta nel creatore, una sessione del modello non torna di nascosto.</summary>
    [Fact]
    public async Task A_session_switched_off_in_the_creator_stays_off()
    {
        var vm = await CustomizeAsync(new TemplateNode { Name = "Mio", Elements = [Quantity("Ripetizioni")], Blocks = [new(Rounds.Id, 1)] }, Rounds);
        vm.SessionBrick.HasSession.Should().BeTrue();

        vm.SessionBrick.HasSession = false;

        vm.BuildRequestForTest().Content.Blocks.Should().BeEmpty();
        Saved(vm).Blocks.Should().BeEmpty();
        vm.BroughtByTemplate.Should().BeNull();
    }

    /// <summary>In Configura anche un'azione, uno stato e un diario hanno un obiettivo; da zero il creatore non lo offre, ma quello di un modello si vede.</summary>
    [Theory]
    [InlineData("niente")]
    [InlineData("un voto col cursore")]
    [InlineData("testo")]
    public async Task The_goal_of_a_template_shows_whatever_the_type(string composition)
    {
        var vm = await CustomizeAsync(Compositions[composition].Payload.Node with { Goal = new() { Target = 3, Period = GoalPeriodType.Rolling, RollingDays = 7 } });

        (vm.GoalBrick.IsAvailable, vm.GoalBrick.HasGoal, vm.GoalBrick.Target).Should().Be((true, true, 3m));
        var goal = vm.BuildRequestForTest().Goal!;
        (goal.TargetValue, goal.RollingDays, goal.ElementId).Should().Be((3m, 7, null));

        vm.GoalBrick.HasGoal = false;
        vm.GoalBrick.IsAvailable.Should().BeTrue("un ripensamento si può disfare");
        vm.BuildRequestForTest().Goal.Should().BeNull();
    }

    [Fact]
    public async Task A_goal_that_counts_the_times_keeps_counting_them()
    {
        var vm = await CustomizeAsync(new TemplateNode { Name = "Mio", Elements = [s_pages], Goal = new() { Target = 8, Period = GoalPeriodType.Rolling, RollingDays = 1 } });
        vm.BuildRequestForTest().Goal!.ElementId.Should().BeNull();

        // Tolto e rimesso è un obiettivo nuovo: parte da ciò che l'abitudine misura, come sempre.
        vm.GoalBrick.HasGoal = false;
        vm.GoalBrick.HasGoal = true;
        vm.GoalBrick.Target = 8m;
        vm.BuildRequestForTest().Goal!.ElementId.Should().Be(vm.Fields[0].Id);
    }

    private static HabitTemplate UserTemplate(string payload) =>
        new() { Id = Guid.NewGuid(), Name = "Mio", IsOfficial = false, PayloadJson = payload };

    private static FakeHabitTemplateService StoreWith(params HabitTemplate[] templates)
    {
        var fake = new FakeHabitTemplateService();
        foreach (var t in templates) fake.Store[t.Id] = t;
        return fake;
    }

    // ===== helpers =====

    private static HabitBuilderViewModel BuildFixture(string name)
    {
        var vm = NewVm();
        FixtureBuilders[name](vm);
        return vm;
    }

    /// <summary>A builder loaded with the REAL seed catalogue, so the fixtures can pick units and
    /// scales by the same codes the seed payloads name.</summary>
    private static HabitBuilderViewModel NewVm(FakeHabitTemplateService? templates = null)
    {
        var settings = new FakeAppSettingService();
        var vm = new HabitBuilderViewModel(new FakeComposedHabitService(), templates ?? new FakeHabitTemplateService(),
            new SeedReferenceData(), new FakeClock(), new RecentColorStore(settings),
            new FavoriteColorStore(settings), new FakeScreenColorPicker());
        vm.InitializeAsync().GetAwaiter().GetResult();
        return vm;
    }

    private sealed class SeedReferenceData : IReferenceDataQueryService
    {
        public ValueTask<IReadOnlyList<UnitOfMeasure>> ListUnitsAsync(CancellationToken ct = default) =>
            new(UnitOfMeasureSeed.All);
        public ValueTask<IReadOnlyList<ScaleTemplate>> ListScalesAsync(CancellationToken ct = default) =>
            new(ScaleTemplateSeed.All);
    }

    private static void AddField(HabitBuilderViewModel vm, FieldNature nature, string name,
        string? unit = null, string? scale = null, bool decimalField = false)
    {
        vm.AddFieldCommand.Execute(nature);
        var field = vm.Fields[^1];
        field.Name = name;
        if (unit is not null) field.UnitOfMeasureId = vm.AvailableUnits.Single(u => u.Code == unit).Id;
        if (scale is not null) field.ScaleTemplateId = vm.AvailableScales.Single(s => s.Code == scale).Id;
        field.AllowsDecimals = decimalField;
    }

    private static void AddSeriesLabel(HabitBuilderViewModel vm, string label)
    {
        vm.AddSeriesLabelCommand.Execute(null);
        vm.SeriesLabels[^1].Name = label;
    }
}
