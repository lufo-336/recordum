using System.Text.Json;
using System.Text.Json.Serialization;
using Recordum.Core.Content;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Core.Services;

namespace Recordum.Core.Templates;

/// <summary>Una composizione salvata: un'abitudine, o un gruppo con tutto quello che ha dentro. Unità e scale si chiamano per codice, perché ogni archivio ha i
/// suoi id; i blocchi per id, perché sono gli stessi in tutti i modelli e in tutte le abitudini che li usano.</summary>
public sealed record TemplatePayload
{
    public required TemplateNode Node { get; init; }

    /// <summary>I blocchi che le abitudini usano, una volta sola.</summary>
    public IReadOnlyList<TemplateBlock> Blocks { get; init; } = [];

    /// <summary>Solo quelle dell'utente: le ufficiali ci sono in ogni archivio.</summary>
    public IReadOnlyList<TemplateUnit> Units { get; init; } = [];

    /// <inheritdoc cref="Units"/>
    public IReadOnlyList<TemplateScale> Scales { get; init; } = [];

    /// <summary>Di che cosa è fatta un'abitudine di questo modello, con gli id del modello.</summary>
    public HabitContent ContentOf(TemplateNode node, Func<string, UnitOfMeasure?> unit, Func<string, Guid?> scaleId)
    {
        ArgumentNullException.ThrowIfNull(node);
        return new([.. node.Elements.Select(e => e.ToSpec(unit, scaleId))], [.. node.Blocks.Select(use => Blocks.Single(b => b.Id == use.Id).ToSpec(use.SortOrder, unit, scaleId))]);
    }
}

public sealed record TemplateNode
{
    public required string Name { get; init; }

    /// <summary>Solo per le figlie: quella della radice è la descrizione del modello.</summary>
    public string? Description { get; init; }

    public string? Color { get; init; }
    public string? Icon { get; init; }
    public TimeOnly? ResetTime { get; init; }

    public IReadOnlyList<TemplateElement> Elements { get; init; } = [];
    public IReadOnlyList<TemplateBlockUse> Blocks { get; init; } = [];

    /// <summary>Null = quelle di partenza, e per un gruppo sempre.</summary>
    public TemplateRules? Rules { get; init; }

    /// <summary>Come si presenta in Home. Le colonne aperte non sono composizione: sono come si è lasciata la schermata.</summary>
    public HabitUiPrefs? Prefs { get; init; }

    public TemplateGoal? Goal { get; init; }

    /// <summary>C'è solo in un gruppo, anche vuoto: le figlie nell'ordine in cui stanno.</summary>
    public IReadOnlyList<TemplateNode>? Children { get; init; }

    [JsonIgnore]
    public bool IsGroup => Children is not null;
}

/// <param name="Id">Dentro un blocco è il suo; sciolto vale solo nel modello, e serve all'obiettivo per dire quale conta.</param>
public sealed record TemplateElement(Guid Id, ElementKind Kind, int SortOrder)
{
    public string? Name { get; init; }

    /// <summary>Il codice dell'unità.</summary>
    public string? Unit { get; init; }

    /// <summary>Il codice della scala.</summary>
    public string? Scale { get; init; }

