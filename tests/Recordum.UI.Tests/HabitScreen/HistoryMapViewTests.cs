using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.VisualTree;
using FluentAssertions;
using Recordum.Presentation.ViewModels.HabitScreen.Calendar;
using Recordum.Presentation.ViewModels.HabitScreen.History;
using Recordum.UI.Tests.Fixtures;
using Recordum.UI.Views.HabitScreen.History;
using Xunit;

namespace Recordum.UI.Tests.HabitScreen;

public sealed class HistoryMapViewTests
{
    private static readonly DateOnly Today = new(2026, 12, 23);

    /// <summary>Due cornici nere uguali non dicevano quale fosse il giorno scelto: la cornice è sua, oggi ha l'anello attorno al numero.</summary>
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_chosen_day_and_today_are_told_apart(bool recorded)
    {
        using var _ = TestCulture.Pin();
        List<CalendarDayMarker> markers = recorded
            ? [.. Enumerable.Range(1, 23).Select(d => new CalendarDayMarker(new DateOnly(2026, 12, d), 4, null, 0, Recordum.Core.Abstractions.MarkerTint.Default))]
            : [];
        var map = new HistoryMapViewModel((_, _, _) => Task.FromResult(new CalendarMarkers(markers)));
        await map.LoadAsync(new(2026, 12, 1), new(2026, 12, 31), MapShape.Month, Today, new DateOnly(2026, 12, 10), CancellationToken.None);
        var view = new HistoryMapView { DataContext = map, HabitColor = "#2F9E5B" };
        var w = new Window { Width = 520, Height = 320, Content = view };
        w.Show();
        PrivateDbHost.Pump();
        Button Day(int day) => view.GetVisualDescendants().OfType<Button>()
            .Single(b => b.DataContext is HistoryDayCell c && c.Date == new DateOnly(2026, 12, day));
        Border Ring(int day) => Day(day).GetVisualDescendants().OfType<Border>().Single(b => b.Name == "TodayRing");
        (Thickness, IBrush?) Frame(int day) => (Day(day).BorderThickness, Day(day).BorderBrush);

        Frame(23).Should().Be(Frame(11), "oggi non ha la cornice della cella");
        Frame(10).Should().NotBe(Frame(11));
        (Ring(23).IsVisible, Ring(10).IsVisible).Should().Be((true, false));
        Ring(23).BorderBrush.Should().NotBeNull("sulla cella piena come su quella vuota");
        ScreenshotProbeTests.Capture(w, $"map-today-and-chosen{(recorded ? "-full" : "")}");

        map.SetSelected(Today);
        PrivateDbHost.Pump();
        Frame(23).Should().NotBe(Frame(11), "oggi è anche il giorno scelto");
        Ring(23).IsVisible.Should().BeTrue();
        w.Close();
    }

    /// <summary>Attorno alla × di una ricaduta l'anello di oggi faceva un altro segno: lì sta attorno al numero, nell'angolo.</summary>
    [AvaloniaFact]
    public async Task On_the_day_of_a_relapse_the_ring_stays_on_the_number()
    {
        using var _ = TestCulture.Pin();
        var markers = new CalendarMarkers([new CalendarDayMarker(Today, 4, null, 0, Recordum.Core.Abstractions.MarkerTint.Danger)]);
        var map = new HistoryMapViewModel((_, _, _) => Task.FromResult(markers));
        await map.LoadAsync(new(2026, 12, 1), new(2026, 12, 31), MapShape.Month, Today, new DateOnly(2026, 12, 10), CancellationToken.None);
        var view = new HistoryMapView { DataContext = map, HabitColor = "#C43C3C" };
        var w = new Window { Width = 520, Height = 320, Content = view };
        w.Show();
        PrivateDbHost.Pump();
        var day = view.GetVisualDescendants().OfType<Button>().Single(b => b.DataContext is HistoryDayCell { IsToday: true });
        Rect Of(string name)
        {
            var c = day.GetVisualDescendants().OfType<Control>().Single(x => x.Name == name);
            c.IsEffectivelyVisible.Should().BeTrue(name);
            return new Rect(c.TranslatePoint(default, day)!.Value, c.Bounds.Size);
        }

        ScreenshotProbeTests.Capture(w, "map-today-relapse");
        Of("TodayRing").Intersects(Of("LapseMark")).Should().BeFalse();
        Of("TodayRing").Contains(Of("DayNumber").Center).Should().BeTrue();
        w.Close();
    }
}
