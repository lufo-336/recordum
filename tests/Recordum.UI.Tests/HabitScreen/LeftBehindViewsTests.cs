using System.Collections;
using System.Reflection;
using Avalonia.Headless.XUnit;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Presentation.ViewModels;
using Recordum.Presentation.ViewModels.HabitScreen;
using Recordum.Presentation.ViewModels.Workspace;
using Recordum.UI.Tests.Fixtures;
using Recordum.UI.Views;
using Xunit;

namespace Recordum.UI.Tests.HabitScreen;

/// <summary>Una vista buttata via smette di ascoltare. Chi tiene aperta l'app tutto il giorno cambia scheda e apre colonne centinaia
/// di volte: se ognuna lasciasse indietro la sua, l'app diventerebbe ogni ora più lenta.</summary>
public sealed class LeftBehindViewsTests : IDisposable
{
    private readonly IDisposable _culture = TestCulture.Pin();
    private MainWindow? _window;
    public void Dispose()
    {
        _window?.Close();
        _culture.Dispose();
    }

    private static readonly PrivateDbHost Host = new("recordum-ui-leftbehind");

    private static async Task<Guid> HabitAsync(string name, HabitType type)
    {
        using var scope = Host.Provider.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<IHabitNodeService>().CreateAsync(
            new HabitNode { NodeType = NodeType.Habit, HabitType = type, Name = name, Color = "#2F7FC1" });
    }

    private async Task<WorkspaceViewModel> OpenAsync()
    {
        var (window, vm) = await ShellFixture.OpenMainWindowAsync(Host.Provider.CreateScope().ServiceProvider.GetRequiredService<MainWindowViewModel>());
        _window = window;
        return vm.Workspace;
    }

    private static async Task SettleAsync()
    {
        for (var i = 0; i < 8; i++) { PrivateDbHost.Pump(); await Task.Delay(5); }
    }

    [AvaloniaTheory]
    [InlineData(HabitType.Action)]
    [InlineData(HabitType.Counter)]
    [InlineData(HabitType.Journal)]
    [InlineData(HabitType.State)]
    [InlineData(HabitType.Resistance)]
    public async Task Going_back_and_forth_between_two_tabs_leaves_nothing_behind(HabitType type)
    {
        var (a, b) = (await HabitAsync("Una", type), await HabitAsync("Altra", type));
        var workspace = await OpenAsync();
        await workspace.OpenSubjectAsync(a, WorkspaceTabKind.Habit, "Una", pin: true);
        await workspace.OpenSubjectAsync(b, WorkspaceTabKind.Habit, "Altra", pin: true);
        async Task RoundAsync()
        {
            await workspace.OpenSubjectAsync(a, WorkspaceTabKind.Habit, "Una", pin: true);
            await SettleAsync();
            await workspace.OpenSubjectAsync(b, WorkspaceTabKind.Habit, "Altra", pin: true);
            await SettleAsync();
        }

        await RoundAsync();
        var before = Listeners(workspace);
        for (var i = 0; i < 5; i++) await RoundAsync();
        Grown(before, Listeners(workspace)).Should().BeEmpty();
    }

    public static TheoryData<HabitType, HabitColumn> Columns
    {
        get
        {
            var data = new TheoryData<HabitType, HabitColumn>();
            foreach (var type in new[] { HabitType.Action, HabitType.Counter, HabitType.Journal })
                foreach (var column in new[] { HabitColumn.Cronologia, HabitColumn.Dettaglio, HabitColumn.Note, HabitColumn.Configura, HabitColumn.Diario })
                    if (column != HabitColumn.Diario || type == HabitType.Journal) data.Add(type, column);
            return data;
        }
    }

    [AvaloniaTheory]
    [MemberData(nameof(Columns))]
    public async Task Opening_and_closing_a_column_leaves_nothing_behind(HabitType type, HabitColumn column)
    {
        var id = await HabitAsync("Una", type);
        var workspace = await OpenAsync();
        await workspace.OpenSubjectAsync(id, WorkspaceTabKind.Habit, "Una", pin: true);
        var screen = workspace.ActiveSubjectTab!.Screen;
        void Show(bool open)
        {
            switch (column)
            {
                case HabitColumn.Cronologia: screen.IsCronologiaOpen = open; break;
                case HabitColumn.Dettaglio: screen.IsDettaglioOpen = open; break;
                case HabitColumn.Note: screen.IsNoteOpen = open; break;
                case HabitColumn.Diario: screen.IsDiarioOpen = open; break;
                default: screen.IsConfiguraOpen = open; break;
            }
        }
        async Task RoundAsync()
        {
            Show(true);
            await SettleAsync();
            Show(false);
            await SettleAsync();
        }
        // Una colonna resta sempre aperta: chiudendo l'unica, lo schermo ne riaprirebbe una.
        if (column == HabitColumn.Cronologia) screen.IsNoteOpen = true; else screen.IsCronologiaOpen = true;

        await RoundAsync();
        var before = Listeners(workspace);
        for (var i = 0; i < 5; i++) await RoundAsync();
        Grown(before, Listeners(workspace)).Should().BeEmpty();
    }

    private static List<string> Grown(Dictionary<string, int> before, Dictionary<string, int> after)
        => [.. after.Where(kv => kv.Value > before.GetValueOrDefault(kv.Key)).Select(kv => $"{kv.Key}: {before.GetValueOrDefault(kv.Key)} → {kv.Value}").Order()];

    /// <summary>Chi ascolta gli eventi dei ViewModel raggiungibili da qui, contato per «evento ← tipo di chi ascolta».</summary>
    private static Dictionary<string, int> Listeners(object root)
    {
        var found = new Dictionary<string, int>();
        var seen = new HashSet<object>(ReferenceEqualityComparer.Instance);
        var queue = new Queue<object>([root]);
        while (queue.TryDequeue(out var o))
        {
            if (!seen.Add(o)) continue;
            if (o is IEnumerable items and not string)
                foreach (var item in items) if (item is not null && IsOurs(item.GetType())) queue.Enqueue(item);
            if (!IsOurs(o.GetType())) continue;
            for (var t = o.GetType(); t is not null && t != typeof(object); t = t.BaseType)
                foreach (var f in t.GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.DeclaredOnly))
                    switch (f.GetValue(o))
                    {
                        case Delegate d:
                            foreach (var one in d.GetInvocationList())
                            {
                                var key = $"{o.GetType().Name}.{f.Name} ← {(one.Target?.GetType() ?? one.Method.DeclaringType)?.FullName}";
                                found[key] = found.GetValueOrDefault(key) + 1;
                            }
                            break;
                        case { } value when IsOurs(value.GetType()) || value is IEnumerable and not string:
                            queue.Enqueue(value);
                            break;
                    }
        }
        return found;

        static bool IsOurs(Type type) => type.Namespace?.StartsWith("Recordum.Presentation", StringComparison.Ordinal) == true;
    }
}
