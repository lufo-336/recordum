using Recordum.Core.HomeRow;
using Recordum.Core.Services;

namespace Recordum.Core.Content;

/// <summary>Come si segna un'abitudine.</summary>
public enum RecordingWay
{
    /// <summary>Un tocco su «Fatto».</summary>
    Done,
    /// <summary>L'orologio di «Da quanto va avanti».</summary>
    Clock,
    /// <summary>«+N».</summary>
    CountUp,
    /// <summary>Si compila e si preme «Registra».</summary>
    Form,
}

/// <summary>Le domande a cui prima rispondeva il tipo. Si calcola dal contenuto: non si salva e non si mostra mai.</summary>
/// <param name="MainMeasure">Quella di Home, dei grafici e degli obiettivi. Null = non c'è niente da misurare.</param>
public sealed record HabitShape(RecordingWay Way, bool ManyTimesADay, ElementSpec? MainMeasure, StripStyle Strip, bool IsDiary)
{
    /// <param name="repeatable">L'opzione «più volte al giorno» dell'abitudine.</param>
    /// <param name="chosenMeasure">La misura scelta in «In Home». Se non c'è più, o non si misura, vale la prima.</param>
    public static HabitShape Of(HabitContent content, bool repeatable, Guid? chosenMeasure = null)
    {
        ArgumentNullException.ThrowIfNull(content);
        var elements = content.InOrder().ToList();
        var measures = elements.Where(e => e.Kind is not (ElementKind.Text or ElementKind.Elapsed)).ToList();
        var main = measures.Find(e => e.Id == chosenMeasure) ?? measures.FirstOrDefault();
        var way = WayOf(content);

        return new HabitShape(
            way,
            way == RecordingWay.CountUp || repeatable,
            main,
            StripOf(way, main, hasText: elements.Count > 0),
            IsDiary: content.Blocks.Count == 0 && elements.Count > 0 && elements.TrueForAll(e => e.Kind == ElementKind.Text));
    }

    private static RecordingWay WayOf(HabitContent content)
    {
        if (content.Loose.Count == 0 && content.Blocks.Count == 0) return RecordingWay.Done;
        if (content.Loose.Any(e => e.Kind == ElementKind.Elapsed)) return RecordingWay.Clock;
        // Solo quelle sciolte: dentro un blocco si conta il giro, e a salvare resta «Registra».
        return content.Loose.Any(e => e is { Kind: ElementKind.Quantity, IsCounted: true }) ? RecordingWay.CountUp : RecordingWay.Form;
    }

    private static StripStyle StripOf(RecordingWay way, ElementSpec? main, bool hasText)
    {
        if (way == RecordingWay.Clock) return StripStyle.Band;
        if (main is null) return hasText ? StripStyle.Dots : StripStyle.Squares;
        return main.Kind == ElementKind.Rating || main.UnitNature == MeasureNature.Reads ? StripStyle.Ramp : StripStyle.Bars;
    }
}
