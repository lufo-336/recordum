# Sessioni con durata e frequenza «Libera» (TEL5-1) — piano

**Spec:** `docs/superpowers/specs/2026-12-11-sessioni-con-durata-design.md` (piano rivisto da agy Neon medio il
2026-12-11, 14 punti integrati; spec approvata dall'autore il 2026-12-11; §4.7 =
scelte di Claude). **Branch:** `telefono-onda5`. Entra prima dei Task 8, 9 e 11 del piano
`2026-12-04-telefono-onda-5.md`.

**Esecuzione:** Claude scrive le stringhe, i test rossi dei punti delicati e un brief per task; agy (Hydrogen high) scrive
codice e test meccanici; Claude verifica (build, test, rosso provato, PNG, diff del codice condiviso) e committa. La
review di fine piano la fa agy (Hydrogen xhigh) sull'intero diff.

**Obiettivo:** un'abitudine può essere «Libera» (solo storico: niente serie, mai da fare) e un contatore può essere «a
sessioni»: +1 secco, ▶/■ che registra una sessione con la sua durata, aggiunta a mano e correzione di durata e ora.

**Architettura in breve:** `ScheduleType` guadagna un valore `Free` (TEXT senza CHECK: nessuna migrazione); l'aggregatore
delle serie lo tratta come giorno neutro; Presentation lo legge per escluderlo da progresso e serie. Il contatore a
sessioni è una composizione già possibile (contatore nudo + cronometro integrato): la durata sta solo su
`completion.duration_seconds`; la Home riceve dati per mostrare conteggio, tempo e cronometro vivo e separa le due azioni.

## Vincoli globali

- `CLAUDE.md` vale tutto: `IClock`, `DayBoundary` risolto una volta in cima, servizi per ogni scrittura (mai `DbContext`
  da Presentation), `TreatWarningsAsErrors`, `net10.0` senza TFM di piattaforma, binding compilati con `x:DataType`.
- **Niente migrazioni**, niente `schema_version`, niente `SyncCatalog`: se un task sembra richiederli, fermarsi e dirlo.
- **Stringhe**: le scrive Claude prima del task (tabella "Parole" in fondo) in `Strings.resx`, `Strings.it.resx` e
  `Strings.Designer.cs`. agy non tocca mai questi tre file; se manca una chiave la elenca sotto DUBBI.
- Nessun dato esistente si riscrive: abitudini vecchie con campo "Tempo" restano come sono.
- `BuilderTemplateParityTests` resta verde; nessun template ufficiale nuovo in questo piano.
- Test UI: `[AvaloniaFact]`, telefono 360 × 780, `RunJobs()` + `ForceRenderTimerTick()`, `TestCulture.Pin()` per
  etichette italiane; ogni PNG con un'asserzione strutturale.
- Test mirati con l'eseguibile (`tests/Recordum.UI.Tests/bin/Debug/net10.0/win-x64/Recordum.UI.Tests.exe -class …`) o
  `dotnet test <progetto> --filter "FullyQualifiedName~<Classe>"`, controllando il totale.

**Build di controllo** (tutti e tre a ogni task):
`dotnet build Recordum.slnx -p:EnableWindowsTargeting=true`, poi i test delle classi toccate in `Recordum.Core.Tests`,
`Recordum.Data.Tests`, `Recordum.Presentation.Tests`, `Recordum.UI.Tests`. Parametri nuovi dei record posizionali
(`HomeTreeRow`, `DailyMagnitude`) **in coda e con default**, così i `new …(...)` dei test e dei fake non cambiano. I 6 test di builder/sessione rossi solo per cultura it-IT su questo PC
non contano (verdi in CI).

## File

