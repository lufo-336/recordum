using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Media;
using Recordum.Plugins.ChartEngine.Layout;
using Recordum.Plugins.Contracts.Charts;
using Recordum.UI.Controls;
using Recordum.UI.Theming;

namespace Recordum.UI.Charts;

/// <summary>Il disegno di un grafico. Dove cade ogni cosa lo decide <see cref="ChartLayout"/>; qui ci sono i colori, presi dalle
/// risorse perché seguano il tema, e il modo di leggerlo: il mouse sopra un giorno, o Tab e le frecce, dicono data e
/// valore; la stessa frase la riceve un lettore di schermo.</summary>
public sealed class ChartPlot : Control
{
    private const double TextSize = 12, ReadingSize = 13, Faded = 0.4;

    public static readonly StyledProperty<ChartRenderModel?> ModelProperty = AvaloniaProperty.Register<ChartPlot, ChartRenderModel?>(nameof(Model));
    public static readonly StyledProperty<IBrush?> TextBrushProperty = AvaloniaProperty.Register<ChartPlot, IBrush?>(nameof(TextBrush));
    public static readonly StyledProperty<IBrush?> InkBrushProperty = AvaloniaProperty.Register<ChartPlot, IBrush?>(nameof(InkBrush));
    public static readonly StyledProperty<IBrush?> GridBrushProperty = AvaloniaProperty.Register<ChartPlot, IBrush?>(nameof(GridBrush));
    public static readonly StyledProperty<IBrush?> SeriesBrushProperty = AvaloniaProperty.Register<ChartPlot, IBrush?>(nameof(SeriesBrush));
    public static readonly StyledProperty<IBrush?> PaperBrushProperty = AvaloniaProperty.Register<ChartPlot, IBrush?>(nameof(PaperBrush));
    public static readonly StyledProperty<IBrush?> EdgeBrushProperty = AvaloniaProperty.Register<ChartPlot, IBrush?>(nameof(EdgeBrush));

    public static readonly DirectProperty<ChartPlot, int> StopProperty =
        AvaloniaProperty.RegisterDirect<ChartPlot, int>(nameof(Stop), p => p.Stop, (p, v) => p.Stop = v);

    public ChartRenderModel? Model { get => GetValue(ModelProperty); set => SetValue(ModelProperty, value); }

    /// <summary>Le scritte degli assi.</summary>
    public IBrush? TextBrush { get => GetValue(TextBrushProperty); set => SetValue(TextBrushProperty, value); }

    /// <summary>I valori e la riga dell'obiettivo.</summary>
    public IBrush? InkBrush { get => GetValue(InkBrushProperty); set => SetValue(InkBrushProperty, value); }
    public IBrush? GridBrush { get => GetValue(GridBrushProperty); set => SetValue(GridBrushProperty, value); }

    /// <summary>Il colore di una serie che non ne ha uno suo: quello dell'abitudine sulla cui schermata sta il grafico.</summary>
    public IBrush? SeriesBrush { get => GetValue(SeriesBrushProperty); set => SetValue(SeriesBrushProperty, value); }

    /// <summary>Il fondo del riquadro con il valore.</summary>
    public IBrush? PaperBrush { get => GetValue(PaperBrushProperty); set => SetValue(PaperBrushProperty, value); }
    public IBrush? EdgeBrush { get => GetValue(EdgeBrushProperty); set => SetValue(EdgeBrushProperty, value); }

    private int _stop = -1;

    /// <summary>Il giorno (o la fetta) che si sta leggendo; -1 = nessuno.</summary>
    public int Stop
    {
        get => _stop;
        set
        {
            value = Scene.IsEmpty ? -1 : Math.Clamp(value, -1, Scene.Stops.Count - 1);
            if (value == _stop) return;
            var before = Spoken;
            SetAndRaise(StopProperty, ref _stop, value);
            InvalidateVisual();
            if (_peer is not null && Spoken is { } now && now != before) _peer.Say(before, now);
        }
    }

    static ChartPlot()
    {
        FocusableProperty.OverrideDefaultValue<ChartPlot>(true);
        ClipToBoundsProperty.OverrideDefaultValue<ChartPlot>(true);
        AffectsRender<ChartPlot>(TextBrushProperty, InkBrushProperty, GridBrushProperty, SeriesBrushProperty, PaperBrushProperty, EdgeBrushProperty, IsFocusedProperty);
    }

