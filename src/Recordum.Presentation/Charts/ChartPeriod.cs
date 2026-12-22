using Recordum.Core.Services;

namespace Recordum.Presentation.Charts;

/// <summary>Quanto indietro guarda un grafico dell'utente.</summary>
public enum ChartPeriod { Days30, Days90, Year, All, Custom }

/// <summary>Le parole con cui un grafico salvato ricorda le sue scelte. Una che questa versione non conosce torna al solito.</summary>
internal static class ChartTokens
{
    public static ChartPeriod Period(string? token) => token switch
    {
        "30d" => ChartPeriod.Days30,
        "1y" => ChartPeriod.Year,
        "all" => ChartPeriod.All,
        "custom" => ChartPeriod.Custom,
        _ => ChartPeriod.Days90,
    };

    public static string Of(ChartPeriod period) => period switch
    {
        ChartPeriod.Days30 => "30d",
        ChartPeriod.Year => "1y",
        ChartPeriod.All => "all",
        ChartPeriod.Custom => "custom",
        _ => "90d",
    };

    public static SeriesSpan Span(string? token) => token switch
    {
        "weekly" => SeriesSpan.Week,
        "monthly" => SeriesSpan.Month,
        _ => SeriesSpan.Day,
    };

    public static string Of(SeriesSpan span) => span switch
    {
        SeriesSpan.Week => "weekly",
        SeriesSpan.Month => "monthly",
        _ => "daily",
    };
}
