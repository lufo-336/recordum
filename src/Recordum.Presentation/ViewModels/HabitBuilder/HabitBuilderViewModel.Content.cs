using System.Globalization;
using System.Text.Json;
using Recordum.Core.Content;
using Recordum.Core.Enums;
using Recordum.Core.Errors;
using Recordum.Core.Models;
using Recordum.Core.Services;
using Recordum.Core.Templates;
using Recordum.Presentation.Formatting;
using Recordum.Presentation.Resources;
using Recordum.Presentation.Templates;
using Recordum.Presentation.ViewModels.Goals;

namespace Recordum.Presentation.ViewModels.HabitBuilder;

// Di che cosa è fatta la composizione, e il giro col modello. Il contenuto è uno solo: l'anteprima, «Crea» e «Salva come modello» leggono lo stesso.
public sealed partial class HabitBuilderViewModel
{
    /// <summary>Il posto di ciò che si aggiunge qui: dopo quello che ha portato il modello.</summary>
    private const int After = int.MaxValue;

    // Gli id restano gli stessi finché il creatore è aperto: salvare il modello e creare l'abitudine parlano dello stesso blocco.
    private readonly Guid _ownId = Guid.NewGuid(), _roundsId = Guid.NewGuid();

    // ===== Ciò che un modello porta e i mattoni non mostrano =====

    private TemplateNode? _brought;
    private ElementSpec? _broughtOwn;
    private ElementSpec? _broughtTimer;
    private BlockSpec? _broughtRounds;
    private readonly List<ElementSpec> _keptElements = [];
    private readonly List<BlockSpec> _keptBlocks = [];

    /// <summary>Che cosa conta l'obiettivo del modello: un elemento, i giri di un blocco o, senza nessuno dei due, le volte. Null = nessun modello lo dice:
    /// allora il primo campo che si somma.</summary>
    private (Guid? Element, Guid? Block)? _broughtMeasure;

    /// <summary>Il tempo di una sessione accanto a un campo Tempo. Senza quel campo diventerebbe «conta le sessioni», che qui è un'altra scelta; e con gli
    /// intervalli accesi qui li nasconderebbe.</summary>
    private ElementSpec? KeptTimer => Fields.Any(f => f.Nature == FieldNature.Time) && (!SessionBrick.HasSession || _broughtRounds is not null) ? _broughtTimer : null;

    /// <summary>Di che cosa è fatta l'abitudine che nascerebbe adesso.</summary>
    internal HabitContent Content()
    {
        if (Abstinence) return new([Own(ElementKind.Elapsed) with { SortOrder = 0 }], []);
        List<ElementSpec> own = CountsOccurrences ? [Own(ElementKind.Quantity)] : Sessions ? [Own(ElementKind.Time)] : [];
        if (KeptTimer is { } timer) own.Add(timer);
        BlockSpec[] rounds = SessionBrick.HasSession ? [Rounds()] : [];
        ElementSpec[] fields = [.. Fields.Select(ElementOf)];

        // Elementi sciolti e blocchi hanno un ordine solo: prima ciò che il modello ha portato, al suo posto, poi il resto come sta nel modulo.
        var place = new[] { own.Select(e => (e.Id, e.SortOrder)), rounds.Select(b => (b.Id, b.SortOrder)), fields.Concat(_keptElements).Select(e => (e.Id, e.SortOrder)), _keptBlocks.Select(b => (b.Id, b.SortOrder)) }
            .SelectMany(x => x).OrderBy(x => x.SortOrder).Index().ToDictionary(x => x.Item.Id, x => x.Index);
        return new(
            [.. own.Concat(fields).Concat(_keptElements).Select(e => e with { SortOrder = place[e.Id] }).OrderBy(e => e.SortOrder)],
            [.. rounds.Concat(_keptBlocks).Select(b => b with { SortOrder = place[b.Id] }).OrderBy(b => b.SortOrder)]);
    }

    /// <summary>L'elemento che non è un campo: «da quanto va avanti», il tempo di una sessione, «+1».</summary>
    private ElementSpec Own(ElementKind kind) => _broughtOwn?.Kind == kind ? _broughtOwn
        : new ElementSpec(_ownId, kind, After) { IsCounted = kind == ElementKind.Quantity, Step = kind == ElementKind.Quantity ? 1 : null };

