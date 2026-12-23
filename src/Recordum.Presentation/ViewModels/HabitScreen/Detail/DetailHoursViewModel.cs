#pragma warning disable CA1863 // CompositeFormat caching not worth it for a few labels per reload
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Services;
using Recordum.Plugins.Contracts.Charts;
using Recordum.Presentation.Resources;

namespace Recordum.Presentation.ViewModels.HabitScreen.Detail;

/// <summary>A che ora del giorno si registra, nel periodo che guarda l'andamento.</summary>
public sealed partial class DetailHoursViewModel(IHourlyDistributionQueryService hourly) : ObservableObject
{
    private static readonly int[] MarkedHours = [0, 6, 12, 18];
    private int _generation;

    [ObservableProperty] private ChartRenderModel? _chart;
    [ObservableProperty] private string? _caption;

    public async Task LoadAsync(DetailSubject subject, DateOnly from, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(subject);
        var generation = ++_generation;
        var hours = await hourly.GetHourlyAsync(subject.Node.Id, from, subject.Today, ct).ConfigureAwait(true);
        // «Di solito» è quello della testata: la stessa regola, sul periodo che si sta guardando.
        var usual = UsualHourRule.Of(await hourly.GetMinutesOfDayAsync(subject.Node.Id, from, subject.Today, ct).ConfigureAwait(true));
        if (generation != _generation) return;

        var c = CultureInfo.CurrentCulture;
        string At(int hour) => new TimeOnly(hour % 24, 0).ToString("t", c);
        var points = hours.Select((n, h) => (n, h)).Where(x => x.n > 0)
            .Select(x => new ChartPoint(x.h, x.n, $"{At(x.h)}–{At(x.h + 1)}", x.n == 1 ? Strings.Count_Times_One : string.Format(c, Strings.Count_Times_Many, x.n))).ToList();
        Caption = usual is { } at ? string.Format(c, Strings.Detail_Hourly_Usual, at.ToString("t", c)) : null;
        // Dove l'ora si dice con AM e PM, «6 AM» basta e ci sta.
        var tick = c.DateTimeFormat.ShortTimePattern.Contains("tt", StringComparison.Ordinal) ? "h tt" : "t";
        Chart = new ChartRenderModel(ChartKind.Bar, Strings.Detail_Hourly_Title, [new ChartSeriesModel(Strings.Chart_Measure_Times, null, points)],
            new ChartAxisModel { From = 0, To = 23, Ticks = [.. MarkedHours.Select(h => new ChartTick(h, new TimeOnly(h, 0).ToString(tick, c)))] },
            new ChartAxisModel(Strings.Chart_Measure_Times.ToLower(c)) { From = 0, WholeNumbers = true })
        {
            EmptyText = Strings.Detail_Hourly_Empty, Summary = Caption ?? "", ShowLegend = false,
        };
    }
}
