using System.Collections.Immutable;
using FluentAssertions;
using Recordum.Core.Abstractions.Services.Dtos;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Presentation.Tests.Fixtures;
using Recordum.Presentation.ViewModels;
using Xunit;

namespace Recordum.Presentation.Tests.ViewModels;

/// <summary>Cercare, o scegliere un tag, trova anche ciò che sta dentro un gruppo, e lo mostra sotto il suo gruppo.</summary>
public class HomeFindInGroupsTests
{
    private readonly FakeHabitTreeQueryService _query = new();
    private readonly FakeTagService _tags = new();
    private readonly Guid _strength = Guid.NewGuid(), _training = Guid.NewGuid(), _legs = Guid.NewGuid(), _reading = Guid.NewGuid();

    public HomeFindInGroupsTests()
    {
        _tags.Tags[_strength] = new Tag { Id = _strength, Name = "Forza" };
        Add(_training, null, "Allenamento", null);
        Add(Guid.NewGuid(), _training, "Panca", HabitType.Counter, tag: _strength);
        Add(_legs, _training, "Gambe", null);
        Add(Guid.NewGuid(), _legs, "Squat", HabitType.Counter, done: true, tag: _strength);
        Add(_reading, null, "Lettura", HabitType.Action);
        Add(Guid.NewGuid(), null, "Panchina al parco", HabitType.Action);
    }

    private void Add(Guid id, Guid? parent, string name, HabitType? type, bool done = false, Guid? tag = null)
        => _query.HomeRows.Add(new HomeTreeRow(id, parent, name, "#112233", type, null, 0, done, PinScope.None, 0, false,
            ImmutableArray.Create(0, 0, 0, 0, 0, 0, done ? 1 : 0), tag is { } t ? [t] : ImmutableArray<Guid>.Empty, SortOrder: _query.HomeRows.Count));

    private async Task<HomeViewModel> OpenAsync()
    {
        var sut = new HomeViewModel(_query, new FakeHabitNodeService(), new FakePurgeService(), tags: _tags);
        await sut.LoadCommand.ExecuteAsync(null);
        return sut;
    }

    private static IEnumerable<string> Shown(HomeViewModel sut) => sut.Rows.Select(r => new string(' ', r.IndentLevel) + r.Name);

    [Fact]
    public async Task A_search_finds_a_habit_inside_a_group_and_shows_it_under_it()
    {
        var sut = await OpenAsync();

        sut.SearchText = "panc";
        Shown(sut).Should().Equal("Allenamento", " Panca", "Panchina al parco");

        sut.SearchText = "squat";
        Shown(sut).Should().Equal("Allenamento", " Gambe", "  Squat");
        sut.State.Should().Be(HomeState.Loaded);

        sut.SearchText = "nuoto";
        Shown(sut).Should().BeEmpty();
        sut.State.Should().Be(HomeState.NoResults);
    }

    [Fact]
    public async Task A_group_found_by_name_comes_with_what_it_holds()
    {
        var sut = await OpenAsync();

        sut.SearchText = "gambe";

        Shown(sut).Should().Equal("Allenamento", " Gambe", "  Squat");
    }

    [Fact]
    public async Task A_tag_finds_the_habits_inside_the_groups()
    {
        var sut = await OpenAsync();

        sut.FilterByTagCommand.Execute(_strength);
        Shown(sut).Should().Equal("Allenamento", " Panca", " Gambe", "  Squat");

        sut.HideCompletedToday = true;
        Shown(sut).Should().Equal("Allenamento", " Panca");
    }

    /// <summary>Chi scrive un nome sa che cosa cerca: una fatta si trova anche con «Nascondi le fatte» acceso, che torna a valere a
    /// ricerca finita.</summary>
    [Fact]
    public async Task A_search_finds_what_is_done_even_while_the_done_ones_are_hidden()
    {
        var sut = await OpenAsync();
        sut.HideCompletedToday = true;
        Shown(sut).Should().NotContain("  Squat");

        sut.SearchText = "squat";
        Shown(sut).Should().Equal("Allenamento", " Gambe", "  Squat");

        sut.SearchText = null;
        Shown(sut).Should().NotContain("  Squat");
        sut.HideCompletedToday.Should().BeTrue();
    }