    private ElementSpec ElementOf(FieldBlockViewModel f)
    {
        var kind = f.Nature switch
        {
            FieldNature.Time => ElementKind.Time,
            FieldNature.Scale => ElementKind.Rating,
            FieldNature.Text => ElementKind.Text,
            _ => ElementKind.Quantity,
        };
        return (f.Brought ?? new ElementSpec(f.Id, kind, After)) with
        {
            Name = string.IsNullOrWhiteSpace(f.Name) ? null : f.Name.Trim(),
            UnitId = f.UnitOfMeasureId,
            UnitNature = UnitOf(f.UnitOfMeasureId) is { } unit ? MeasureRules.Of(kind, unit) : null,
            ScaleId = f.ScaleTemplateId,
            HasDecimals = f.HasDecimals,
        };
    }

    /// <summary>Gli intervalli. Quelli del modello, se nessuno li ha cambiati, restano quel blocco lì; cambiati sono un blocco nuovo, o si cambierebbero anche
    /// alle altre abitudini che lo usano.</summary>
    private BlockSpec Rounds()
    {
        var rows = SessionBrick.Segments.Where(s => !string.IsNullOrWhiteSpace(s.Name)).ToList();
        if (_broughtRounds is { } was && rows.Select(s => s.Name.Trim()).SequenceEqual(was.Elements.Select(e => e.Name))) return was;
        return new BlockSpec(_roundsId, _broughtRounds?.Name ?? Strings.Template_Text_Round, _broughtRounds?.Repeat ?? BlockRepeat.Free, _broughtRounds?.RepeatCount, _broughtRounds?.SortOrder ?? After,
            [.. rows.Select((s, i) => new ElementSpec(s.Id, ElementKind.Time, i) { Name = s.Name.Trim(), UnitId = s.Unit?.Id, UnitNature = s.Unit is null ? null : MeasureRules.Of(ElementKind.Time, s.Unit) })]);
    }

    /// <summary>I campi che si compilano registrando, blocchi compresi: non il tempo di una sessione, «+1» e gli intervalli.</summary>
    internal IReadOnlyList<ElementSpec> FilledFields()
    {
        if (Abstinence || CountsOccurrences) return [];
        var content = Content();
        var rounds = content.Blocks.Where(OldComposition.IsRounds).SelectMany(b => b.Elements).Select(e => e.Id).ToHashSet();
        return [.. content.InOrder().Where(e => !IsSessionTime(e) && !rounds.Contains(e.Id))];
    }

    /// <summary>Il tempo che prende il cronometro. Un campo Tempo a cui manca ancora l'unità non lo è.</summary>
    internal bool IsSessionTime(ElementSpec e) => (Sessions && e.Id == Own(ElementKind.Time).Id) || (KeptTimer is { } timer && e.Id == timer.Id);

    /// <summary>Il nome di un elemento; senza, quello della sua specie.</summary>
    internal static string LabelOf(ElementSpec e) => e.Name ?? DefaultName(NatureOf(e.Kind));

    internal static FieldNature NatureOf(ElementKind kind) => kind switch
    {
        ElementKind.Time => FieldNature.Time,
        ElementKind.Rating => FieldNature.Scale,
        ElementKind.Text => FieldNature.Text,
        _ => FieldNature.Quantity,
    };

    internal UnitOfMeasure? UnitOf(Guid? id) => id is null ? null : AvailableUnits.FirstOrDefault(u => u.Id == id);

    // ===== Dal modello =====

    /// <summary>Riempie il creatore dal modello <paramref name="templateId"/>: l'inverso di <see cref="BuildTemplate"/>, e crearla da qui dà la stessa abitudine di
    /// <c>HabitTemplateService.InstantiateAsync</c>. Da chiamare su un creatore nuovo, dopo <see cref="InitializeAsync"/>. I testi di un modello ufficiale passano
    /// da <see cref="OfficialTexts"/> (per Id), quelli di un modello dell'utente restano come li ha scritti. Un'unità o una scala che non si trova lascia il campo
    /// incompleto (lo blocca <see cref="CanLaunch"/>).</summary>
    /// <exception cref="HabitTemplateNotFoundException">Il modello non c'è.</exception>
    /// <exception cref="NotSupportedException">Il modello non si può leggere.</exception>
    public async Task LoadTemplateAsync(Guid templateId, CancellationToken ct = default)
    {
        var template = await _templates.GetAsync(templateId, ct).ConfigureAwait(true) ?? throw new HabitTemplateNotFoundException(templateId);
        var payload = TemplatePayloadJson.Read(template.PayloadJson);
        string Text(string seeded) => OfficialTexts.TemplateText(templateId, seeded);
        var node = _brought = payload.Node;

        // Un modello dell'utente si chiama come lo chiama l'utente: rinominato, dà il nome nuovo (come InstantiateAsync).
        Name = template.IsOfficial ? Text(node.Name) : template.Name;
        Description = OfficialTexts.TemplateDescription(template);
        if (!string.IsNullOrWhiteSpace(node.Color)) Color = node.Color;
        Icon = node.Icon;
        if (node.Prefs?.JournalGesture is { } gesture) JournalGesture = gesture;
        var ids = LoadContent(payload, Text);
        LoadRules(node.Rules ?? new TemplateRules(), Text);
        if (node.Goal is { } goal) LoadGoal(goal, ids, Text);
        Recompute();
    }

