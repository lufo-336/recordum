namespace Recordum.Plugins.Contracts.Charts;

/// <summary>Un grafico da disegnare: serie, assi e parole, già scritte nella lingua dell'app. Niente della piattaforma, e
/// niente del tema: i colori di testo e linee li mette chi disegna, che sa quando il tema cambia.</summary>
public sealed record ChartRenderModel(
    ChartKind Kind, string? Title, IReadOnlyList<ChartSeriesModel> Series, ChartAxisModel XAxis, ChartAxisModel YAxis)
{
    /// <summary>Il grafico detto in una frase, per chi non lo vede.</summary>
    public string Summary { get; init; } = "";

    /// <summary>Che cosa scrivere al posto del grafico quando non c'è niente da disegnare.</summary>
    public string EmptyText { get; init; } = "";

    /// <summary>Le righe di confronto: un obiettivo, quante volte chiede il programma.</summary>
    public IReadOnlyList<ChartReference> References { get; init; } = [];

    public bool ShowLegend { get; init; } = true;

    /// <summary>I grafici che stanno sopra e sotto a questo, alti uguale: a sinistra si lascia a tutti lo stesso posto per le scritte,
    /// così gli stessi giorni stanno in colonna.</summary>
    public IReadOnlyList<ChartRenderModel> AlignedWith { get; init; } = [];
}

/// <param name="ColorHex">"#RRGGBB", o null per il colore dell'abitudine sulla cui schermata sta il grafico.</param>
public sealed record ChartSeriesModel(string Label, string? ColorHex, IReadOnlyList<ChartPoint> Points);

/// <summary>Un valore di una serie. Un giorno senza dati non è un punto a zero: non c'è.</summary>
/// <param name="X">Il giorno (<see cref="DateOnly.DayNumber"/>) su un asse del tempo, altrimenti la posizione.</param>
/// <param name="Where">Come si chiama il punto: «martedì 3 dicembre», «7–8».</param>
/// <param name="Reading">Il valore come lo legge l'utente: «7 h 30 min», «3 giorni».</param>
public sealed record ChartPoint(double X, double Y, string Where = "", string Reading = "");

/// <summary>Una riga orizzontale di confronto.</summary>
public sealed record ChartReference(double Y, string Label);

public enum ChartScale
{
    Number,
    /// <summary>Giorni: X è un <see cref="DateOnly.DayNumber"/>.</summary>
    Time,
    /// <summary>Secondi, scritti in ore e minuti.</summary>
    Duration,
}

/// <param name="Label">Di che cosa sono i numeri («km», «giorni a settimana»): una volta, in cima all'asse.</param>
public sealed record ChartAxisModel(string? Label = null, ChartScale Scale = ChartScale.Number)
{
    /// <summary>Gli estremi da mostrare anche se i dati si fermano prima: il periodo scelto, i capi di una scala.</summary>
    public double? From { get; init; }

    /// <inheritdoc cref="From"/>
    public double? To { get; init; }

    /// <summary>Quanto spazio occupa un punto: 1 = un giorno (o un'ora), 7 = una settimana.</summary>
    public double Step { get; init; } = 1;

    /// <summary>I valori si contano: niente tacche a metà.</summary>
    public bool WholeNumbers { get; init; }

    /// <summary>Le tacche già decise, quando hanno un nome proprio: gli scaglioni di una scala, le ore.</summary>
    public IReadOnlyList<ChartTick>? Ticks { get; init; }
}

public readonly record struct ChartTick(double At, string Text);
