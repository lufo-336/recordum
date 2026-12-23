using FluentAssertions;
using Recordum.Core.Abstractions.Services.Dtos;
using Recordum.Presentation.Tests.Fixtures;
using Recordum.Presentation.ViewModels.HabitScreen.Notes;
using Xunit;

namespace Recordum.Presentation.Tests.ViewModels.HabitScreen.Notes;

[Collection(ProcessGlobalCultureCollection.Name)]
public class NoteHistoryViewModelTests
{
    private static (NoteHistoryViewModel vm, FakeNoteService svc, Guid noteId) CreateSut()
    {
        var svc = new FakeNoteService();
        var noteId = Guid.NewGuid();
        svc.Versions[noteId] =
        [
            new NoteVersion(Guid.NewGuid(), "v1", new DateTime(2026, 6, 1, 9, 0, 0, DateTimeKind.Utc)),
            new NoteVersion(Guid.NewGuid(), "v2", new DateTime(2026, 6, 2, 9, 0, 0, DateTimeKind.Utc)),
        ];
        return (new NoteHistoryViewModel(svc), svc, noteId);
    }

    [Fact]
    public async Task LoadAsync_orders_newest_first_and_marks_current()
    {
        var (vm, _, noteId) = CreateSut();
        await vm.LoadAsync(noteId, TimeZoneInfo.Utc);

        vm.Versions.Select(v => v.BodyMd).Should().Equal("v2", "v1");
        vm.Versions[0].IsCurrent.Should().BeTrue();
        vm.Versions[1].IsCurrent.Should().BeFalse();
        vm.SelectedVersion.Should().Be(vm.Versions[0]);
        vm.PreviewMarkdown.Should().Be("v2");
    }

    /// <summary>Le versioni si salvano in UTC e si leggono sull'orologio di chi le ha scritte, come la nota (TEL5-16).</summary>
    [Fact]
    public async Task A_version_shows_the_local_time_it_was_written()
    {
        using var _ = new CultureScope("it-IT");
        var svc = new FakeNoteService();
        var noteId = Guid.NewGuid();
        svc.Versions[noteId] = [new NoteVersion(Guid.NewGuid(), "di notte", new DateTime(2026, 6, 1, 22, 30, 0, DateTimeKind.Utc))];
        var vm = new NoteHistoryViewModel(svc);

        await vm.LoadAsync(noteId, TestTimeZones.Fixed(2));

        vm.Versions[0].TimestampDisplay.Should().StartWith("2 giu 00:30");
    }

    [Fact]
    public async Task RestoreCommand_restores_selected_and_raises_event()
    {
        var (vm, svc, noteId) = CreateSut();
        await vm.LoadAsync(noteId, TimeZoneInfo.Utc);
        vm.SelectedVersion = vm.Versions[1]; // "v1"
        var raised = false;
        vm.Restored += (_, _) => raised = true;

        await vm.RestoreCommand.ExecuteAsync(null);

        svc.RestoreCalls.Should().ContainSingle()
            .Which.Should().Be((noteId, vm.Versions[1].Id));
        raised.Should().BeTrue();
    }

    /// <summary>DSK-120: aprendo le versioni è scelta quella corrente, e «Ripristina» prometteva qualcosa che non succede.</summary>
    [Fact]
    public async Task The_current_version_has_nothing_to_restore()
    {
        var (vm, svc, noteId) = CreateSut();
        await vm.LoadAsync(noteId, TimeZoneInfo.Utc);
        vm.RestoreCommand.CanExecute(null).Should().BeFalse("è scelta la versione corrente");

        await vm.RestoreCommand.ExecuteAsync(null);
        svc.RestoreCalls.Should().BeEmpty();

        vm.SelectedVersion = vm.Versions[1];
        vm.RestoreCommand.CanExecute(null).Should().BeTrue();
    }

    [Fact]
    public async Task RestoreCommand_disabled_when_no_selection()
    {
        var (vm, _, noteId) = CreateSut();
        await vm.LoadAsync(noteId, TimeZoneInfo.Utc);
        vm.SelectedVersion = null;

        vm.RestoreCommand.CanExecute(null).Should().BeFalse();
    }
}
