using CommunityToolkit.Mvvm.ComponentModel;
using Recordum.Core.Abstractions.Services.Dtos;
using Recordum.Presentation.Formatting;

namespace Recordum.Presentation.ViewModels.HabitScreen.Notes;

public sealed partial class NoteVersionRowViewModel(NoteVersion version, bool isCurrent, TimeZoneInfo zone) : ObservableObject
{
    public NoteVersion Version { get; } = version;
    public Guid Id => Version.Id;
    public string BodyMd => Version.BodyMd;
    public bool IsCurrent { get; } = isCurrent;

    public string TimestampDisplay
    {
        get
        {
            // Salvata in UTC, si legge sull'orologio di chi l'ha scritta (TEL5-16, come la nota).
            var local = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(Version.CreatedAt, DateTimeKind.Utc), zone);
            var ts = DayText.Moment(local);
            return IsCurrent ? $"{ts} · {Recordum.Presentation.Resources.Strings.Notes_History_Current}" : ts;
        }
    }

    /// <summary>La riga detta da un lettore di schermo: quando e che cosa.</summary>
    public string AccessibleName => $"{TimestampDisplay} · {Summary}";

    public string Summary
    {
        get
        {
            if (string.IsNullOrWhiteSpace(BodyMd)) return Recordum.Presentation.Resources.Strings.Notes_Untitled;
            var firstLine = BodyMd.Split('\n').Select(l => l.Trim())
                .FirstOrDefault(l => !string.IsNullOrEmpty(l)) ?? Recordum.Presentation.Resources.Strings.Notes_Untitled;
            return firstLine.Length <= 40 ? firstLine : firstLine[..40] + "…";
        }
    }
}