    public ElementLook? Look { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool IsCounted { get; init; }

    public decimal? Step { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool HasDecimals { get; init; }

    public static TemplateElement Of(ElementSpec element, Func<Guid, string?> unitCode, Func<Guid, string?> scaleCode)
    {
        ArgumentNullException.ThrowIfNull(element);
        ArgumentNullException.ThrowIfNull(unitCode);
        ArgumentNullException.ThrowIfNull(scaleCode);
        return new(element.Id, element.Kind, element.SortOrder)
        {
            Name = element.Name,
            Unit = element.UnitId is { } unit ? unitCode(unit) : null,
            Scale = element.ScaleId is { } scale ? scaleCode(scale) : null,
            Look = element.Look,
            IsCounted = element.IsCounted,
            Step = element.Step,
            HasDecimals = element.HasDecimals,
        };
    }

    public ElementSpec ToSpec(Func<string, UnitOfMeasure?> unit, Func<string, Guid?> scaleId)
    {
        ArgumentNullException.ThrowIfNull(unit);
        ArgumentNullException.ThrowIfNull(scaleId);
        var measuredIn = Unit is { } code ? unit(code) : null;
        return new(Id, Kind, SortOrder)
        {
            Name = Name,
            UnitId = measuredIn?.Id,
            UnitNature = measuredIn is null ? null : MeasureRules.Of(Kind, measuredIn),
            ScaleId = Scale is { } scale ? scaleId(scale) : null,
            Look = Look,
            IsCounted = IsCounted,
            Step = Step,
            HasDecimals = HasDecimals,
        };
    }
}

/// <param name="Id">Quello vero: se fra i blocchi di chi usa il modello c'è già, vale il suo, com'è adesso.</param>
public sealed record TemplateBlock(Guid Id, string Name, BlockRepeat Repeat, int? RepeatCount, IReadOnlyList<TemplateElement> Elements)
{
    public static TemplateBlock Of(BlockSpec block, Func<Guid, string?> unitCode, Func<Guid, string?> scaleCode)
    {
        ArgumentNullException.ThrowIfNull(block);
        return new(block.Id, block.Name, block.Repeat, block.RepeatCount, [.. block.Elements.Select(e => TemplateElement.Of(e, unitCode, scaleCode))]);
    }

    public BlockSpec ToSpec(int sortOrder, Func<string, UnitOfMeasure?> unit, Func<string, Guid?> scaleId) =>
        new(Id, Name, Repeat, RepeatCount, sortOrder, [.. Elements.Select(e => e.ToSpec(unit, scaleId))]);
}

/// <summary>Il posto di un blocco nella pagina di un'abitudine, fra gli elementi sciolti.</summary>
public sealed record TemplateBlockUse(Guid Id, int SortOrder);

/// <summary>Le regole di un'abitudine: quando è prevista, i giorni di fila, quante volte al giorno.</summary>
public sealed record TemplateRules
{
    public ScheduleType ScheduleType { get; init; }
    public string? ScheduleDaysJson { get; init; }
    public int? ScheduleWeeklyTarget { get; init; }
    public int? ScheduleEveryXDays { get; init; }
    public string? ScheduleMonthlyDaysJson { get; init; }
    public StreakMode StreakMode { get; init; }
    public StreakRecovery StreakRecovery { get; init; }
    public int? StreakToleranceMinutes { get; init; }
    public string? NoteMarkerColor { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Repeatable { get; init; }

    /// <summary>I nomi delle volte («Mattina», «Sera»).</summary>
    public IReadOnlyList<string>? SeriesLabels { get; init; }

    public static TemplateRules Of(HabitConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);
        return new()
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
            SeriesLabels = string.IsNullOrWhiteSpace(config.SeriesLabelsJson) ? null : JsonSerializer.Deserialize<List<string>>(config.SeriesLabelsJson),
        };
    }

    public void CopyTo(HabitConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);
        config.ScheduleType = ScheduleType;
        config.ScheduleDaysJson = ScheduleDaysJson;
        config.ScheduleWeeklyTarget = ScheduleWeeklyTarget;
        config.ScheduleEveryXDays = ScheduleEveryXDays;
        config.ScheduleMonthlyDaysJson = ScheduleMonthlyDaysJson;
        config.StreakMode = StreakMode;
        config.StreakRecovery = StreakRecovery;
        config.StreakToleranceMinutes = StreakToleranceMinutes;
        config.NoteMarkerColor = NoteMarkerColor;
        config.Repeatable = Repeatable;
        config.SeriesLabelsJson = SeriesLabels is { Count: > 0 } ? JsonSerializer.Serialize(SeriesLabels) : null;
    }
}

public sealed record TemplateGoal
{
    /// <summary>Null = quello dell'abitudine.</summary>
    public string? Name { get; init; }

    public decimal Target { get; init; }
    /// <summary>Mai <see cref="GoalPeriodType.Fixed"/>: le date di un obiettivo passato non si riusano.</summary>
    public GoalPeriodType Period { get; init; } = GoalPeriodType.Open;
    public int? RollingDays { get; init; }

    /// <summary>L'elemento che si somma, sciolto o di un blocco. Con <see cref="BlockId"/> si contano i giri; senza nessuno dei due, quante volte.</summary>
    public Guid? ElementId { get; init; }

    public Guid? BlockId { get; init; }

    /// <summary>Solo per un gruppo: i posti delle abitudini che contano, fra tutte le sue in ordine d'albero (i sottogruppi si attraversano); null = tutte.</summary>
    public IReadOnlyList<int>? Habits { get; init; }

    /// <summary>Solo per un gruppo: quante ne servono in un giorno; null = tutte.</summary>
    public int? Required { get; init; }
}

public sealed record TemplateUnit(string Code, string Name, string? Symbol, MeasureNature Nature);

public sealed record TemplateScale(string Code, string Name, int MinValue, int MaxValue, ScalePrecision Precision, IReadOnlyList<TemplateAnchor> Anchors);

public sealed record TemplateAnchor(int Value, string? Label);
