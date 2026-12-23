using FluentAssertions;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Presentation.Tests.Fixtures;
using Recordum.Presentation.ViewModels.HabitEditor.Sections;
using Xunit;

namespace Recordum.Presentation.Tests.ViewModels.HabitEditor;

public class TagsSectionViewModelTests
{
    private readonly FakeTagService _tags = new();
    private readonly HabitNode _node = new() { Id = Guid.NewGuid(), NodeType = NodeType.Habit, HabitType = HabitType.Action };

    private async Task<TagsSectionViewModel> CreateSutAsync(params string[] availableTagNames)
    {
        foreach (var n in availableTagNames)
            await _tags.CreateAsync(new Tag { Id = Guid.NewGuid(), Name = n });
        var sut = new TagsSectionViewModel(_tags);
        await sut.LoadAsync(_node);
        return sut;
    }

    [Fact]
    public async Task LoadAsync_populates_available_tags()
    {
        var sut = await CreateSutAsync("alpha", "beta");
        sut.AvailableTags.Should().HaveCount(2);
    }

    [Fact]
    public async Task LoadAsync_sets_IsSelected_for_already_attached_tag()
    {
        // Create two tags, attach one to the node before load.
        var tagA = new Tag { Id = Guid.NewGuid(), Name = "a" };
        var tagB = new Tag { Id = Guid.NewGuid(), Name = "b" };
        await _tags.CreateAsync(tagA);
        await _tags.CreateAsync(tagB);
        await _tags.AttachAsync(_node.Id, tagA.Id);

        var sut = new TagsSectionViewModel(_tags);
        await sut.LoadAsync(_node);

        var chipA = sut.AvailableTags.Single(c => c.Name == "a");
        var chipB = sut.AvailableTags.Single(c => c.Name == "b");
        chipA.IsSelected.Should().BeTrue();
        chipB.IsSelected.Should().BeFalse();
    }

    [Fact]
    public async Task LoadAsync_populates_selected_ids_from_existing_attachments()
    {
        // Legacy-style test: verify the chip for "a" is selected after attach.
        var sut = await CreateSutAsync("a", "b");
        var chipA = sut.AvailableTags.First(c => c.Name == "a");
        await _tags.AttachAsync(_node.Id, chipA.Id);

        // Reload.
        await sut.LoadAsync(_node);

        sut.AvailableTags.Single(c => c.Name == "a").IsSelected.Should().BeTrue();
        sut.AvailableTags.Single(c => c.Name == "b").IsSelected.Should().BeFalse();
    }

    [Fact]
    public async Task ToggleTagCommand_selects_unselected_chip_and_calls_SetTagsAsync()
    {
        // Arrange: two tags, tag "a" attached, tag "b" not.
        var tagA = new Tag { Id = Guid.NewGuid(), Name = "a" };
        var tagB = new Tag { Id = Guid.NewGuid(), Name = "b" };
        await _tags.CreateAsync(tagA);
        await _tags.CreateAsync(tagB);
        await _tags.AttachAsync(_node.Id, tagA.Id);

        var sut = new TagsSectionViewModel(_tags);
        await sut.LoadAsync(_node);

        var chipB = sut.AvailableTags.Single(c => c.Name == "b");
        chipB.IsSelected.Should().BeFalse();

        // Act: toggle "b" on.
        await sut.ToggleTagCommand.ExecuteAsync(chipB);

        // Assert: chip is now selected, both ids persisted.
        chipB.IsSelected.Should().BeTrue();
        _tags.Attachments.Should().Contain((_node.Id, tagA.Id));
        _tags.Attachments.Should().Contain((_node.Id, tagB.Id));
    }

    /// <summary>Un tag d'abitudine si poteva solo scegliere: senza passare dal diario non se ne creava nessuno.</summary>
    [Theory]
    [InlineData("salute")]
    [InlineData("  #salute ")]
    public async Task A_new_name_makes_a_tag_and_puts_it_on_the_habit(string typed)
    {
        var sut = await CreateSutAsync("alba", "sport");
        sut.NewTag = typed;

        await sut.AddTagCommand.ExecuteAsync(null);

        sut.AvailableTags.Select(c => (c.Name, c.IsSelected)).Should().Equal(("alba", false), ("salute", true), ("sport", false));
        var made = _tags.Tags.Values.Single(t => t.Name == "salute");
        _tags.Attachments.Should().Equal((_node.Id, made.Id));
        sut.NewTag.Should().BeEmpty("la casella è pronta per il prossimo");
        sut.Summary.Should().Be("salute");
    }

    [Fact]
    public async Task A_name_that_exists_is_picked_whatever_its_capitals()
    {
        var sut = await CreateSutAsync("Salute");
        sut.NewTag = "salute";
        await sut.AddTagCommand.ExecuteAsync(null);
        _tags.Tags.Should().ContainSingle();
        sut.AvailableTags.Single().IsSelected.Should().BeTrue();

        sut.NewTag = "SALUTE";
        await sut.AddTagCommand.ExecuteAsync(null);
        sut.AvailableTags.Single().IsSelected.Should().BeTrue("scriverlo di nuovo non lo toglie");
        sut.NewTag.Should().BeEmpty();
    }

    [Fact]
    public async Task A_tag_born_meanwhile_in_the_diary_is_not_made_twice()
    {
        var sut = await CreateSutAsync();
        var born = await _tags.CreateAsync(new Tag { Name = "mare" });
        sut.NewTag = "Mare";
        await sut.AddTagCommand.ExecuteAsync(null);
        _tags.Tags.Should().ContainSingle();
        _tags.Attachments.Should().Equal((_node.Id, born));
        sut.AvailableTags.Single().Name.Should().Be("mare");
    }

    [Theory]
    [InlineData("due parole")]
    [InlineData("2026")]
    [InlineData("a.b")]
    public async Task A_name_the_diary_could_not_read_back_is_refused_with_the_reason(string typed)
    {
        var sut = await CreateSutAsync();
        sut.NewTag = typed;
        await sut.AddTagCommand.ExecuteAsync(null);
        _tags.Tags.Should().BeEmpty();
        sut.Status.Should().Be(Recordum.Presentation.ViewModels.HabitEditor.EditorStatus.Error);
        sut.ErrorMessage.Should().Be(Recordum.Presentation.Resources.Strings.Editor_Error_TagName);
        sut.NewTag.Should().Be(typed, "si corregge, non si riscrive");

        sut.NewTag = "";
        await sut.AddTagCommand.ExecuteAsync(null);
        sut.Status.Should().Be(Recordum.Presentation.ViewModels.HabitEditor.EditorStatus.Idle, "svuotata la casella non c'è più niente di sbagliato");
    }

    [Fact]
    public async Task ToggleTagCommand_adds_then_removes_via_SetTagsAsync()
    {
        var sut = await CreateSutAsync("a");
        var chip = sut.AvailableTags.Single();

        await sut.ToggleTagCommand.ExecuteAsync(chip);
        chip.IsSelected.Should().BeTrue();
        _tags.Attachments.Should().Contain((_node.Id, chip.Id));

        await sut.ToggleTagCommand.ExecuteAsync(chip);
        chip.IsSelected.Should().BeFalse();
        _tags.Attachments.Should().NotContain((_node.Id, chip.Id));
    }
}
