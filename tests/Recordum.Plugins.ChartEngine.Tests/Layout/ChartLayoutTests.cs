using System.Globalization;
using Recordum.Plugins.ChartEngine.Layout;
using Recordum.Plugins.Contracts.Charts;

namespace Recordum.Plugins.ChartEngine.Tests.Layout;

/// <summary>Dove cade ogni cosa di un grafico, senza disegnarla.</summary>
public sealed class ChartLayoutTests
{
    private const double W = 480, H = 200;
    private static readonly DateOnly Monday = new(2026, 12, 7);
    private static readonly ChartLettering Letters = new(t => t.Length * 6, 14);

    private static ChartPoint P(int day, double y, string where = "", string reading = "") => new(Monday.DayNumber + day, y, where, reading);

    private static ChartSeriesModel S(params ChartPoint[] points) => new("serie", "#4F6B4A", points);

    private static ChartRenderModel Model(ChartKind kind, params ChartSeriesModel[] series) => new(kind, null, series,
        new ChartAxisModel(Scale: ChartScale.Time), new ChartAxisModel());

    private static ChartScene Arrange(ChartRenderModel model, double width = W, double height = H) => ChartLayout.Arrange(model, width, height, Letters);

    private static void Inside(ChartRect outer, ChartRect inner)
    {
        const double e = 0.01;
        Assert.True(inner.X >= outer.X - e && inner.Right <= outer.Right + e && inner.Y >= outer.Y - e && inner.Bottom <= outer.Bottom + e, $"{inner} fuori da {outer}");
    }

    [Fact]
    public void Two_distant_days_stay_distant()
    {
        var scene = Arrange(Model(ChartKind.Scatter, S(P(0, 3), P(1, 4), P(11, 5))));
        var x = scene.Dots.Select(d => d.At.X).ToList();
        Assert.Equal(10, (x[2] - x[1]) / (x[1] - x[0]), 6);
    }

    [Fact]
    public void A_day_without_data_gets_nothing()
    {
        var scene = Arrange(Model(ChartKind.Bar, S(P(0, 3), P(4, 5))));
        Assert.Equal(2, scene.Bars.Count);
        Assert.Equal(2, scene.Stops.Count);
    }

    [Fact]
    public void A_long_silence_breaks_the_line()
    {
        // Dieci giorni di fila, tre settimane di niente, altri cinque: una riga che attraversa il vuoto racconterebbe dati che non ci sono.
        var days = Enumerable.Range(0, 10).Concat(Enumerable.Range(31, 5)).Select(d => P(d, d % 4)).ToArray();
        var scene = Arrange(Model(ChartKind.Line, S(days)));
        Assert.Equal([10, 5], scene.Strokes.Select(s => s.Spots.Count));
    }

    [Theory]
    [InlineData(7, 12)]
    [InlineData(1, 30)]
    [InlineData(3, 9)]
    public void Who_records_every_so_often_still_has_one_line(int every, int times)
        => Assert.Single(Arrange(Model(ChartKind.Line, S([.. Enumerable.Range(0, times).Select(i => P(i * every, i % 5))]))).Strokes);

    [Fact]
    public void A_skipped_day_does_not_break_the_line()
        => Assert.Single(Arrange(Model(ChartKind.Line, S(P(0, 1), P(1, 2), P(3, 2), P(4, 3)))).Strokes);

    [Fact]
    public void Bars_stand_side_by_side_inside_the_plot()
    {
        var scene = Arrange(Model(ChartKind.Bar, S([.. Enumerable.Range(0, 90).Select(d => P(d, 1 + d % 7))])));
        Assert.Equal(90, scene.Bars.Count);
        Assert.All(scene.Bars, b => Inside(scene.Plot, b.Rect));
        Assert.All(scene.Bars, b => Assert.Equal(scene.Plot.Bottom, b.Rect.Bottom, 6));
        Assert.All(scene.Bars, b => Assert.True(b.Rect.Width >= 1, $"{b.Rect.Width}"));
        for (var i = 1; i < scene.Bars.Count; i++)
            Assert.True(scene.Bars[i].Rect.X >= scene.Bars[i - 1].Rect.Right - 0.01, $"la barra {i} copre la precedente");
    }

    /// <summary>In un riquadro basso le barre lo riempiono lo stesso: con un massimo di 11 l'asse si ferma a 15, non a 20.</summary>
    [Fact]
    public void In_a_low_box_the_bars_still_use_the_room()
        => Assert.Equal(["0", "5", "10", "15"], Arrange(Model(ChartKind.Bar, S(P(0, 11), P(1, 3))) with { YAxis = new ChartAxisModel("volte") { WholeNumbers = true } }, W, 130).YTicks.Select(t => t.Text));