    public ChartPlot()
    {
        this.SetResourceReference(TextBrushProperty, "Brush.TextMuted");
        this.SetResourceReference(InkBrushProperty, "Brush.Text");
        this.SetResourceReference(GridBrushProperty, "Brush.Border");
        this.SetResourceReference(SeriesBrushProperty, "Brush.Habit");
        this.SetResourceReference(PaperBrushProperty, "Brush.SurfaceElevated");
        this.SetResourceReference(EdgeBrushProperty, "Brush.FieldBorder");
    }

    // ---- posizione ----

    private ChartScene? _scene;

    public ChartScene Scene => _scene ??= Model is { } m
        ? ChartLayout.Arrange(m, Bounds.Width, Bounds.Height, new ChartLettering(t => Text(t, TextSize, null).Width, Text("0", TextSize, null).Height))
        : ChartScene.Empty;

    protected override Size MeasureOverride(Size availableSize) => new(
        double.IsFinite(availableSize.Width) ? availableSize.Width : 320, double.IsFinite(availableSize.Height) ? availableSize.Height : 180);

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ModelProperty) Take(change.OldValue as ChartRenderModel);
        else if (change.Property == BoundsProperty || change.Property == TextElement.FontFamilyProperty)
        {
            _scene = null;
            InvalidateVisual();
        }
    }

    /// <summary>Dati nuovi: chi stava leggendo un giorno resta su quel giorno, se c'è ancora.</summary>
    private void Take(ChartRenderModel? old)
    {
        double? was = _stop >= 0 && old is not null && _scene is { } s && _stop < s.Stops.Count ? XOf(old, s.Stops[_stop]) : null;
        _scene = null;
        var now = was is { } x && Model is { } m && m.Kind == old!.Kind ? Scene.Stops.ToList().FindIndex(stop => XOf(m, stop) == x) : -1;
        _stop = -1;
        Stop = now;
        InvalidateVisual();
        static double XOf(ChartRenderModel m, ChartStop stop) => m.Kind == ChartKind.Pie ? stop.Items[0].Series : m.Series[stop.Items[0].Series].Points[stop.Items[0].Point].X;
    }

    // ---- lettura ----

    private sealed record Reader(string Where, IReadOnlyList<(int Series, string Label, string Text)> Lines);

    private Reader? Current()
    {
        if (_stop < 0 || Model is not { } m || _stop >= Scene.Stops.Count) return null;
        var items = Scene.Stops[_stop].Items;
        if (m.Kind == ChartKind.Pie)
        {
            var series = m.Series[items[0].Series];
            return new Reader(series.Label, [(items[0].Series, "", Share(m, items[0].Series))]);
        }
        var alone = m.Series.Count == 1;
        return new Reader(m.Series[items[0].Series].Points[items[0].Point].Where,
            items.Select(i => (i.Series, alone ? "" : m.Series[i.Series].Label, m.Series[i.Series].Points[i.Point].Reading)).ToList());
    }

    /// <summary>«12 h · 40%»: quanto vale una fetta e che parte è.</summary>
    internal string Share(ChartRenderModel model, int series)
    {
        var part = Scene.Slices.FirstOrDefault(s => s.Series == series)?.Sweep / 360 ?? 0;
        var reading = model.Series[series].Points is { Count: > 0 } p ? p[0].Reading : "";
        return string.IsNullOrEmpty(reading) ? Percent(part) : $"{reading} · {Percent(part)}";
    }

    private static string Percent(double part) => string.Create(CultureInfo.CurrentCulture, $"{Math.Round(part * 100, MidpointRounding.AwayFromZero):0}%");

    /// <summary>Quello che c'è scritto nel riquadro, una riga sotto l'altra; null quando non si sta leggendo niente.</summary>
    public string? Reading => Current() is { } r ? string.Join('\n', Phrases(r)) : null;

    private string? Spoken => Current() is { } r ? string.Join(", ", Phrases(r)) : null;

    private static IEnumerable<string> Phrases(Reader r)
        => new[] { r.Where }.Concat(r.Lines.Select(l => l.Label.Length > 0 ? $"{l.Label}: {l.Text}" : l.Text)).Where(t => t.Length > 0);

    // ---- mouse e tastiera ----

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var at = e.GetPosition(this);
        Stop = Scene.Nearest(at.X, at.Y);
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        Stop = -1;
    }

    protected override void OnGotFocus(FocusChangedEventArgs e)
    {
        base.OnGotFocus(e);
        // Con Tab si arriva sull'ultimo giorno: è quello che interessa, e fa vedere subito che il grafico si legge.
        if (e.NavigationMethod != NavigationMethod.Pointer && _stop < 0) Stop = Model?.Kind == ChartKind.Pie ? 0 : Scene.Stops.Count - 1;
    }

    protected override void OnLostFocus(FocusChangedEventArgs e)
    {
        base.OnLostFocus(e);
        if (!IsPointerOver) Stop = -1;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || Scene.IsEmpty || e.KeyModifiers != KeyModifiers.None) return;
        var last = Scene.Stops.Count - 1;
        int? to = e.Key switch
        {
            Key.Left => _stop < 0 ? last : Math.Max(0, _stop - 1),
            Key.Right => _stop < 0 ? last : Math.Min(last, _stop + 1),
            Key.Home => 0,
            Key.End => last,
            _ => null,
        };
        if (to is not { } stop) return;
        Stop = stop;
        e.Handled = true;
    }

    // ---- disegno ----

    private FormattedText Text(string text, double size, IBrush? brush, FontWeight weight = FontWeight.Normal) => new(text, CultureInfo.CurrentCulture,
        FlowDirection.LeftToRight, new Typeface(TextElement.GetFontFamily(this), FontStyle.Normal, weight), size, brush);

    /// <summary>Il colore di una serie: il suo, o quello dell'abitudine sulla schermata.</summary>
    internal IBrush Colour(int series) => HabitColors.TryParse(Model!.Series[series].ColorHex, out var c) ? new SolidColorBrush(c) : SeriesBrush ?? Brushes.Gray;

    public override void Render(DrawingContext context)
    {
        // Un fondo trasparente ma disegnato: senza, il mouse passerebbe attraverso gli spazi fra una barra e l'altra.
        context.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size));
        var scene = Scene;
        if (scene.IsEmpty || Model is not { } model) return;
        if (model.Kind == ChartKind.Pie) Slices(context, scene);
        else
        {
            Axes(context, scene, model);
            Fills(context, scene, model);
            Guides(context, scene);
        }
        if (Current() is { } reader) Bubble(context, scene, reader);
        if (IsFocused && ((IPseudoClasses)Classes).Contains(":focus-visible"))
            context.DrawRectangle(new Pen(InkBrush, 1.5), new Rect(Bounds.Size).Deflate(1), 4);
    }

    private static double Crisp(double at) => Math.Round(at) + 0.5;

    private void Axes(DrawingContext context, ChartScene scene, ChartRenderModel model)
    {
        var grid = new Pen(GridBrush);
        foreach (var tick in scene.YTicks)
        {
            context.DrawLine(grid, new Point(scene.Plot.X, Crisp(tick.At)), new Point(scene.Plot.Right, Crisp(tick.At)));
            var text = Text(tick.Text, TextSize, TextBrush);
            context.DrawText(text, new Point(scene.Plot.X - 8 - text.Width, tick.At - text.Height / 2));
        }
        foreach (var tick in scene.XTicks)
        {
            var text = Text(tick.Text, TextSize, TextBrush);
            context.DrawText(text, new Point(tick.At - text.Width / 2, scene.Plot.Bottom + 6));
        }
        if (!string.IsNullOrEmpty(model.YAxis.Label)) context.DrawText(Text(model.YAxis.Label, TextSize, TextBrush), default);
    }

    private void Fills(DrawingContext context, ChartScene scene, ChartRenderModel model)
    {
        var reading = _stop >= 0 ? scene.Stops[_stop].Items : null;
        foreach (var bar in scene.Bars)
        {
            using var _ = context.PushOpacity(reading is null || reading.Contains((bar.Series, bar.Point)) ? 1 : Faded);
            var r = bar.Rect;
            // Uno zero registrato è una registrazione: una riga sottile, non un buco.
            var rect = r.Height < 2 ? new Rect(r.X, scene.Zero - 2, r.Width, 2) : new Rect(r.X, r.Y, r.Width, r.Height);
            var corner = model.Kind == ChartKind.StackedBar || r.Height < 4 ? 0 : Math.Min(3, r.Width / 3);
            var up = r.Bottom <= scene.Zero + 0.01;
            context.DrawRectangle(Colour(bar.Series), null, new RoundedRect(rect, up ? corner : 0, up ? corner : 0, up ? 0 : corner, up ? 0 : corner));
        }
        foreach (var stroke in scene.Strokes)
        {
            var colour = Colour(stroke.Series);
            if (model.Kind == ChartKind.Area)
                using (context.PushOpacity(0.22))
                    context.DrawGeometry(colour, null, Path(stroke.Spots, scene.Zero));
            context.DrawGeometry(null, new Pen(colour, 2, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round), Path(stroke.Spots, null));
        }
        foreach (var dot in scene.Dots)
            context.DrawEllipse(Colour(dot.Series), null, new Point(dot.At.X, dot.At.Y), 3.5, 3.5);
    }

    private static StreamGeometry Path(IReadOnlyList<ChartSpot> spots, double? floor)
    {
        var geometry = new StreamGeometry();
        using var path = geometry.Open();
        path.BeginFigure(floor is { } f ? new Point(spots[0].X, f) : new Point(spots[0].X, spots[0].Y), floor is not null);
        foreach (var spot in floor is null ? spots.Skip(1) : spots) path.LineTo(new Point(spot.X, spot.Y));
        if (floor is { } ground) path.LineTo(new Point(spots[^1].X, ground));
        path.EndFigure(floor is not null);
        return geometry;
    }

    private void Guides(DrawingContext context, ChartScene scene)
    {
        foreach (var line in scene.References)
        {
            var pen = new Pen(InkBrush, 1, new DashStyle([4, 4], 0));
            context.DrawLine(pen, new Point(scene.Plot.X, Crisp(line.At)), new Point(scene.Plot.Right, Crisp(line.At)));
            if (line.Text.Length == 0) continue;
            var text = Text(line.Text, TextSize, InkBrush);
            var at = new Point(Math.Max(scene.Plot.X, scene.Plot.Right - text.Width), line.At - text.Height - 2);
            using (context.PushOpacity(0.85)) context.FillRectangle(PaperBrush ?? Brushes.Transparent, new Rect(at.X - 4, at.Y, text.Width + 4, text.Height));
            context.DrawText(text, at);
        }
    }

    private void Slices(DrawingContext context, ChartScene scene)
    {
        var centre = new Point(scene.Center.X, scene.Center.Y);
        for (var i = 0; i < scene.Slices.Count; i++)
        {
            var slice = scene.Slices[i];
            using var _ = context.PushOpacity(_stop < 0 || _stop == i ? 1 : Faded);
            if (slice.Sweep >= 359.99)
            {
                context.DrawEllipse(Colour(slice.Series), null, centre, scene.Radius, scene.Radius);
                continue;
            }
            var geometry = new StreamGeometry();
            using (var path = geometry.Open())
            {
                path.BeginFigure(centre, true);
                path.LineTo(On(scene, slice.Start, scene.Radius));
                path.ArcTo(On(scene, slice.Start + slice.Sweep, scene.Radius), new Size(scene.Radius, scene.Radius), 0, slice.Sweep > 180, SweepDirection.Clockwise);
                path.EndFigure(true);
            }
            // Un filo di fondo fra una fetta e l'altra: due abitudini dello stesso colore restano due.
            context.DrawGeometry(Colour(slice.Series), new Pen(PaperBrush, 1.5, lineJoin: PenLineJoin.Round), geometry);
        }
    }

    private static Point On(ChartScene scene, double degrees, double radius)
    {
        var a = degrees * Math.PI / 180;
        return new Point(scene.Center.X + radius * Math.Sin(a), scene.Center.Y - radius * Math.Cos(a));
    }

    /// <summary>Il riquadro con giorno e valori, accanto al punto e sempre dentro il grafico.</summary>
    private void Bubble(DrawingContext context, ChartScene scene, Reader reader)
    {
        Point anchor;
        if (scene.Slices.Count > 0) anchor = On(scene, scene.Slices[_stop].Start + scene.Slices[_stop].Sweep / 2, scene.Radius * 0.6);
        else
        {
            var stop = scene.Stops[_stop];
            anchor = new Point(stop.X, scene.Plot.Y);
            if (scene.Bars.Count == 0)
            {
                context.DrawLine(new Pen(EdgeBrush), new Point(Crisp(stop.X), scene.Plot.Y), new Point(Crisp(stop.X), scene.Plot.Bottom));
                foreach (var (series, point) in stop.Items)
                    if (SpotOf(scene, series, point, stop.X) is { } spot) context.DrawEllipse(Colour(series), new Pen(PaperBrush, 2), spot, 5, 5);
            }
        }

        const double pad = 8, chip = 8;
        var swatches = Model!.Series.Count > 1 && Model.Kind != ChartKind.Pie;
        var lines = new List<(FormattedText Text, int Series)>();
        if (reader.Where.Length > 0) lines.Add((Text(reader.Where, TextSize, TextBrush), -1));
        foreach (var (series, label, text) in reader.Lines)
            lines.Add((Text(label.Length > 0 ? $"{label}: {text}" : text, ReadingSize, InkBrush, FontWeight.SemiBold), swatches ? series : -1));
        double Wide((FormattedText Text, int Series) l) => l.Text.Width + (l.Series >= 0 ? chip + 6 : 0);
        var size = new Size(lines.Max(Wide) + 2 * pad, lines.Sum(l => l.Text.Height) + 2 * (pad - 2));
        var x = anchor.X + 12 + size.Width <= Bounds.Width ? anchor.X + 12 : anchor.X - 12 - size.Width;
        var box = new Rect(new Point(Math.Clamp(x, 0, Math.Max(0, Bounds.Width - size.Width)), Math.Clamp(anchor.Y, 0, Math.Max(0, Bounds.Height - size.Height))), size);
        context.DrawRectangle(PaperBrush, new Pen(EdgeBrush), box.Deflate(0.5), 6, 6, BoxShadows.Parse("0 2 8 0 #22000000"));
        var y = box.Y + pad - 2;
        foreach (var line in lines)
        {
            var left = box.X + pad;
            if (line.Series >= 0)
            {
                context.DrawRectangle(Colour(line.Series), null, new Rect(left, y + (line.Text.Height - chip) / 2, chip, chip), 2, 2);
                left += chip + 6;
            }
            context.DrawText(line.Text, new Point(left, y));
            y += line.Text.Height;
        }
    }

    /// <summary>Il punto di una serie a una fermata, quando i pallini non si disegnano (linee lunghe).</summary>
    private static Point? SpotOf(ChartScene scene, int series, int point, double x)
    {
        if (scene.Dots.FirstOrDefault(d => d.Series == series && d.Point == point) is { } dot) return new Point(dot.At.X, dot.At.Y);
        foreach (var stroke in scene.Strokes.Where(s => s.Series == series))
            foreach (var spot in stroke.Spots)
                if (Math.Abs(spot.X - x) < 0.01) return new Point(spot.X, spot.Y);
        return null;
    }

    // ---- lettore di schermo ----

    private Peer? _peer;

    protected override AutomationPeer OnCreateAutomationPeer() => _peer = new Peer(this);

    /// <summary>Un'immagine con un nome che la racconta, e un valore che cambia a ogni passo delle frecce.</summary>
    private sealed class Peer(ChartPlot owner) : ControlAutomationPeer(owner), IValueProvider
    {
        private ChartPlot Plot => (ChartPlot)Owner;

        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Image;
        protected override bool IsControlElementCore() => true;
        protected override bool IsContentElementCore() => true;

        protected override string? GetNameCore() => Plot.Model is not { } m ? base.GetNameCore()
            : string.IsNullOrEmpty(m.Title) ? m.Summary : string.IsNullOrEmpty(m.Summary) ? m.Title : $"{m.Title}. {m.Summary}";

        public bool IsReadOnly => true;
        public string? Value => Plot.Spoken;
        public void SetValue(string? value) => throw new InvalidOperationException("Un grafico si legge soltanto.");

        internal void Say(string? before, string now) => RaisePropertyChangedEvent(ValuePatternIdentifiers.ValueProperty, before, now);
    }
}
