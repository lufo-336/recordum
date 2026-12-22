using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Recordum.Core.Enums;
using Recordum.Presentation.Resources;
using Recordum.Presentation.Services;
using Recordum.Presentation.ViewModels.HabitBuilder;
using Recordum.UI.Services;
using Recordum.UI.Tests.Fixtures;
using Recordum.UI.Tests.Settings;
using Recordum.UI.Views.HabitBuilder;
using Recordum.UI.Views.Startup;
using Xunit;

namespace Recordum.UI.Tests;

/// <summary>Esc chiude la finestra che si ha davanti, prima però ciò che ci sta aperto sopra (una tendina). Il creatore con
/// qualcosa dentro chiede, come sul telefono (TEL5-21): «Annulla» è una scelta, Esc e la X possono scappare.</summary>
public sealed class EscapeTests : IDisposable
{
    private readonly IDisposable _culture = TestCulture.Pin();
    public void Dispose() => _culture.Dispose();

    private static readonly PrivateDbHost Host = new("recordum-ui-escape");

    private static void Press(Window w, PhysicalKey key)
    {
        w.KeyPressQwerty(key, RawInputModifiers.None);
        if (w.IsVisible) w.KeyReleaseQwerty(key, RawInputModifiers.None);   // il tasto premuto può averla già chiusa
        PrivateDbHost.Pump();
    }

    private static T Named<T>(Window w, string name) where T : Control =>
        w.GetVisualDescendants().OfType<T>().First(c => c.Name == name && c.IsEffectivelyVisible);

    [AvaloniaFact]
    public async Task Settings_close()
    {
        var (window, shown) = await SettingsHarness.OpenAsync(Host.Provider);

        Press(window, PhysicalKey.Escape);

        window.IsVisible.Should().BeFalse();
        await shown.WaitAsync(TimeSpan.FromSeconds(5));
    }

    [AvaloniaFact]
    public async Task An_open_dropdown_goes_first()
    {
        using var creator = await Creator.OpenAsync(name: null);
        ((HabitBuilderViewModel)((HabitBuilderView)creator.Window.Content!).DataContext!).AddFieldCommand.Execute(FieldNature.Quantity);
        PrivateDbHost.Pump();
        var units = creator.Window.GetVisualDescendants().OfType<ComboBox>().First(c => c.IsEffectivelyVisible);
        units.Focus();
        units.IsDropDownOpen = true;
        PrivateDbHost.Pump();

        Press(creator.Window, PhysicalKey.Escape);

        units.IsDropDownOpen.Should().BeFalse();
        creator.Window.IsVisible.Should().BeTrue();
        creator.Asked.Should().BeEmpty("il primo Esc era per la tendina");

        Press(creator.Window, PhysicalKey.Escape);
        creator.Asked.Should().ContainSingle();
        await creator.AnswerAsync(discard: true);
        (await creator.Result.WaitAsync(TimeSpan.FromSeconds(5))).Should().BeNull();
    }

    [AvaloniaFact]
    public async Task The_template_picker_closes_without_choosing()
    {
        var launcher = new AvaloniaHabitTemplatePickerLauncher(Host.Provider, () => null);
        Window? window = null;
        launcher.WindowCreatedForTests += w => window = w;
        var picked = launcher.PickAsync();
        await SettingsHarness.WaitAsync(() => window is { IsVisible: true });

        Press(window!, PhysicalKey.Escape);

        window!.IsVisible.Should().BeFalse();
        (await picked.WaitAsync(TimeSpan.FromSeconds(5))).Should().BeNull();
    }

    private sealed class Creator : IDisposable
    {
        private readonly AvaloniaConfirmationDialog _confirm = (AvaloniaConfirmationDialog)Host.Provider.GetRequiredService<IConfirmationDialog>();
        public Window Window { get; private set; } = null!;
        public Task<Guid?> Result { get; private set; } = null!;
        public List<ConfirmationWindow> Asked { get; } = [];

        public static async Task<Creator> OpenAsync(string? name)
        {
            var creator = new Creator();
            creator._confirm.DialogCreatedForTests += creator.Asked.Add;
            var launcher = new AvaloniaHabitBuilderLauncher(Host.Provider, () => null);
            launcher.WindowCreatedForTests += w => creator.Window = w;
            creator.Result = launcher.LaunchAsync();
            await SettingsHarness.WaitAsync(() => creator.Window is { IsVisible: true, Content: HabitBuilderView });
            if (name is not null) Named<TextBox>(creator.Window, "NameBox").Text = name;
            PrivateDbHost.Pump();
            return creator;
        }

        public async Task AnswerAsync(bool discard)
        {
            var dialog = Asked[^1];
            var button = discard ? dialog.YesButton : dialog.NoButton;
            var at = button.TranslatePoint(new Point(button.Bounds.Width / 2, button.Bounds.Height / 2), dialog)!.Value;
            dialog.MouseDown(at, MouseButton.Left);
            dialog.MouseUp(at, MouseButton.Left);
            await Task.Delay(20);
            PrivateDbHost.Pump();
        }

        public void Dispose() => _confirm.DialogCreatedForTests -= Asked.Add;
    }

    [AvaloniaFact]
    public async Task The_creator_with_nothing_in_it_just_closes()
    {
        using var creator = await Creator.OpenAsync(name: null);

        Press(creator.Window, PhysicalKey.Escape);

        creator.Asked.Should().BeEmpty();
        (await creator.Result.WaitAsync(TimeSpan.FromSeconds(5))).Should().BeNull();
    }

    [AvaloniaTheory]
    [InlineData("esc")]
    [InlineData("x")]
    public async Task The_creator_asks_before_throwing_a_habit_away(string how)
    {
        using var creator = await Creator.OpenAsync("Panca piana");
        void Leave()
        {
            if (how == "esc") Press(creator.Window, PhysicalKey.Escape);
            else creator.Window.Close();
            PrivateDbHost.Pump();
        }

        Leave();
        creator.Window.IsVisible.Should().BeTrue();
        creator.Asked.Should().ContainSingle();
        creator.Asked[0].Title.Should().Be(Strings.HabitBuilder_Discard_Title);
        await creator.AnswerAsync(discard: false);
        creator.Window.IsVisible.Should().BeTrue("ha detto Annulla: si continua a comporre");
        Named<TextBox>(creator.Window, "NameBox").Text.Should().Be("Panca piana");

        Leave();
        creator.Asked.Should().HaveCount(2);
        await creator.AnswerAsync(discard: true);
        creator.Window.IsVisible.Should().BeFalse();
        (await creator.Result.WaitAsync(TimeSpan.FromSeconds(5))).Should().BeNull();
    }
}
