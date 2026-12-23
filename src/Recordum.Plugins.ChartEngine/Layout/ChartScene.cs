namespace Recordum.Plugins.ChartEngine.Layout;

/// <summary>Quanto è larga una scritta e quanto è alta una riga: lo sa chi disegna.</summary>
public sealed record ChartLettering(Func<string, double> Width, double LineHeight);

public readonly record struct ChartRect(double X, double Y, double Width, double Height)
{
    public double Right => X + Width;
    public double Bottom => Y + Height;
}

public readonly record struct ChartSpot(double X, double Y);

/// <param name="Series">L'indice della serie nel modello.</param>
/// <param name="Point">L'indice del punto nella sua serie.</param>
public sealed record ChartBar(int Series, int Point, ChartRect Rect);

/// <summary>Un tratto di linea senza buchi: almeno due punti.</summary>
public sealed record ChartStroke(int Series, IReadOnlyList<ChartSpot> Spots);

public sealed record ChartDot(int Series, int Point, ChartSpot At);

/// <param name="Start">Gradi da mezzogiorno, in senso orario.</param>
public sealed record ChartSlice(int Series, double Start, double Sweep);

/// <summary>Una tacca o una riga di confronto: la sua posizione lungo l'asse e la scritta.</summary>
public readonly record struct ChartGuide(double At, string Text);

/// <summary>Un punto dove ci si ferma col mouse o con le frecce: un giorno, con il valore di ogni serie che ce l'ha.</summary>
public sealed record ChartStop(double X, IReadOnlyList<(int Series, int Point)> Items);

/// <summary>Un grafico già messo in posizione: a chi disegna restano i colori.</summary>
public sealed record ChartScene
{
    public static ChartScene Empty { get; } = new();

    public ChartRect Plot { get; init; }

    /// <summary>L'altezza dello zero, da cui partono barre e aree.</summary>
    public double Zero { get; init; }

    public IReadOnlyList<ChartGuide> XTicks { get; init; } = [];
    public IReadOnlyList<ChartGuide> YTicks { get; init; } = [];
    public IReadOnlyList<ChartGuide> References { get; init; } = [];
    public IReadOnlyList<ChartBar> Bars { get; init; } = [];
    public IReadOnlyList<ChartStroke> Strokes { get; init; } = [];
    public IReadOnlyList<ChartDot> Dots { get; init; } = [];
    public IReadOnlyList<ChartSlice> Slices { get; init; } = [];
    public ChartSpot Center { get; init; }
    public double Radius { get; init; }

    /// <summary>Da sinistra a destra; per la torta, nell'ordine delle fette.</summary>
    public IReadOnlyList<ChartStop> Stops { get; init; } = [];

    public bool IsEmpty => Stops.Count == 0;

    /// <summary>La fermata sotto il mouse: il giorno più vicino, o la fetta. -1 se non ce n'è.</summary>
    public int Nearest(double x, double y)
    {
        if (Slices.Count > 0) return SliceAt(x, y);
        var best = -1;
        for (var i = 0; i < Stops.Count; i++)
            if (best < 0 || Math.Abs(Stops[i].X - x) < Math.Abs(Stops[best].X - x)) best = i;
        return best;
    }

    private int SliceAt(double x, double y)
    {
        double dx = x - Center.X, dy = y - Center.Y;
        if (dx * dx + dy * dy > Radius * Radius) return -1;
        var angle = Math.Atan2(dx, -dy) * 180 / Math.PI;
        if (angle < 0) angle += 360;
        for (var i = 0; i < Slices.Count; i++)
            if (angle < Slices[i].Start + Slices[i].Sweep) return i;
        return Slices.Count - 1;
    }
}