    /// <returns>L'id che ogni elemento sciolto del modello ha preso qui: ogni abitudine ha i suoi.</returns>
    private Dictionary<Guid, Guid> LoadContent(TemplatePayload payload, Func<string, string> text)
    {
        ElementSpec Say(ElementSpec e) => e.Name is null ? e : e with { Name = text(e.Name) };
        var content = payload.ContentOf(payload.Node, code => FindOrStageUnit(code, payload.Units), code => FindOrStageScale(code, payload.Scales));
        var ids = content.Loose.ToDictionary(e => e.Id, _ => Guid.NewGuid());
        // Chi ha un'unità che non si trova non è una sessione: è un campo a cui l'unità va ridata.
        Guid[] sessions = [.. payload.Node.Elements.Where(e => e is { Kind: ElementKind.Time, Unit: null }).OrderBy(e => e.SortOrder).Select(e => ids[e.Id])];
        ElementSpec[] loose = [.. content.Loose.OrderBy(e => e.SortOrder).Select(e => Say(e) with { Id = ids[e.Id] })];
        BlockSpec[] blocks = [.. content.Blocks.OrderBy(b => b.SortOrder).Select(b => b with { Name = text(b.Name), Elements = [.. b.Elements.OrderBy(e => e.SortOrder).Select(Say)] })];

        if (loose is [{ Kind: ElementKind.Elapsed } elapsed])
        {
            (_broughtOwn, Abstinence) = (elapsed, true);
            return ids;
        }
        if (loose is [{ } tally] && OldComposition.IsTally(tally) && blocks.Length == 0)
        {
            (_broughtOwn, CountsOccurrences) = (tally, true);
            return ids;
        }

        var timeField = loose.Any(e => e.Kind == ElementKind.Time && !sessions.Contains(e.Id));
        foreach (var e in loose)
        {
            if (e.Id == sessions.FirstOrDefault())
            {
                if (timeField) _broughtTimer = e;
                else (_broughtOwn, Sessions) = (e, true);
            }
            // Un testo sta in un campo solo quando è tutto ciò che c'è: accanto ad altro, per questo modulo sarebbe un diario.
            else if (sessions.Contains(e.Id) || (e.Kind == ElementKind.Text && loose.Length + blocks.Length > 1) || !CanAddField(NatureOf(e.Kind))) _keptElements.Add(e);
            else AddField(NatureOf(e.Kind), e);
        }

        // Gli intervalli hanno un mattone; gli altri blocchi passano interi. Prima gli altri: il mattone c'è solo se l'abitudine registra già qualcosa.
        var rounds = blocks.FirstOrDefault(b => OldComposition.IsRounds(b) && b.Elements.All(e => e.Name is not null));
        _keptBlocks.AddRange(blocks.Where(b => b != rounds));
        Recompute();
        if (rounds is null) return ids;
        if (SessionBrick.IsAvailable) LoadRounds(rounds);
        else _keptBlocks.Add(rounds);
        return ids;
    }

    private void LoadRounds(BlockSpec rounds)
    {
        _broughtRounds = rounds;
        SessionBrick.HasSession = true;
        // Via i due segmenti di partenza, uno alla volta (mai Clear su una collezione bindata): il modello dice i suoi.
        while (SessionBrick.Segments.Count > 0) SessionBrick.Segments.RemoveAt(SessionBrick.Segments.Count - 1);
        foreach (var e in rounds.Elements) SessionBrick.Segments.Add(new SegmentRowViewModel { Name = e.Name!, Unit = UnitOf(e.UnitId) });
    }

    private void LoadRules(TemplateRules rules, Func<string, string> text)
    {
        Schedule.ScheduleType = ScheduleChoices.Read(rules.ScheduleType);
        Schedule.WeeklyTarget = rules.ScheduleWeeklyTarget;
        Schedule.EveryXDays = rules.ScheduleEveryXDays;
        Schedule.StreakMode = rules.StreakMode;
        Schedule.StreakRecovery = rules.StreakRecovery;
        Schedule.StreakToleranceMinutes = rules.StreakToleranceMinutes;
        foreach (var day in DaysOf(rules.ScheduleDaysJson))
            if (Schedule.Days.FirstOrDefault(d => d.DayKey == day) is { } toggle) toggle.IsSelected = true;
        foreach (var day in ScheduleChoices.ReadMonthDays(rules.ScheduleMonthlyDaysJson)) Schedule.MonthDays[day - 1].IsSelected = true;
        Repeatable = rules.Repeatable;
        foreach (var label in rules.SeriesLabels ?? []) SeriesLabels.Add(new SeriesLabelRowViewModel { Name = text(label) });
    }

