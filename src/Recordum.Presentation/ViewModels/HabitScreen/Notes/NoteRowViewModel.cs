using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Core.Time;
using Recordum.Presentation.Formatting;

namespace Recordum.Presentation.ViewModels.HabitScreen.Notes;

public sealed partial class NoteRowViewModel(Note note, DayBoundary day) : ObservableObject
{
    public Note Note { get; } = note;
    public Guid Id => Note.Id;

    private string FirstNonEmptyLine() =>
        Note.BodyMd.Split('\n')
            .Select(l => l.Trim())
            .FirstOrDefault(l => !string.IsNullOrEmpty(l)) ?? Recordum.Presentation.Resources.Strings.Notes_Untitled;

    public string Summary
    {
        get
        {
            if (string.IsNullOrWhiteSpace(Note.BodyMd)) return Recordum.Presentation.Resources.Strings.Notes_Untitled;
            var firstLine = FirstNonEmptyLine();
            return firstLine.Length <= 40 ? firstLine : firstLine[..40] + "…";
        }
    }

    /// <summary>Prima riga non vuota intera: tagliarla spezzerebbe i marcatori Markdown nella resa della riga.</summary>
    public string PreviewMarkdown =>
        string.IsNullOrWhiteSpace(Note.BodyMd)
            ? Recordum.Presentation.Resources.Strings.Notes_Untitled
            : FirstNonEmptyLine();

    // TEL5-16: gli orari si mostrano nel fuso del giorno dell'abitudine (quello del dispositivo), mai in UTC.
    private DateTime Local(long unixMs) =>
        TimeZoneInfo.ConvertTime(DateTimeOffset.FromUnixTimeMilliseconds(unixMs), day.TimeZone).DateTime;

    private DateTime Local(DateTime utc) =>
        TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), day.TimeZone);

    private long CreatedAtMs =>
        new DateTimeOffset(DateTime.SpecifyKind(Note.CreatedAt, DateTimeKind.Utc)).ToUnixTimeMilliseconds();

    /// <summary>Stable anchor: assigned calendar day, else creation day. Never changes on edit.</summary>
    public string AnchorDateDisplay =>
        DayText.ShortYear(NoteAnchor.For(Note, day));

    public bool IsDiario => Note.Category == NoteCategory.Diario;

    /// <summary>Time-of-day the note was written, from CreatedAt.</summary>
    public string CreatedAtTimeDisplay => DayText.Time(Local(Note.CreatedAt));

    /// <summary>True once the note has been edited after creation (1s tolerance for clock granularity).</summary>
    public bool WasModified => Note.UpdatedAtMs > CreatedAtMs + 1000;

#pragma warning disable CA1863 // CompositeFormat caching not worth complexity for low-frequency UI string
    public string ModifiedAtDisplay => string.Format(
        CultureInfo.CurrentCulture,
        Recordum.Presentation.Resources.Strings.Notes_ModifiedAt,
        DayText.Moment(Local(Note.UpdatedAtMs), withYear: true));
#pragma warning restore CA1863

    /// <summary>Quello che legge l'accessibilità per la riga (TEL5-22: senza, TalkBack leggeva il nome del tipo).</summary>
    public string AccessibleName => $"{AnchorDateDisplay} · {CreatedAtTimeDisplay} · {Summary}";

    public void Refresh()
    {
        OnPropertyChanged(nameof(Summary));
        OnPropertyChanged(nameof(AccessibleName));
        OnPropertyChanged(nameof(PreviewMarkdown));
        OnPropertyChanged(nameof(AnchorDateDisplay));
        OnPropertyChanged(nameof(WasModified));
        OnPropertyChanged(nameof(ModifiedAtDisplay));
    }
}