    [Fact]
    public void One_bar_alone_is_not_a_wall()
        => Assert.InRange(Assert.Single(Arrange(Model(ChartKind.Bar, S(P(0, 4)))).Bars).Rect.Width, 8, ChartLayout.MaxBar);

    [Fact]
    public void Two_habits_on_the_same_day_share_the_space()
    {
        var scene = Arrange(Model(ChartKind.Bar, S(P(0, 3), P(1, 2)), S(P(0, 5), P(1, 1))));
        var first = scene.Bars.Single(b => b is { Series: 0, Point: 0 }).Rect;
        var second = scene.Bars.Single(b => b is { Series: 1, Point: 0 }).Rect;
        Assert.True(second.X >= first.Right - 0.01, $"{first} e {second}");
        Assert.Equal(first.Width, second.Width, 6);
        Assert.True(second.Height > first.Height);
    }

    [Fact]
    public void Stacked_bars_add_up()
    {
        var scene = Arrange(Model(ChartKind.StackedBar, S(P(0, 3)), S(P(0, 5)), S(P(0, 2))));
        var bars = scene.Bars.OrderBy(b => b.Series).Select(b => b.Rect).ToList();
        Assert.Equal(scene.Plot.Bottom, bars[0].Bottom, 6);
        Assert.Equal(bars[0].Y, bars[1].Bottom, 6);
        Assert.Equal(bars[1].Y, bars[2].Bottom, 6);
        Assert.Equal(5.0 / 3, bars[1].Height / bars[0].Height, 6);
        Assert.True(scene.YTicks.Count > 0 && double.Parse(scene.YTicks[^1].Text, CultureInfo.CurrentCulture) >= 10, "l'asse arriva almeno alla somma");
    }

    [Fact]
    public void A_value_below_zero_hangs_from_the_zero_line()
    {
        var scene = Arrange(Model(ChartKind.Bar, S(P(0, -4), P(1, 6))));
        var down = scene.Bars.Single(b => b.Point == 0).Rect;
        var up = scene.Bars.Single(b => b.Point == 1).Rect;
        Assert.Equal(up.Bottom, down.Y, 6);
        Assert.Equal(scene.Zero, down.Y, 6);
        Assert.All(scene.Bars, b => Inside(scene.Plot, b.Rect));
    }

    [Fact]
    public void A_zero_is_a_record_and_has_its_stop()
    {
        var scene = Arrange(Model(ChartKind.Bar, S(P(0, 0), P(1, 6))));
        Assert.Equal(2, scene.Stops.Count);
        Assert.Equal(0, scene.Bars.Single(b => b.Point == 0).Rect.Height, 6);
    }

    [Theory]
    [InlineData(ChartKind.Line)]
    [InlineData(ChartKind.Area)]
    [InlineData(ChartKind.Scatter)]
    [InlineData(ChartKind.Bar)]
    [InlineData(ChartKind.StackedBar)]
    public void All_the_same_value_or_just_one_is_still_a_chart(ChartKind kind)
    {
        foreach (var value in new double[] { 0, 1, 72.4, -3 })
            foreach (var count in new[] { 1, 5 })
            {
                var scene = Arrange(Model(kind, S([.. Enumerable.Range(0, count).Select(d => P(d, value))])));
                Assert.False(scene.IsEmpty);
                Assert.Equal(count, scene.Stops.Count);
                Assert.All(scene.Bars, b => Inside(scene.Plot, b.Rect));
                foreach (var spot in scene.Strokes.SelectMany(s => s.Spots).Concat(scene.Dots.Select(d => d.At)))
                    Inside(scene.Plot, new ChartRect(spot.X, spot.Y, 0, 0));
            }
    }

    [Fact]
    public void One_reading_alone_is_a_dot_because_a_line_would_not_show()
    {
        var scene = Arrange(Model(ChartKind.Line, S(P(0, 5))));
        Assert.Single(scene.Dots);
    }

    [Fact]
    public void Few_readings_show_their_dots_and_many_do_not()
    {
        Assert.Equal(10, Arrange(Model(ChartKind.Line, S([.. Enumerable.Range(0, 10).Select(d => P(d, d))]))).Dots.Count);
        Assert.Empty(Arrange(Model(ChartKind.Line, S([.. Enumerable.Range(0, 200).Select(d => P(d, d % 9))]))).Dots);
    }