    private static string[] DaysOf(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return [];
        try { return JsonSerializer.Deserialize<string[]>(json) ?? []; }
        catch (JsonException) { return []; }   // un elenco di giorni illeggibile è un programma incompleto, non un errore
    }

    private void LoadGoal(TemplateGoal goal, Dictionary<Guid, Guid> ids, Func<string, string> text)
    {
        var element = goal.ElementId is { } id ? ids.GetValueOrDefault(id, id) : (Guid?)null;
        if (!GoalBrick.IsAvailable || !Content().Has(element, goal.BlockId)) return;
        GoalBrick.Load(goal.Target, string.IsNullOrWhiteSpace(goal.Name) ? null : text(goal.Name), goal.Period, goal.RollingDays);
        _broughtMeasure = (element, goal.BlockId);
    }

    // Per codice, senza badare alle maiuscole, come InstantiateAsync. Un codice che il catalogo non ha ma che il modello definisce (un'unità inventata) si
    // prepara di nuovo, come ConfirmCustomUnit.
    private UnitOfMeasure? FindOrStageUnit(string code, IReadOnlyList<TemplateUnit> definitions)
    {
        bool Same(string other) => string.Equals(other, code, StringComparison.OrdinalIgnoreCase);
        if (AvailableUnits.FirstOrDefault(u => Same(u.Code)) is { } known) return known;
        if (definitions.FirstOrDefault(d => Same(d.Code)) is not { } def) return null;
        var unit = new UnitOfMeasure { Id = Guid.NewGuid(), Code = def.Code, Name = def.Name, Symbol = def.Symbol, Nature = def.Nature };
        _stagedUnits.Add(unit);
        AvailableUnits.Add(unit);
        return unit;
    }

    private Guid? FindOrStageScale(string code, IReadOnlyList<TemplateScale> definitions)
    {
        bool Same(string other) => string.Equals(other, code, StringComparison.OrdinalIgnoreCase);
        if (AvailableScales.FirstOrDefault(s => Same(s.Code)) is { } known) return known.Id;
        if (definitions.FirstOrDefault(d => Same(d.Code)) is not { } def) return null;
        var scale = new ScaleTemplate
        {
            Id = Guid.NewGuid(), Code = def.Code, Name = def.Name, MinValue = def.MinValue, MaxValue = def.MaxValue, Precision = def.Precision,
            Anchors = [.. def.Anchors.Select(a => new ScaleAnchor { Id = Guid.NewGuid(), Value = a.Value, Label = a.Label })],
        };
        _stagedScales.Add(scale);
        AvailableScales.Add(scale);
        return scale.Id;
    }

    /// <summary>«Dal modello arrivano anche: …»: i blocchi e gli elementi che qui non hanno un posto, e i nomi delle sezioni di Configura dove si cambia il resto;
    /// null se si vede già tutto.</summary>
    public string? BroughtByTemplate
    {
        get
        {
            var prefs = _brought?.Prefs;
            List<string> parts = [.. _keptBlocks.Select(b => b.Name), .. _keptElements.Select(LabelOf)];
            if (_brought?.ResetTime is not null) parts.Add(Strings.Editor_Section_ResetTime);
            if (KeptTimer is not null) parts.Add(Strings.Editor_Section_Timer);
            if (prefs?.Strip is not null || prefs?.KeyFigure is not null) parts.Add(Strings.Editor_Section_HomeRow);
            if (_brought?.Rules?.NoteMarkerColor is not null) parts.Add(Strings.Editor_Section_Notes);
#pragma warning disable CA1863 // CompositeFormat caching not worth it for a line that changes with the culture
            return parts.Count == 0 ? null : string.Format(CultureInfo.CurrentCulture, Strings.HabitBuilder_BroughtByTemplate, string.Join(", ", parts));
#pragma warning restore CA1863
        }
    }

    // ===== L'obiettivo =====

