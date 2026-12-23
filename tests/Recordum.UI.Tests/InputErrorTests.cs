using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Data.Converters;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using CommunityToolkit.Mvvm.ComponentModel;
using FluentAssertions;
using Recordum.UI.Converters;
using Recordum.UI.Tests.Fixtures;
using Xunit;

namespace Recordum.UI.Tests;

/// <summary>Visto nell'app: scrivendo «due» in una casella numerica usciva in rosso «System.InvalidCastException: Could not convert…».</summary>
public sealed partial class InputErrorTests
{
    public sealed partial class Numbers : ObservableObject
    {
        [ObservableProperty] private int? _maybe = 3;
        [ObservableProperty] private int _whole = 3;
        [ObservableProperty] private decimal? _dec = 3;
    }

    public static TheoryData<string, IValueConverter?, string, string> Cases => new()
    {
        { nameof(Numbers.Maybe), null, "abc", "Solo numeri interi" },
        { nameof(Numbers.Whole), null, "", "Solo numeri interi" },
        { nameof(Numbers.Dec), null, "abc", "Solo numeri" },
        { nameof(Numbers.Maybe), OptionalIntConverter.Instance, "1,5", "Solo numeri interi" },
        { nameof(Numbers.Dec), SheetNumberConverter.Fractional, "due", "Solo numeri" },
    };

    [AvaloniaTheory]
    [MemberData(nameof(Cases), DisableDiscoveryEnumeration = true)]
    public void A_rejected_number_is_explained_in_plain_words(string path, IValueConverter? converter, string text, string expected)
    {
        using var _ = TestCulture.Pin();
        var box = new TextBox { DataContext = new Numbers() };
        box.Bind(TextBox.TextProperty, new Binding(path) { Mode = BindingMode.TwoWay, Converter = converter });
        var w = new Window { Width = 400, Height = 300, Content = box };
        w.Show();
        PrivateDbHost.Pump();
        box.Text = text;
        PrivateDbHost.Pump();

        DataValidationErrors.GetHasErrors(box).Should().BeTrue();
        var shown = box.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text).ToList();
        shown.Should().Contain(expected).And.NotContain(t => t != null && t.Contains("System.", StringComparison.Ordinal));
        w.Close();
    }
}
