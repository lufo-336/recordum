using Recordum.Plugins.Contracts.Charts;

namespace Recordum.Plugins.ChartEngine.Layout;

/// <summary>Mette in posizione un grafico: scale, tacche, barre affiancate o impilate, linee che si interrompono dove i dati
/// mancano, fette. Solo numeri: niente colori e niente piattaforma.</summary>
public static class ChartLayout
{
    /// <summary>Oltre questa larghezza una barra sembra un muro: tre giorni di dati non riempiono la finestra.</summary>
    public const double MaxBar = 28;

    private const double BarShare = 0.72;
    private const double DotRoom = 8;
    private const double AxisGap = 8;

    private readonly record struct Value(int Series, int Point, double X, double Y);

    public static ChartScene Arrange(ChartRenderModel model, double width, double height, ChartLettering letters)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(letters);
        if (width <= 0 || height <= 0) return ChartScene.Empty;
        var values = ValuesOf(model);
        if (values.Count == 0) return ChartScene.Empty;
        return model.Kind == ChartKind.Pie ? Pie(values, width, height) : Plane(model, values, width, height, letters);
    }

    private static List<Value> ValuesOf(ChartRenderModel model) => model.Series
        .SelectMany((s, i) => s.Points.Select((p, j) => new Value(i, j, p.X, p.Y)))
        .Where(v => double.IsFinite(v.X) && double.IsFinite(v.Y))
        .OrderBy(v => v.X).ThenBy(v => v.Series).ToList();

    private static ChartScene Plane(ChartRenderModel model, List<Value> values, double width, double height, ChartLettering letters)
    {
        // ---- quanto resta al disegno ----
        var (top, plotHeight) = Room(model, height, letters);
        var (low, high, marks) = Heights(model, values, plotHeight, letters);
        var gutter = model.AlignedWith.Select(m => GutterOf(m, height, letters)).Append(Gutter(marks, letters)).Max();
        var plot = new ChartRect(Math.Min(gutter, width), top, Math.Max(0, width - gutter), plotHeight);
        double Down(double y) => plot.Bottom - (y - low) / (high - low) * plot.Height;
        var zero = Down(Math.Clamp(0, low, high));

        // ---- da quando a quando ----
        var step = model.XAxis.Step > 0 ? model.XAxis.Step : 1;
        var from = Math.Min(model.XAxis.From ?? double.MaxValue, values[0].X);
        var to = Math.Max(model.XAxis.To ?? double.MinValue, values[^1].X);
        var end = Math.Max(to + 1, values[^1].X + step);
        double Across(double x) => plot.X + (x - from) / (end - from) * plot.Width;
        double Middle(double x) => Across(x + step / 2);
        var slot = step / (end - from) * plot.Width;

        var stops = values.GroupBy(v => v.X).Select(g => new ChartStop(Middle(g.Key), g.Select(v => (v.Series, v.Point)).ToList())).ToList();
        var scene = new ChartScene
        {
            Plot = plot, Zero = zero, Stops = stops,
            YTicks = marks.Select(m => new ChartGuide(Down(m.At), m.Text)).ToList(),
            XTicks = Under(model.XAxis, from, end, step, plot, width, letters, Across),
            References = model.References.Select(r => new ChartGuide(Down(r.Y), r.Label)).ToList(),
        };

        switch (model.Kind)
        {
            case ChartKind.Bar:
                return scene with { Bars = SideBySide(values, model.Series.Count, slot, Middle, Down, zero) };
            case ChartKind.StackedBar:
                return scene with { Bars = Stacked(values, slot, Middle, Down) };
            case ChartKind.Scatter:
                return scene with { Dots = values.Select(v => new ChartDot(v.Series, v.Point, new ChartSpot(Middle(v.X), Down(v.Y)))).ToList() };
            default:
                var (strokes, dots) = Lines(values, step, model.Kind == ChartKind.Line, Middle, Down);
                return scene with { Strokes = strokes, Dots = dots };
        }
    }

    private static (double Top, double Height) Room(ChartRenderModel model, double height, ChartLettering letters)
    {
        var top = letters.LineHeight / 2 + (string.IsNullOrEmpty(model.YAxis.Label) ? 0 : letters.LineHeight + 4);
        return (top, Math.Max(0, height - top - letters.LineHeight - AxisGap));
    }

    private static double Gutter(IReadOnlyList<ChartTick> marks, ChartLettering letters) => marks.Count == 0 ? 0 : marks.Max(m => letters.Width(m.Text)) + AxisGap;

    /// <summary>Quanto posto vogliono a sinistra le scritte di un grafico vicino, alto come questo.</summary>
    private static double GutterOf(ChartRenderModel neighbour, double height, ChartLettering letters)
        => neighbour.Kind != ChartKind.Pie && ValuesOf(neighbour) is { Count: > 0 } values
            ? Gutter(Heights(neighbour, values, Room(neighbour, height, letters).Height, letters).Marks, letters) : 0;

    // ---- in verticale ----

    private static (double Low, double High, IReadOnlyList<ChartTick> Marks) Heights(
        ChartRenderModel model, List<Value> values, double room, ChartLettering letters)
    {
        var axis = model.YAxis;
        var (min, max) = model.Kind == ChartKind.StackedBar
            ? (values.GroupBy(v => v.X).Min(g => g.Sum(v => Math.Min(0, v.Y))), values.GroupBy(v => v.X).Max(g => g.Sum(v => Math.Max(0, v.Y))))
            : (values.Min(v => v.Y), values.Max(v => v.Y));
        foreach (var r in model.References) (min, max) = (Math.Min(min, r.Y), Math.Max(max, r.Y));
        // Barre e aree si leggono per quanto sono alte: senza lo zero mentirebbero.
        if (model.Kind is ChartKind.Bar or ChartKind.StackedBar or ChartKind.Area) (min, max) = (Math.Min(0, min), Math.Max(0, max));
        if (axis.From is { } from) min = Math.Min(min, from);
        if (axis.To is { } to) max = Math.Max(max, to);

        if (axis.Ticks is { Count: > 0 } named)
        {
            if (min == max) max = min + 1;
            return (min, max, Thinned(named, letters.LineHeight, room / (max - min)));
        }
        var most = (int)Math.Clamp(room / (letters.LineHeight * 1.7), 2, 5);
        var steps = axis.Scale == ChartScale.Duration ? NiceTicks.Durations(min, max, most) : NiceTicks.Numbers(min, max, most, axis.WholeNumbers);
        return (steps[0], steps[^1], steps.Select(s =>
            new ChartTick(s, axis.Scale == ChartScale.Duration ? NiceTicks.DurationText(s) : NiceTicks.NumberText(s))).ToList());
    }

    /// <summary>I nomi che stanno uno sopra l'altro senza toccarsi: il primo e l'ultimo restano sempre.</summary>
    private static List<ChartTick> Thinned(IReadOnlyList<ChartTick> named, double line, double perUnit)
    {
        var sorted = named.OrderBy(t => t.At).ToList();
        var last = sorted[^1];
        var kept = new List<ChartTick> { sorted[0] };
        foreach (var t in sorted.Skip(1).SkipLast(1))
            if ((t.At - kept[^1].At) * perUnit >= line && (last.At - t.At) * perUnit >= line) kept.Add(t);
        if (sorted.Count > 1) kept.Add(last);
        return kept;
    }

    // ---- in orizzontale ----

    private static List<ChartGuide> Under(ChartAxisModel axis, double from, double end, double step, ChartRect plot, double width,
        ChartLettering letters, Func<double, double> across)
    {
        List<ChartGuide> ticks;
        if (axis.Ticks is { } given) ticks = given.Select(t => new ChartGuide(across(t.At), t.Text)).ToList();
        else if (axis.Scale == ChartScale.Time)
            ticks = NiceTicks.Days(DateOnly.FromDayNumber((int)from), DateOnly.FromDayNumber((int)end - 1), plot.Width, letters.Width, every: step)
                // La data di una settimana sta sotto la sua barra, e il nome di un mese sotto quella del mese; se le barre sono settimane,
                // il mese sta dove comincia davvero.
                .Select(t => new ChartGuide(across(t.At + (step >= NiceTicks.MonthStep || ((t.At - from) % step == 0 && t.Text.Contains(' ')) ? step : 1) / 2), t.Text)).ToList();
        else ticks = NiceTicks.Numbers(from, end - step, 5).Where(n => n >= from && n < end).Select(n => new ChartGuide(across(n + step / 2), NiceTicks.NumberText(n))).ToList();

        var inside = ticks.Where(t => t.At - letters.Width(t.Text) / 2 >= 0 && t.At + letters.Width(t.Text) / 2 <= width).ToList();
        if (inside.Count > 0 || ticks.Count == 0) return inside;
        var half = letters.Width(ticks[0].Text) / 2;
        return half * 2 > width ? [] : [ticks[0] with { At = Math.Clamp(ticks[0].At, half, width - half) }];
    }

    // ---- barre ----

    private static double BarWidth(double slot) => Math.Max(Math.Min(slot, 1), Math.Min(slot * BarShare, MaxBar));

    private static List<ChartBar> SideBySide(List<Value> values, int series, double slot, Func<double, double> middle, Func<double, double> down, double zero)
    {
        var bar = BarWidth(slot / series);
        return values.Select(v =>
        {
            var left = middle(v.X) + (v.Series - series / 2.0) * bar;
            var y = down(v.Y);
            return new ChartBar(v.Series, v.Point, new ChartRect(left, Math.Min(y, zero), bar, Math.Abs(y - zero)));
        }).ToList();
    }

    private static List<ChartBar> Stacked(List<Value> values, double slot, Func<double, double> middle, Func<double, double> down)
    {
        var width = BarWidth(slot);
        var bars = new List<ChartBar>(values.Count);
        foreach (var column in values.GroupBy(v => v.X))
        {
            double above = 0, below = 0;
            foreach (var v in column)
            {
                var start = v.Y >= 0 ? above : below;
                double a = down(start), b = down(start + v.Y);
                bars.Add(new ChartBar(v.Series, v.Point, new ChartRect(middle(v.X) - width / 2, Math.Min(a, b), width, Math.Abs(a - b))));
                if (v.Y >= 0) above += v.Y; else below += v.Y;
            }
        }
        return bars;
    }

    // ---- linee ----

    private static (List<ChartStroke>, List<ChartDot>) Lines(List<Value> values, double step, bool dotted, Func<double, double> middle, Func<double, double> down)
    {
        var strokes = new List<ChartStroke>();
        var dots = new List<ChartDot>();
        foreach (var line in values.GroupBy(v => v.Series).Select(g => g.ToList()))
        {
            var hole = Hole(line, step);
            var few = dotted && line.Count > 1 && (middle(line[^1].X) - middle(line[0].X)) / (line.Count - 1) >= DotRoom;
            for (int start = 0, i = 1; i <= line.Count; i++)
            {
                if (i < line.Count && line[i].X - line[i - 1].X <= hole) continue;
                var piece = line.GetRange(start, i - start);
                if (piece.Count > 1) strokes.Add(new ChartStroke(line[0].Series, piece.Select(v => new ChartSpot(middle(v.X), down(v.Y))).ToList()));
                if (few || piece.Count == 1) dots.AddRange(piece.Select(v => new ChartDot(v.Series, v.Point, new ChartSpot(middle(v.X), down(v.Y)))));
                start = i;
            }
        }
        return (strokes, dots);
    }

    /// <summary>Oltre quale distanza due punti non si uniscono: una settimana per chi registra ogni giorno, quattro volte il
    /// solito per chi registra più di rado (chi si pesa la domenica ha una linea sola).</summary>
    private static double Hole(List<Value> line, double step)
    {
        if (line.Count < 2) return double.MaxValue;
        var gaps = line.Zip(line.Skip(1), (a, b) => b.X - a.X).Order().ToList();
        return Math.Max(7, 4 * Math.Max(step, gaps[gaps.Count / 2]));
    }

    // ---- torta ----

    private static ChartScene Pie(List<Value> values, double width, double height)
    {
        var totals = values.GroupBy(v => v.Series).OrderBy(g => g.Key).Select(g => (Series: g.Key, Point: g.First().Point, Sum: g.Sum(v => v.Y))).Where(t => t.Sum > 0).ToList();
        var all = totals.Sum(t => t.Sum);
        if (all <= 0) return ChartScene.Empty;
        var slices = new List<ChartSlice>(totals.Count);
        double done = 0;
        foreach (var t in totals)
        {
            slices.Add(new ChartSlice(t.Series, done / all * 360, t.Sum / all * 360));
            done += t.Sum;
        }
        return new ChartScene
        {
            Plot = new ChartRect(0, 0, width, height), Center = new ChartSpot(width / 2, height / 2), Radius = Math.Max(0, Math.Min(width, height) / 2 - 2),
            Slices = slices, Stops = totals.Select(t => new ChartStop(width / 2, [(t.Series, t.Point)])).ToList(),
        };
    }
}