| File | Cosa |
|---|---|
| `src/Recordum.Core/Enums/ScheduleType.cs` | modifica: valore `Free` in coda |
| `src/Recordum.Data/Services/Evaluators/ScheduleEvaluator.cs` | modifica: `Free` non è mai previsto |
| `src/Recordum.Data/Services/Aggregators/SchedulingAwareStreakAggregator.cs` | modifica: giorno `Free` → `DayVerdict.Neutral` prima dei valutatori |
| `src/Recordum.Data/Services/HabitConfigService.cs` | modifica: validazione di `Free` (azzera i campi di frequenza) |
| `src/Recordum.Core/Abstractions/Services/Dtos/HomeTreeRow.cs` | modifica: `IsFreeSchedule`, `LastCompletionMs`, campi sessione |
| `src/Recordum.Data/Services/Queries/HabitTreeQueryService.cs` | modifica: li valorizza |
| `src/Recordum.Core/HomeRow/HomeRowPresentation.cs` | modifica: `KeyFigureKind.LastSeen`, `SessionsToday` |
| `src/Recordum.Presentation/ViewModels/GroupProgress.cs`, `HomeViewModel.cs`, `HomeRowViewModel.cs` | modifica |
| `src/Recordum.Presentation/ViewModels/HabitBuilder/ScheduleBrickViewModel.cs`, `HabitBuilderViewModel.cs`, `SessionBrickViewModel.cs` | modifica |
| `src/Recordum.Presentation/ViewModels/HabitEditor/HabitEditorViewModel.cs` + sezioni Scheduling/Streak/Goal | modifica |
| `src/Recordum.Presentation/ViewModels/HabitScreen/ScheduleText.cs`, `Figures/HabitFiguresViewModel.cs`, `Detail/DetailViewModel.cs` | modifica |
| `src/Recordum.Core/Composition/HabitComposition.cs`, `HabitCompositionRules.cs` | modifica: mattone sessioni |
| `src/Recordum.Core/Abstractions/Services/ICompletionService.cs` + `src/Recordum.Data/Services/CompletionService.cs` | modifica: `CorrectSessionAsync`; `DailyMagnitude` con secondi |
| `src/Recordum.Presentation/ViewModels/Quick/CounterQuickActionHandler.cs` | modifica: +1 e cronometro separati |
| `src/Recordum.Presentation/ViewModels/HabitScreen/Sessions/SessionListViewModel.cs`, `SessionEditViewModel.cs` | nuovi |
| `src/Recordum.UI/...` | Task 6, dopo i mockup |

---

## Task 1: Frequenza «Libera» nei dati e nelle serie

- [x] Fatto 2026-12-11 (Claude): enum, `ScheduleEvaluator`, cortocircuito nell'aggregatore, azzeramento in `ValidateCrossFields`, `EnumSanityTests` — verifica: Data 1025 verdi (11 rossi solo UnixOnly/Keyring/Performance, fuori dalla CI Windows), Core 200; rosso provato su Occurrences/Weekly/azzeramento. Il caso Daily era già verde (valore sconosciuto = non previsto).

**Cosa.** `ScheduleType.Free` (in coda all'enum: i valori salvati sono testo, l'ordine non conta ma non si riordina).
`tests/Recordum.Core.Tests/Enums/EnumSanityTests.cs` conta 6 valori di `ScheduleType`: diventa 7.
- `ScheduleEvaluator`: per `Free` nessun giorno è previsto.
- `SchedulingAwareStreakAggregator`: nel ciclo per giorno, se la configurazione di quel giorno (`cfgForDay`, che viene da
  `HabitConfigTimeline`: la frequenza è versionata) è `Free`, il verdetto è `DayVerdict.Neutral` **prima** di chiamare il
  valutatore del modo di serie (`OccurrencesStreakModeEvaluator` e `WeeklyStreakModeEvaluator` ignorano `IsScheduled`).
  Conseguenza voluta: un'abitudine sempre Libera ha serie 0 e non si "rompe"; se torna a una frequenza, i giorni Liberi
  passati non rompono la serie.
- `HabitConfigService` (`ValidateCrossFields` o dove oggi si validano i campi di frequenza): con `Free` i campi
  `ScheduleDaysJson`, `ScheduleWeeklyTarget`, `ScheduleEveryXDays`, `ScheduleMonthlyDaysJson` vanno a null; nessun errore.
- `HabitConfigHistory` fotografa `Free` come ogni altro valore (colonna già esistente).

**Test (Data.Tests, li scrive Claude rossi prima del brief):**
- `FreeScheduleStreakTests.Free_habit_with_completions_has_no_streak_and_never_breaks` — 10 giorni, registrazioni in 3
  sparsi: serie corrente 0, nessuna rottura registrata (`StreakBrokenAt` resta null).
