using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.VisualTree;
using FluentAssertions;
using Recordum.UI.Controls;
using Recordum.UI.Tests.Fixtures;
using Recordum.UI.Theming;
using Xunit;

namespace Recordum.UI.Tests.Styles;

/// <summary>Menu, elenchi, finestrelle e calendario stanno sul fondo dei popup della direzione visiva (§4.2), non sul grigio del
/// tema; e nel calendario i numeri sono alla misura del testo e oggi si legge, in chiaro e in scuro.</summary>
public sealed class PopupStyleTests
{
    private static Window Show(Control content, string theme)
    {
        var window = new Window
        {
            Width = 500, Height = 500, Content = content,
            RequestedThemeVariant = theme == "Dark" ? ThemeVariant.Dark : ThemeVariant.Light,
        };
        window.Show();
        PrivateDbHost.Pump();
        return window;
    }

    private static Color Token(Window window, string key) =>
        ((ISolidColorBrush)window.FindResource(window.ActualThemeVariant, key)!).Color;

    /// <summary>Il colore disegnato davvero in un punto del controllo: un fondo può arrivare da uno qualunque dei livelli sotto.</summary>
    private static Color Drawn(Window window, Control control, double x, double y)
    {
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        PrivateDbHost.Pump();
        var at = control.TranslatePoint(new Point(x, y), window)!.Value;
        using var frame = window.CaptureRenderedFrame()!;
        using var pixels = frame.Lock();
        var i = (int)at.Y * pixels.RowBytes + (int)at.X * 4;
        byte Part(int n) => System.Runtime.InteropServices.Marshal.ReadByte(pixels.Address, i + n);
        return pixels.Format == Avalonia.Platform.PixelFormat.Bgra8888 ? Color.FromRgb(Part(2), Part(1), Part(0)) : Color.FromRgb(Part(0), Part(1), Part(2));
    }

    [AvaloniaTheory]
    [InlineData("Light")]
    [InlineData("Dark")]
    public void The_calendar_reads_like_the_rest_of_the_app(string theme)
    {
        var calendar = new Calendar { HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
        var window = Show(calendar, theme);
        try
        {
            ScreenshotProbeTests.Capture(window, $"calendar-{theme}");
            var ground = Token(window, "Brush.SurfaceElevated");
            var days = calendar.GetVisualDescendants().OfType<CalendarDayButton>().Where(d => d.IsEffectivelyVisible).ToList();
            days.Should().HaveCountGreaterThan(27).And.OnlyContain(d => d.FontSize == 14, "i numeri hanno la misura del testo, non 20");

            var plain = days.First(d => !d.Classes.Contains(":today") && !d.Classes.Contains(":inactive") && !d.Classes.Contains(":selected"));
            Drawn(window, plain, 4, 4).Should().Be(ground, "un giorno qualunque sta sul fondo del calendario");
            var today = days.Single(d => d.Classes.Contains(":today"));
            HabitColors.Contrast(((ISolidColorBrush)today.GetVisualDescendants().OfType<TextBlock>().First().Foreground!).Color, Drawn(window, today, 6, 6))
                .Should().BeGreaterThanOrEqualTo(4.5, "oggi si legge");
            Drawn(window, today, 0, 0).Should().Be(ground, "gli angoli sono tondi, come ogni altro riquadro");

            calendar.DisplayMode = CalendarMode.Year;
            PrivateDbHost.Pump();
            ScreenshotProbeTests.Capture(window, $"calendar-months-{theme}");
            var months = calendar.GetVisualDescendants().OfType<CalendarButton>().Where(m => m.IsEffectivelyVisible).ToList();
            months.Should().HaveCount(12);
            Drawn(window, months.First(m => m.Classes.Count(c => c is ":selected" or ":inactive") == 0), 4, 4).Should().Be(ground, "anche un mese");
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData("Light")]
    [InlineData("Dark")]
    public void Menus_and_lists_stand_on_the_ground_of_the_popups(string theme)
    {
        var button = new Button { Content = "…", Flyout = new MenuFlyout { Items = { new MenuItem { Header = "Rinomina" } } } };
        var card = new Button { Content = "i", Flyout = new Flyout { Content = new TextBlock { Text = "Una finestrella" } } };
        var choices = new ChoiceBox { ItemsSource = new[] { "Uno", "Due" } };
        var calendar = new Button { Content = "altro giorno", Flyout = new Flyout { Content = new Calendar() } };
        var date = new CalendarDatePicker();
        var range = new Button { Content = "dal al", Flyout = new Flyout { Content = new StackPanel { Children = { date } } } };
        var window = Show(new StackPanel { Children = { button, card, calendar, range, choices } }, theme);
        try
        {
            var ground = Token(window, "Brush.SurfaceElevated");
            Color Ground(IBrush? brush) => ((ISolidColorBrush)brush!).Color;
            T Opened<T>() where T : Control => window.GetVisualDescendants().OfType<T>()
                .Concat(OverlayLayer.GetOverlayLayer(window)!.GetVisualDescendants().OfType<T>()).First();

            button.Flyout!.ShowAt(button);
            PrivateDbHost.Pump();
            Ground(Opened<MenuFlyoutPresenter>().Background).Should().Be(ground, "un menu");
            button.Flyout.Hide();

            card.Flyout!.ShowAt(card);
            PrivateDbHost.Pump();
            Ground(Opened<FlyoutPresenter>().Background).Should().Be(ground, "una finestrella");
            card.Flyout.Hide();

            calendar.Flyout!.ShowAt(calendar);
            PrivateDbHost.Pump();
            Opened<Calendar>().BorderThickness.Should().Be(default(Thickness), "un bordo solo, quello della finestrella");
            calendar.Flyout.Hide();

            range.Flyout!.ShowAt(range);
            PrivateDbHost.Pump();
            date.IsDropDownOpen = true;
            PrivateDbHost.Pump();
            date.GetVisualDescendants().OfType<Popup>().Single().Child!.GetSelfAndVisualDescendants().OfType<Calendar>().Single()
                .BorderThickness.Should().Be(new Thickness(1), "il calendario del selettore di date sta sopra la finestrella, e si deve staccare");
            range.Flyout.Hide();

            choices.IsDropDownOpen = true;
            PrivateDbHost.Pump();
            var popup = choices.GetVisualDescendants().OfType<Popup>().Single(p => p.Name == "PART_Popup");
            Ground(((Border)popup.Child!).Background).Should().Be(ground, "un elenco a tendina");
        }
        finally { window.Close(); }
    }
}