    [Fact]
    public void A_reading_alone_among_silences_is_not_lost()
    {
        // Tanti punti, quindi niente pallini, ma uno sta da solo fra due vuoti: una riga di un punto non si vede.
        var days = Enumerable.Range(0, 120).Append(160).Concat(Enumerable.Range(200, 120)).Select(d => P(d, d % 9)).ToArray();
        var scene = Arrange(Model(ChartKind.Line, S(days)));
        Assert.Equal(120, Assert.Single(scene.Dots).Point);
    }

    [Fact]
    public void The_chosen_period_shows_whole_even_if_the_data_start_later()
    {
        var model = Model(ChartKind.Bar, S(P(25, 3), P(29, 4))) with
        {
            XAxis = new ChartAxisModel(Scale: ChartScale.Time) { From = Monday.DayNumber, To = Monday.DayNumber + 29 },
        };
        var scene = Arrange(model);
        var day = scene.Plot.Width / 30;
        Assert.Equal(scene.Plot.X + 25.5 * day, scene.Stops[0].X, 6);
        Assert.Equal(scene.Plot.Right - day / 2, scene.Stops[1].X, 6);
    }

    [Fact]
    public void A_week_takes_the_space_of_seven_days()
    {
        var model = Model(ChartKind.Bar, S(P(0, 3), P(7, 5))) with
        {
            XAxis = new ChartAxisModel(Scale: ChartScale.Time) { From = Monday.DayNumber, To = Monday.DayNumber + 13, Step = 7 },
        };
        var scene = Arrange(model);
        Assert.Equal(scene.Plot.X + scene.Plot.Width / 4, scene.Stops[0].X, 6);
        Assert.Equal(scene.Plot.X + scene.Plot.Width * 3 / 4, scene.Stops[1].X, 6);
        // La data sotto la barra è quella del lunedì, e sta sotto la barra.
        Assert.Contains(scene.XTicks, t => Math.Abs(t.At - scene.Stops[0].X) < 0.01);
    }

    /// <summary>Cinque settimane in una finestra larga: ci starebbe anche una data ogni due giorni, ma una barra è una settimana.
    /// Prima le date dei giorni in mezzo finivano prima di quella del lunedì, una sopra l'altra.</summary>
    [Theory]
    [InlineData(300)]
    [InlineData(480)]
    [InlineData(1400)]
    [InlineData(2600)]
    public void Under_a_week_there_is_its_monday_however_wide_the_window(double width)
    {
        var scene = Arrange(Model(ChartKind.Bar, S([.. Enumerable.Range(0, 5).Select(w => P(w * 7, 1 + w))])) with
        {
            XAxis = new ChartAxisModel(Scale: ChartScale.Time) { From = Monday.DayNumber, To = Monday.DayNumber + 34, Step = 7 },
        }, width);
        EachDateIsUnderItsBar(scene);
    }

    [Theory]
    [InlineData(300)]
    [InlineData(700)]
    [InlineData(1400)]
    [InlineData(2600)]
    public void Under_a_month_there_is_its_name_however_wide_the_window(double width)
    {
        DateOnly[] months = [new(2026, 9, 1), new(2026, 10, 1), new(2026, 11, 1), new(2026, 12, 1)];
        var scene = Arrange(Model(ChartKind.Bar, new ChartSeriesModel("serie", "#4F6B4A", [.. months.Select(m => new ChartPoint(m.DayNumber, m.Month, "", ""))])) with
        {
            XAxis = new ChartAxisModel(Scale: ChartScale.Time) { From = months[0].DayNumber, To = new DateOnly(2026, 12, 31).DayNumber, Step = 30 },
        }, width);
        EachDateIsUnderItsBar(scene);
        Assert.All(scene.XTicks, t => Assert.DoesNotContain(' ', t.Text));
    }

    private static void EachDateIsUnderItsBar(ChartScene scene)
    {
        Assert.NotEmpty(scene.XTicks);
        var bars = scene.Bars.Select(b => b.Rect.X + b.Rect.Width / 2).ToList();
        Assert.All(scene.XTicks, t => Assert.Contains(bars, x => Math.Abs(x - t.At) < 0.01));
        for (var i = 1; i < scene.XTicks.Count; i++)
            Assert.True(scene.XTicks[i].At - scene.XTicks[i - 1].At > (Letters.Width(scene.XTicks[i].Text) + Letters.Width(scene.XTicks[i - 1].Text)) / 2,
                $"«{scene.XTicks[i - 1].Text}» e «{scene.XTicks[i].Text}» si toccano");
    }