    /// <summary>Che cosa conta l'obiettivo: quello che contava nel modello, o il primo campo i cui valori si sommano (di un peso o di un voto il totale non vuol
    /// dire niente), o le volte.</summary>
    private GoalMeasure Counted(HabitContent content)
    {
        GoalMeasure Of(ElementSpec e) => GoalMeasure.Of(FieldOf(e), UnitOf(e.UnitId));
        if (_broughtMeasure is { } measure && content.Has(measure.Element, measure.Block))
            return measure.Block is { } block ? new GoalMeasure(null, content.Blocks.First(b => b.Id == block).Name, null, null)
                : measure.Element is { } element ? Of(content.InOrder().First(e => e.Id == element))
                : GoalMeasure.Times;
        return Fields.Select(ElementOf).FirstOrDefault(e => GoalMeasure.CanAddUp(FieldOf(e), UnitOf(e.UnitId))) is { } first ? Of(first) : GoalMeasure.Times;
    }

    private static MetricDefinition FieldOf(ElementSpec e) => OldComposition.ToField(Guid.Empty, e with { Name = LabelOf(e) });

    private Goal? BuildGoal(Guid nodeId)
    {
        var goal = GoalBrick.Build(nodeId, Name.Trim());
        if (goal is not null && _broughtMeasure is { Block: { } block } && Content().Has(null, block)) goal.BlockId = block;
        return goal;
    }

    // ===== Al modello =====

    /// <summary>La composizione com'è adesso. Unità e scale dell'utente viaggiano con lei: in un altro archivio non ci sono.</summary>
    private TemplatePayload BuildTemplate()
    {
        var content = Content();
        string? UnitCode(Guid id) => UnitOf(id)?.Code;
        string? ScaleCode(Guid id) => AvailableScales.FirstOrDefault(s => s.Id == id)?.Code;
        var prefs = BuildUiPrefs();
        return new TemplatePayload
        {
            Node = new TemplateNode
            {
                Name = Name.Trim(),
                Color = Color,
                Icon = Icon,
                ResetTime = _brought?.ResetTime,
                Elements = [.. content.Loose.Select(e => TemplateElement.Of(e, UnitCode, ScaleCode))],
                Blocks = [.. content.Blocks.Select(b => new TemplateBlockUse(b.Id, b.SortOrder))],
                Rules = RulesOf(BuildConfig(Guid.Empty)),
                Prefs = prefs == new HabitUiPrefs() ? null : prefs,
                Goal = BuildGoal(Guid.Empty) is { } g
                    ? new TemplateGoal
                    {
                        Name = string.IsNullOrWhiteSpace(GoalBrick.Name) ? null : g.Name,   // assente = quello dell'abitudine
                        Target = g.TargetValue, Period = g.PeriodType, RollingDays = g.RollingDays, ElementId = g.ElementId, BlockId = g.BlockId,
                    }
                    : null,
            },
            Blocks = [.. content.Blocks.Select(b => TemplateBlock.Of(b, UnitCode, ScaleCode))],
            Units = [.. AvailableUnits.Where(u => !u.IsOfficial && content.InOrder().Any(e => e.UnitId == u.Id)).Select(u => new TemplateUnit(u.Code, u.Name, u.Symbol, u.Nature))],
            Scales = [.. AvailableScales.Where(s => !s.IsOfficial && content.InOrder().Any(e => e.ScaleId == s.Id)).Select(s =>
                new TemplateScale(s.Code, s.Name, s.MinValue, s.MaxValue, s.Precision, [.. s.Anchors.OrderBy(a => a.Value).Select(a => new TemplateAnchor(a.Value, a.Label))]))],
        };
    }

    /// <summary>Le regole del modello sono quelle che «Crea» darebbe all'abitudine: le due strade non possono divergere.</summary>
    private TemplateRules RulesOf(HabitConfig config) => new()
    {
        ScheduleType = config.ScheduleType,
        ScheduleDaysJson = config.ScheduleDaysJson,
        ScheduleWeeklyTarget = config.ScheduleWeeklyTarget,
        ScheduleEveryXDays = config.ScheduleEveryXDays,
        ScheduleMonthlyDaysJson = config.ScheduleMonthlyDaysJson,
        StreakMode = config.StreakMode,
        StreakRecovery = config.StreakRecovery,
        StreakToleranceMinutes = config.StreakToleranceMinutes,
        NoteMarkerColor = config.NoteMarkerColor,
        Repeatable = config.Repeatable,
        SeriesLabels = config.SeriesLabelsJson is null ? null : NamedSeriesLabels(),
    };

    /// <summary>Per le prove: il modello che «Salva come modello» scriverebbe.</summary>
    internal string BuildTemplatePayloadJsonForTest() => TemplatePayloadJson.Write(BuildTemplate());
}
