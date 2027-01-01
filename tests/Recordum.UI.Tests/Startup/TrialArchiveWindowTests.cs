using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Styling;
using Avalonia.VisualTree;
using FluentAssertions;
using Recordum.Presentation.Resources;
using Recordum.Presentation.ViewModels.Startup;
using Recordum.UI.Bootstrap;
using Recordum.UI.Tests.Fixtures;
using Xunit;

namespace Recordum.UI.Tests.Startup;

public class TrialArchiveWindowTests
{
    private const string Folder = @"C:\Users\Luca\AppData\Local\Recordum\backups";

    /// <summary>Sul computer i dati messi da parte si ritrovano: la finestra dice dove, per intero.</summary>
    [AvaloniaTheory]
    [InlineData("Light")]
    [InlineData("Dark")]
    public void The_window_says_what_happens_and_where_the_data_go(string theme)
    {
        using var _ = TestCulture.Pin();
        var window = DesktopStartupHost.NewTrialArchiveWindow(new TrialArchiveViewModel(Folder));
        window.RequestedThemeVariant = theme == "Dark" ? ThemeVariant.Dark : ThemeVariant.Light;
        window.Show();
        try
        {
            PrivateDbHost.Pump();
            ScreenshotProbeTests.Capture(window, $"startup-trial-{theme.ToLowerInvariant()}");

            var texts = window.GetVisualDescendants().OfType<TextBlock>().ToList();
            texts.Should().Contain(t => t.Text == Strings.Startup_Trial_Message);
            var where = texts.Single(t => t.Name == "WhereText");
            where.Text.Should().EndWith("\n" + Folder, "il percorso sta su una riga sua");
            where.TextLayout.TextLines.Should().OnlyContain(line => !line.HasCollapsed && line.Width <= where.Bounds.Width + 1);
        }
        finally { window.Close(); }
    }
}
