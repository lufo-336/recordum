using FluentAssertions;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Core.Time;
using Recordum.Presentation.Resources;
using Recordum.Presentation.Tests.Fixtures;
using Recordum.Presentation.ViewModels.HabitScreen.Journal;
using Xunit;

namespace Recordum.Presentation.Tests.ViewModels.HabitScreen;

/// <summary>Onda 5, Task 7: stato della bozza (<see cref="JournalQuickEntryViewModel.DraftStatus"/>)
/// durante il salvataggio in background e il ripristino.</summary>
public class JournalQuickEntryDraftStatusTests
{
    private sealed class GatedAppSettingService : IAppSettingService
    {
        private readonly FakeAppSettingService _inner = new();
        public TaskCompletionSource? SetGate { get; set; }
        public Exception? ThrowOnSet { get => _inner.ThrowOnSet; set => _inner.ThrowOnSet = value; }
        public Dictionary<string, string> Store => _inner.Store;

        public ValueTask<string?> GetAsync(string key, CancellationToken ct = default) => _inner.GetAsync(key, ct);

        public async ValueTask SetAsync(string key, string value, CancellationToken ct = default)
        {
            if (SetGate is { } gate) await gate.Task.ConfigureAwait(true);
            await _inner.SetAsync(key, value, ct).ConfigureAwait(true);
        }

        public ValueTask<T?> GetEnumAsync<T>(string key, CancellationToken ct = default) where T : struct, Enum =>
            _inner.GetEnumAsync<T>(key, ct);

        public ValueTask SetEnumAsync<T>(string key, T value, CancellationToken ct = default) where T : struct, Enum =>
            _inner.SetEnumAsync(key, value, ct);
    }

    private static HabitNode Journal() => new()
    {
        Id = Guid.NewGuid(),
        NodeType = NodeType.Habit,
        HabitType = HabitType.Journal,
        Name = "Diario della giornata",
    };

    private static JournalQuickEntryViewModel Build(IAppSettingService settings)
    {
        var notes = new FakeNoteService();
        return new JournalQuickEntryViewModel(
            new FakeDiaryService(notes),
            notes,
            new FakeAttachmentService(),
            new FakePhotoImporter(),
            new FakeTagService(),
            new FakeOpenFileDialog(),
            new FakeConfirmationDialog(),
            new FakeClock(),
            settings);
    }

    [Fact]
    public async Task DraftStatus_transitions_through_Saving_to_Saved_and_back_to_Idle_when_cleared()
    {
        var settings = new GatedAppSettingService();
        var sut = Build(settings);
        var node = Journal();
        await sut.LoadAsync(node, DayBoundary.Utc, isDiaryMode: true);

        sut.DraftStatus.Should().Be(JournalDraftStatus.Idle);

        settings.SetGate = new TaskCompletionSource();
        sut.ActiveText = "Una giornata lenta";

        sut.DraftStatus.Should().Be(JournalDraftStatus.Saving);

        settings.SetGate.SetResult();
        await sut.FlushDraftAsync();

        sut.DraftStatus.Should().Be(JournalDraftStatus.Saved);

        settings.SetGate = new TaskCompletionSource();
        sut.ActiveText = string.Empty;
        sut.DraftStatus.Should().Be(JournalDraftStatus.Saving);

        settings.SetGate.SetResult();
        await sut.FlushDraftAsync();

        sut.DraftStatus.Should().Be(JournalDraftStatus.Idle);
    }

    [Fact]
    public async Task DraftStatus_returns_to_Idle_when_draft_write_fails()
    {
        var settings = new GatedAppSettingService { ThrowOnSet = new IOException("disk full") };
        var sut = Build(settings);
        await sut.LoadAsync(Journal(), DayBoundary.Utc, isDiaryMode: true);

        sut.ActiveText = "Testo";
        await sut.FlushDraftAsync();

        sut.ErrorMessage.Should().Be(Strings.Diario_Editor_DraftFailed);
        sut.DraftStatus.Should().Be(JournalDraftStatus.Idle);
    }

    [Fact]
    public async Task LoadAsync_sets_Saved_when_a_non_empty_draft_is_restored()
    {
        var settings = new GatedAppSettingService();
        var node = Journal();
        var first = Build(settings);
        await first.LoadAsync(node, DayBoundary.Utc, isDiaryMode: true);
        first.ActiveText = "Bozza precedente";
        await first.FlushDraftAsync();

        var second = Build(settings);
        await second.LoadAsync(node, DayBoundary.Utc, isDiaryMode: true);

        second.ActiveText.Should().Be("Bozza precedente");
        second.DraftStatus.Should().Be(JournalDraftStatus.Saved);
    }
}
