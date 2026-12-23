using System.Collections.Immutable;
using System.Globalization;
using FluentAssertions;
using Recordum.Core.Abstractions.Services.Dtos;
using Recordum.Core.Enums;
using Recordum.Presentation.Resources;
using Recordum.Presentation.Tests.Fixtures;
using Recordum.Presentation.ViewModels;
using Recordum.Presentation.ViewModels.Quick;
using Xunit;

namespace Recordum.Presentation.Tests.ViewModels.Home;

/// <summary>Archivio e Cestino: ciò che un gruppo contiene sta sotto di lui e torna con lui, da lì non si registra, e per cancellare
/// per sempre l'app chiede.</summary>
public sealed class HomeArchiveAndTrashTests
{
    private readonly FakeHabitTreeQueryService _query = new();
    private readonly FakeHabitNodeService _nodes = new();
    private readonly FakePurgeService _purge = new();
    private readonly FakeConfirmationDialog _ask = new();

    private static HomeTreeRow Row(string name, Guid? id = null, Guid? parent = null, HabitType? type = HabitType.Action,
        bool archived = false, int order = 0, bool session = false) =>
        new(id ?? Guid.NewGuid(), parent, name, "#112233", type, null, order, false, PinScope.None, 0, archived,
            ImmutableArray.Create(0, 0, 0, 0, 0, 0, 0), ImmutableArray<Guid>.Empty, SortOrder: order, HasSessionTimer: session);

    private async Task<HomeViewModel> OpenAsync(HomeTab tab, bool asks = true)
    {
        var sut = new HomeViewModel(_query, _nodes, _purge, quickActions: new QuickActionHandlerSelector([]), confirm: asks ? _ask : null);
        await sut.LoadCommand.ExecuteAsync(null);
        if (tab != HomeTab.Active) await sut.SwitchTabCommand.ExecuteAsync(tab);
        return sut;
    }

    private static IEnumerable<string> Shown(HomeViewModel sut) => sut.Rows.Select(r => new string(' ', r.IndentLevel) + r.Name);

    private static HomeRowViewModel Of(HomeViewModel sut, string name) => sut.Rows.Single(r => r.Name == name);

    private static string Say(string format, object what) => string.Format(CultureInfo.CurrentCulture, format, what);

    /// <summary>Nel cestino: il gruppo «Mente» con «Diario» e «Lettura», e «Corsa», che stava in un gruppo ancora vivo.</summary>
    private Guid FillTrash()
    {
        var mind = Guid.NewGuid();
        _query.TrashRows.Add(Row("Diario", parent: mind, type: HabitType.Journal, order: 0));
        _query.TrashRows.Add(Row("Lettura", parent: mind, type: HabitType.Counter, order: 1));
        _query.TrashRows.Add(Row("Mente", mind, type: null, order: 2));
        _query.TrashRows.Add(Row("Corsa", parent: Guid.NewGuid(), order: 3));
        return mind;
    }

    /// <summary>«Salute» archiviata, con «Acqua» e il gruppo «Sonno» (con «A letto») che da soli archiviati non sono; «Camminata» in Home.</summary>
    private Guid FillArchive()
    {
        var (health, sleep) = (Guid.NewGuid(), Guid.NewGuid());
        _query.HomeRows.Add(Row("Camminata", order: 0));
        _query.HomeRows.Add(Row("Salute", health, type: null, archived: true, order: 1));
        _query.HomeRows.Add(Row("Acqua", parent: health, type: HabitType.Counter, order: 2));
        _query.HomeRows.Add(Row("Sonno", sleep, health, type: null, order: 3));
        _query.HomeRows.Add(Row("A letto", parent: sleep, order: 4));
        return health;
    }

    [Fact]
    public async Task What_a_trashed_group_contained_is_under_it()
    {
        FillTrash();

        var sut = await OpenAsync(HomeTab.Trash);

        Shown(sut).Should().Equal("Mente", " Diario", " Lettura", "Corsa");
        sut.Roots.Select(r => r.Name).Should().Equal("Mente", "Corsa");
    }

    [Fact]
    public async Task What_an_archived_group_contains_is_in_the_archive_and_can_be_found_there()
    {
        FillArchive();
        var sut = await OpenAsync(HomeTab.Active);
        Shown(sut).Should().Equal("Camminata");

        await sut.SwitchTabCommand.ExecuteAsync(HomeTab.Archived);
        Shown(sut).Should().Equal("Salute", " Acqua", " Sonno", "  A letto");

        sut.SearchText = "acqua";
        Shown(sut).Should().Equal("Salute", " Acqua");
        sut.SearchText = "sonno";
        Shown(sut).Should().Equal(["Salute", " Sonno", "  A letto"], "un gruppo trovato si apre su ciò che contiene");
        sut.SearchText = "camminata";
        sut.State.Should().Be(HomeState.NoResults);
    }