    /// <summary>Dove le settimane sono troppe per scriverle tutte restano i mesi, dove cominciano davvero.</summary>
    [Fact]
    public void Many_weeks_are_read_by_months()
    {
        var scene = Arrange(Model(ChartKind.Bar, S([.. Enumerable.Range(0, 52).Select(w => P(w * 7, 1 + w % 4))])) with
        {
            XAxis = new ChartAxisModel(Scale: ChartScale.Time) { From = Monday.DayNumber, To = Monday.DayNumber + 363, Step = 7 },
        });
        Assert.NotEmpty(scene.XTicks);
        Assert.All(scene.XTicks, t => Assert.DoesNotContain(' ', t.Text));
        for (var i = 1; i < scene.XTicks.Count; i++) Assert.True(scene.XTicks[i].At > scene.XTicks[i - 1].At);
    }

    [Fact]
    public void A_scale_shows_its_own_marks_from_end_to_end()
    {
        var model = Model(ChartKind.Line, S(P(0, 3), P(1, 4))) with
        {
            YAxis = new ChartAxisModel { From = 1, To = 5, Ticks = [new(1, "Pessimo"), new(3, "Così così"), new(5, "Ottimo")] },
        };
        var scene = Arrange(model);
        Assert.Equal(["Pessimo", "Così così", "Ottimo"], scene.YTicks.Select(t => t.Text));
        Assert.Equal(scene.Plot.Bottom, scene.YTicks[0].At, 6);
        Assert.Equal(scene.Plot.Y, scene.YTicks[2].At, 6);
        Assert.Equal((scene.Plot.Y + scene.Plot.Bottom) / 2, scene.Dots[0].At.Y, 6);
    }

    [Fact]
    public void The_names_of_the_marks_have_their_room_and_too_many_are_thinned_out()
    {
        var names = Enumerable.Range(0, 11).Select(i => new ChartTick(i, $"scaglione numero {i}")).ToList();
        var model = Model(ChartKind.Line, S(P(0, 3))) with { YAxis = new ChartAxisModel { From = 0, To = 10, Ticks = names } };
        var scene = Arrange(model, height: 120);
        Assert.True(scene.Plot.X >= Letters.Width(names[10].Text), "la scritta più lunga ci sta tutta");
        for (var i = 1; i < scene.YTicks.Count; i++)
            Assert.True(scene.YTicks[i - 1].At - scene.YTicks[i].At >= Letters.LineHeight, "due nomi uno sopra l'altro");
        Assert.Equal(names[0].Text, scene.YTicks[0].Text);
        Assert.Equal(names[10].Text, scene.YTicks[^1].Text);
    }

    /// <summary>L'umore sopra e le pagine sotto: lo stesso giorno sta nella stessa colonna, anche se a sinistra di uno ci sono scritte
    /// lunghe e dell'altro solo cifre.</summary>
    [Fact]
    public void Charts_shown_together_keep_the_same_days_in_column()
    {
        var mood = Model(ChartKind.Line, S(P(0, 1), P(3, 4), P(6, 5))) with { YAxis = new ChartAxisModel { Ticks = [new ChartTick(1, "Molto basso"), new ChartTick(5, "Molto buono")] } };
        var pages = Model(ChartKind.Line, S(P(0, 10), P(3, 12), P(6, 20))) with { YAxis = new ChartAxisModel("pagine al giorno") };
        Assert.NotEqual(Arrange(mood).Plot.X, Arrange(pages).Plot.X);

        var (above, below) = (Arrange(mood with { AlignedWith = [pages] }), Arrange(pages with { AlignedWith = [mood] }));
        Assert.Equal(above.Stops.Select(s => s.X), below.Stops.Select(s => s.X));
        Assert.Equal(Arrange(mood).Plot.X, above.Plot.X);
        // Un vicino senza dati non sposta niente.
        Assert.Equal(Arrange(mood).Plot, Arrange(mood with { AlignedWith = [Model(ChartKind.Line, S())] }).Plot);
    }

    [Fact]
    public void A_goal_above_the_data_is_still_in_sight()
    {
        var model = Model(ChartKind.Bar, S(P(0, 3), P(1, 4))) with { References = [new(10, "obiettivo")] };
        var scene = Arrange(model);
        var line = Assert.Single(scene.References);
        Assert.Equal("obiettivo", line.Text);
        Assert.InRange(line.At, scene.Plot.Y, scene.Bars.Min(b => b.Rect.Y));
    }