- `FreeScheduleStreakTests.Days_while_free_are_neutral_when_schedule_returns_to_daily` — Daily con 3 giorni fatti, poi
  Free per 4 giorni vuoti, poi Daily e 1 giorno fatto: la serie conta 4 (i giorni Liberi non rompono). Provare il rosso
  togliendo il cortocircuito.
- `HabitConfigServiceTests.Free_schedule_clears_schedule_fields` — salvare Free con `ScheduleWeeklyTarget = 3`: torna null.

## Task 2: «Libera» in Presentation (creatore, Configura, Home, testa, Dettaglio)

- [x] Fatto 2026-12-11 (agy Hydrogen high, verificato da Claude): codice + 15 test; stringhe di tutto il piano e rinomina «A intervalli» scritte da Claude — verifica: build verde, Core 201, Data 1020, Presentation 1955 (6 rossi solo cultura it-IT), `HomeTreeBudgetTests` verde; i 2 test di `GroupProgressTests` rossi prima del codice. Scelta di agy: per una Libera `ActionAsync` dà 3 cifre (Ultima volta, Questa settimana, in tutto) senza serie.

**Dati alla Home.** `HomeTreeRow` aggiunge `bool IsFreeSchedule = false` (in coda). L'ultima registrazione c'è già:
`LastCompletionAt` (riusarla, niente campo doppio). `HabitTreeQueryService` valorizza il flag nella query batch di oggi
(niente query per riga: budget E9/E20, la Home con 300 righe resta sotto i 500 ms). «oggi / ieri / N giorni fa» si
calcola col giorno dell'abitudine (`row.HabitDay ?? row.AppDay`), mai con la mezzanotte.

**Progresso e filtro.** `GroupProgress.Count` esclude le righe Libere dal denominatore «x di y» (come già fa con le
astinenze non iniziate). Il filtro «Fatte» (`HomeViewModel`, `q.Where(r => !GroupProgress.IsDoneOn(...))`) non nasconde
mai una Libera, nemmeno registrata oggi: la condizione diventa «Libera oppure non fatta»; `HasEntryOn` resta vero per la
striscia. Un gruppo fatto solo di Libere non mostra «x di y».

**Cifra chiave.** `KeyFigureKind.LastSeen` nuovo: «oggi», «ieri», «3 giorni fa», «12 nov» (oltre 6 giorni), «mai». Per
una riga Libera la cifra chiave che oggi sarebbe `Streak` diventa `LastSeen`; le altre (`CounterTotal`, `JournalToday`,
`StateValue`, …) restano. La riga Libera non scolorisce e non segnala un giorno vuoto.
`HomeRowSectionViewModel` (scelta della cifra chiave in Configura) e `SamplePreviewFactory.KeyFigureText` (anteprima del
creatore) conoscono `LastSeen` e (Task 4) `SessionsToday`; per una Libera non propongono `Streak`.

**Creatore.** `ScheduleBrickViewModel`: `Free` fra le scelte, con la riga d'aiuto «Niente serie, mai da fare»; è
completa senza altri campi; `BuildSummary` ha un ramo per `Free` (oggi il `_` lo chiamerebbe «Ogni giorno»).
`HabitBuilderViewModel`: con `Free` i mattoni Obiettivo (`GoalBrick.IsAvailable = false`, che spegne `HasGoal`: accettato)
e Serie si nascondono. Un controllo nascosto non deve bloccare: con `Free`, `CanLaunch`, `LaunchBlockedReason`,
`FirstRejectedInput`, `BuildRequest` e `BuildTemplatePayloadJson` ignorano tolleranza della serie, `RollingDays` e gli
input rifiutati dei mattoni nascosti.

**Configura.** `HabitEditorViewModel.RefreshSectionVisibility` osserva `ScheduleType`: con Free nasconde le sezioni Serie
e Obiettivo. Un `Goal` esistente **non si cancella né si chiude**: resta nei dati e ricompare tornando a una frequenza.
La sezione Frequenza (`SchedulingSectionView` e il suo VM) offre Free.

**Obiettivo nascosto ovunque.** Un `Goal` conservato su una Libera non compare: `DetailViewModel.Goal`,
`HabitFiguresViewModel` (`MeasuredAsync`, `CounterTapAsync` con `DailyTarget`), `CounterTodayContent`.
`ActionTodayContent` non mostra `CurrentStreak` né `Pct30` per una Libera. `HabitScreenViewModel.OnHabitUpdatedEvent`
ricarica anche il Dettaglio, così cambiare frequenza in Configura con il Dettaglio aperto lo aggiorna.

