using System.Globalization;
using Recordum.Plugins.ChartEngine.Layout;

namespace Recordum.Plugins.ChartEngine.Tests.Layout;

/// <summary>Le tacche di un asse: numeri tondi, mai troppi, e che contengono sempre i dati.</summary>
public sealed class NiceTicksTests
{
    private static readonly CultureInfo Italian = CultureInfo.GetCultureInfo("it-IT");
    private static readonly CultureInfo English = CultureInfo.GetCultureInfo("en-US");

    private static double[] Numbers(double min, double max, bool whole = false) => [.. NiceTicks.Numbers(min, max, 5, whole)];

    [Theory]
    [InlineData(0, 10, new double[] { 0, 2, 4, 6, 8, 10 })]
    [InlineData(0, 9.2, new double[] { 0, 2, 4, 6, 8, 10 })]
    [InlineData(0, 12345, new double[] { 0, 5000, 10000, 15000 })]
    [InlineData(0, 0.03, new[] { 0, 0.01, 0.02, 0.03 })]
    [InlineData(-5, 3, new double[] { -6, -4, -2, 0, 2, 4 })]
    public void Steps_are_round_and_hold_the_data(double min, double max, double[] expected) => Assert.Equal(expected, Numbers(min, max));

    [Theory]
    [InlineData(0, 1, new double[] { 0, 1 })]
    [InlineData(0, 2, new double[] { 0, 1, 2 })]
    [InlineData(0, 7, new double[] { 0, 2, 4, 6, 8 })]
    public void What_is_counted_has_no_halves(double min, double max, double[] expected) => Assert.Equal(expected, Numbers(min, max, whole: true));

    [Fact]
    public void Readings_close_to_each_other_do_not_start_from_zero()
        => Assert.Equal([70, 70.5, 71, 71.5, 72], Numbers(70.2, 71.9));

    [Theory]
    [InlineData(70, false)]
    [InlineData(0, false)]
    [InlineData(0, true)]
    [InlineData(-3, true)]
    [InlineData(0.002, false)]
    [InlineData(1_000_000, false)]
    public void One_value_alone_still_gets_an_axis(double value, bool whole)
    {
        var ticks = Numbers(value, value, whole);
        Assert.True(ticks.Length >= 2, string.Join(" ", ticks));
        Assert.True(ticks[0] <= value && ticks[^1] >= value, string.Join(" ", ticks));
        Assert.Equal(ticks.Length, ticks.Distinct().Count());
    }

    [Fact]
    public void There_are_never_too_many()
    {
        var random = new Random(7);
        for (var i = 0; i < 2000; i++)
        {
            var a = (random.NextDouble() - 0.3) * Math.Pow(10, random.Next(-3, 7));
            var b = a + random.NextDouble() * Math.Pow(10, random.Next(-3, 7));
            foreach (var ticks in new[] { NiceTicks.Numbers(a, b, 5), NiceTicks.Numbers(a, b, 5, whole: true) })
            {
                Assert.InRange(ticks.Count, 2, 6);
                var hair = (ticks[1] - ticks[0]) / 1e6;   // un valore sotto lo zero di un milionesimo di passo non sposta l'asse
                Assert.True(ticks[0] <= a + hair && ticks[^1] >= b - hair, $"{a} … {b}: {string.Join(" ", ticks)}");
            }
        }
    }

    [Theory]
    [InlineData(5400, "0 | 30 min | 1 h | 1 h 30 min")]
    [InlineData(8 * 3600, "0 | 2 h | 4 h | 6 h | 8 h")]
    [InlineData(28, "0 | 10 s | 20 s | 30 s")]
    [InlineData(4 * 60, "0 | 1 min | 2 min | 3 min | 4 min")]
    [InlineData(90 * 3600, "0 | 20 h | 40 h | 60 h | 80 h | 100 h")]
    public void Time_is_read_in_hours_and_minutes(double seconds, string expected)
        => Assert.Equal(expected, string.Join(" | ", NiceTicks.Durations(0, seconds, 5).Select(t => NiceTicks.DurationText(t))));

    [Fact]
    public void Numbers_are_written_as_the_country_writes_them()
    {
        Assert.Equal("12.000", NiceTicks.NumberText(12000, Italian));
        Assert.Equal("70,5", NiceTicks.NumberText(70.5, Italian));
        Assert.Equal("70.5", NiceTicks.NumberText(70.5, English));
    }

    // ---- giorni ----

    /// <summary>Un carattere = 6 px, come Inter a 11: abbastanza per provare che due scritte non si toccano.</summary>
    private static double Width(string text) => text.Length * 6;

    private static List<ChartTickAt> Days(DateOnly from, DateOnly to, double room, CultureInfo? culture = null)
        => [.. NiceTicks.Days(from, to, room, Width, culture ?? Italian).Select(t => new ChartTickAt(DateOnly.FromDayNumber((int)t.At), t.Text))];

    private sealed record ChartTickAt(DateOnly Day, string Text);

    [Fact]
    public void A_month_is_read_by_mondays()
    {
        var ticks = Days(new(2026, 12, 1), new(2026, 12, 30), 480);
        Assert.Equal(["7 dic", "14 dic", "21 dic", "28 dic"], ticks.Select(t => t.Text));
        Assert.All(ticks, t => Assert.Equal(DayOfWeek.Monday, t.Day.DayOfWeek));
    }

    [Fact]
    public void The_order_of_day_and_month_is_the_one_of_the_country()
        => Assert.Equal("Dec 7", Days(new(2026, 12, 1), new(2026, 12, 30), 480, English)[0].Text);

    [Fact]
    public void A_year_is_read_by_months_and_january_says_which_year()
    {
        var ticks = Days(new(2026, 2, 10), new(2027, 2, 9), 700);
        Assert.All(ticks, t => Assert.Equal(1, t.Day.Day));
        Assert.Equal(["mar", "apr", "mag", "giu", "lug", "ago", "set", "ott", "nov", "dic", "2027", "feb"], ticks.Select(t => t.Text));
    }

    [Fact]
    public void A_week_is_read_day_by_day()
        => Assert.Equal(7, Days(new(2026, 12, 14), new(2026, 12, 20), 480).Count);

    [Fact]
    public void Many_years_are_read_by_years()
        => Assert.Equal(["2020", "2022", "2024", "2026"], Days(new(2019, 5, 1), new(2027, 3, 1), 130).Select(t => t.Text));

    [Theory]
    [InlineData(1)]
    [InlineData(9)]
    [InlineData(30)]
    [InlineData(90)]
    [InlineData(365)]
    [InlineData(1500)]
    [InlineData(9000)]
    public void The_names_never_touch(int days)
    {
        var to = new DateOnly(2026, 12, 22);
        var from = to.AddDays(1 - days);
        foreach (var room in new double[] { 40, 180, 300, 520, 900 })
        {
            var ticks = Days(from, to, room);
            for (var i = 1; i < ticks.Count; i++)
            {
                var distance = (ticks[i].Day.DayNumber - ticks[i - 1].Day.DayNumber) * room / days;
                Assert.True(distance >= (Width(ticks[i].Text) + Width(ticks[i - 1].Text)) / 2,
                    $"{days} giorni in {room} px: «{ticks[i - 1].Text}» tocca «{ticks[i].Text}»");
            }
            Assert.All(ticks, t => Assert.InRange(t.Day, from, to));
        }
    }

    [Fact]
    public void One_day_alone_says_its_date()
        => Assert.Equal("22 dic", Assert.Single(Days(new(2026, 12, 22), new(2026, 12, 22), 300)).Text);
}
