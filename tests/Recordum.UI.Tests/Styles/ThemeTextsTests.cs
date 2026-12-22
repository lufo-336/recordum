using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using Avalonia.VisualTree;
using FluentAssertions;
using Recordum.UI.Tests.Fixtures;
using Recordum.UI.Themes;
using Xunit;

namespace Recordum.UI.Tests.Styles;

/// <summary>Le scritte che arrivano dal tema di Avalonia (Taglia/Copia/Incolla, il menu delle barre di scorrimento, i
/// segnaposto di data e ora, il selettore di file di ripiego di Linux) sono in inglese: l'app le dice con le sue parole.</summary>
public sealed class ThemeTextsTests
{
    [AvaloniaTheory]
    [InlineData("it-IT", "Taglia|Copia|Incolla")]
    [InlineData("en-US", "Cut|Copy|Paste")]
    public void The_menu_of_a_text_box_speaks_the_language_of_the_app(string culture, string words)
    {
        using var _ = TestCulture.Pin(culture);
        var box = new TextBox { Text = "acqua", Width = 200, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left };
        var window = new Window { Width = 400, Height = 300, Content = box };
        window.Show();
        PrivateDbHost.Pump();
        box.SelectAll();

        var p = box.TranslatePoint(new Point(20, box.Bounds.Height / 2), window)!.Value;
        window.MouseDown(p, MouseButton.Right);
        window.MouseUp(p, MouseButton.Right);
        PrivateDbHost.Pump();

        var menu = box.ContextFlyout.Should().BeOfType<MenuFlyout>().Subject;
        menu.IsOpen.Should().BeTrue();
        string.Join('|', menu.Items.OfType<MenuItem>().Select(i => i.Header)).Should().Be(words);
        window.Close();
    }

    [AvaloniaFact]
    public void Every_text_of_the_theme_is_said_by_the_app()
    {
        var theme = Application.Current!.Styles.OfType<FluentTheme>().Single();
        var ofTheTheme = TextKeys(theme.Resources).ToHashSet();
        ofTheTheme.Should().Contain("StringTextFlyoutCutText", "la ricerca delle chiavi deve funzionare").And.HaveCountGreaterThan(20);

        ThemeTexts.Keys.Where(k => k.StartsWith("String", StringComparison.Ordinal)).Should()
            .BeEquivalentTo(ofTheTheme, "una versione nuova di Avalonia può aggiungere una scritta inglese");

        using var culture = TestCulture.Pin();
        foreach (var key in ofTheTheme)
        {
            Application.Current.TryGetResource(key, ThemeVariant.Light, out var said).Should().BeTrue(key);
            theme.TryGetResource(key, ThemeVariant.Light, out var english);
            said.Should().BeOfType<string>().Which.Should().NotBeNullOrWhiteSpace(key);
            if (key is not ("StringManagedFileChooserOkText" or "StringManagedFileChooserOverwritePromptCancelText"))
                said.Should().NotBe(english, key);
        }
    }

    /// <summary>Gli stili dell'app si caricano prima di aprire il database, cioè prima di sapere la lingua scelta: una parola
    /// presa con <c>x:Static</c> resterebbe in quella del sistema.</summary>
    [Fact]
    public void No_style_of_the_app_fixes_a_word_before_the_language_is_known()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Recordum.slnx"))) dir = dir.Parent;
        var ui = Path.Combine(dir!.FullName, "src", "Recordum.UI");
        var files = Directory.GetFiles(Path.Combine(ui, "Themes"), "*.axaml").Append(Path.Combine(ui, "App.axaml")).ToList();
        files.Should().HaveCountGreaterThan(4);
        files.Where(f => File.ReadAllText(f).Contains(":Strings.", StringComparison.Ordinal)).Select(Path.GetFileName).Should().BeEmpty();
    }

    private static IEnumerable<string> TextKeys(IResourceProvider? provider)
    {
        if (provider is ResourceDictionary d)
            return d.Keys.OfType<string>().Where(k => k.StartsWith("String", StringComparison.Ordinal))
                .Concat(d.MergedDictionaries.SelectMany(TextKeys));
        if (provider is Avalonia.Markup.Xaml.Styling.ResourceInclude include) return TextKeys(include.Loaded);
        return [];
    }
}
