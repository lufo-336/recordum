using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Presentation.ViewModels;
using Recordum.Presentation.ViewModels.HabitScreen;
using Recordum.Presentation.ViewModels.Workspace;
using Recordum.UI.Controls;
using Recordum.UI.Tests.Fixtures;
using Recordum.UI.Views;
using Xunit;

namespace Recordum.UI.Tests;

/// <summary>Quello che si sta scrivendo non si perde chiudendo (CLAUDE.md, colonna Note: «mai perso»): la scheda con Ctrl+W,
/// la finestra con Alt+F4, la X o lo spegnimento del computer. Con la tastiera il fuoco non lascia la casella, quindi il
/// salvataggio «quando si esce dal campo» da solo non basta.</summary>
public sealed class UnsavedWritingTests : IDisposable
{
    private readonly IDisposable _culture = TestCulture.Pin();
    private readonly List<Window> _windows = [];
    public void Dispose()
    {
        foreach (var w in _windows) w.Close();
        _culture.Dispose();
    }

    private static readonly PrivateDbHost Host = new("recordum-ui-unsaved");

    private async Task<(MainWindow Window, HabitScreenViewModel Screen, Guid Id)> OpenAsync(bool pin = true)
    {
        using var scope = Host.Provider.CreateScope();
        var id = await scope.ServiceProvider.GetRequiredService<IHabitNodeService>().CreateAsync(
            new HabitNode { NodeType = NodeType.Habit, HabitType = HabitType.Action, Name = "Corsa", Color = "#2F7FC1" });
        var (window, vm) = await ShellFixture.OpenMainWindowAsync(Host.Provider.CreateScope().ServiceProvider.GetRequiredService<MainWindowViewModel>());
        _windows.Add(window);
        await vm.Workspace.OpenSubjectAsync(id, WorkspaceTabKind.Habit, "Corsa", pin: pin);
        var screen = vm.Workspace.ActiveSubjectTab!.Screen;
        (screen.IsCronologiaOpen, screen.IsDettaglioOpen, screen.IsNoteOpen, screen.IsConfiguraOpen) = (true, false, false, false);
        PrivateDbHost.Pump();
        return (window, screen, id);
    }

    private static T Named<T>(Window w, string name) where T : Control =>
        w.GetVisualDescendants().OfType<T>().Single(c => c.Name == name && c.IsEffectivelyVisible);

    /// <summary>Scrive come l'utente: il fuoco nella casella, i tasti, e il fuoco resta lì.</summary>
    private static async Task WriteAsync(string where, Window w, HabitScreenViewModel screen)
    {
        switch (where)
        {
            case "day-note":
                Named<TextBox>(w, "DayNoteBox").Focus();
                break;
            case "note":
                screen.IsNoteOpen = true;
                PrivateDbHost.Pump();
                await screen.Notes.NewCommand.ExecuteAsync(null);
                PrivateDbHost.Pump();
                Named<DiaryEditor>(w, "NoteEditor").GetVisualDescendants().OfType<AvaloniaEdit.Editing.TextArea>().First().Focus();
                break;
            case "name":
                screen.IsConfiguraOpen = true;
                PrivateDbHost.Pump();
                var box = Named<TextBox>(w, "NameBox");
                box.Focus();
                box.SelectAll();
                break;
        }
        PrivateDbHost.Pump();
        w.KeyTextInput("Scritto a mano");
        PrivateDbHost.Pump();
    }

    /// <summary>Che cosa c'è nel database adesso, letto da un altro thread mentre questo aspetta: niente di accodato sul
    /// thread dell'interfaccia può arrivare a salvare dopo, come quando il processo sta per finire.</summary>
    private static string? Stored(string where, Guid id) => Task.Run(async () =>
    {
        using var scope = Host.Provider.CreateScope();
        if (where == "name") return (await scope.ServiceProvider.GetRequiredService<IHabitNodeService>().GetAsync(id))?.Name;
        var notes = await scope.ServiceProvider.GetRequiredService<INoteService>().ListByHabitAsync(id);
        return notes.Count == 0 ? null : notes[0].BodyMd;
    }).GetAwaiter().GetResult();