    /// <summary>Come nel selettore dei modelli: chi cerca non bada agli accenti.</summary>
    [Theory]
    [InlineData("caffe")]
    [InlineData("CAFFÈ")]
    [InlineData("universita")]   // per il nome del suo tag
    public async Task A_search_does_not_mind_accents(string typed)
    {
        var university = Guid.NewGuid();
        _tags.Tags[university] = new Tag { Id = university, Name = "Università" };
        Add(Guid.NewGuid(), null, "Caffè", HabitType.Counter, tag: university);
        var sut = await OpenAsync();

        sut.SearchText = typed;

        Shown(sut).Should().Equal("Caffè");
    }

    /// <summary>Un gruppo che l'utente tiene chiuso si apre su ciò che si è trovato, e finita la ricerca è di nuovo chiuso.</summary>
    [Fact]
    public async Task A_closed_group_opens_on_what_was_found_and_goes_back()
    {
        var sut = await OpenAsync();
        Toggle(sut, _training);
        Shown(sut).Should().Equal("Allenamento", "Lettura", "Panchina al parco");

        sut.SearchText = "squat";
        Shown(sut).Should().Equal("Allenamento", " Gambe", "  Squat");
        sut.Rows[0].IsExpanded.Should().BeTrue();

        Toggle(sut, _legs);   // anche mentre si cerca un gruppo si chiude
        Shown(sut).Should().Equal("Allenamento", " Gambe");
        sut.SearchText = "squa";
        Shown(sut).Should().Equal("Allenamento", " Gambe", "  Squat");

        sut.SearchText = null;
        Shown(sut).Should().Equal("Allenamento", "Lettura", "Panchina al parco");
        Toggle(sut, _training);
        Shown(sut).Should().Equal("Allenamento", " Panca", " Gambe", "  Squat", "Lettura", "Panchina al parco");
    }

    /// <summary>«Nascondi le fatte» si tiene acceso tutto il giorno: non è una ricerca, e i gruppi chiusi restano chiusi.</summary>
    [Fact]
    public async Task Hiding_what_is_done_leaves_closed_groups_closed()
    {
        var sut = await OpenAsync();
        Toggle(sut, _training);

        sut.HideCompletedToday = true;

        Shown(sut).Should().Equal("Allenamento", "Lettura", "Panchina al parco");
    }