    [Fact]
    public void The_dates_stay_inside_the_drawing()
    {
        foreach (var width in new double[] { 160, 240, 480, 900 })
        {
            var scene = Arrange(Model(ChartKind.Bar, S([.. Enumerable.Range(0, 30).Select(d => P(d, d))])), width);
            Assert.NotEmpty(scene.XTicks);
            Assert.All(scene.XTicks, t =>
            {
                Assert.True(t.At - Letters.Width(t.Text) / 2 >= -0.01, $"{width}: «{t.Text}» esce a sinistra");
                Assert.True(t.At + Letters.Width(t.Text) / 2 <= width + 0.01, $"{width}: «{t.Text}» esce a destra");
            });
        }
    }

    [Fact]
    public void The_stops_go_in_order_and_gather_every_series()
    {
        var scene = Arrange(Model(ChartKind.Line, S(P(0, 3), P(2, 4)), S(P(1, 1), P(2, 2, "mercoledì", "2 km"))));
        Assert.Equal(3, scene.Stops.Count);
        Assert.True(scene.Stops[0].X < scene.Stops[1].X && scene.Stops[1].X < scene.Stops[2].X);
        Assert.Equal([(0, 1), (1, 1)], scene.Stops[2].Items.Select(i => (i.Series, i.Point)));
    }

    [Fact]
    public void The_mouse_picks_the_closest_day()
    {
        var scene = Arrange(Model(ChartKind.Bar, S(P(0, 3), P(1, 4), P(9, 4))));
        Assert.Equal(0, scene.Nearest(scene.Plot.X, 100));
        Assert.Equal(1, scene.Nearest(scene.Stops[1].X + 2, 100));
        Assert.Equal(2, scene.Nearest(scene.Plot.Right, 100));
    }

    // ---- torta ----

    private static ChartRenderModel Pie(params double[] totals) => Model(ChartKind.Pie, [.. totals.Select(t => S(new ChartPoint(0, t)))]);

    [Fact]
    public void The_slices_make_a_whole_turn()
    {
        var scene = Arrange(Pie(1, 1, 2));
        Assert.Equal([0, 90, 180], scene.Slices.Select(s => s.Start));
        Assert.Equal([90, 90, 180], scene.Slices.Select(s => s.Sweep));
        Assert.Equal(3, scene.Stops.Count);
    }

    [Fact]
    public void Who_has_nothing_has_no_slice()
        => Assert.Equal([0, 2], Arrange(Pie(3, 0, 1, -2)).Slices.Select(s => s.Series));

    [Fact]
    public void The_mouse_finds_its_slice_and_nothing_outside_the_pie()
    {
        var scene = Arrange(Pie(1, 1, 2));
        var (cx, cy, r) = (scene.Center.X, scene.Center.Y, scene.Radius);
        Assert.Equal(0, scene.Nearest(cx + r / 3, cy - r / 3));
        Assert.Equal(1, scene.Nearest(cx + r / 3, cy + r / 3));
        Assert.Equal(2, scene.Nearest(cx - r / 2, cy));
        Assert.Equal(-1, scene.Nearest(cx + r + 5, cy));
    }

    // ---- niente ----

    [Theory]
    [InlineData(ChartKind.Line)]
    [InlineData(ChartKind.Bar)]
    [InlineData(ChartKind.Pie)]
    public void With_nothing_to_draw_the_scene_says_so(ChartKind kind)
    {
        Assert.True(Arrange(Model(kind)).IsEmpty);
        Assert.True(Arrange(Model(kind, S())).IsEmpty);
        Assert.Equal(-1, Arrange(Model(kind, S())).Nearest(10, 10));
    }

    [Fact]
    public void A_pie_of_zeros_is_nothing() => Assert.True(Arrange(Pie(0, 0)).IsEmpty);

    [Theory]
    [InlineData(0, 0)]
    [InlineData(20, 10)]
    [InlineData(5, 400)]
    [InlineData(400, 5)]
    public void Without_room_nothing_breaks(double width, double height)
    {
        foreach (var kind in Enum.GetValues<ChartKind>())
        {
            var scene = Arrange(Model(kind, S(P(0, 3), P(1, 4)), S(P(1, 9))), width, height);
            Assert.All(scene.Bars, b => Assert.True(b.Rect is { Width: >= 0, Height: >= 0 }));
            Assert.True(scene.Radius >= 0);
        }
    }

    [Fact]
    public void Numbers_out_of_this_world_are_left_out()
    {
        var scene = Arrange(Model(ChartKind.Line, S(P(0, double.NaN), P(1, double.PositiveInfinity), P(2, 4))));
        Assert.Single(scene.Stops);
    }
}
