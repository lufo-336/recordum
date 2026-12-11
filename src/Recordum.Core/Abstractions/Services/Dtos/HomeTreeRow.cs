using System.Collections.Immutable;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Enums;
using Recordum.Core.Time;

namespace Recordum.Core.Abstractions.Services.Dtos;

public sealed record HomeTreeRow(
    Guid HabitNodeId,
    Guid? ParentId,
    string Name,
    string ColorHex,
    HabitType? HabitType,
    DateTime? LastCompletionAt,
    int CurrentStreakCount,
    bool IsCompletedToday,
    PinScope PinScope,
    int ChildCount,
    bool IsArchived,
    ImmutableArray<int> CompletionsLast7Days,
    ImmutableArray<Guid> TagIds,
    ImmutableArray<int> CompletionsLast14Days = default,
    decimal? TodayCounterTotal = null,
    string? TodayCounterUnitCode = null,
    decimal? TodayStateValue = null,
    AbstinenceStatus AbstinenceStatus = AbstinenceStatus.NotStarted,
    long? AbstinenceOpenSinceMs = null,
    int? JournalEntriesThisWeek = null,
    string? Icon = null,
    int SortOrder = 0,
    // 2.1-bis: per-day primary-metric value over the 14-day window (index 0 = 13 days ago,
    // 13 = today; null = no value that day). Counter = daily sum; State = last value of the
    // day (point-in-time reading, last-wins); other types leave it default/empty.
    ImmutableArray<decimal?> ValuesLast14Days = default,
    // True when the counter's primary metric is a duration (Seconds). Paired with a null/non-time
    // TodayCounterUnitCode it means TodayCounterTotal is still RAW SECONDS — the presentation layer
    // renders those as h:mm:ss so the row agrees with the records list instead of printing "720".
    bool TodayCounterIsDuration = false,
    // Il giorno dell'abitudine e quello dell'app (cascata reset: abitudine -> gruppi -> app). Null = non risolti
    // (gruppi, fixture): la riga non dice mai "reset".
    DayBoundary? HabitDay = null,
    DayBoundary? AppDay = null,
    string? TodayCounterUnitSymbol = null,
    string? TodayCounterUnitName = null,
    bool TodayCounterUnitIsOfficial = false,
    // Astinenza: i giorni in cui un periodo è finito (stessi indici di CompletionsLast14Days, 13 = oggi). Un giorno
    // di ricaduta non è un giorno pulito (GIO-9): lì la banda vale 0, anche se nello stesso giorno si è ricominciato.
    ImmutableArray<bool> LapsesLast14Days = default,
    // Lo Stato: la scala della metrica primaria, con gli scaglioni (il nome del valore lo legge Presentation).
    Recordum.Core.Models.ScaleTemplate? StateScale = null,
    // Onda 5: contatore senza campi con un timer integrato (la riga del telefono mostra ▶/■) e se quel timer corre.
    bool HasSessionTimer = false,
    bool IsSessionTimerRunning = false,
    // Frequenza «Libera» (solo storico, TEL5-1): mai da fare, fuori dal «x di y», niente serie.
    bool IsFreeSchedule = false,
    // Contatore a sessioni (TEL5-1): conteggio e somma delle durate di oggi, più i tempi del timer attivo.
    int TodaySessionCount = 0,
    long TodaySessionSeconds = 0,
    long? SessionTimerStartedAtMs = null,
    long SessionTimerAccumulatedPausedMs = 0,
    long? SessionTimerPausedAtMs = null);