    [AvaloniaTheory]
    [InlineData("day-note")]
    [InlineData("note")]
    [InlineData("name")]
    public async Task Closing_the_window_keeps_what_was_being_written(string where)
    {
        var (window, screen, id) = await OpenAsync();
        await WriteAsync(where, window, screen);

        window.Close();

        Stored(where, id).Should().Be("Scritto a mano");
    }

    [AvaloniaTheory]
    [InlineData("day-note")]
    [InlineData("note")]
    [InlineData("name")]
    public async Task Closing_the_column_where_one_is_writing_keeps_it(string where)
    {
        var (window, screen, id) = await OpenAsync();
        await WriteAsync(where, window, screen);

        if (where == "day-note") (screen.IsNoteOpen, screen.IsCronologiaOpen) = (true, false);
        else if (where == "note") screen.IsNoteOpen = false;
        else screen.IsConfiguraOpen = false;
        for (var i = 0; i < 20; i++) { await Task.Delay(10); PrivateDbHost.Pump(); }

        Stored(where, id).Should().Be("Scritto a mano");
    }

    /// <summary>Un clic su un'altra abitudine riusa la scheda in anteprima: quello che ci si stava scrivendo è dell'abitudine di prima.</summary>
    [AvaloniaTheory]
    [InlineData("day-note")]
    [InlineData("note")]
    [InlineData("name")]
    public async Task Another_habit_in_the_same_preview_keeps_what_was_being_written(string where)
    {
        var (window, screen, id) = await OpenAsync(pin: false);
        await WriteAsync(where, window, screen);
        using var scope = Host.Provider.CreateScope();
        var other = await scope.ServiceProvider.GetRequiredService<IHabitNodeService>().CreateAsync(
            new HabitNode { NodeType = NodeType.Habit, HabitType = HabitType.Action, Name = "Lettura", Color = "#2F7FC1" });

        await ((MainWindowViewModel)window.DataContext!).Workspace.OpenSubjectAsync(other, WorkspaceTabKind.Habit, "Lettura", pin: false);
        for (var i = 0; i < 20; i++) { await Task.Delay(10); PrivateDbHost.Pump(); }

        Stored(where, id).Should().Be("Scritto a mano");
        Stored(where, other).Should().Be(where == "name" ? "Lettura" : null, "e l'altra abitudine resta com'era");
    }

    [AvaloniaFact]
    public async Task A_note_opened_and_never_written_leaves_nothing_behind()
    {
        var (window, screen, id) = await OpenAsync();
        screen.IsNoteOpen = true;
        PrivateDbHost.Pump();
        await screen.Notes.NewCommand.ExecuteAsync(null);
        PrivateDbHost.Pump();
        Stored("note", id).Should().Be("", "il «+» crea la nota subito: le foto hanno bisogno del suo id");

        window.Close();

        Stored("note", id).Should().BeNull("sennò resta «Senza titolo» nell'elenco");
    }

    [AvaloniaTheory]
    [InlineData("day-note")]
    [InlineData("note")]
    [InlineData("name")]
    public async Task Closing_the_tab_with_the_keyboard_keeps_it_too(string where)
    {
        var (window, screen, id) = await OpenAsync();
        await WriteAsync(where, window, screen);

        window.KeyPressQwerty(PhysicalKey.W, RawInputModifiers.Control);
        window.KeyReleaseQwerty(PhysicalKey.W, RawInputModifiers.Control);
        for (var i = 0; i < 20; i++) { await Task.Delay(10); PrivateDbHost.Pump(); }

        ((MainWindowViewModel)window.DataContext!).Workspace.Tabs.Should().NotContain(t => t.SubjectId == id);
        Stored(where, id).Should().Be("Scritto a mano");
    }
}
