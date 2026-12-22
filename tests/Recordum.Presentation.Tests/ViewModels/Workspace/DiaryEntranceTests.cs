using System.Collections.Immutable;
using FluentAssertions;
using Recordum.Core.Abstractions.Services.Dtos;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Data.SeedData;
using Recordum.Presentation.Tests.Fixtures;
using Recordum.Presentation.ViewModels.Workspace;
using Xunit;

namespace Recordum.Presentation.Tests.ViewModels.Workspace;

/// <summary>«Diario» nella barra: un diario solo si apre, più di uno si scelgono, nessuno si crea.</summary>
public class DiaryEntranceTests
{
    private readonly FakeHabitTreeQueryService _tree = new();
    private readonly FakeHabitUiPrefsService _prefs = new();
    private readonly FakeHabitTemplateService _templates = new();
    private readonly FakeHabitBuilderLauncher _builder = new();
    private readonly List<DiaryChoice> _chosen = [];
    private readonly List<Guid> _created = [];

    private DiaryEntranceViewModel Sut()
    {
        var sut = new DiaryEntranceViewModel(_tree, _prefs, _templates, _builder);
        sut.DiaryChosen += (_, d) => _chosen.Add(d);
        sut.DiaryCreated += (_, id) => _created.Add(id);
        return sut;
    }

    private Guid Row(string name, HabitType? type = HabitType.Journal, bool archived = false, JournalPrimaryGesture? gesture = null)
    {
        var id = Guid.NewGuid();
        _tree.HomeRows.Add(new HomeTreeRow(id, null, name, "#A352A8", type, null, 0, false, PinScope.None, 0, archived,
            ImmutableArray.Create(new int[7]), ImmutableArray<Guid>.Empty));
        if (gesture is { } g) _prefs.Store[id] = new HabitUiPrefs { JournalGesture = g };
        return id;
    }

    [Fact]
    public async Task One_diary_opens_straight_away()
    {
        Row("Corsa", HabitType.Action);
        var id = Row("Diario della sera", gesture: JournalPrimaryGesture.Diary);
        var sut = Sut();

        await sut.OpenCommand.ExecuteAsync(null);

        _chosen.Should().Equal(new DiaryChoice(id, "Diario della sera", "#A352A8"));
        sut.IsMenuOpen.Should().BeFalse();
    }

    [Fact]
    public async Task More_than_one_is_a_choice_in_the_order_of_the_home()
    {
        var evening = Row("Sera");
        var dreams = Row("Alba");
        var sut = Sut();

        await sut.OpenCommand.ExecuteAsync(null);

        _chosen.Should().BeEmpty();
        sut.IsMenuOpen.Should().BeTrue();
        sut.IsEmpty.Should().BeFalse();
        sut.Diaries.Select(d => d.Id).Should().Equal(evening, dreams);

        sut.ChooseCommand.Execute(sut.Diaries[1]);
        _chosen.Select(d => d.Id).Should().Equal(dreams);
        sut.IsMenuOpen.Should().BeFalse();
    }

    [Fact]
    public async Task What_is_not_a_diary_to_write_in_is_not_offered()
    {
        Row("Salute", type: null);
        Row("Pasti", gesture: JournalPrimaryGesture.QuickNote);
        Row("Vecchio diario", archived: true);
        var sut = Sut();

        await sut.OpenCommand.ExecuteAsync(null);

        sut.Diaries.Should().BeEmpty();
        sut.IsEmpty.Should().BeTrue();
        sut.IsMenuOpen.Should().BeTrue("si propone di crearne uno");
        _chosen.Should().BeEmpty();
    }

    [Fact]
    public async Task Creating_one_starts_from_the_diary_template_and_opens_it()
    {
        _templates.Store[HabitTemplateSeed.DailyJournalId] = new HabitTemplate { Id = HabitTemplateSeed.DailyJournalId, Name = "Daily journal" };
        var created = Guid.NewGuid();
        _builder.Answer = () => created;
        var sut = Sut();
        await sut.OpenCommand.ExecuteAsync(null);

        await sut.CreateCommand.ExecuteAsync(null);

        _builder.Templates.Should().Equal(HabitTemplateSeed.DailyJournalId);
        _created.Should().Equal(created);
        sut.IsMenuOpen.Should().BeFalse();
    }

    [Fact]
    public async Task Without_the_template_the_creator_opens_blank_and_giving_up_creates_nothing()
    {
        var sut = Sut();

        await sut.CreateCommand.ExecuteAsync(null);

        _builder.Templates.Should().BeEmpty();
        _builder.Blank.Should().Be(1);
        _created.Should().BeEmpty();
    }

    [Fact]
    public async Task The_list_is_read_again_every_time()
    {
        Row("Sera");
        var dreams = Row("Alba");
        var sut = Sut();
        await sut.OpenCommand.ExecuteAsync(null);
        sut.IsMenuOpen = false;
        _tree.HomeRows.RemoveAt(0);

        await sut.OpenCommand.ExecuteAsync(null);

        _chosen.Select(d => d.Id).Should().Equal([dreams], "adesso è l'unico");
    }

}
