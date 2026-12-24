using System.Text.RegularExpressions;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input.TextInput;
using FluentAssertions;
using Recordum.UI.Controls;
using Xunit;

namespace Recordum.UI.Tests.Controls;

/// <summary>TEL5-28: un <see cref="TextBox"/> con <c>PasswordChar</c> copre il testo a schermo, ma il suo peer di
/// automazione (Avalonia 12.1.2, <c>TextBoxAutomationPeer.Value => Owner.Text</c>) lo consegna in chiaro all'albero di
/// accessibilità (Android: <c>nodeInfo.Text</c>; visto con <c>uiautomator dump</c> sul Galaxy il 2026-12-15).
/// <see cref="SecretTextBox"/> espone solo i segnaposto.</summary>
public class SecretTextBoxTests
{
    private static IValueProvider ValueOf(Control c) =>
        (IValueProvider)ControlAutomationPeer.CreatePeerForElement(c);

    [AvaloniaFact]
    public void A_plain_password_TextBox_leaks_the_text_to_automation()
    {
        // Il difetto di Avalonia che SecretTextBox ripara: se un giorno questo test cade, Avalonia l'ha corretto.
        var box = new TextBox { PasswordChar = '●', Text = "segreta" };
        new Window { Content = box }.Show();
        ValueOf(box).Value.Should().Be("segreta");
    }

    [AvaloniaFact]
    public void The_secret_box_exposes_only_mask_characters_of_the_same_length()
    {
        var box = new SecretTextBox { PasswordChar = '●', Text = "segreta" };
        new Window { Content = box }.Show();

        ValueOf(box).Value.Should().Be("●●●●●●●");
        ValueOf(box).Value.Should().NotContain("segreta");
    }

    [AvaloniaFact]
    public void Revealed_or_without_mask_the_text_is_shown_as_on_screen()
    {
        var box = new SecretTextBox { PasswordChar = '●', Text = "visibile", RevealPassword = true };
        new Window { Content = box }.Show();
        ValueOf(box).Value.Should().Be("visibile");
    }

    [AvaloniaFact]
    public void Setting_the_value_from_automation_appends_to_the_real_text_not_the_mask()
    {
        // Android ActionSetText fa SetValue(Value + testo): con Value mascherato non deve scrivere pallini nella passphrase.
        var box = new SecretTextBox { PasswordChar = '●', Text = "abc" };
        new Window { Content = box }.Show();
        var value = ValueOf(box);

        value.SetValue(value.Value + "de");

        box.Text.Should().Be("abcde");
    }

    [AvaloniaFact]
    public void Setting_a_whole_new_value_replaces_the_text()
    {
        var box = new SecretTextBox { PasswordChar = '●', Text = "abc" };
        new Window { Content = box }.Show();

        ValueOf(box).SetValue("nuova");

        box.Text.Should().Be("nuova");
    }

    /// <summary>Visto sul Galaxy il 2026-12-24: per la tastiera era un campo qualsiasi. «qundo» diventava «quando» sotto i pallini, e una
    /// passphrase cambiata così non apre più niente; in più la tastiera ne imparava le parole.</summary>
    [AvaloniaFact]
    public void The_keyboard_is_told_not_to_correct_nor_to_learn_a_secret()
    {
        var told = TextInputOptions.FromStyledElement(new SecretTextBox { PasswordChar = '●' });

        told.ContentType.Should().Be(TextInputContentType.Password);
        told.ShowSuggestions.Should().BeFalse();
        told.IsSensitive.Should().BeTrue();
        told.AutoCapitalization.Should().BeFalse();
    }

    [AvaloniaFact]
    public void The_secret_box_keeps_the_TextBox_theme()
    {
        var box = new SecretTextBox { PasswordChar = '●' };
        var window = new Window { Width = 300, Height = 100, Content = box };
        window.Show();
        box.Bounds.Height.Should().BeGreaterThan(0);
        box.Template.Should().NotBeNull();
    }

    /// <summary>Guardia: ogni campo con <c>PasswordChar</c> nelle viste è un <see cref="SecretTextBox"/>.</summary>
    [Fact]
    public void No_view_uses_a_plain_TextBox_with_PasswordChar()
    {
        var root = FindRepoRoot();
        var offenders = Directory.EnumerateFiles(Path.Combine(root, "src", "Recordum.UI"), "*.axaml", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .SelectMany(f => Regex.Matches(File.ReadAllText(f), @"<TextBox\b[^>]*\bPasswordChar=", RegexOptions.Singleline)
                .Select(_ => Path.GetFileName(f)))
            .ToList();
        offenders.Should().BeEmpty();
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Recordum.slnx"))) dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("Recordum.slnx non trovato");
    }
}
