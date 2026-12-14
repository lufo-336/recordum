using Avalonia;
using Avalonia.Controls;
using Recordum.Presentation.ViewModels.Home;

namespace Recordum.UI.Controls;

/// <summary>Le misure delle tre versioni delle righe della Home, ereditate lungo l'albero visuale
/// (la Home le imposta su di sé, righe, strisce e intestazione le leggono).</summary>
public sealed record HomeRowsMetrics(double RowHeight, double Command, double Column, double Gap, bool HeaderInitials, bool Marks)
{
    public static readonly AttachedProperty<HomeRows> RowsProperty =
        AvaloniaProperty.RegisterAttached<HomeRowsMetrics, Control, HomeRows>("Rows", HomeRows.Comfortable, inherits: true);

    /// <summary>Vero sotto la cornice del telefono: righe e comandi da dito (spec §9.4). Ereditata come
    /// <see cref="RowsProperty"/>.</summary>
    public static readonly AttachedProperty<bool> TouchProperty =
        AvaloniaProperty.RegisterAttached<HomeRowsMetrics, Control, bool>("Touch", false, inherits: true);

    /// <summary>L'area attiva minima di un comando sotto il dito; a vista il comando resta di <see cref="Command"/>.</summary>
    public const double TouchTarget = 40;

    /// <summary>Larghezza minima dell'area toccabile sopra la cella di oggi (TEL5-13).</summary>
    public const double TodayIncrementMinWidth = 32;

    /// <summary>Margine destro della colonna comandi rispetto al bordo interno della scheda.</summary>
    public const double CommandTrailing = 7;

    private static readonly HomeRowsMetrics ComfortableMetrics = new(36, 28, 26, 0, HeaderInitials: false, Marks: false);
    private static readonly HomeRowsMetrics CompactMetrics = new(30, 24, 26, 0, HeaderInitials: true, Marks: false);
    private static readonly HomeRowsMetrics MarksMetrics = new(30, 24, 14, 3, HeaderInitials: true, Marks: true);

    // Telefono (mockup dell'onda 4: comando 32, celle 22). Le righe sono alte almeno quanto l'area attiva del comando.
    private static readonly HomeRowsMetrics TouchComfortableMetrics = new(44, 32, 26, 0, HeaderInitials: false, Marks: false);
    private static readonly HomeRowsMetrics TouchCompactMetrics = new(TouchTarget, 32, 22, 0, HeaderInitials: true, Marks: false);
    private static readonly HomeRowsMetrics TouchMarksMetrics = new(TouchTarget, 32, 14, 3, HeaderInitials: true, Marks: true);

    /// <summary>Altezza della cella disegnata da <see cref="HeatmapStrip"/> per il giorno di oggi.</summary>
    public double CellHeight => Marks ? Column : 24;

    public static HomeRows GetRows(Control element) => element.GetValue(RowsProperty);

    public static void SetRows(Control element, HomeRows value) => element.SetValue(RowsProperty, value);

    public static bool GetTouch(Control element) => element.GetValue(TouchProperty);

    public static void SetTouch(Control element, bool value) => element.SetValue(TouchProperty, value);

    public static double CommandsWidth(HomeRowsMetrics metrics)
    {
        ArgumentNullException.ThrowIfNull(metrics);
        return metrics.Command + CommandTrailing;
    }

    public static HomeRowsMetrics For(HomeRows rows, bool touch) => !touch ? For(rows) : rows switch
    {
        HomeRows.Compact => TouchCompactMetrics,
        HomeRows.Marks => TouchMarksMetrics,
        _ => TouchComfortableMetrics,
    };

    public static HomeRowsMetrics For(HomeRows rows) => rows switch
    {
        HomeRows.Compact => CompactMetrics,
        HomeRows.Marks => MarksMetrics,
        _ => ComfortableMetrics,
    };

    public static HomeRowsMetrics Of(Control element) => For(GetRows(element), GetTouch(element));

    public static int VisibleDays(HomeRows rows, double width)
    {
        var days = width >= 640 ? 14 : width >= 400 ? 7 : width >= 340 ? 5 : 4;
        return rows == HomeRows.Marks ? Math.Max(7, days) : days;
    }
}
