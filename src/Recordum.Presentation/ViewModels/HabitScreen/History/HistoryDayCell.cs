using CommunityToolkit.Mvvm.ComponentModel;
using Recordum.Presentation.Formatting;
using Recordum.Presentation.Resources;

namespace Recordum.Presentation.ViewModels.HabitScreen.History;

/// <summary>Un giorno della mappa. <see cref="Step"/> 0–4 è il gradino del colore dell'abitudine; <see cref="IsLapse"/> è
/// una ricaduta (cella vuota col contorno e una ×, non un giorno rosso né pulito); <see cref="InRange"/> falso = fuori mese o fuori periodo.</summary>
public sealed partial class HistoryDayCell(DateOnly date, bool inRange, bool isToday, bool isFuture) : ObservableObject
{
    public DateOnly Date { get; } = date;
    public int DayNumber => Date.Day;
    public bool InRange { get; } = inRange;
    public bool IsToday { get; } = isToday;
    public bool IsFuture { get; } = isFuture;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AccessibleName), nameof(Tip))]
    private int _step;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AccessibleName), nameof(Tip))]
    private bool _isLapse;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AccessibleName), nameof(Tip))]
    private int _noteCount;
    [ObservableProperty] private bool _isSelected;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AccessibleName), nameof(Tip))]
    private string? _value;

    /// <summary>Che cosa dire del giorno quando il valore non basta (<see cref="Calendar.CalendarDayMarker.Words"/>).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AccessibleName), nameof(Tip))]
    private string? _words;

    private string? What => IsLapse ? Strings.History_Day_Relapse
        : Words ?? (Value is { Length: > 0 } v ? v : Step > 0 ? Strings.History_Day_Recorded : null);

    /// <summary>Quello che legge l'accessibilità per la cella (TEL5-22): la data, che cosa c'è stato, se c'è una nota.</summary>
    public string AccessibleName => string.Join(" · ",
        new[] { DayText.MonthDay(Date), What, HasNote ? Strings.History_Day_WithNote : null }.Where(t => t is not null));

    /// <summary>Lo stesso, col mouse: un giorno senza niente non ha niente da dire.</summary>
    public string? Tip => What is null && !HasNote ? null : AccessibleName;

    public bool HasNote => NoteCount > 0;

    partial void OnNoteCountChanged(int value) => OnPropertyChanged(nameof(HasNote));
}

/// <summary>Una heatmap d'anno della forma "Tutto": colonne di settimana.</summary>
public sealed record HistoryYear(int Year, IReadOnlyList<IReadOnlyList<HistoryDayCell>> Weeks);
