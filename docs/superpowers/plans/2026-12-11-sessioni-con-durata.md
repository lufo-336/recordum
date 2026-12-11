# Sessioni con durata e frequenza «Libera» (TEL5-1) — piano

**Spec:** `docs/superpowers/specs/2026-12-11-sessioni-con-durata-design.md` (approvata dall'autore il 2026-12-11; §4.7 =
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
`dotnet build Recordum.slnx -p:EnableWindowsTargeting=true`, poi i test delle classi toccate in `Recordum.Data.Tests`,
`Recordum.Presentation.Tests`, `Recordum.UI.Tests`. I 6 test di builder/sessione rossi solo per cultura it-IT su questo PC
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

**Cosa.** `ScheduleType.Free` (in coda all'enum: i valori salvati sono testo, l'ordine non conta ma non si riordina).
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

**Dati alla Home.** `HomeTreeRow` aggiunge `bool IsFreeSchedule` e `long? LastCompletionMs` (ultima registrazione
dell'abitudine, qualunque giorno; per l'astinenza non serve). `HabitTreeQueryService` li valorizza nella stessa query
batch di oggi (niente query per riga: budget E9/E20, la Home con 300 righe resta sotto i 500 ms).

**Progresso e filtro.** `GroupProgress.Count` esclude le righe Libere dal denominatore «x di y» (come già fa con le
astinenze non iniziate) e `GroupProgress.IsDoneOn` non le considera "da fare"; il filtro «Fatte» (`HideCompletedToday`)
non le nasconde mai (non hanno un "fatto"). Un gruppo fatto solo di Libere mostra nessun «x di y».

**Cifra chiave.** `KeyFigureKind.LastSeen` nuovo: «oggi», «ieri», «3 giorni fa», «12 nov» (oltre 6 giorni), «mai». Per
una riga Libera la cifra chiave che oggi sarebbe `Streak` diventa `LastSeen`; le altre (`CounterTotal`, `JournalToday`,
`StateValue`, …) restano. La riga Libera non scolorisce e non segnala un giorno vuoto.

**Creatore.** `ScheduleBrickViewModel`: `Free` fra le scelte, con la riga d'aiuto «Solo storico: niente serie, mai da
fare»; è completa senza altri campi. `HabitBuilderViewModel`: con `Free` i mattoni Obiettivo (`GoalBrick.IsAvailable`) e
Serie si nascondono; se l'utente li aveva compilati e passa a Free, non entrano nel payload (ma non si azzera quello che ha
scritto finché resta nel creatore, così tornando indietro lo ritrova).

**Configura.** `HabitEditorViewModel.RefreshSectionVisibility` osserva `ScheduleType`: con Free nasconde le sezioni Serie
e Obiettivo. Un `Goal` esistente **non si cancella né si chiude**: resta nei dati e ricompare tornando a una frequenza.
La sezione Frequenza (`SchedulingSectionView` e il suo VM) offre Free.

**Testa e Dettaglio.** `ScheduleText`: «Libera» per la riga sotto il nome e per il riassunto. `HabitFiguresViewModel`: per
un'abitudine Libera la cifra "Serie" di ogni caso (`ActionAsync`, `CounterTapAsync`, `JournalAsync`, `MeasuredAsync`,
`SessionAsync`, …) è sostituita da «Ultima volta» e la percentuale sui giorni previsti (`Pct30`) da «Questa settimana»
(registrazioni nella settimana di calendario corrente, lunedì–domenica secondo `DayBoundary`). `DetailViewModel`: i
pannelli `StreakSummary` e `StreakTimeline` non compaiono per una Libera.

**Test (Presentation.Tests; i primi due li scrive Claude rossi):**
- `GroupProgressTests.Free_rows_are_not_in_the_denominator_and_never_pending`.
- `HabitFiguresViewModelTests.Free_habit_shows_last_seen_and_this_week_instead_of_streak` (cultura fissata).
- `HabitBuilderViewModelTests.Free_schedule_hides_goal_and_streak_and_drops_them_from_payload`.
- `HabitEditorViewModelTests.Switching_to_free_hides_goal_section_and_keeps_existing_goal` (il `Goal` è ancora nel
  servizio dopo il salvataggio).
- `HomeRowPresentationTests.Free_row_uses_last_seen_key_figure` + formato di «ieri»/«3 giorni fa»/data.
- Data.Tests: `HabitTreeQueryServiceTests.Free_flag_and_last_completion_are_filled` e il test di prestazioni Home
  esistente resta verde in locale.

