using System.Globalization;
using FluentAssertions;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Presentation.Formatting;
using Recordum.Presentation.Tests.Fixtures;
using Recordum.Presentation.ViewModels.HabitScreen.Notes;
using Xunit;
using Recordum.Core.Time;

namespace Recordum.Presentation.Tests.ViewModels.HabitScreen.Notes;

[Collection(ProcessGlobalCultureCollection.Name)]
public class NoteRowViewModelTests
{
    private static long Ms(DateTime utc) => new DateTimeOffset(utc, TimeSpan.Zero).ToUnixTimeMilliseconds();

    [Fact]
    public void Summary_returns_first_nonblank_line()
    {
        var n = new Note { Id = Guid.NewGuid(), BodyMd = "\n# Heading\nbody body body" };
        var sut = new NoteRowViewModel(n, DayBoundary.Utc);
        sut.Summary.Should().Be("# Heading");
    }

    [Fact]
    public void Summary_truncates_long_first_line_at_40_chars_with_ellipsis()
    {
        var n = new Note { Id = Guid.NewGuid(), BodyMd = new string('a', 100) };
        var sut = new NoteRowViewModel(n, DayBoundary.Utc);
        sut.Summary.Should().HaveLength(41);
        sut.Summary.Should().EndWith("…");
    }

    [Fact]
    public void Summary_empty_body_returns_untitled_marker()
    {
        var n = new Note { Id = Guid.NewGuid(), BodyMd = "" };
        var sut = new NoteRowViewModel(n, DayBoundary.Utc);
        sut.Summary.Should().Be(Recordum.Presentation.Resources.Strings.Notes_Untitled);
    }

    [Fact]
    public void Refresh_raises_PropertyChanged_for_Summary()
    {
        var n = new Note { Id = Guid.NewGuid(), BodyMd = "before", UpdatedAtMs = 0 };
        var sut = new NoteRowViewModel(n, DayBoundary.Utc);
        var changes = new List<string?>();
        sut.PropertyChanged += (_, e) => changes.Add(e.PropertyName);

        n.BodyMd = "after";
        sut.Refresh();

        changes.Should().Contain("Summary");
        sut.Summary.Should().Be("after");
    }

    [Fact]
    public void AnchorDateDisplay_uses_TargetDate_when_present()
    {
        var created = new DateTime(2026, 6, 1, 8, 0, 0, DateTimeKind.Utc);
        var row = new NoteRowViewModel(new Note
        {
            CreatedAt = created, UpdatedAtMs = Ms(created),
            TargetDate = new DateOnly(2026, 5, 20),
        }, DayBoundary.Utc);
        row.AnchorDateDisplay.Should().Be(DayText.ShortYear(new DateOnly(2026, 5, 20)));
    }

    [Fact]
    public void AnchorDateDisplay_falls_back_to_CreatedAt_when_TargetDate_null()
    {
        var created = new DateTime(2026, 6, 1, 8, 0, 0, DateTimeKind.Utc);
        var row = new NoteRowViewModel(new Note { CreatedAt = created, UpdatedAtMs = Ms(created), TargetDate = null }, DayBoundary.Utc);
        row.AnchorDateDisplay.Should().Be(DayText.ShortYear(new DateOnly(2026, 6, 1)));
    }

    [Fact]
    public void WasModified_is_false_for_a_never_edited_note()
    {
        var created = new DateTime(2026, 6, 1, 8, 0, 0, DateTimeKind.Utc);
        var row = new NoteRowViewModel(new Note { CreatedAt = created, UpdatedAtMs = Ms(created) }, DayBoundary.Utc);
        row.WasModified.Should().BeFalse();
    }

    [Fact]
    public void WasModified_is_true_when_it_was_edited_on_another_day()
    {
        var created = new DateTime(2026, 6, 1, 8, 0, 0, DateTimeKind.Utc);
        var row = new NoteRowViewModel(new Note { CreatedAt = created, UpdatedAtMs = Ms(created.AddDays(2)) }, DayBoundary.Utc);
        row.WasModified.Should().BeTrue();
    }

    /// <summary>DSK-119: «+» crea la nota vuota e il testo si salva dopo, quindi ogni nota appena scritta si diceva «Modificata».</summary>
    [Fact]
    public void Writing_a_note_is_not_modifying_it()
    {
        var created = new DateTime(2026, 6, 1, 8, 0, 0, DateTimeKind.Utc);
        var row = new NoteRowViewModel(new Note { CreatedAt = created, UpdatedAtMs = Ms(created.AddMinutes(5)) }, DayBoundary.Utc);
        row.WasModified.Should().BeFalse();
    }

    [Fact]
    public void A_note_row_has_no_category_label()
    {
        typeof(NoteRowViewModel).GetProperty("CategoryLabel").Should().BeNull();
    }

    [Theory]
    [InlineData("it-IT", "08:05")]
    [InlineData("en-US", "8:05 AM")]
    public void The_time_is_written_as_in_the_country_of_the_reader(string culture, string expected)
    {
        using var _ = new CultureScope(culture);
        var row = new NoteRowViewModel(new Note
        {
            Id = Guid.NewGuid(),
            HabitNodeId = Guid.NewGuid(),
            BodyMd = "x",
            CreatedAt = new DateTime(2026, 6, 19, 8, 5, 0, DateTimeKind.Utc),
        }, DayBoundary.Utc);

        // Fra l'ora e AM/PM ICU mette uno spazio stretto, che cambia con la versione.
        row.CreatedAtTimeDisplay.Replace('\u202f', ' ').Should().Be(expected);
    }

    // TEL5-16 / TEL5-27: gli orari della nota si leggono nel fuso del giorno dell'abitudine, non in UTC.
    private static readonly DayBoundary PlusOne =
        new(TimeZoneInfo.CreateCustomTimeZone("T+1", TimeSpan.FromHours(1), "T+1", "T+1"), TimeOnly.MinValue);

    [Fact]
    public void Times_are_shown_in_the_day_time_zone_not_in_UTC()
    {
        using var _ = new CultureScope("it-IT");
        var created = new DateTime(2026, 12, 15, 11, 45, 0, DateTimeKind.Utc);
        var row = new NoteRowViewModel(new Note
        {
            BodyMd = "x", CreatedAt = created, UpdatedAtMs = Ms(created.AddMinutes(10)),
        }, PlusOne);

        row.CreatedAtTimeDisplay.Should().Be("12:45");
        row.ModifiedAtDisplay.Should().Contain("15 dic 2026 12:55");
    }
}