**Testa e Dettaglio.** `ScheduleText`: «Libera» (chiave `Schedule.Free.Short`) per la riga sotto il nome e per il
riassunto. `HabitFiguresViewModel`: per
un'abitudine Libera la cifra "Serie" di ogni caso (`ActionAsync`, `CounterTapAsync`, `JournalAsync`, `MeasuredAsync`,
`SessionAsync`, …) è sostituita da «Ultima volta» e la percentuale sui giorni previsti (`Pct30`) da «Questa settimana»
(registrazioni nella settimana di calendario corrente, lunedì–domenica secondo `DayBoundary`). `DetailViewModel`: i
pannelli `StreakSummary` e `StreakTimeline` non compaiono per una Libera.

**Test (Presentation.Tests; i primi due li scrive Claude rossi):**
- `GroupProgressTests.Free_rows_are_not_in_the_denominator_and_never_pending`.
- `HomeViewModelTests.Done_filter_never_hides_a_free_row_recorded_today`.
- `HabitBuilderViewModelTests.Switching_to_free_with_incomplete_goal_does_not_block_launch` (Obiettivo acceso senza
  target, tolleranza rifiutata, poi Libera: «Crea» è abilitato).
- `ScheduleBrickViewModelTests.Free_summary_is_not_daily`.
- `HabitFiguresViewModelTests.Free_habit_shows_last_seen_and_this_week_instead_of_streak` (cultura fissata).
- `HabitBuilderViewModelTests.Free_schedule_hides_goal_and_streak_and_drops_them_from_payload`.
- `HabitEditorViewModelTests.Switching_to_free_hides_goal_section_and_keeps_existing_goal` (il `Goal` è ancora nel
  servizio dopo il salvataggio).
- `HomeRowPresentationTests.Free_row_uses_last_seen_key_figure` + formato di «ieri»/«3 giorni fa»/data.
- Data.Tests: `HabitTreeQueryServiceTests.Free_flag_and_last_completion_are_filled` e il test di prestazioni Home
  esistente resta verde in locale.

## Task 3: Contatore a sessioni nei dati

- [x] Fatto 2026-12-11 (agy Hydrogen high + Claude): `SessionCounterRules.IsSessionCounter`, `HabitComposition.Sessions`, `CorrectSessionAsync`, `DailyMagnitude.Seconds`, campi sessione in `HomeTreeRow` — verifica: Core 217, Data 1030, Presentation 1955 (6 cultura), `HomeTreeBudgetTests` verde; i 4 `CorrectSessionTests` di Claude rossi sullo stub. Correzione di Claude: il predicato di agy escludeva il contatore **senza campi** col timer a intervalli, che aveva già ▶/■ (`HabitTreeSessionFlagsTests` rosso): ora `TimerMode.Session` vale solo senza campi, Workout log resta fuori per i suoi campi.

**Composizione.** `HabitComposition` aggiunge `bool Sessions` (contatore a sessioni = contatore nudo + cronometro
integrato). `HabitCompositionRules`: `Sessions` implica `CountsOccurrences`; con `Sessions` `CanAddField` ammette
`Quantity` e `Scale` (campi aggiuntivi, es. "capitolo") ma **non** `Time` né `Text`; `ResolveType` resta `Counter`. Il
contatore nudo senza `Sessions` resta senza campi come oggi.