    [Fact]
    public async Task From_a_habit_of_a_trashed_group_one_brings_back_the_group()
    {
        var mind = FillTrash();
        var sut = await OpenAsync(HomeTab.Trash);

        Of(sut, "Diario").RestoreLabel.Should().Be(Say(Strings.Home_ContextMenu_RestoreGroup, "Mente"));
        await Of(sut, "Diario").RestoreCommand.ExecuteAsync(null);
        _nodes.RestoreCalls.Should().Equal([mind], "da sola non può tornare: il suo gruppo è ancora nel cestino");

        Of(sut, "Mente").RestoreLabel.Should().Be(Strings.Home_ContextMenu_Restore);
        Of(sut, "Corsa").RestoreLabel.Should().Be(Strings.Home_ContextMenu_Restore);
        await Of(sut, "Corsa").RestoreCommand.ExecuteAsync(null);
        _nodes.RestoreCalls.Last().Should().Be(Of(sut, "Corsa").HabitNodeId);
    }

    [Fact]
    public async Task From_a_habit_of_an_archived_group_one_brings_back_the_outermost_group()
    {
        var health = FillArchive();
        var sut = await OpenAsync(HomeTab.Archived);

        Of(sut, "A letto").UnarchiveLabel.Should().Be(Say(Strings.Home_ContextMenu_RestoreGroup, "Salute"));
        Of(sut, "Salute").UnarchiveLabel.Should().Be(Strings.Home_ContextMenu_Unarchive);
        sut.SearchText = "letto";
        await Of(sut, "A letto").UnarchiveCommand.ExecuteAsync(null);

        _nodes.ArchivedCalls.Should().Equal((health, false));
    }

    [Fact]
    public async Task Two_habits_of_the_same_trashed_group_bring_it_back_once()
    {
        var mind = FillTrash();
        var sut = await OpenAsync(HomeTab.Trash);
        sut.SelectInteractive(Of(sut, "Diario"), ctrl: false, shift: false);
        sut.SelectInteractive(Of(sut, "Lettura"), ctrl: true, shift: false);

        await Of(sut, "Lettura").RestoreCommand.ExecuteAsync(null);

        _nodes.RestoreCalls.Should().Equal(mind);
    }

    [Theory]
    [InlineData("Diario", false)]
    [InlineData("Mente", true)]
    public async Task Deleting_for_good_asks_first_and_says_what_goes_with_it(string name, bool group)
    {
        FillTrash();
        var sut = await OpenAsync(HomeTab.Trash);
        var row = Of(sut, name);

        _ask.Result = false;
        await row.PurgeCommand.ExecuteAsync(null);
        _purge.PurgeCalls.Should().BeEmpty("ha risposto no");
        _ask.LastTitle.Should().Be(Strings.Home_Confirm_PurgeTitle);
        _ask.LastMessage.Should().Be(Say(group ? Strings.Home_Confirm_PurgeGroupMessage : Strings.Home_Confirm_PurgeMessage, name));
        _ask.LastConfirmLabel.Should().Be(Strings.Confirm_Delete);

        _ask.Result = true;
        await row.PurgeCommand.ExecuteAsync(null);
        _purge.PurgeCalls.Should().Equal(row.HabitNodeId);
    }

    [Fact]
    public async Task Deleting_many_for_good_asks_once_and_a_no_keeps_the_selection()
    {
        FillTrash();
        var sut = await OpenAsync(HomeTab.Trash);
        sut.SelectInteractive(Of(sut, "Diario"), ctrl: false, shift: false);
        sut.SelectInteractive(Of(sut, "Corsa"), ctrl: true, shift: false);

        _ask.Result = false;
        await Of(sut, "Corsa").PurgeCommand.ExecuteAsync(null);
        _purge.PurgeCalls.Should().BeEmpty();
        _ask.LastMessage.Should().Be(Say(Strings.Home_Confirm_PurgeManyMessage, 2));
        sut.HasMultiSelection.Should().BeTrue();

        _ask.Result = true;
        await Of(sut, "Corsa").PurgeCommand.ExecuteAsync(null);
        _ask.Calls.Should().Be(2, "una domanda per volta, non una per riga");
        _purge.PurgeCalls.Should().BeEquivalentTo([Of(sut, "Diario").HabitNodeId, Of(sut, "Corsa").HabitNodeId]);
    }