    /// <summary>Ciò che si è appena creato si vede, scelto: dentro un gruppo chiuso, con una ricerca accesa, dall'archivio.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task What_was_just_created_inside_a_closed_group_is_shown(bool group)
    {
        var (sut, launcher, _) = await CreatingAsync(group);
        Toggle(sut, _training);
        sut.SelectedRow = sut.Rows.Single(r => r.HabitNodeId == _training);

        await CreateAsync(sut, group);

        if (!group) launcher.LastParentId.Should().Be(_training);
        Shown(sut).Should().Contain(" Nuova");
        sut.SelectedRow!.Name.Should().Be("Nuova");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task What_was_just_created_while_searching_is_shown(bool group)
    {
        var (sut, _, _) = await CreatingAsync(group);
        sut.SearchText = "lettura";
        sut.HideCompletedToday = true;

        await CreateAsync(sut, group);

        sut.SearchText.Should().BeNull();
        sut.HideCompletedToday.Should().BeTrue("non la nascondeva");
        sut.SelectedRow!.Name.Should().Be("Nuova");
    }

    /// <summary>La riga dell'abitudine che si guarda, nascosta da una ricerca: passando dall'archivio la ricerca si vuota, la riga torna
    /// e la scheda è sempre quella.</summary>
    [Fact]
    public async Task Coming_back_from_the_archive_the_row_of_what_one_is_looking_at_is_lit()
    {
        var sut = await OpenAsync();
        sut.Follow(_reading);
        sut.SearchText = "panc";
        sut.SelectedRow.Should().BeNull();

        var kept = _query.HomeRows.ToList();
        _query.HomeRows.Clear();
        await sut.SwitchTabCommand.ExecuteAsync(HomeTab.Archived);
        sut.SelectedRow.Should().BeNull();
        _query.HomeRows.AddRange(kept);
        await sut.SwitchTabCommand.ExecuteAsync(HomeTab.Active);

        sut.SelectedRow!.HabitNodeId.Should().Be(_reading);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task What_was_just_created_from_the_archive_goes_among_the_active_ones(bool group)
    {
        var (sut, launcher, nodes) = await CreatingAsync(group);
        await sut.SwitchTabCommand.ExecuteAsync(HomeTab.Archived);
        sut.SelectedRow = sut.Rows.Single(r => r.Name == "Vecchia scheda");

        await CreateAsync(sut, group);

        (group ? nodes.Store.Values.Single().ParentId : launcher.LastParentId).Should().BeNull("dentro un gruppo archiviato non si vedrebbe");
        sut.ActiveTab.Should().Be(HomeTab.Active);
        sut.SelectedRow!.Name.Should().Be("Nuova");
    }

    [Fact]
    public async Task A_habit_asked_from_a_groups_page_goes_in_that_group_whatever_is_selected()
    {
        var (sut, launcher, _) = await CreatingAsync(group: false);
        var (asking, other) = (Guid.NewGuid(), Guid.NewGuid());
        Add(asking, null, "Che chiede", null);
        Add(other, null, "Scelto nell'elenco", null);
        await sut.LoadCommand.ExecuteAsync(null);
        sut.SelectById(other);

        await sut.OpenNewHabitInAsync(asking);
        launcher.LastParentId.Should().Be(asking);
        sut.SelectedRow!.Name.Should().Be("Nuova");

        sut.SelectById(other);
        await sut.OpenNewHabitCommand.ExecuteAsync(null);
        launcher.LastParentId.Should().Be(other, "«Nuova» segue di nuovo l'elenco");
    }

    private static Task CreateAsync(HomeViewModel sut, bool group)
        => (group ? sut.CreateGroupCommand : sut.OpenNewHabitCommand).ExecuteAsync(null);

    private async Task<(HomeViewModel Sut, Launcher Launcher, FakeHabitNodeService Nodes)> CreatingAsync(bool group)
    {
        _query.HomeRows.Add(new HomeTreeRow(Guid.NewGuid(), null, "Vecchia scheda", "#112233", null, null, 99, false, PinScope.None, 0, true,
            ImmutableArray.Create(0, 0, 0, 0, 0, 0, 0), ImmutableArray<Guid>.Empty));
        var launcher = new Launcher(this);
        var nodes = new FakeHabitNodeService { OnCreate = node => Add(node.Id, node.ParentId, "Nuova", null) };
        var sut = new HomeViewModel(_query, nodes, new FakePurgeService(), launcher, tags: _tags);
        await sut.LoadCommand.ExecuteAsync(null);
        return (sut, launcher, nodes);
    }

    /// <summary>Il selettore che crea davvero la riga, dove la Home gli dice.</summary>
    private sealed class Launcher(HomeFindInGroupsTests test) : Recordum.Presentation.ViewModels.HabitEditor.IHabitTemplatePickerLauncher
    {
        public Guid? LastParentId { get; private set; }

        public Task<Guid?> PickAsync(Guid? parentId = null, CancellationToken ct = default)
        {
            LastParentId = parentId;
            var id = Guid.NewGuid();
            test.Add(id, parentId, "Nuova", HabitType.Action);
            return Task.FromResult<Guid?>(id);
        }
    }

    private static void Toggle(HomeViewModel sut, Guid group)
    {
        var row = sut.Rows.Single(r => r.HabitNodeId == group);
        row.IsExpanded = !row.IsExpanded;
    }
}