## Task 3: Contatore a sessioni nei dati

**Composizione.** `HabitComposition` aggiunge `bool Sessions` (contatore a sessioni = contatore nudo + cronometro
integrato). `HabitCompositionRules`: `Sessions` implica `CountsOccurrences`; con `Sessions` `CanAddField` ammette
`Quantity` e `Scale` (campi aggiuntivi, es. "capitolo") ma **non** `Time` né `Text`; `ResolveType` resta `Counter`. Il
contatore nudo senza `Sessions` resta senza campi come oggi.

**Sessioni come registrazioni.** Una sessione è una `Completion`; la durata è `DurationSeconds` (null per un +1).
- `ICompletionService.CorrectSessionAsync(Guid completionId, int? durationSeconds, DateTime? newLocalTime, CancellationToken)`:
  - durata: imposta `DurationSeconds`; se la sessione era cronometrata (`StartedAtMs` valorizzato) ricalcola `EndedAt` =
    inizio + durata (pause comprese già sottratte: la durata è quella netta, `EndedAt` diventa inizio + durata);
  - ora: per una cronometrata **trasla** inizio, fine e `CompletedAt` dello stesso scarto (durata invariata); per una
    a mano sposta solo `CompletedAt`. L'ora resta dentro lo stesso giorno di `DayBoundary` della registrazione: se cade
    fuori, errore di validazione (l'interfaccia non lo permette, il servizio si difende).
  - Passa da `UpdateAsync` esistente (interceptor dei timestamp, trigger di sync).
- `DailyMagnitude` aggiunge `long Seconds` (somma di `DurationSeconds` del giorno; 0 se nessuna). `GetDailyMagnitudeAsync`
  continua a dare in `Magnitude` il conteggio per i contatori nudi, così il cerchio del calendario mostra il numero di
  sessioni; la tinta per i contatori a sessioni usa `Seconds` con passo minimo 1 se c'è almeno una registrazione.
- `HabitTreeQueryService`: `HasSessionTimer` vale per ogni contatore con cronometro integrato a sessioni (anche con campi:
  oggi richiede zero metriche). `HomeTreeRow` aggiunge `int TodaySessionCount`, `long TodaySessionSeconds`,
  `long? SessionTimerStartedAtMs`, `long SessionTimerPausedMs` (per il cronometro vivo sulla riga).

**Test (Data.Tests; i due di `CorrectSessionAsync` li scrive Claude rossi):**
- `CorrectSessionTests.Changing_duration_of_timed_session_moves_end_not_start`.
- `CorrectSessionTests.Changing_time_of_timed_session_shifts_whole_interval`.
- `CorrectSessionTests.Time_outside_the_record_day_is_rejected` (con un reset non a mezzanotte).
- `HabitCompositionRulesTests` per `Sessions` (campi ammessi e negati).
- `CompletionServiceTests.Daily_magnitude_carries_seconds`.
- `HabitTreeQueryServiceTests.Session_counter_with_extra_field_has_session_timer_and_today_totals`.

## Task 4: Contatore a sessioni in Presentation

**Azioni rapide.** Oggi `CounterQuickActionHandler` con `SessionTimerFromHome` fa solo il toggle del cronometro. Separare:
l'azione «+1» registra sempre una sessione senza durata (con il suo `CompletionUndoToken`); l'azione «cronometro» fa
▶/■ (comportamento di oggi, compreso Annulla dopo ■). Da un giorno diverso da oggi: +1 retroattivo a `NoonOf(giorno)`,
cronometro → `OpenSheetOrScreen` come oggi. Con un campo **obbligatorio** il +1 apre il foglio; senza obbligatori
registra subito. Il nome dell'entrata nuova del gestore (metodo o parametro) lo decide il costruttore; il chiamante Home
e `PhoneSheetCoordinator` vanno allineati.

**Riga Home.** `HomeRowViewModel`: due comandi (`QuickLogCommand` resta il +1; nuovo `SessionToggleCommand` per ▶/■),
`QuickLogGlyph` non fa più il toggle per i contatori a sessioni. Riassunto `KeyFigureKind.SessionsToday`: «3 sessioni ·
4 h 10 min» (o «1 sessione», «nessuna sessione»); col cronometro acceso «● 0:42:17» che ticchetta come
`IsResistanceClock` in `HomeViewModel` (stesso timer, non uno per riga), calcolato da `SessionTimerStartedAtMs` meno le
pause.

**Pagina dell'abitudine.** `SessionListViewModel` (nuovo, in `HabitScreen/Sessions/`): le sessioni del giorno scelto,
numerate in ordine di ora, ognuna con orario (intervallo «14:05–16:20» se cronometrata, ora singola altrimenti), durata
formattata «2:15» o `NeedsDuration = true`; totale «3 sessioni · 4 h 10». `SessionEditViewModel` (nuovo): Durata
(ore:minuti), Ora, `SaveCommand` (chiama `CorrectSessionAsync`), `DeleteCommand` (passa dalla conferma
`IConfirmationDialog` e da `DeleteAsync`), `AddCommand` per «Aggiungi sessione» (nuova `Completion` nel giorno scelto con
durata facoltativa). Si ricarica sugli eventi del bus come le altre liste della pagina. `HabitFiguresViewModel.SessionAsync`
legge solo `DurationSeconds` per le abitudini del modello nuovo (il ripiego sul primo campo tempo resta per le vecchie).

**Creatore.** Nel contatore la domanda «Come conti?» con *Volte*, *Sessioni con durata*, *Valori* (il VM espone l'enum e
mappa su `CountsOccurrences`/`Sessions`/campi). *Sessioni con durata* accende il cronometro integrato in modo
`Stopwatch`. Il mattone «Sessione» di oggi (timer a segmenti, `SessionBrickViewModel`) cambia **solo le stringhe** in
«A intervalli» (chiavi nuove, tabella Parole); i nomi tecnici restano.

**Test (Presentation.Tests; i primi due li scrive Claude rossi):**
- `CounterQuickActionHandlerTests.Plus_one_on_session_counter_records_without_duration_even_with_timer`.
- `HomeRowViewModelTests.Session_row_summary_and_live_clock` (orologio finto, 3 sessioni, poi cronometro acceso).
- `SessionListViewModelTests` (ordine, intervallo vs ora, `NeedsDuration`, totale).
- `SessionEditViewModelTests` (salva durata, sposta ora, elimina con conferma, aggiungi).
- `HabitBuilderViewModelTests.Sessions_choice_builds_counter_with_stopwatch_and_no_time_field`.
- `BuilderTemplateParityTests` verdi.

## Task 5: Mockup e decisione dell'autore (Claude, niente codice)

Mockup a 360 px (companion o PNG inviato) di: riga Home a sessioni con due azioni (spenta e col cronometro acceso),
riga Libera, elenco sessioni nella pagina, foglio «Correggi sessione», scelta «Come conti?» e frequenza «Libera» nel
creatore. Vanno insieme a TEL5-2/3/5 del Task 11 dell'onda 5 (barra in basso, pagina meno carica, aggiunta manuale): un
solo giro di mockup. Il Task 6 parte solo con la scelta dell'autore scritta qui sotto.

## Task 6: Viste (dopo il Task 5)

Si scrive dal mockup approvato. Punti già fissi: `HabitRow` condivisa fra le teste mostra due pulsanti da almeno 44 px
sul telefono (`HomeRowsMetrics.SetTouch`) per i contatori a sessioni e resta allineata a `DayHeader`
(`HomeView.axaml.cs` oggi suppone un solo pulsante); elenco sessioni e foglio di correzione nella pagina telefono
(`PhoneHabitView`, `SheetHost`); creatore e Configura con «Libera» e «Come conti?»; chiaro e scuro.

**Test (UI.Tests):** riga a sessioni con due pulsanti e riassunto, cronometro vivo che cambia dopo un tick; riga Libera
senza «x di y»; correzione di una sessione dal foglio che aggiorna l'elenco; PNG chiaro/scuro con asserzione strutturale.

## Task 7: Chiusura

Review di agy (Hydrogen xhigh) dell'intero diff del piano; correzioni; CI verde; tracker (`TEL5-1` → `fixed`, nota sulla
Libera), `ROADMAP.md`, memoria `recordum-telefono-onda5` e `recordum-counter-repeatability-rethink` (punto 2 chiuso).
Prova sul Galaxy (Alan Wake 2: +1, ▶/■, correzione, Libera) con l'autore, avvisando prima di reinstallare.

---

## Parole (le scrive Claude; en / it)

| Chiave | en | it |
|---|---|---|
| `Schedule.Free` | Free (history only) | Libera (solo storico) |
| `Schedule.Free.Help` | No streak, never due. | Niente serie, mai da fare. |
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