    [Fact]
    public async Task Without_a_way_to_ask_nothing_is_deleted_for_good()
    {
        FillTrash();
        var sut = await OpenAsync(HomeTab.Trash, asks: false);

        await Of(sut, "Corsa").PurgeCommand.ExecuteAsync(null);

        _purge.PurgeCalls.Should().BeEmpty();
    }

    [Theory]
    [InlineData(HomeTab.Active, true)]
    [InlineData(HomeTab.Archived, false)]
    [InlineData(HomeTab.Trash, false)]
    public async Task One_records_from_the_home_and_brings_back_from_the_other_two_lists(HomeTab tab, bool home)
    {
        var archived = tab == HomeTab.Archived;
        var rows = tab == HomeTab.Trash ? _query.TrashRows : _query.HomeRows;
        rows.Add(Row("Lettura", archived: archived));
        rows.Add(Row("Panca", type: HabitType.Counter, archived: archived, session: true));

        var sut = await OpenAsync(tab);

        Of(sut, "Lettura").QuickActionCommand.CanExecute(null).Should().Be(home);
        Of(sut, "Lettura").ShowQuickLogButton.Should().Be(home);
        Of(sut, "Panca").ShowSessionToggle.Should().Be(home);
        Of(sut, "Panca").ShowTodayIncrement.Should().Be(home);
        Of(sut, "Panca").SessionToggleCommand.CanExecute(null).Should().Be(home);
        sut.Rows.Should().OnlyContain(r => r.ShowBringBack == !home);
    }

    [Theory]
    [InlineData(HomeTab.Archived)]
    [InlineData(HomeTab.Trash)]
    public async Task The_button_of_the_row_does_what_the_menu_of_its_list_says(HomeTab tab)
    {
        var id = Guid.NewGuid();
        (tab == HomeTab.Trash ? _query.TrashRows : _query.HomeRows).Add(Row("Lettura", id, archived: tab == HomeTab.Archived));
        var row = Of(await OpenAsync(tab), "Lettura");

        row.BringBackLabel.Should().Be(tab == HomeTab.Trash ? Strings.Home_ContextMenu_Restore : Strings.Home_ContextMenu_Unarchive);
        await row.BringBackCommand.ExecuteAsync(null);

        _nodes.RestoreCalls.Should().Equal(tab == HomeTab.Trash ? [id] : []);
        _nodes.ArchivedCalls.Should().Equal(tab == HomeTab.Archived ? [(id, false)] : []);
    }

    [Fact]
    public async Task What_is_in_the_trash_is_not_opened_nor_renamed()
    {
        FillTrash();
        FillArchive();
        var trash = await OpenAsync(HomeTab.Trash);
        trash.Rows.Should().OnlyContain(r => !r.CanOpen);
        Of(trash, "Corsa").BeginRenameCommand.Execute(null);
        Of(trash, "Corsa").IsRenaming.Should().BeFalse("il menu non lo offre, e F2 nemmeno");

        (await OpenAsync(HomeTab.Archived)).Rows.Should().OnlyContain(r => r.CanOpen);
        (await OpenAsync(HomeTab.Active)).Rows.Should().OnlyContain(r => r.CanOpen);
    }

    /// <summary>L'unione può portare un'abitudine nuova dentro un gruppo che di qui è nel cestino: è viva, e in qualche elenco deve stare.</summary>
    [Fact]
    public async Task A_living_habit_whose_group_is_in_the_trash_is_in_the_home()
    {
        FillArchive();
        _query.HomeRows.Add(Row("Dal telefono", parent: Guid.NewGuid(), order: 9));

        Shown(await OpenAsync(HomeTab.Active)).Should().Equal("Camminata", "Dal telefono");
    }

    /// <summary>Un gruppo dentro sé stesso (dati rovinati) non deve bloccare l'app: si perde quel ramo, non l'elenco.</summary>
    [Fact]
    public async Task A_group_inside_itself_does_not_hang_the_lists()
    {
        var (a, b) = (Guid.NewGuid(), Guid.NewGuid());
        _query.HomeRows.Add(Row("Camminata"));
        _query.HomeRows.Add(Row("Uno", a, b, type: null));
        _query.HomeRows.Add(Row("Due", b, a, type: null));

        var opening = Task.Run(() => OpenAsync(HomeTab.Active));

        (await Task.WhenAny(opening, Task.Delay(TimeSpan.FromSeconds(20)))).Should().BeSameAs(opening);
        Shown(await opening).Should().Equal("Camminata");
    }
}