**Sessioni come registrazioni.** Una sessione è una `Completion`; la durata è `DurationSeconds` (null per un +1).
- `ICompletionService.CorrectSessionAsync(Guid completionId, int? durationSeconds, TimeOnly? newTime, CancellationToken)`:
  `newTime` è l'ora locale dentro il giorno della registrazione, risolta con `DayBoundary` dell'abitudine (giorno via
  `IResetTimeResolver`, come le altre scritture; attenzione al cambio d'ora legale e a un reset non a mezzanotte);
  - durata: imposta `DurationSeconds`; se la sessione era cronometrata (`StartedAtMs` valorizzato) ricalcola `EndedAt` =
    inizio + durata (pause comprese già sottratte: la durata è quella netta, `EndedAt` diventa inizio + durata);
  - ora: per una cronometrata **trasla** inizio, fine e `CompletedAt` dello stesso scarto (durata invariata); per una
    a mano sposta solo `CompletedAt`. L'ora resta dentro lo stesso giorno di `DayBoundary` della registrazione: se cade
    fuori, errore di validazione (l'interfaccia non lo permette, il servizio si difende).
  - Passa da `UpdateAsync` esistente (interceptor dei timestamp, trigger di sync).
- `DailyMagnitude` aggiunge `long Seconds = 0` in coda (somma di `DurationSeconds` del giorno). `GetDailyMagnitudeAsync`
  continua a dare in `Magnitude` il conteggio per i contatori nudi, così il cerchio del calendario mostra il numero di
  sessioni; la tinta per i contatori a sessioni usa `Seconds` con passo minimo 1 se c'è almeno una registrazione.
- **Predicato unico «contatore a sessioni»** (helper in Core, usato da `HabitTreeQueryService`,
  `CounterQuickActionHandler`, `HabitFiguresViewModel`, creatore): `HabitType == Counter`, `HasIntegratedTimer`,
  `TimerMode` è `Stopwatch` o `Countdown` (**non** `Session`, che è il timer a intervalli di Workout log), e **nessuna
  metrica `MetricType.Seconds`** (le abitudini vecchie con campo Tempo restano come sono). Campi `Quantity`/`Scale`
  ammessi. Nessun flag nuovo in `HabitConfig`: il predicato vale anche per il round-trip dei template.
- `HabitTreeQueryService`: `HasSessionTimer` usa il predicato (oggi richiede zero metriche). `HomeTreeRow` aggiunge in
  coda, con default: `int TodaySessionCount`, `long TodaySessionSeconds`, `long? SessionTimerStartedAtMs`,
  `long SessionTimerAccumulatedPausedMs`, `long? SessionTimerPausedAtMs` (pausa in corso: il cronometro della riga si
  ferma lì, come `TimerControlViewModel`).

**Test (Data.Tests; i due di `CorrectSessionAsync` li scrive Claude rossi):**
- `CorrectSessionTests.Changing_duration_of_timed_session_moves_end_not_start`.
- `CorrectSessionTests.Pause_accumulated_session_keeps_net_duration` (una sessione con pause: la durata corretta è netta).
- `CorrectSessionTests.Changing_time_of_timed_session_shifts_whole_interval`.
- `CorrectSessionTests.Time_outside_the_record_day_is_rejected` (con un reset non a mezzanotte).
- `HabitCompositionRulesTests` per `Sessions` (campi ammessi e negati).
- `CompletionServiceTests.Daily_magnitude_carries_seconds`.
- `HabitTreeQueryServiceTests.Session_counter_with_extra_field_has_session_timer_and_today_totals`.
- `HabitTreeQueryServiceTests.Workout_log_and_old_time_field_counters_are_not_session_counters`.

## Task 4: Contatore a sessioni in Presentation

- [x] Fatto 2026-12-11 (agy Hydrogen high + Claude): +1 e `ToggleSessionTimerAsync` separati, riga con `SessionToggleCommand` e cronometro vivo, eventi timer su entrambe le teste e in Panoramica, `SessionListViewModel`/`SessionEditViewModel`, calendario e heatmap coi secondi, «Come conti?» — verifica: Core 218, Data 1030, Presentation 1983 (6 cultura); i 4 test di Claude in `QuickActionResultTests` rossi prima. Claude ha corretto 8 errori di build di agy (CA1859, `MetricType.Scale` inesistente, campo `_sessions` invece della proprietà, lambda col parametro `_`, `InlineData` non costanti). Suite UI locale interrotta per memoria: verificata dalla CI.

**Azioni rapide.** Oggi `CounterQuickActionHandler` con `SessionTimerFromHome` fa solo il toggle del cronometro, ed esce
verso il foglio appena ci sono metriche. Per un contatore a sessioni (predicato del Task 3) separare: l'azione «+1»
registra **sempre subito** una sessione senza durata e con i campi vuoti (come fa ■; non esiste un "campo obbligatorio"),
col suo `CompletionUndoToken`; l'azione «cronometro» fa ▶/■ (comportamento di oggi, compreso Annulla dopo ■). Da un giorno
diverso da oggi: +1 retroattivo a `NoonOf(giorno)`, cronometro → `OpenSheetOrScreen` come oggi. Il nome dell'entrata nuova
del gestore lo decide il costruttore; i chiamanti in Presentation vanno allineati (`PhoneSheetCoordinator` sta in UI:
Task 6).

**Riga Home.** `HomeRowViewModel`: due comandi (`QuickActionCommand` resta il +1; nuovo `SessionToggleCommand` per ▶/■),
`QuickLogGlyph` non fa più il toggle per i contatori a sessioni. Riassunto `KeyFigureKind.SessionsToday`: «3 sessioni ·
4 h 10 min» (o «1 sessione», «nessuna sessione»); col cronometro acceso «● 0:42:17» che ticchetta col `_clockTicker` di
`HomeViewModel` (lo stesso di `IsResistanceClock`, non uno per riga), calcolato da inizio, pause accumulate e pausa in
corso (`PausedAtMs ?? clock.UtcNowMs`); un timer in pausa non si registra al ticker. Le due azioni valgono su **entrambe
le teste**: in `HomeViewModel` l'iscrizione a `TimerStarted`/`TimerStopped` esce dal `if (_sessionToggleFromHome)` e si
aggiungono `TimerPaused`/`TimerResumed`; `PanoramicaViewModel` (righe di un gruppo) fa lo stesso: eventi del timer e
registrazione al ticker.

**Pagina dell'abitudine.** `SessionListViewModel` (nuovo, in `HabitScreen/Sessions/`): le sessioni del giorno scelto,
numerate in ordine di ora, ognuna con orario (intervallo «14:05–16:20» se cronometrata, ora singola altrimenti), durata
formattata «2:15» o `NeedsDuration = true`; totale «3 sessioni · 4 h 10». `SessionEditViewModel` (nuovo): Durata
(ore:minuti), Ora, `SaveCommand` (chiama `CorrectSessionAsync`), `DeleteCommand` (passa dalla conferma
`IConfirmationDialog` e da `DeleteAsync`), `AddCommand` per «Aggiungi sessione» (nuova `Completion` nel giorno scelto con
durata facoltativa). Si ricarica sugli eventi del bus come le altre liste della pagina. Cablaggio in `HabitScreenViewModel`: creato in
`LoadAsync` solo per un contatore a sessioni, aggiornato da `SelectDayAsync`, sottoscrizioni rilasciate in `Dispose`.
`AddCommand` stampiglia con `DayBoundary`: oggi = adesso, un giorno passato = `NoonOf(giorno)` con `IsRetroactive`.

**Calendario e heatmap.** `HabitScreenViewModel.LoadMarkersAsync`/`TintStepFor`: per un contatore a sessioni la tinta
segue `DailyMagnitude.Seconds` (passo minimo 1 se c'è almeno una registrazione), il numero nel cerchio resta il
conteggio (`Magnitude`). `YearHeatmapViewModel` (oggi `GetHeatmapAsync`, solo conteggi) fa lo stesso per le sessioni. `HabitFiguresViewModel.SessionAsync`
legge solo `DurationSeconds` per le abitudini del modello nuovo (il ripiego sul primo campo tempo resta per le vecchie).

**Creatore.** Nel contatore la domanda «Come conti?» con *Volte*, *Sessioni con durata*, *Valori* (il VM espone l'enum e
mappa su `CountsOccurrences`/`Sessions`/campi). *Sessioni con durata* accende il cronometro integrato in modo
`Stopwatch` in `BuildConfig`, tiene `SessionBrick.IsAvailable = false` e mostra la tessera Tempo spenta con un suggerimento
(`FieldTileHint`). `LoadTemplateAsync` riconosce un contatore a sessioni col predicato del Task 3 (oggi riconosce solo
`TimerMode.Session` e il contatore nudo senza timer): salvare come template e riaprire non perde la modalità. Il mattone «Sessione» di oggi (timer a segmenti, `SessionBrickViewModel`) cambia **solo le stringhe** in
«A intervalli» (chiavi nuove, tabella Parole); i nomi tecnici restano.

**Test (Presentation.Tests; i primi due li scrive Claude rossi):**
- `CounterQuickActionHandlerTests.Plus_one_on_session_counter_records_without_duration_even_with_timer`.
- `HomeRowViewModelTests.Session_row_summary_and_live_clock` (orologio finto, 3 sessioni, poi cronometro acceso).
- `SessionListViewModelTests` (ordine, intervallo vs ora, `NeedsDuration`, totale).
- `SessionEditViewModelTests` (salva durata, sposta ora, elimina con conferma, aggiungi).
- `HabitBuilderViewModelTests.Sessions_choice_builds_counter_with_stopwatch_and_no_time_field`.
- `BuilderTemplateParityTests` verdi, più un caso di round-trip per *Sessioni con durata* con frequenza `Free`.
- `HomeRowViewModelTests.Paused_session_timer_does_not_tick` e `HomeViewModelTests.Timer_events_update_rows_on_desktop_too`.
- `HabitScreenViewModelTests.Session_tint_follows_seconds_and_circle_shows_count`.
- `SessionEditViewModelTests.Add_on_past_day_with_non_midnight_reset_is_retroactive_noon`.

## Task 5: Mockup e decisione dell'autore (Claude, niente codice)

Mockup a 360 px (companion o PNG inviato) di: riga Home a sessioni con due azioni (spenta e col cronometro acceso),
riga Libera, elenco sessioni nella pagina, foglio «Correggi sessione», scelta «Come conti?» e frequenza «Libera» nel
creatore. Vanno insieme a TEL5-2/3/5 del Task 11 dell'onda 5 (barra in basso, pagina meno carica, aggiunta manuale): un
solo giro di mockup. Il Task 6 parte solo con la scelta dell'autore scritta qui sotto.

- [x] Fatto 2026-12-11 (Claude + autore): mockup in `docs/design/2026-12-11-sessioni-mockups/task5-telefono.{html,png}`.
  **Scelta dell'autore:** riga Home **R1** (resta la striscia dei 5 giorni, riassunto corto «3 · 4h10» o cronometro
  acceso in rosso, +1 e ▶/■ da 40 px con margine fino a 44; le Libere mostrano «ieri» / «3 giorni fa» al posto della
  serie e non scoloriscono). Pagina **P1** (testa con tre cifre su una riga; scheda nuova «Oggi» prima di Cronologia e
  Configura, con l'elenco delle sessioni, «Aggiungi sessione» e due settimane a quadratini; il calendario grande resta
  in Cronologia; in basso una sola riga +1 e «Inizia»; barra delle schede da 40 px; «per un altro giorno» passa dal
  giorno scelto in Cronologia). Foglio di correzione/aggiunta e creatore **approvati così**: Annulla e Salva testuali ai
  lati del titolo (niente × piccola, TEL5-5), durata con +15 min / +30 min / +1 h, ora, «Elimina sessione» solo in
  correzione («Nuova sessione» per l'aggiunta); «Come conti?» Volte / Sessioni con durata / Valori, frequenza «Libera
  (solo storico)» con Obiettivo e Serie nascosti.

## Task 6: Viste (dopo il Task 5)

Si scrive dal mockup approvato. Punti già fissi: `HabitRow` condivisa fra le teste mostra due pulsanti da almeno 44 px
sul telefono (`HomeRowsMetrics.SetTouch`) per i contatori a sessioni e resta allineata a `DayHeader`
(`HomeView.axaml.cs` oggi suppone un solo pulsante); `HabitBuilderView.axaml.cs` e `SchedulingSectionView.axaml.cs` hanno
le scelte della frequenza scritte a mano (aggiungere Free); `PhoneSheetCoordinator` (UI) apre il foglio di aggiunta
sessione dove oggi `HabitCase.Session` non ha foglio; il Dettaglio nasconde i pannelli di serie; elenco sessioni e foglio di correzione nella pagina telefono
(`PhoneHabitView`, `SheetHost`); creatore e Configura con «Libera» e «Come conti?»; chiaro e scuro.

**Test (UI.Tests):** riscrivere e riaccendere `PhoneHomeUndoAndSessionTests.Session_row_toggles_play_stop_shows_undo_toast_and_undo_restores_timer` (sospeso dopo il Task 4: toccava ▶/■ sul pulsante unico); riga a sessioni con due pulsanti e riassunto, cronometro vivo che cambia dopo un tick; riga Libera
senza «x di y»; correzione di una sessione dal foglio che aggiorna l'elenco; PNG chiaro/scuro con asserzione strutturale.

- [x] Fatto 2026-12-11 (agy Hydrogen high in due parti parallele + Claude): riga Home R1 (`SessionToggle` accanto a
  `QuickLog`, `HomeRowsMetrics.TwoCommands` per tenere la striscia allineata a `DayHeader`), «Libera» e «Come conti?»
  nel creatore e in Configura, pagina P1 (`PhoneSessionTodayView`, testa a tre cifre, riga +1/Inizia, schede a 40 px),
  foglio `PhoneSessionSheet` con +15/+30 min/+1 h; test riacceso — verifica: build verde, Presentation 1986 (6 cultura),
  UI mirati 94 su 96 (2 cultura in `HabitBuilderViewTests`), PNG guardati. Correzioni di Claude: 4 errori di build;
  riassunto della riga in forma corta `FormatSessionsCompact` («3 · 4h10», come R1: quello lungo nascondeva il nome e
  spingeva ▶ 10 px fuori dai 360); la pagina tornava a ignorare le colonne salvate (agy aveva messo Configura davanti).

## Task 7: Chiusura

Review di agy (Hydrogen xhigh) dell'intero diff del piano; correzioni; CI verde; tracker (`TEL5-1` → `fixed`, nota sulla
Libera), `ROADMAP.md`, memoria `recordum-telefono-onda5` e `recordum-counter-repeatability-rethink` (punto 2 chiuso).
Prova sul Galaxy (Alan Wake 2: +1, ▶/■, correzione, Libera) con l'autore, avvisando prima di reinstallare.

- [x] Fatto in parte 2026-12-11 (agy Hydrogen xhigh review + agy Hydrogen high correzioni + Claude): review in
  `.superpowers/sdd/2026-12-11-sessioni/review-task7-report.md` (ALTA 2, MEDIA 7, BASSA 3), corretti i punti 1–11 in
  `9c8474ec` con un test ciascuno (rosso provato su `CorrectSessionTests` e sulla chiusura del foglio); CI rossa su 3
  test che cercavano il +1 per classe, corretti in `901bc215`; tracker e ROADMAP aggiornati. Correzioni di Claude
  sopra agy: test di `ActionTodayView` montato da solo (la vista vive solo nell'anteprima del creatore), navigatore
  collegato nel test della conferma, Annulla del +1 retroattivo tenuto con testo neutro «· fatto» (agy lo toglieva
  anche dalla Home del computer). **Resta**: prova sul Galaxy con l'autore (APK firmato con la chiave del PC Windows).

---

## Parole (le scrive Claude; en / it)

| Chiave | en | it |
|---|---|---|
| `Schedule.Free` | Free (history only) | Libera (solo storico) |
| `Schedule.Free.Help` | No streak, never due. | Niente serie, mai da fare. |
| `Schedule.Free.Short` | Free | Libera |
| `Editor.HomeRow.KF.LastSeen` / `.SessionsToday` | Last time / Sessions today | Ultima volta / Sessioni di oggi |
| `Builder.Field.TimeInSessions.Hint` | Sessions already record their duration. | Le sessioni registrano già la loro durata. |
| `KeyFigure.LastSeen.Today` / `.Yesterday` / `.DaysAgo` / `.Never` | today / yesterday / {0} days ago / never | oggi / ieri / {0} giorni fa / mai |
| `Figures.LastSeen` | Last time | Ultima volta |
| `Figures.ThisWeek` | This week | Questa settimana |
| `Sessions.Count.One` / `.Many` / `.None` | 1 session / {0} sessions / no sessions | 1 sessione / {0} sessioni / nessuna sessione |
| `Sessions.AddDuration` | add duration | aggiungi durata |
| `Sessions.Edit.Title` | Edit session {0} | Correggi sessione {0} |
| `Sessions.Edit.Duration` / `.Time` / `.Delete` | Duration / Time / Delete session | Durata / Ora / Elimina sessione |
| `Sessions.Add` | Add session | Aggiungi sessione |
| `Sessions.Delete.Confirm` | Delete this session? | Eliminare questa sessione? |
| `Builder.CountHow` | How do you count? | Come conti? |
| `Builder.CountHow.Times` / `.Sessions` / `.Values` | Times / Sessions with duration / Values | Volte / Sessioni con durata / Valori |
| `Builder.SessionBrick.Name` (rinomina) | Intervals | A intervalli |
