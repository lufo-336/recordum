using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Platform;
using Avalonia.Headless.XUnit;
using FluentAssertions;
using Recordum.UI.Phone;
using Xunit;

namespace Recordum.UI.Tests.Phone;

/// <summary>TEL5-14: i margini di sistema si applicano una volta sola. Le pagine dentro un <c>PageNavigationHost</c>
/// li ricevono da Avalonia (<c>Page.SafeAreaPadding</c>); la radice del telefono non deve aggiungerli di nuovo, e il
/// margine della tastiera di chi ospita pagine conta solo la parte di tastiera oltre il bordo sicuro.</summary>
public class SafeAreaInsetsTests
{
    private static readonly Thickness Safe = new(0, 27, 0, 75);

    [AvaloniaFact]
    public void The_phone_root_does_not_take_the_TopLevel_safe_area_padding()
    {
        Control? root = null;
        _ = new PhoneStartupHost(r => root = r);
        TopLevel.GetAutoSafeAreaPadding(root!).Should().BeFalse(
            "le pagine ricevono già i margini dal PageNavigationHost: con la radice imbottita contano due volte (TEL5-14)");
    }

    [Theory]
    [InlineData(0, 0)]      // tastiera chiusa: la pagina mette già il bordo sicuro
    [InlineData(283, 208)]  // tastiera aperta: solo la parte oltre il bordo sicuro
    [InlineData(50, 0)]     // tastiera più bassa del bordo sicuro: niente
    public void A_page_host_margin_leaves_out_the_safe_bottom(double inset, double expectedBottom) =>
        KeyboardInsetTracker.PageHostMargin(inset, Safe).Should().Be(new Thickness(0, 0, 0, expectedBottom));

    [Theory]
    [InlineData(0, 75)]     // tastiera chiusa: il bordo sicuro
    [InlineData(283, 283)]  // tastiera aperta: la tastiera, che copre il bordo
    public void A_content_margin_takes_the_safe_area_and_the_larger_bottom(double inset, double expectedBottom) =>
        KeyboardInsetTracker.ContentMargin(inset, Safe).Should().Be(new Thickness(0, 27, 0, expectedBottom));

    [AvaloniaFact]
    public void The_page_host_tracker_applies_the_page_host_margin()
    {
        var host = new Border();
        var window = new Window { Width = 360, Height = 780, Content = host };
        window.Show();
        try
        {
            using var tracker = KeyboardInsetTracker.TrackPageHostMargin(host);
            tracker.Apply(InputPaneState.Open, new Rect(0, 497, 360, 283), Safe);
            host.Margin.Should().Be(new Thickness(0, 0, 0, 208));
            tracker.Apply(InputPaneState.Closed, default, Safe);
            host.Margin.Should().Be(default(Thickness));
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void The_content_tracker_keeps_non_page_layers_out_of_the_system_bars()
    {
        var layer = new UserControl { Content = new TextBlock { Text = "velo" } };
        var window = new Window { Width = 360, Height = 780, Content = layer };
        window.Show();
        try
        {
            using var tracker = KeyboardInsetTracker.TrackContentPadding(layer);
            tracker.Apply(InputPaneState.Closed, default, Safe);
            layer.Padding.Should().Be(new Thickness(0, 27, 0, 75), "velo e promemoria non sono pagine: il bordo lo mettono loro");
            layer.Margin.Should().Be(default(Thickness), "lo sfondo del velo copre anche le barre di sistema");
            tracker.Apply(InputPaneState.Open, new Rect(0, 497, 360, 283), Safe);
            layer.Padding.Should().Be(new Thickness(0, 27, 0, 283));
        }
        finally { window.Close(); }
    }
}
