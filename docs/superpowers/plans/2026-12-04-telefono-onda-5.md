# Onda 5 — registrare tutto dal telefono: piano

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or
> superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** ogni riga del manifesto di `docs/DOGFOODING.md` si registra dal telefono sull'APK `io.github.lufo336.recordum`: i
cinque tipi dai fogli dal basso (e sulla Home per chi non chiede valori, con "Annulla" per 5 s), il diario in un `TextBox`
serif con la barra e i `#tag`, la fotocamera nella Galleria senza permesso `CAMERA`, la notifica fissa del timer, e il
backup automatico in una cartella del selettore di sistema.

**Architecture:** si costruisce sopra la cornice e la sequenza d'avvio dell'onda 4 (`PhoneShell`, `SheetHost`,
`PhoneNavigator`, `PhoneHabitView`, `KeyboardInsetTracker`, `PhoneStartupHost`). "Backup ora" (`PhoneBackupSaveFileDialog`,
`PhoneBackupPage`), il ripristino (`PhoneOpenFileDialog`, `PhoneRestorePage`) e il raddrizzamento EXIF
(`SkiaPhotoImporter.ApplyOrigin`) sono già fatti e non si ripetono. `IQuickActionHandler` restituisce un risultato ricco
col token di annullamento; `IAbstinenceService` accetta istanti precisi e restituisce l'id del periodo creato;
`IActiveTimerService` aggiunge il ripristino dallo snapshot per l'Annulla dopo `■`; i fogli per tipo vivono in un
coordinatore unico chiamato sia dalla Home sia dal comando in basso di `PhoneHabitView`; tre astrazioni nuove (o messe per
testa) portano fotocamera (`ICameraCapture`), cartelle SAF (`IExternalFolderStore`, riusabile per il futuro `ISyncFileStore`)
e appunti (`IClipboard` su Android), mentre la notifica del timer vive tutta nella testa Android guidata dal database e
dagli eventi del bus.

**Tech Stack:** .NET 10, Avalonia 12.1.2 (`Avalonia.Android` 12.1.2, `TabbedPage`/`NavigationPage`/`ContentPage`,
`SheetHost`), EF Core 10, SQLite3MC, xunit v3 headless, .NET for Android (`minSdk` 30, `targetSdk` 36), API di sistema
Android (`MediaStore`, `NotificationManager`, `DocumentsContract` / Storage Access Framework, `ClipboardManager`).

**Spec:** `docs/superpowers/specs/2026-11-24-telefono-onde-4-5-design.md` (§2, decisioni T7–T8 al §5, §9.3–§9.6, **§10**,
§11, §14, §17, §18). Mockup: `docs/design/2026-11-24-telefono-onde-4-5/fogli.html`,
`docs/design/2026-11-10-telefono-mockups/cornice.html`. Sonde: `docs/design/2026-11-24-telefono-sonde.md` (§3–§4),
`docs/design/2026-11-22-saf-drive-probe.md`. Manifesto: `docs/DOGFOODING.md`. Checklist: `docs/CHECKLIST.md` §5.

**Branch:** `telefono-onda5` (da `telefono-onda4`, o da `main` se l'onda 4 è già unita).

## Global Constraints

- `Recordum.Presentation`, `.Core`, `.Data`, `.Plugins*` e `Recordum.UI` restano `net10.0`: nessun `-windows`, nessun
  `-android` (`PlatformNeutralityTests` e `NoWpfReferenceTests`).
- Ogni astrazione di host nuova o spostata per testa (`ICameraCapture`, `IExternalFolderStore`, `IFolderPicker`,
  `IClipboard`): implementazione Desktop + Android (o segnaposto Desktop solo dove la funzione è nascosta per contratto),
  doppi headless dedicati nell'harness dei test telefono (`tests/Recordum.UI.Tests/Fixtures/PhoneTestDoubles.cs`), test DI
  per ciascuna testa e guardia in `PhoneShellServicesTests` su `AndroidHead.cs` (nessun `Null*` in `AddRecordumPhoneShell()`
  maschera un servizio obbligatorio sul telefono).
- Stringhe solo in `Strings.resx` + `Strings.it.resx` + `Strings.Designer.cs` (a mano via shell; l'hook blocca Edit/Write su
  `*.Designer.cs`). Tutte le chiavi nuove stanno nella tabella "Parole" in fondo; mai dare `.resx` né `*.Designer.cs` ad
  agy (`2026-11-27-telefono-onda-4-passaggio.md`). Rispettare `GlossaryGuardTests` (`docs/GLOSSARY.md`).
- Versioni esatte in `Directory.Packages.props`. **Nessun pacchetto NuGet nuovo** e nessun AndroidX aggiunto a mano.
- `TreatWarningsAsErrors` resta globale anche su `Recordum.Android`; ogni `NoWarn` ha un commento col perché.
- Manifest Android (`scripts/android/check-manifest.sh`): `package` `io.github.lufo336.recordum`, `minSdk` 30, **nessun**
  `INTERNET`, **nessun** `CAMERA`, `android:allowBackup="false"`, aggiunto solo `POST_NOTIFICATIONS` (e `<queries>` per
  `ACTION_IMAGE_CAPTURE`).
- Tempo solo da `IClock`; giorni solo da `DayBoundary`; chiavi solo da `CipherPragmas`; file temporanei in chiaro solo in
  `TempDirectory` distrutti con `SecureWipe` in `finally` e spazzati all'avvio. Nessun cambio allo schema di `SyncCatalog`
  (`unisci` congelato): usare i trigger `trg_sync_del_*` esistenti per ogni Annulla.
- Avalonia: `InitializeComponent()`, `x:DataType` su ogni vista e template, `[AvaloniaFact]`, `RunJobs()` +
  `ForceRenderTimerTick()` dopo un'azione, larghezza telefono nei test **360 × 780**, chiaro e scuro, con un'asserzione
  strutturale per ogni PNG.
- Test mirati: su Windows/Linux `dotnet test … -- --filter-class` è ignorato da vstest — lanciare l'eseguibile
  (`tests/.../Recordum.*.Tests -class <Namespace.Classe>`). Ogni test di regressione va provato rosso prima del verde.
- Build Linux/Windows: su VM con poca RAM `dotnet build-server shutdown` prima della publish Android con
  `UseSharedCompilation=false MSBUILDDISABLENODEREUSE=1 DOTNET_CLI_USE_MSBUILD_SERVER=0`; in `install-phone.sh`/`.ps1` build
  Release pulita (`dotnet clean -c Release`) firmata con la chiave del dogfooding, preceduta da "Backup ora". Mai
  `adb uninstall`. Sul Galaxy solo intent e tocchi a mano dell'autore, mai tocchi adb a coordinate.

## Review Focus

1. **Annulla dopo `■` e cronometro con pause + lapide dell'unione:** fermare una sessione che aveva pause accumulate
   (`AccumulatedPausedMs > 0`) e poi premere "Annulla" entro 5 s → la `Completion` sparisce passando da `DeleteAsync`
   (trigger `trg_sync_del_completions` → `sync_tombstone`) **e** `active_timer` torna con l'originale `StartedAtMs`,
   `AccumulatedPausedMs` e `PausedAtMs` senza azzerare il tempo trascorso. Test nel Task 1
   (`UndoStopSessionRestoresTimerAndTombstoneTests`).
2. **Morte del processo Android mentre la fotocamera è aperta (Sonda 4):** la riga `MediaStore` creata senza `IS_PENDING`
   resta orfana se l'utente annulla o il sistema uccide Recordum; l'URI persistito su disco in `FilesDir` sopravvive al
   kill e allo sweep d'avvio toglie le righe a 0 byte ma lascia intatte le foto già scritte nella Galleria (`> 0` byte). Test
   nel Task 5 (`PendingCameraCaptureStoreTests`) + prova sul Galaxy.
3. **Notifica del timer toccata a processo ucciso e dietro il velo di sicurezza (Sonda 3):** l'abitudine arriva in
   `OnNewIntent` (l'`OnCreate` salvato non ce l'ha), mentre lo sblocco / `LockOverlay` può essere chiuso davanti → il router
   attende sia `MainReady` sia `!IsLocked` prima di spingere `PhoneHabitPage` e non lascia intent pendenti dopo una rotazione.
   Test nel Task 8 (`NotificationNavigationRouterTests`) + prova sul Galaxy (`am kill`, `am force-stop`).
4. **Diario sul telefono (`TextBox`), autocorrezione e tastiera sopra barra e `#tag`:** un binding circolare che riscrive
   `TextBox.Text` durante la digitazione resetta il compositore IME Android; in `PhoneDiaryPage` i tasti scrivono verso
   `ActiveText` senza riscrittura riflessa, la bozza `diary.draft.<id>` si salva a ogni modifica, e i `#tag` da dito +
   la barra stanno sopra `InputPane.OccludedRect`. Test nel Task 7 (`PhoneDiaryPageTests`).
5. **Backup automatico in una cartella SAF + ripristino + guardie `AndroidHead`:** un errore durante la consegna nel
   selettore cancella la copia temporanea con `SecureWipe` e non scrive `backup_log`; la ritenzione cancella per nome nel
   selettore; il ripristino di un `.recbak` del computer conserva `backup.auto.path` e `HomeRows` del telefono; e nessuna
   astrazione di host resta senza registrazione esplicita in `AndroidHead.cs`. Test nei Task 9 e 10
   (`AutoBackupExternalStoreTests`, `PhoneShellServicesTests`).

---

### Task 1: Esito ricco delle azioni rapide (`QuickActionResult`), `StartAsync` con id, `LapseAsync` ad istante e `RestoreAsync` del timer

- [x] Fatto 2026-12-04 (Claude): Core/Data/Presentation come sotto, con tre deviazioni decise in esecuzione —
  (1) **interruttore spento = computer di oggi**: una sessione senza campi conta uno (oggi il computer fa +1, non apre la
  scheda come diceva lo Step 1); (2) **nessuna proprietà nuova su `IAppHead`**: il default spento lo registra
  `AddRecordumCore` con `TryAddSingleton`, l'acceso `AddRecordumPhoneShell` (la cornice del telefono è solo Android; per
  accenderlo sul computer basta registrarlo in `AddRecordumDesktopShell`); (3) `QuickActionResult(Kind, Undo, TodayCount,
  DurationSeconds)` con `Handled` **calcolato** (`Kind != OpenSheetOrScreen`) e un `Kind` in più, `Declined` (spunta
  già fatta e conferma rifiutata: niente cambia, niente si apre). `TimerStopResult.Completion.Id` è valorizzato. Test:
  `UndoStopSessionRestoresTimerAndTombstoneTests`, `AbstinenceInstantLapseTests`, `HabitTreeSessionFlagsTests`,
  `QuickActionResultTests`, `CoreCompositionTests`, `PhoneShellServicesTests` — rosso provato rompendo il codice; suite
  Presentation (1832) e Data (1019) verdi, testa Android compila.

**Livello:** Sonnet (Claude — tocca Core, Data, trigger `sync_tombstone` e firme condivise; mai Haiku né agy).
**Fermarsi e salire:** con `QuickActionOptions.SessionTimerFromHome == false` (computer) `CounterQuickActionHandler` cambia
semantica sul computer, `AbstinenceService` o `ActiveTimerService` rompe un contratto esistente, oppure la cancellazione da
Annulla salta i trigger dell'unione.

**Files:**
- Create: `src/Recordum.Presentation/ViewModels/Quick/QuickActionResult.cs` (**nuovo**)
- Create: `src/Recordum.Presentation/ViewModels/Quick/QuickActionOptions.cs` (**nuovo** — `SessionTimerFromHome`)
- Create: `src/Recordum.Core/Abstractions/Services/ActiveTimerSnapshot.cs` (**nuovo**)
- Modify: `src/Recordum.Presentation/ViewModels/Quick/IQuickActionHandler.cs`,
  `ActionQuickActionHandler.cs`, `CounterQuickActionHandler.cs`, `AbstinenceQuickActionHandler.cs`,
  `OpenScreenQuickActionHandler.cs`
- Modify: `src/Recordum.Presentation/Bootstrap/RecordumServiceCollectionExtensions.cs` (registra `QuickActionOptions()`
  default `false`), `src/Recordum.UI/Bootstrap/IAppHead.cs` (`bool SessionQuickActionOnHome { get; }`),
  `src/Recordum.UI/Bootstrap/AppComposition.cs` (`AddHeadDependentServices` registra `new QuickActionOptions(head.SessionQuickActionOnHome)`),
  `src/Recordum.Desktop/DesktopHead.cs` (`false`), `src/Recordum.Android/AndroidHead.cs` (`true`),
  `src/Recordum.UI/Phone/PhoneShellServices.cs` (`new QuickActionOptions(true)`), `tests/Recordum.UI.Tests/Fixtures/FakeAppHead.cs`
- Modify: `src/Recordum.Core/Abstractions/Services/IAbstinenceService.cs`,
  `src/Recordum.Data/Services/AbstinenceService.cs`
- Modify: `src/Recordum.Core/Abstractions/Services/IActiveTimerService.cs`,
  `src/Recordum.Data/Services/ActiveTimerService.cs`
- Modify: `src/Recordum.Core/Abstractions/Services/Dtos/HomeTreeRow.cs`,
  `src/Recordum.Data/Services/Queries/HabitTreeQueryService.cs`
- Test: `tests/Recordum.Data.Tests/Services/UndoStopSessionRestoresTimerAndTombstoneTests.cs` (**nuovo**),
  `tests/Recordum.Data.Tests/Services/AbstinenceInstantLapseTests.cs` (**nuovo**), aggiornamenti ai test di
  `QuickActionHandler` (con caso "parametro muto" su `SessionTimerFromHome`) e `HabitTreeQueryService`

**Interfaces — Consumes / Produces:**

```csharp
namespace Recordum.Presentation.ViewModels.Quick;

public sealed record QuickActionOptions(bool SessionTimerFromHome = false); // nuovo: acceso da AndroidHead/PhoneShellServices, spento su Desktop finché Domanda 7 resta aperta

public enum QuickActionOutcomeKind // nuovo
{
    OpenSheetOrScreen,
    Checked,
    Unchecked,
    CounterIncremented,
    SessionStarted,
    SessionStopped,
    AbstinenceStarted,
}

public abstract record QuickActionUndoToken(Guid HabitNodeId); // nuovo
public sealed record CompletionUndoToken(Guid HabitNodeId, Guid CompletionId,
    Recordum.Core.Abstractions.Services.ActiveTimerSnapshot? StoppedTimer = null)
    : QuickActionUndoToken(HabitNodeId); // nuovo
public sealed record AbstinenceStartUndoToken(Guid HabitNodeId, Guid PeriodId)
    : QuickActionUndoToken(HabitNodeId); // nuovo

public sealed record QuickActionResult( // nuovo: TodayCount e DurationSeconds evitano di rileggere la Home asincrona per il toast
    bool Handled, QuickActionOutcomeKind Kind, QuickActionUndoToken? Undo = null,
    int? TodayCount = null, int? DurationSeconds = null);

public interface IQuickActionHandler
{
    HabitType HabitType { get; }
    ValueTask<QuickActionResult> ExecuteAsync(Guid habitNodeId, DateOnly? day, CancellationToken ct = default);
}
```

```csharp
namespace Recordum.Core.Abstractions.Services;

public sealed record ActiveTimerSnapshot( // nuovo: dati per rimettere active_timer com'era prima di Stop
    Guid HabitNodeId, TimerMode TimerMode, long StartedAtMs, int? SegmentIndex,
    long? PausedAtMs, long AccumulatedPausedMs);

public sealed record TimerStopResult(Completion Completion, ActiveTimerSnapshot PreviousTimer, int DurationSeconds); // nuovo

// IAbstinenceService (modifiche mirate: compatibile con await esistenti, più istante preciso)
Task<Guid?> StartAsync(Guid habitNodeId, CancellationToken ct = default); // null se già in corso
Task LapseAsync(Guid habitNodeId, DateOnly? day = null, CancellationToken ct = default);
Task LapseAtAsync(Guid habitNodeId, DateTimeOffset at, CancellationToken ct = default); // nuovo

// IActiveTimerService (aggiunte per Annulla su Session Stop)
ValueTask<TimerStopResult> StopWithSnapshotAsync(Guid habitNodeId, CancellationToken ct = default); // nuovo
ValueTask<ActiveTimer> RestoreAsync(ActiveTimerSnapshot snapshot, CancellationToken ct = default); // nuovo

// HomeTreeRow (campi opzionali con default in coda)
bool HasSessionTimer = false, bool IsSessionTimerRunning = false
```

**Decisioni:**
- `IQuickActionHandler.ExecuteAsync` restituisce `QuickActionResult` col token dell'entità appena creata (§10.1) più
  `TodayCount` (per `+1`) o `DurationSeconds` (per `■`): l'Annulla conosce l'id esatto da togliere e ha subito i dati del
  toast senza aspettare il ricaricamento asincrono della Home.
- `QuickActionOptions.SessionTimerFromHome` disaccoppia la risposta alla Domanda 7: finché è `false` su `DesktopHead`, il
  computer resta invariato; se l'autore sceglie ▶/■ anche sul computer basterà girare `DesktopHead.SessionQuickActionOnHome`.
- Le note opzionali della ricaduta non aggiungono una colonna a `abstinence_periods` (`SyncCatalog` congelato per `unisci`):
  si salvano nel `PhoneRelapseSheet` tramite `INoteService.CreateAsync` come `NoteCategory.Veloce` ancorata al giorno.
- `HabitTreeQueryService` legge `MetricDefinitions`, `HabitConfig` e `ActiveTimers` nella stessa query in blocco della Home,
  senza query per riga: `HasSessionTimer` è vero solo quando `metricCount == 0 && HasIntegratedTimer && TimerMode is not null`
  (un contatore con metriche e timer come `Allenamento` apre il foglio a serie e non mostra ▶/■ sulla riga).

- [ ] **Step 1: test rossi** (`UndoStopSessionRestoresTimerAndTombstoneTests`, Review Focus 1): avviare una sessione alle `t0`,
  mettere in pausa 5 min, riprendere, fermare con `StopWithSnapshotAsync` → `Completion` salvata con `DurationSeconds`,
  `ActiveTimer` rimosso; chiamare `ICompletionService.DeleteAsync(completion.Id)` + `IActiveTimerService.RestoreAsync(result.PreviousTimer)`:
  asserire che `sync_tombstone` contenga `completion.Id`, che `Completions` sia vuota, e che `ActiveTimer` abbia ancora
  `StartedAtMs == t0`, `AccumulatedPausedMs == 300_000` e durata attiva invariata (non ripartita da zero); verificare anche
  il caso "era in pausa al momento di `■`" (`PausedAtMs` conservato) e il rifiuto `TimerAlreadyActiveException` se nel
  frattempo un altro timer è partito. `AbstinenceInstantLapseTests`: `StartAsync` torna il `Guid` creato (o `null` al secondo
  tentativo), `LapseAtAsync` chiude al millisecondo esatto, lancia `ArgumentOutOfRangeException` sul futuro e
  `AbstinenceLapseBeforeStartException` prima di `StartedAtMs`. In `QuickActionHandlerTests`: test del "parametro muto" su
  `SessionTimerFromHome` (`false` → `OpenSheetOrScreen` per Sessione; `true` → `▶/■` per ogni `TimerMode` non null su
  `day == null` o `day == today`, `OpenSheetOrScreen` su `day != today` senza fermare il timer di oggi, e `OpenSheetOrScreen`
  per `Allenamento` che ha metriche + timer). Rosso provato prima del codice.
- [ ] **Step 2:** implementare `QuickActionResult` e `QuickActionOptions`, cablare `IAppHead.SessionQuickActionOnHome`,
  aggiornare `ActionQuickActionHandler` (`CompletionUndoToken` su nuova spunta; `Unchecked` senza token), `CounterQuickActionHandler`
  nell'ordine esatto: (1) se `metrics.ListByHabitAsync` ha `Count > 0` → `OpenSheetOrScreen` (`Allenamento`, `Lettura`,
  `Evacuazioni`), (2) se `cfg?.HasIntegratedTimer == true && cfg.TimerMode is not null` (ogni `HabitCase.Session`): se
  `!options.SessionTimerFromHome` → `OpenSheetOrScreen`; altrimenti risolve `boundary`/`today` e se `day is { } d && d != today` →
  `OpenSheetOrScreen`; altrimenti se timer attivo → `StopWithSnapshotAsync` + `SessionStopped` + `DurationSeconds`; altrimenti →
  `StartAsync(habitNodeId, cfg.TimerMode.Value, ct)` + `SessionStarted`; (3) altrimenti (0 metriche, non sessione) → `+1` +
  `CounterIncremented` + `CompletionUndoToken` + `TodayCount`; aggiornare `AbstinenceQuickActionHandler` e `OpenScreenQuickActionHandler`.
- [ ] **Step 3:** aggiornare `AbstinenceService`, `ActiveTimerService`, `HabitTreeQueryService` e tutti i chiamanti/test
  esistenti in Presentation (`QuickActionHandlerTests`, `HomeRowViewModelTests`). Eseguire `Recordum.Data.Tests` e
  `Recordum.Presentation.Tests` → tutti verdi.
- [ ] **Step 4:** commit `feat(core,data): QuickActionResult con token Annulla, LapseAtAsync e RestoreAsync del timer`.

---

### Task 2: Sessione (`▶` / `■`) e barra "Annulla" per 5 s dalla Home e dalla striscia del timer

- [x] Fatto 2026-12-06 (Claude + agy): Presentation e stringhe Claude, `UndoToastViewModel`, `PhoneUndoToast`, cornice e
  test UI agy; Presentation 1861 verdi, `PhoneHomeUndoAndSessionTests` 6/6, `PhoneShellTests` e `PhoneShellServicesTests`
  verdi, PNG chiaro/scuro guardati. Deviazioni:
  - l'icona della riga è un'intenzione (`QuickLogGlyph`) e non più il tipo: `QuickLogIconConverter` la traduce in Lucide;
  - **corsa trovata dal test UI**: la registrazione pubblica `CompletionRecorded`, la Home si ricarica e stacca le righe
    prima che il tocco finisca, e l'esito (quindi l'Annulla) si perdeva. `DetachRows` non stacca più
    `QuickActionExecuted`; `OnRowQuickActionExecuted` ignora la Home buttata e non apre niente da una riga buttata
    (test `The_undo_is_announced_even_when_the_recording_reloads_the_list_first`);
  - `PhoneUndoToast` ha `FallbackValue=False`: la vista di una cornice buttata (DataContext null) non si mostra;
  - review del Task 1 (BASSA): `StartAsync`/`RestoreAsync` non leggono più "c'è già un timer?" prima di inserire;
    l'indice unico violato (2067) diventa `TimerAlreadyActiveException`.
  - review del Task 2 (agy, MEDIA + BASSA, entrambe vere): Annulla dopo ■ rimette prima il timer e poi cancella la
    sessione (se un timer è ripartito la sessione resta); su un giorno passato la riga di una sessione mostra il +.

**Livello:** Sonnet (Claude per `HomeViewModel`, `TimerStatusBarViewModel`, `QuickLogIconConverter` e test rossi; **agy** per
`UndoToastViewModel` e vista/animazione discreta della barra in `PhoneShell`).
**Fermarsi e salire:** con `SessionTimerFromHome == false` (computer) la riga Home mostra `▶/■` al posto di `+` o avvia una
sessione contro Domanda 7, oppure il timer di 5 s perde riferimento a `PhoneShell` dopo `RebuildShell`.

**Files:**
- Create: `src/Recordum.Presentation/ViewModels/Home/UndoToastViewModel.cs` (**nuovo**)
- Create: `src/Recordum.UI/Phone/PhoneUndoToast.axaml(.cs)` (**nuovo**)
- Modify: `src/Recordum.Presentation/ViewModels/HomeRowViewModel.cs` (`HasSessionTimer`, `ShowSessionQuickIcon` guidato da
  `QuickActionOptions.SessionTimerFromHome`, `IsSessionTimerRunning`, `QuickActionExecutedEventArgs` con `QuickActionResult`,
  refresh stato sessione)
- Modify: `src/Recordum.Presentation/ViewModels/HomeViewModel.cs` (accetta `QuickActionOptions?`, `Subscribe` anche a
  `WellKnownEvents.TimerStarted` e `WellKnownEvents.TimerStopped`; `RecordRequestedFor` solo su `Kind == OpenSheetOrScreen`;
  evento/esposizione dell'ultimo `QuickActionResult` annullabile con `HabitName`)
- Modify: `src/Recordum.Presentation/ViewModels/Timer/ActiveTimerRowViewModel.cs` e
  `src/Recordum.Presentation/ViewModels/Timer/TimerStatusBarViewModel.cs` (`StopAsync` chiama `StopWithSnapshotAsync` e
  alza `SessionStopped` con `HabitNodeId`, `HabitName`, `TimerStopResult` — sul computer l'evento resta ignorato)
- Modify: `src/Recordum.UI/Converters/QuickLogIconConverter.cs` (o `QuickLogSessionIconConverter` + binding in
  `src/Recordum.UI/Views/Rows/HabitRow.axaml`: `Icon.Play` / `Icon.Square` solo quando `ShowSessionQuickIcon`)
- Modify: `src/Recordum.UI/Phone/PhoneShell.axaml(.cs)` (integra `PhoneUndoToast` sopra la barra in basso e sopra
  `_timerBar`, ascolta sia la Home sia `_timer.SessionStopped` per mostrare Annulla 5 s anche dopo `■` dalla striscia del
  timer, svuota/rilascia su `Dispose`)
- Test: `tests/Recordum.Presentation.Tests/ViewModels/UndoToastViewModelTests.cs` (**nuovo**),
  `tests/Recordum.UI.Tests/Phone/PhoneHomeUndoAndSessionTests.cs` (**nuovo**, con PNG 360×780)

**Interfaces — Consumes / Produces:**

```csharp
namespace Recordum.Presentation.ViewModels.Home;

public sealed partial class UndoToastViewModel : ObservableObject, IDisposable // nuovo
{
    public UndoToastViewModel(
        ICompletionService completions, IAbstinenceService abstinence,
        IActiveTimerService timers, IClock clock, ITickSourceFactory? ticks = null);

    public static readonly TimeSpan Duration = TimeSpan.FromSeconds(5);
    public bool IsVisible { get; }
    public string Message { get; }
    public bool IsUndoing { get; }

    public void Show(string habitName, QuickActionResult result, string summaryText);
    public void Dismiss();
    public IAsyncRelayCommand UndoCommand { get; }
}
```

```csharp
namespace Recordum.Presentation.ViewModels.Timer;

public sealed class SessionStoppedEventArgs(Guid habitNodeId, string habitName, TimerStopResult stop) : EventArgs // nuovo
{
    public Guid HabitNodeId { get; } = habitNodeId;
    public string HabitName { get; } = habitName;
    public TimerStopResult Stop { get; } = stop;
}
```

**Decisioni:**
- `UndoToastViewModel` usa `IClock.UtcNow` e `ITickSourceFactory` (intervallo 250 ms o scadenza controllata con `IClock`), mai
  `Task.Delay`: scadenza deterministica nei test e zero perdite dopo `Dispose`.
- Testo di `fogli.html` schermo 1: per spunta (`"{0} · fatto"`), `+1` (`"{0} · {1} oggi"`, da `result.TodayCount`), `■`
  (`"{0} · {mm:ss}"`, da `result.DurationSeconds` o `TimerStopResult.DurationSeconds`) e `Inizia` astinenza
  (`"{0} · iniziata"`); toccare `▶` (avvia sessione, non registra ancora) **non** mostra Annulla (basta `■` sulla riga o
  sulla striscia del timer, come in `fogli.html` didascalia 4).
- La barra "Annulla" si disegna **solo in `PhoneShell`** (sopra la barra del timer se visibile, sopra i tab altrimenti),
  così la finestra del computer resta invariata; un secondo tocco sostituisce subito il toast precedente e azzera i 5 s.

- [ ] **Step 1: test rossi** (`UndoToastViewModelTests`): `Show` rende visibile con messaggio atteso; avanzare `FakeClock` di
  `4,9 s` → resta visibile, a `5,0 s` sparisce da solo; secondo `Show` resetta la scadenza a nuovi `5,0 s`; eseguire
  `UndoCommand` durante l'attesa disattiva il comando mentre `IsUndoing`, chiama il servizio esatto (`DeleteAsync` per spunta/`+1`,
  `DeletePeriodAsync` per `Inizia`, `DeleteAsync` + `RestoreAsync` per `■`) e nasconde il toast; errore nel servizio non
  crashia. `PhoneHomeUndoAndSessionTests`: con `SessionTimerFromHome == true` la riga Sessione mostra `Icon.Play` poi
  `Icon.Square` al tocco (`false` lascia `Icon.Plus`), striscia `TimerStatusBar` compare sopra i tab; `■` sia dalla riga Home
  sia dalla striscia `TimerStatusBar` registra e mostra `PhoneUndoToast` col tempo `mm:ss` in cima alla Home, e toccare
  Annulla ripristina il timer (PNG chiaro+scuro 360×780).
- [ ] **Step 2:** aggiornare `HomeRowViewModel`, `HomeViewModel`, `ActiveTimerRowViewModel`, `TimerStatusBarViewModel` e
  `HabitRow.axaml` / `QuickLogIconConverter`; verificare che tutti i test di `HomeViewModelTests` sul computer restino verdi.
- [ ] **Step 3:** scrivere `UndoToastViewModel` e `PhoneUndoToast`, collegare in `PhoneShell` (riattaccare/ricostruire pulito in
  `BuildShell` / `Dispose`). Verificare `PhoneHomeUndoAndSessionTests` e ispezionare i PNG `phone-home-undo-*` e
  `phone-home-session-*`.
- [ ] **Step 4:** commit `feat(phone): sessione ▶/■ sulla riga Home e toast Annulla 5 s`.

---

### Task 3: Coordinatore dei fogli (`PhoneSheetCoordinator`), foglio valore (`PhoneMeasuredSheet`) e foglio Stato (`PhoneStateSheet`)

- [x] Fatto 2026-12-06 (Claude + agy): coordinatore, riga del giorno, instradamento, larghezze, codice dei fogli e test
  Claude; aspetto dei fogli dai mockup agy. `PhoneMeasuredAndStateSheetTests` 16/16 (rossi visti prima), `PhoneHabitPageTests`,
  `PhoneShellTests`, `HabitHeadViewTests`, `HeadCommandTests`, `QuickAddViewTests`, `TimerStatusBarViewTests` verdi; PNG guardati.
  Deviazioni:
  - il foglio lo sceglie `HabitCase` (Measured / State), non il tipo del quick-add: la sessione ha un valore in secondi ma
    il suo comando è il cronometro; la serie (Task 4) e gli altri casi restano sul comando della testa;
  - `OpenForHomeRowAsync` non prende `existing`; `OpenForHabitScreenAsync` ha un `shown` per chi deve chiudere il foglio
    quando sparisce la pagina; i fogli alzano `IPhoneRecordingSheet.Recorded` e il coordinatore li chiude;
  - nella casella grande solo numeri interi/decimali; durata, scala e testo stanno nelle celle sotto (`MetricCellView`);
  - "Inizia" è uscito dalla riga del tempo di `TimerControlView`; `HorizontalAlignment` legato a `CommandAlignment` (il
    computer resta `Right`, provato); "+1" in un `DockPanel` che riempie;
  - `SaveButton` senza la classe `record` (ne imponeva il testo colorato: misurato, test reso rosso e poi verde);
  - due test vecchi di `PhoneHabitPageTests` aggiornati al foglio nuovo.
  - review del Task 3 (agy: 3 ALTA, 2 MEDIA, 1 BASSA, tutte vere; corrette con test rossi prima):
    - dalla Home si apre il foglio solo se il caso ne ha uno suo (`BuildOwnSheet`); serie, sessione su un altro giorno,
      Stato senza scaglioni aprono la pagina come prima (`OpenForHomeRowAsync` torna null);
    - le celle sotto la casella ricevono `Host` (cronometro di una durata vivo);
    - la casella grande: `SheetNumberConverter` accetta punto o virgola come decimale e nessun separatore delle
      migliaia (misurato: in it-IT "35.5" diventava **355**), più la guardia R10; **le celle `MetricCellView` del computer
      fanno ancora 35.5 → 355 in it-IT**: difetto vecchio, da decidere con l'autore; *(2026-12-09: misurato, la cella
      lo rifiutava, non lo moltiplicava; per decisione dell'autore ora usa `SheetNumberConverter` anche sul computer)*;
    - `SheetHost` usa un `DockPanel` (lo StackPanel misurava il foglio ad altezza infinita) e i fogli scorrono
      (`SheetScroll`);
    - `Brush.OnHabit` (bianco o quasi nero secondo il contrasto col colore dell'abitudine) al posto di `Brush.OnAccent`,
      che in scuro era quasi nero sul blu (3,3:1);
    - "per un altro giorno" alto 40;
  - CI: `DayDerivationGuardTests` ha voluto `PhoneSheetDayLine` nella whitelist (il DateTime del Calendar, come
    `PhoneHabitView`).

**Livello:** Sonnet (Claude per `PhoneSheetCoordinator`, cambio giorno dentro il foglio, tastiera/fuoco e fix larghezza
comandi in `SessionCommandView` / `CounterTapCommandView`; **agy** per il layout XAML di `PhoneMeasuredSheet` e `PhoneStateSheet` dai mockup).
**Fermarsi e salire:** aprire un foglio dalla Home cambia tab o spinge `PhoneHabitPage`, la larghezza dei comandi cambia sul
computer, oppure la tastiera numerica copre il pulsante di salvataggio su 360 × 780.

**Files:**
- Create: `src/Recordum.UI/Phone/PhoneSheetCoordinator.cs` (**nuovo**)
- Create: `src/Recordum.UI/Phone/PhoneMeasuredSheet.axaml(.cs)` (**nuovo**)
- Create: `src/Recordum.UI/Phone/PhoneStateSheet.axaml(.cs)` (**nuovo**, sostituisce `StateCommandView` nel foglio telefono)
- Modify: `src/Recordum.UI/Phone/PhoneShell.axaml(.cs)` (in `OnRowOpened`, con `_home.RecordRequestedFor == id` chiama
  `PhoneSheetCoordinator` con `_screens` e **resta sulla Home**, senza spingere `PhoneHabitPage`)
- Modify: `src/Recordum.UI/Phone/PhoneHabitView.axaml(.cs)` (in `OnRecordClick` usa `PhoneSheetCoordinator` con il proprio
  `HabitScreenViewModel`)
- Modify: `src/Recordum.UI/Views/HabitScreen/Head/SessionCommandView.axaml(.cs)` e
  `src/Recordum.UI/Views/HabitScreen/Head/CounterTapCommandView.axaml(.cs)` (fix larghezza comandi su telefono guidato da
  `HomeRowsMetrics.Touch` / `CommandAlignment == Stretch`, senza cambiare il layout del computer)
- Test: `tests/Recordum.UI.Tests/Phone/PhoneMeasuredAndStateSheetTests.cs` (**nuovo**, con PNG 360×780 chiaro/scuro)

**Interfaces — Consumes / Produces:**

```csharp
namespace Recordum.UI.Phone;

/// Apre in SheetHost il foglio giusto per il caso dell'abitudine. Se aperto dalla Home crea e dispone uno SubjectScreen
/// tramite ISubjectScreenFactory sul giorno della Home (restituisce true se ha registrato); se aperto da PhoneHabitPage
/// riusa lo screen già caricato.
public sealed class PhoneSheetCoordinator // nuovo
{
    public Task<bool> OpenForHomeRowAsync(
        PhoneShell shell, ISubjectScreenFactory screens,
        Guid habitNodeId, DateOnly? day, HabitScreenViewModel? existing = null);
    public Task<bool> OpenForHabitScreenAsync(SheetHost sheet, HabitScreenViewModel screen, Control themeAnchor);
}
```

**Decisioni:**
- `OpenForHomeRowAsync` usa `ISubjectScreenFactory` (sempre presente in `PhoneShell`, incapsula creazione e `Dispose` dello
  scope DI in `SubjectScreen`), non `IServiceScopeFactory` che su `PhoneShell` è opzionale.
- Il foglio **mostra sempre il giorno su cui si scrive**: "oggi" quando `SelectedDay == CurrentDay`, oppure pillola gialla di
  avviso (`Brush.Warning` / stile `.daychip` di `fogli.html`) quando `SelectedDay != CurrentDay` (sia arrivato dalla Home su un
  giorno passato, sia scelto nel foglio con "per un altro giorno").
- `"per un altro giorno"` apre dentro al foglio stesso il selettore data (`Calendar` con `DisplayDateEnd <= CurrentDay`), senza
  spingere una pagina sopra il foglio; cambiando giorno ricarica `Screen.SelectDayAsync(day)`.
- `PhoneMeasuredSheet` (`fogli.html` schermo 2): per tutti i contatori con ≥ 1 metrica (`Lettura`, `Evacuazioni` con scala),
  `HabitScreenViewModel` istanzia `CounterSeriesQuickAddViewModel` (`Series[0].Cells`), mentre `MeasuredQuickAddViewModel` è
  usato solo da `HabitType.State` (`PhoneStateSheet`). `PhoneMeasuredSheet` legge `Series[0].Cells` (e impila le eventuali
  altre celle della riga): per celle numeriche/durata (`Number`, `Duration`) mostra la casella grande in alto (`Height=56`,
  `FontFeatures="+tnum"`, `TextInputOptions.ContentType="Number"`, fuoco automatico all'apertura del foglio, suffisso unità
  dentro il riquadro); per una cella scala (`Scale`, es. Bristol 1–7) mostra gli scaglioni toccabili / slider; campo nota
  (`"Una nota per questo giorno…"`), pulsante a tutta larghezza col colore dell'abitudine (`"Registra …"`), e chiude il
  foglio solo quando `SaveAsync` termina con `ErrorMessage == null`.
- `PhoneStateSheet` (`cornice.html` schermo 2): legge `MeasuredQuickAddViewModel` (`Steps` / `Row`), scaglioni verticali alti
  ≥ 44 px con numero a sinistra ed etichetta, pieno col colore dell'abitudine per lo scaglione attivo di quel giorno; campo
  nota; un tocco sullo scaglione salva e **chiude subito il foglio** (chiude il difetto di coda dell'onda 4); con scale > 10
  scaglioni o decimali liberi ripiega sulle celle.
- **Larghezza dei comandi sul telefono (difetto onda 4):** `PhoneHabitView.axaml` imposta già `CommandAlignment="Stretch"`;
  il difetto sta in `SessionCommandView.axaml` (`HorizontalAlignment="Right"` fisso su `Timer` e `ManualButton`) e
  `CounterTapCommandView.axaml` (`StackPanel` orizzontale che non allarga `+1`). Sulle sole viste telefono (attivate da
  `HomeRowsMetrics.Touch`, già impostato da `PhoneShell`), `SessionCommandView` e `CounterTapCommandView` allargano `Timer`,
  `ManualButton` e `+1` all'intera larghezza disponibile lasciando invariato il layout del computer (`Touch == false`).

- [ ] **Step 1: test rossi** (`PhoneMeasuredAndStateSheetTests`): tocco su icona rapida di `Lettura` (Contatore misurato),
  `Evacuazioni` con scala (contatore con `MetricInputKind.Scale` su `CounterSeriesQuickAddViewModel`) e `Umore` (Stato) dalla
  Home → `Sheet.IsOpen == true` e `Today.StackDepth == 1` (nessuna `PhoneHabitPage` spinta, anche costruendo `PhoneShell`
  senza `scopes`); da `PhoneHabitView` → il pulsante in basso apre lo stesso tipo di foglio; in `PhoneMeasuredSheet`
  scrivere `"35,5"` (cultura it-IT) e nota → registra `35.5m` sul giorno mostrato e chiude il foglio; toccare `"per un altro giorno"`
  → mostra chip del giorno passato nel foglio e registra `IsRetroactive == true`; in `PhoneStateSheet` il tocco sullo scaglione
  salva con eventuale nota e chiude il foglio; verifica strutturale larghezza comandi `SessionCommandView` / `CounterTapCommandView`
  a 360 px con `Touch == true` e allineamento destro intatto con `Touch == false`; PNG chiaro+scuro 360×780 per entrambi. Rosso
  provato prima dei fogli nuovi.
- [ ] **Step 2:** implementare `PhoneSheetCoordinator` su `ISubjectScreenFactory`, sistemare `SessionCommandView` e
  `CounterTapCommandView` sotto `HomeRowsMetrics.Touch`, aggiornare `OnRecordClick` in `PhoneHabitView` e instradare
  `OnRowOpened` in `PhoneShell` quando `recording == true`.
- [ ] **Step 3:** scrivere `PhoneMeasuredSheet` (su `CounterSeriesQuickAddViewModel`, numerico + scala) e `PhoneStateSheet`
  (verifica di focus e `TextInputOptions.ContentType`), far girare `PhoneMeasuredAndStateSheetTests`, ispezionare i PNG.
- [ ] **Step 4:** commit `feat(phone): coordinatore fogli, foglio Contatore con valore e foglio Stato`.

---

### Task 4: Foglio "A serie" con serie di oggi e precompilazione (`PhoneSeriesSheet`), e foglio ricaduta (`PhoneRelapseSheet`)

- [x] Fatto 2026-12-09 (Claude; i due XAML scritti da Claude, non da agy, per chiudere in una sessione):
  - `CounterSeriesQuickAddViewModel` in modalità telefono (`CounterSeriesPhoneModeTests` 7/7) e
    `TimerControlViewModel.SessionStopped` (verificato: CI verde a 8c347974, test locale verde);
  - `AbstinenceQuickAddViewModel.LapseAtAsync(at, note)`: rifiuta futuro e istanti non dopo l'inizio con un messaggio
    (`Abstinence.Error.Future`, `.BeforeStartTime`), nota → `Note` `Veloce` sul giorno della ricaduta; `StartedAt`,
    `LocalStartedAt`, `LocalNow`, `LocalInstant(day, time)` (ora saltata dal cambio d'ora → avanti di un'ora),
    `FreeForDisplay`; 10 test nuovi, rosso provato;
  - `PhoneSeriesSheet` (tutto il caso `Series`, anche più campi non ripetibili; serie del giorno, "Aggiungi la serie N",
    "Fine"; rilegge al cambio giorno; cronometro con ■ se `TimerControl.IsActive`) e `PhoneRelapseSheet` (Adesso /
    Prima… con `Calendar` + `TimePicker` 24 h, partito su mezzogiorno del giorno della Home se non è oggi; pulsante
    `Brush.Ink`, "Annulla");
  - `IPhoneClosableSheet.CloseRequested` gestito dal coordinatore; `PhoneShell.Undo` esposto; **la barra "Annulla"
    della cornice sta sotto la velatura**: il foglio "A serie" ne ha una copia (`UndoToast`) sullo stesso ViewModel;
    `PhoneHabitView` inoltra `SessionStopped` della testa alla barra (non quando un suo foglio è aperto);
  - Home: anche `Resistance` apre il foglio; tolto `RequestLapsePrompt()` da `PhoneShell.OnRowOpened`; sulla pagina
    `AbstinenceCommandView.UseSheetForLapse` toglie il flyout e apre il foglio;
  - `PhoneSeriesAndRelapseSheetTests` 11/11 (rosso provato togliendo il caso ricaduta e `CloseRequested`), PNG
    `phone-sheet-series|abstinence-light|dark` guardati; aggiornati due test vecchi (la serie ora ha il suo foglio; per
    "caso senza foglio suo" uno Stato senza scaglioni); `DayDerivationGuardTests`: whitelist per il `Calendar` di
    "Prima…";
  - nota: un caso `Series` non ha mai un timer proprio (il timer fa il caso `Session`): il ■ nel foglio serve solo a
    un timer rimasto da una config cambiata. 6 test Presentation rossi su questo PC (builder/sessione, `Work`/`Lavoro`)
    sono di cultura it-IT e c'erano già prima: in CI sono verdi.
  - review agy (Hydrogen xhigh, 2026-12-09: 2 ALTA, 4 MEDIA, 3 BASSA, tutte vere; corrette con test rossi prima):
    - il foglio "A serie" rileggeva il giorno vecchio: ascolta `CompletionDate` del quick-add, non `SelectedDay` dello
      schermo (che cambia prima);
    - la ricaduta su un giorno della Home prima dell'inizio del periodo: il giorno parte dall'inizio (dentro i limiti
      del `Calendar`); "Prima…" senza giorno o ora dice `Sheet.Relapse.PickDayTime` invece di non fare niente;
    - `RecordNextSetAndContinueAsync` tiene `IsSaving` fino a rilettura finita; un guasto della sola rilettura non smentisce
      il salvataggio;
    - la barra "Annulla" nel foglio si accende solo dopo il suo ■ (prima mostrava quella di un'altra abitudine);
    - `LocalInstant`: misurato che `GetUtcOffset` su un'ora saltata dà già l'offset invernale (2:30 → 3:30): tolto il
      ramo `AddHours(1)`, test con un fuso a regola estiva;
    - `HasOwnSheet` senza costruire il foglio; `CompiledBinding` su `EarlierPanel`; parole inglesi allineate alla
      tabella del piano ("Add set {0}", "Set {0}", "pick day and time", messaggi d'errore);
    - dubbio aperto: `MetricCellView` a 360 px con scale o durate col cronometro di cella nel foglio "A serie" (il PNG
      prova solo intero + decimale).

**Livello:** Sonnet (Claude per ViewModel `CounterSeriesQuickAddViewModel`, `TimerControlViewModel` e validazione orario
ricaduta; **agy** per i due layout XAML `PhoneSeriesSheet` e `PhoneRelapseSheet`).
**Fermarsi e salire:** cambiare `CounterSeriesQuickAddViewModel` rompe il flusso a batch o la compilazione dei campi sul
computer (`SeriesQuickAddViewTests`), o due registrazioni consecutive a serie duplicano `CompletionValue.SeriesIndex` /
perdono la precompilazione.

**Files:**
- Create: `src/Recordum.UI/Phone/PhoneSeriesSheet.axaml(.cs)` (**nuovo**)
- Create: `src/Recordum.UI/Phone/PhoneRelapseSheet.axaml(.cs)` (**nuovo**)
- Modify: `src/Recordum.Presentation/ViewModels/HabitScreen/QuickAdd/CounterSeriesQuickAddViewModel.cs`
  (`TodayLoggedSets`, `LoadPhoneSeriesAsync()` caricato solo dove lo chiede il telefono senza alterare `LoadDayAsync()` del
  computer, `RecordNextSetAndContinueAsync()`, precompila `Series[0]` coi valori dell'ultima serie di oggi)
- Modify: `src/Recordum.Presentation/ViewModels/HabitScreen/TimerControlViewModel.cs` (`StopAsync` chiama
  `_timers.StopWithSnapshotAsync` e alza `SessionStopped` così il foglio "A serie" può mostrare "Annulla" per 5 s dopo `■`)
- Modify: `src/Recordum.Presentation/ViewModels/HabitScreen/QuickAdd/AbstinenceQuickAddViewModel.cs`
  (`LapseAtAsync(DateTimeOffset at, string? note, INoteService? ...)` oppure comando/metodo nel foglio che chiama
  `IAbstinenceService.LapseAtAsync` e `INoteService.CreateAsync` per l'eventuale nota `Veloce`)
- Modify: `src/Recordum.UI/Phone/PhoneSheetCoordinator.cs`, `PhoneHabitView.axaml(.cs)` (su telefono anche `HabitCase.Abstinence`
  in `CanLapse` apre `PhoneRelapseSheet` dal comando in basso al posto del `Flyout` desktop; collega `Screen.TimerControl.SessionStopped`
  al `PhoneUndoToast` della `PhoneShell`), `PhoneShell.axaml(.cs)` (espone `UndoToast` o metodo `ShowSessionStoppedUndo` per
  i fogli)
- Test: `tests/Recordum.Presentation.Tests/ViewModels/CounterSeriesPhoneModeTests.cs` (**nuovo**),
  `tests/Recordum.UI.Tests/Phone/PhoneSeriesAndRelapseSheetTests.cs` (**nuovo**, con PNG 360×780)

**Interfaces — Consumes / Produces:**

```csharp
namespace Recordum.Presentation.ViewModels.HabitScreen.QuickAdd;

public sealed record LoggedSeriesSummary(int Number, string SummaryText); // nuovo: "serie 1" · "10 ripetizioni · 40,0 kg"

// Aggiunte su CounterSeriesQuickAddViewModel (senza toccare SaveAsync né LoadDayAsync usati dal desktop):
public ObservableCollection<LoggedSeriesSummary> TodayLoggedSets { get; }
public int NextSetNumber => TodayLoggedSets.Count + 1;
public Task LoadPhoneSeriesAsync(CancellationToken ct = default); // chiamato solo dal telefono: carica le serie del CompletionDay e precompila Series[0]
public Task<bool> RecordNextSetAndContinueAsync(CancellationToken ct = default); // salva una serie, aggiorna TodayLoggedSets, precompila la prossima e resta aperto
```

**Decisioni:**
- **Computer invariato:** `LoadDayAsync()` e `SaveAsync()` su `CounterSeriesQuickAddViewModel` restano intatti (nessuna
  precompilazione automatica su `HabitScreenViewModel.SelectDayAsync` / `OnCompletionEvent` sul computer). Solo
  `PhoneSeriesSheet` / `PhoneSheetCoordinator` chiamano `LoadPhoneSeriesAsync()` all'apertura e al cambio giorno nel foglio.
- Modalità "una serie alla volta" sul telefono (`RecordNextSetAndContinueAsync`): ogni tocco su `"Aggiungi la serie N"` scrive
  subito una `Completion` (niente serie perse se il telefono muore fra una serie e l'altra), ricarica `TodayLoggedSets` via
  `LoadPhoneSeriesAsync()`, incrementa `NextSetNumber`, lascia `Series[0]` precompilato coi valori appena salvati e **mantiene
  aperto il foglio** finché l'utente tocca `"Fine"`, lo scrim o Indietro. Il pulsante batch `SaveCommand` di desktop resta
  identico.
- Nel foglio "A serie" il cronometro dell'abitudine (`Screen.TimerControl`), se `IsActive`, sta nell'intestazione a destra
  col pulsante `■`; premere `■` ferma con `StopWithSnapshotAsync`, mantiene aperto il foglio aggiornato e mostra il toast
  `"Annulla"` per 5 s (`"{Abitudine} · {mm:ss}"`) via `PhoneShell`.
- `PhoneRelapseSheet` (`fogli.html` schermo 6): sostituisce del tutto `Flyout` di `AbstinenceCommandView` sul telefono; il
  pulsante `"Segna la ricaduta"` usa lo stile neutro primario (`Ink`, **mai rosso**); `"Prima…"` mostra selettore giorno +
  `TimePicker` validato su `(StartedAtMs, Clock.UtcNow]`; rimuove il ramo provvisorio `abstinence.RequestLapsePrompt()` da
  `PhoneShell.OnRowOpened`.

- [ ] **Step 1: test rossi** (`CounterSeriesPhoneModeTests`): `LoadPhoneSeriesAsync` popola `TodayLoggedSets` in ordine
  cronologico del giorno scelto e precompila `Series[0]` dall'ultima serie; `LoadDayAsync` invece non sovrascrive i valori
  in corso su desktop; `RecordNextSetAndContinueAsync` salva, aggiorna `NextSetNumber` da 3 a 4 e conserva i valori
  precompilati; desktop `SaveAsync` invariato. `PhoneSeriesAndRelapseSheetTests`: dalla Home Allenamento apre `PhoneSeriesSheet`
  restando sulla Home, registra 2 serie consecutive senza chiudere il foglio poi chiude con `"Fine"`, mostra il timer attivo e
  `■`, e premere `■` nel foglio mostra `"Annulla"` per 5 s con durata (e Annulla ripristina il timer); Senza fumo in corso
  apre `PhoneRelapseSheet`, mostra `"libero da …"`, rifiuta ora futura o precedente all'inizio, salva nota opzionale come
  `NoteCategory.Veloce`, pulsante non rosso; PNG chiaro+scuro 360×780.
- [ ] **Step 2:** estendere `CounterSeriesQuickAddViewModel` (`TodayLoggedSets`, `LoadPhoneSeriesAsync`, precompilazione e
  `RecordNextSetAndContinueAsync`), aggiornare `TimerControlViewModel.StopAsync` (`SessionStopped`) e collegare la validazione
  di `AbstinenceQuickAddViewModel` / nota opzionale.
- [ ] **Step 3:** scrivere `PhoneSeriesSheet` e `PhoneRelapseSheet`, collegare in `PhoneSheetCoordinator`, `PhoneHabitView` e
  `PhoneShell`, togliere `RequestLapsePrompt()` da `PhoneShell.OnRowOpened`. Eseguire tutti i test Presentation + UI e guardare i PNG.
- [ ] **Step 4:** commit `feat(phone): fogli Contatore a serie e Segna una ricaduta`.

---

### Task 5: `ICameraCapture` e scatto nella Galleria Android senza `CAMERA` né `IS_PENDING` (Sonda 4)

- [x] Fatto 2026-12-11 (Claude + agy): Step 1–2 a codice il 2026-12-09; Step 3 sul Galaxy col foglio del Task 6 —
  scatto in verticale (rotazione 270°) importato dritto, "annulla" senza righe vuote in `Pictures/Recordum` (controllato
  con `content query` su MediaStore). Sotto, la cronaca del 2026-12-09.
- [ ] (storico) In corso 2026-12-09 (Claude + agy): Step 1–2 a codice, Step 3 senza il Galaxy.
  - Claude: `PendingCameraCaptureStore` (scrittura atomica, file rovinato = vuoto, sweep che riprova le cancellazioni
    fallite, `SweepTempFiles`, `NewTempPath`; 13 test, rosso provato), `ICameraCapture`, `AndroidCameraCapture` (riga
    MediaStore senza `IS_PENDING`, URI salvato prima di lanciare, riga cancellata se annullata o a 0 byte, copia in
    TempDirectory se scattata, un solo scatto alla volta, annullamento del token = la riga resta allo sweep),
    `MainActivity.OnActivityResult` (gli altri codici alla base), registrazione e sweep in `AndroidHead`.
  - agy (Hydrogen high, brief): `NullCameraCapture` con `TryAddSingleton` nelle due shell (la testa Android registra
    dopo e vince, al posto di `PhoneTestDoubles`), `IAppHead.OnMainServicesReady` + `PhoneStartupHost.Services` /
    `MainServicesReady`, `App.axaml.cs`, test di registrazione (rosso provato da Claude), `CoreCompositionTests`,
    `<queries>` nel manifest, controllo in `check-manifest.sh` / `.ps1`. Il computer non chiama `OnMainServicesReady`
    (no-op).
  - verificato: soluzione verde, APK Release compilato, `check-manifest.ps1` ok. **Manca la prova sul Galaxy** (scatta
    e annulla, scatto in verticale) con un comando di prova o dopo il Task 6, che dà allo scatto un pulsante.
  - review agy (Hydrogen xhigh: 2 ALTA, 3 MEDIA, 2 BASSA, tutte vere): lo sweep salta lo scatto in corso
    (`isActive`, test con rosso provato) e quello d'avvio gira una volta per processo (`SweepAtStartupAsync`, lo scatto
    lo aspetta prima di creare la sua copia `cam-*`); un flag `deleteEmptyRow` si spegne appena la foto ha byte, così un
    guasto dopo (copia, file dell'elenco) non cancella più la foto dalla Galleria; `StatSize` -1 → si legge un byte;
    token già annullato rifiutato; esito senza scatto in attesa → pulizia delle sole righe; `Insert` e la copia
    diventano esiti `Failed`; `Dispose` degli oggetti Java; `OnMainServicesReady` documentato come ripetibile.
    `AndroidCameraCapture` non ha test automatici (solo Android): la prova è sul Galaxy.

**Livello:** Opus o Sonnet (Claude — codice Android `MediaStore`, persistenza URI anti-kill, `<queries>` nel manifest,
`SecureWipe`; niente Haiku).
**Fermarsi e salire:** su Samsung Galaxy S21 la fotocamera restituisce `Canceled` pur avendo premuto scatta (indica che
`IS_PENDING` o un permesso di scrittura blocca l'URI), o lo scatto resta in memoria invece che in `Pictures/Recordum`.

**Files:**
- Create: `src/Recordum.Presentation/Services/ICameraCapture.cs` (**nuovo**)
- Create: `src/Recordum.UI/Services/Null/NullCameraCapture.cs` (**nuovo** — Desktop, `IsAvailable => false`)
- Create: `src/Recordum.UI/Phone/PendingCameraCaptureStore.cs` (**nuovo** — logica pura `net10.0` di persistenza URI su
  disco e policy sweep testabile in headless, usata da `AndroidCameraCapture`)
- Create: `src/Recordum.Android/Media/AndroidCameraCapture.cs` (**nuovo**)
- Modify: `src/Recordum.UI/Bootstrap/AvaloniaShellServices.cs` (`AddRecordumDesktopShell`: registra `ICameraCapture -> NullCameraCapture`),
  `src/Recordum.UI/Bootstrap/IAppHead.cs` (`void OnMainServicesReady(IServiceProvider services)`),
  `src/Recordum.UI/Phone/PhoneStartupHost.cs` (`public IServiceProvider? Services => _services;` e
  `public event EventHandler<IServiceProvider>? MainServicesReady;` alzato in `ShowMain(services)`),
  `src/Recordum.UI/App.axaml.cs` (`PhoneHost.MainServicesReady += (_, sp) => head.OnMainServicesReady(sp);`),
  `src/Recordum.Desktop/DesktopHead.cs` (no-op `OnMainServicesReady`),
  `src/Recordum.Android/AndroidHead.cs` (registra `ICameraCapture -> AndroidCameraCapture`, e in `OnMainServicesReady(services)`
  avvia `Task.Run(() => services.GetRequiredService<AndroidCameraCapture>().SweepPendingAsync())`),
  `src/Recordum.Android/MainActivity.cs` (`OnActivityResult` consegna il risultato `RequestCodeCameraCapture = 1001` a
  `AndroidCameraCapture`, inoltrando i codici non gestiti a `base.OnActivityResult`),
  `src/Recordum.Android/Properties/AndroidManifest.xml` (`<queries>` per `ACTION_IMAGE_CAPTURE`, **nessun** `CAMERA`),
  `scripts/android/check-manifest.sh` (aggiunge controllo presenza `<queries>` / `android.media.action.IMAGE_CAPTURE`)
- Test: `tests/Recordum.UI.Tests/Phone/PendingCameraCaptureStoreTests.cs` (**nuovo**),
  `tests/Recordum.UI.Tests/Fixtures/PhoneTestDoubles.cs` (**nuovo** — estensione `AddAndroidHeadDoubles()` con `NullCameraCapture`
  usata dall'harness headless telefono), aggiornamenti a `tests/Recordum.Presentation.Tests/Fixtures/*` (`AddShellDoubles`),
  `tests/Recordum.Presentation.Tests/Bootstrap/CoreCompositionTests.cs` (`typeof(ICameraCapture)` tra i servizi piattaforma),
  `tests/Recordum.UI.Tests/Fixtures/FakeAppHead.cs` (`OnMainServicesReady`), verifica su
  `SkiaPhotoImporterTests.Default_mode_resizes_applies_orientation_and_strips_exif` (già verde in onda 2d, rieseguito)

**Interfaces — Consumes / Produces:**

```csharp
namespace Recordum.Presentation.Services;

public enum CameraCaptureStatus { Captured, Cancelled, Unavailable, Failed } // nuovo

/// Percorso temporaneo in TempDirectory (mai URI): il chiamante importa con IPhotoImporter e poi cancella il file
/// temporaneo con SecureWipe in finally.
public sealed record CameraCaptureResult( // nuovo
    CameraCaptureStatus Status, string? TempFilePath = null, string? ErrorMessage = null);

public interface ICameraCapture // nuovo
{
    bool IsAvailable { get; }
    Task<CameraCaptureResult> CaptureAsync(CancellationToken ct = default);
}
```

**Decisioni (§18 e Sonda 4):**
- `MediaStore.Images.Media.ExternalContentUri` con `DisplayName`, `MimeType="image/jpeg"`, `RelativePath="Pictures/Recordum"`
  e **senza `IS_PENDING`** (sonda 4: con `IS_PENDING=1` la fotocamera Samsung fallisce silenziosamente).
- L'URI della riga appena inserita si salva subito su un piccolo JSON atomico in `FilesDir/pending-camera-uris.json` prima di
  lanciare `MediaStore.ActionImageCapture`: se Android uccide Recordum mentre la fotocamera è aperta, allo sweep dell'avvio
  successivo per ogni URI rimasto:
  - se la dimensione nel `ContentResolver` (o flusso aperto) è `0` / illeggibile → `ContentResolver.Delete(uri, null, null)` e
    rimozione dall'elenco (nessuna tessera grigia/vuota in Galleria);
  - se ha byte (`> 0`) → **non** si cancella (l'utente ha scattato, decisione T8: l'originale resta nella Galleria) e si toglie
    solo dal file pendente.
- Manifest Android: **nessun** permesso `CAMERA` (check in `scripts/android/check-manifest.sh`), aggiunto solo `<queries>`
  per `android.media.action.IMAGE_CAPTURE` (`minSdk` 30 lo richiede per visibilità dell'app fotocamera) e cattura di
  `ActivityNotFoundException`.
- Raddrizzamento EXIF: `SkiaPhotoImporter.ApplyOrigin` è già verificato e testato (`Orientation=6` → pixel dritti prima di
  spogliare EXIF in `ResizeAndClean`/`CleanOnly`): nessuna riscrittura necessaria in `Recordum.Data`, ma si verifica dal vivo
  su uno scatto reale del Galaxy S21 (`SM-G991B`).

- [ ] **Step 1: test rossi** (`PendingCameraCaptureStoreTests`, Review Focus 2): persistenza su disco sopravvive a rilettura;
  file JSON corrotto non lancia eccezione e resetta pulito; policy di sweep cancella esattamente gli URI con `byteLength == 0`
  e preserva gli URI con `byteLength > 0` togliendoli tutti dal file pendente; sweep `TempDirectory` cancella eventuali file
  `cam-*` rimasti.
- [ ] **Step 2:** creare `ICameraCapture`, `NullCameraCapture`, `PendingCameraCaptureStore`, `AndroidCameraCapture` (copia su
  `TempDirectory/cam-{guid}.jpg` su `Result.Ok`, pulizia immediata su `Result.Canceled`), aggiungere
  `IAppHead.OnMainServicesReady(IServiceProvider)` + `PhoneStartupHost.MainServicesReady` (`Services`), collegare
  `MainActivity.OnActivityResult` (`RequestCodeCameraCapture = 1001`), `AndroidHead`, `AndroidManifest.xml` (`<queries>` senza
  `CAMERA`), i doppi headless in `PhoneTestDoubles`/`CoreCompositionTests` e il controllo `<queries>` in `scripts/android/check-manifest.sh`.
- [ ] **Step 3:** suite `Data` (`SkiaPhotoImporterTests`) e `UI` (`PendingCameraCaptureStoreTests`) verdi; build Android Release + `check-manifest.sh`
  verde. **Sul Galaxy** (dopo Backup ora, `install-phone.sh`, anche con comando di prova temporaneo o subito dopo Task 6):
  scatta e annulla → 0 righe vuote nell'album `Recordum`; scatta in verticale (`Orientation=6`) → originale dritto/salvato in
  `Pictures/Recordum`, file temporaneo assente in `TempDirectory`.
- [ ] **Step 4:** commit `feat(android): ICameraCapture via MediaStore senza CAMERA né IS_PENDING`.

---

### Task 6: Foglio "Nota veloce con le foto" (`PhoneQuickNoteSheet`) e instradamento Diario/Nota veloce

- [x] Fatto 2026-12-11 (Claude + agy); `#tag` provati sul Galaxy su cacf55fa dall'autore (TEL5-7 `verified-fixed`):
  - Claude: stringhe, test rossi `JournalQuickEntryCameraTests` e `PhoneQuickNoteSheetTests`, guardia `IsInserting`
    durante lo scatto (rosso provato); agy (Hydrogen high, brief `.superpowers/sdd/2026-12-04-telefono-onda-5/`): il
    ViewModel (3df3a6f8, 71 s) e il foglio con l'instradamento (b230af8c, 216 s). Lezione: nei test headless alzare
    `ClickEvent` non esegue il `Command` del pulsante: l'helper `Click` del test lo esegue.
  - review agy (Hydrogen xhigh, 413 s: 2 ALTA, 4 MEDIA, 1 BASSA, tutte vere), corrette da agy in cacf55fa: `TrySaveAsync`
    (Recorded solo se la voce è scritta), token del foglio che annulla lo scatto alla chiusura, flush della bozza prima
    dello scope della Home (in `finally`, Claude), Scatta/Galleria/Salva fermi durante un import, `TagMenuController` della
    pagina sotto che non azzera i suggerimenti del foglio, `Focusable=False` sui suggerimenti, Indisponibile = errore.
  - verificato: Presentation verde (tranne i 6 noti della cultura it-IT su questo PC), UI `PhoneQuickNoteSheetTests` 10/10,
    `PhoneHabitPageTests`, `PhoneShellTests`, `JournalQuickEntryViewTests`, `JournalDiaryEditorViewTests`,
    `IconCatalogTests` (81 chiavi); CI verde su linux, windows e android (48674891203). PNG `phone-sheet-quicknote-*`
    guardati. Sul Galaxy: foglio, scatto, annulla e Salva ok; i `#tag` non compaiono (TEL5-7, da provare su cacf55fa).


**Livello:** Sonnet (Claude per aggiornamento `JournalQuickEntryViewModel` e test foto/camera; **agy** per `PhoneQuickNoteSheet`
XAML dai mockup `fogli.html` schermo 7).
**Fermarsi e salire:** la scelta di `Scatta` perde il file temporaneo prima dell'import D10 o lascia un file JPEG in chiaro in
`TempDirectory`; oppure `Scatta` resta visibile sul computer.

**Files:**
- Modify: `src/Recordum.Presentation/ViewModels/HabitScreen/Journal/JournalQuickEntryViewModel.cs` e
  `src/Recordum.Presentation/ViewModels/HabitScreen/HabitScreenViewModel.cs` (`HabitScreenViewModel` riceve `ICameraCapture`
  da DI e lo passa a `new JournalQuickEntryViewModel(..., _camera)` così non resta mai `null` a runtime; `JournalQuickEntryViewModel`
  aggiunge `ICameraCapture? camera = null`, `bool CanCapturePhoto`, `[RelayCommand(CanExecute = nameof(CanCapturePhoto))] TakePhotoAsync`,
  `Task<(string Text, int Caret)?> CapturePhotoAsync(string text, int caret, CancellationToken ct)` condiviso col diario,
  garanzia `SecureWipe.DeleteFile` in `finally` sul file temporaneo della camera, ed estrazione di `ImportFilesAsync` riusata
  da galleria e camera senza duplicare il mapping degli errori `PhotoImportException`)
- Modify: `src/Recordum.UI/Themes/Icons.axaml` (**nuove** chiavi `Icon.Camera`, `Icon.Image` da Lucide v0.511, verificate da
  `IconCatalogTests`)
- Create: `src/Recordum.UI/Phone/PhoneQuickNoteSheet.axaml(.cs)` (**nuovo** — `fogli.html` schermo 7, con vassoio inline
  a misura di dito `MinHeight=44` per `InlineSuggestions` **al posto** di `TagMenuController`/`Popup` così non finisce sotto
  la tastiera dentro `SheetHost`, griglia/striscia `PendingPhotos` con `×`, pulsanti `Scatta` (`IsVisible={CanCapturePhoto}`)
  e `Dalla galleria`, selettore opzionale giorno, pulsante `Salva`)
- Modify: `src/Recordum.UI/Phone/PhoneSheetCoordinator.cs`, `PhoneHabitView.axaml(.cs)`, `PhoneShell.axaml(.cs)`
  (`OpenForHomeRowAsync` su `HabitType.Journal` legge la preferenza `JournalGesture`: se `QuickNote` apre
  `PhoneQuickNoteSheet` sulla Home; `PhoneHabitView` usa `PhoneQuickNoteSheet` per `QuickNote` e apre la pagina diario per
  `Diary` dal Task 7)
- Test: `tests/Recordum.Presentation.Tests/ViewModels/JournalQuickEntryCameraTests.cs` (**nuovo**),
  `tests/Recordum.UI.Tests/Phone/PhoneQuickNoteSheetTests.cs` (**nuovo**, con PNG 360×780 chiaro/scuro)

**Decisioni:**
- `JournalQuickEntryViewModel` riceve `ICameraCapture` da `HabitScreenViewModel` (provato in `JournalQuickEntryCameraTests`
  risolvendo `HabitScreenViewModel` da DI con camera finta vs `NullCameraCapture` — guardia "parametro muto" di CLAUDE.md §7),
  ed estrae un unico percorso `ImportFilesAsync(IEnumerable<string> paths, CancellationToken ct)` usato sia da `IOpenFileDialog`
  ("Dalla galleria") sia da `ICameraCapture` ("Scatta"): gestione errori HEIC/Troppi pixel/Troppo grande identica senza
  codice duplicato.
- Il file temporaneo della fotocamera viene sempre cancellato con `SecureWipe.DeleteFile` subito dopo `_photoImporter.ImportAsync`
  (anche se l'import fallisce su HEIC/dimensioni).
- Su Desktop (`ICameraCapture.IsAvailable == false`), `CanCapturePhoto == false` nasconde del tutto il pulsante `Scatta`.
- **Suggerimenti `#tag` dentro `SheetHost`:** `PhoneQuickNoteSheet` non riusa `TagMenuController` (`Popup` con
  `Placement="BottomEdgeAlignedLeft"`): siccome `SheetHost` solleva il foglio subito sopra `InputPane.OccludedRect`, un `Popup`
  verso il basso finirebbe dietro la tastiera su 360 × 780. Usa invece una fascia/vassoio inline nel foglio (`MinHeight=44`
  per riga) che al tocco chiama `AcceptInlineSuggestion(name)` e aggiorna `DraftBox`.
- `Icon.Camera` e `Icon.Image` in `Icons.axaml` rispettano il contratto di `IconCatalogTests` (viewBox 24×24, `M` assoluto
  su ogni tratto).

- [ ] **Step 1: test rossi** (`JournalQuickEntryCameraTests`): `HabitScreenViewModel` costruito con fake `ICameraCapture` espone
  `JournalQuickEntry.CanCapturePhoto == true` e con `NullCameraCapture` espone `false`; `TakePhotoAsync` con fake
  `ICameraCapture(Captured(tempFile))` importa la foto in `PendingPhotos` (modalità QuickNote) **e cancella `tempFile`**; se
  `_photoImporter` lancia `PhotoImportException`, mostra lo stesso errore e cancella comunque `tempFile`; su `Cancelled` non
  cambia né testo né foto né errori. `PhoneQuickNoteSheetTests`: dalla Home un diario con gesto `QuickNote` apre
  `PhoneQuickNoteSheet` senza lasciare la Home; bottone `Scatta` presente con camera disponibile e assente con
  `NullCameraCapture`; `#tag` inline a misura di dito (`≥ 44 px`) resta visibile sopra `InputPane.OccludedRect` simulata e
  inserisce al tocco; thumbnail in attesa e `Salva` chiudono il foglio e creano la voce; PNG 360×780 chiaro e scuro. Rosso
  provato prima delle modifiche.
- [ ] **Step 2:** aggiungere `Icon.Camera` / `Icon.Image` in `Icons.axaml` (`IconCatalogTests` verde), aggiornare
  `HabitScreenViewModel` e `JournalQuickEntryViewModel` con `ICameraCapture` e helper condiviso d'importazione.
- [ ] **Step 3:** scrivere `PhoneQuickNoteSheet`, collegare in `PhoneSheetCoordinator`, `PhoneHabitView` e `PhoneShell`; eseguire
  `Presentation` + `PhoneQuickNoteSheetTests` + `IconCatalogTests` e guardare i PNG.
- [ ] **Step 4:** commit `feat(phone): foglio Nota veloce con fotocamera, galleria e suggerimenti #tag`.

---

### Task 7: Diario sul telefono a tutto schermo (`PhoneDiaryPage`), barra sopra tastiera e `#tag` da dito (§10.2)

- [ ] A codice 2026-12-11 (agy + Claude), **correzioni della review in corso** (vedi sotto):
  - d4c3e95d `MarkdownToolbarEditor` (agy; 40 test, due mutazioni rosse provate da Claude);
  - 7a914ef6 `PhoneDiaryPage`, `PhoneDiarySectionView`, `DraftStatus`, instradamento (agy); Claude: 8 stringhe
    `Phone.Diary.*`, test sistemati (helper `Named` che cerca anche nell'albero logico: un controllo dentro uno
    `ScrollViewer` nascosto non ha template; riapertura dopo la fine di `IsNavigating`), e **barra delle schede
    nascosta** (`PhoneShell.UpdateTabStrip`, parte `PART_TabStrip` del template di `TabbedPage`) sotto il diario e con
    la tastiera aperta su ogni pagina (TEL5-4; due test, rosso provato). PNG `phone-diary-*` guardati: barra sopra la
    tastiera come nel mockup.
  - review agy (Hydrogen xhigh) su `7f8d72b9..7a914ef6`: 1 ALTA (chiusura durante uno scatto), 2 MEDIA (chiusura
    durante il salvataggio, test mancanti per `ownsScreen: false`), 3 BASSA. Correzioni affidate ad agy col brief
    `.superpowers/sdd/2026-12-04-telefono-onda-5/brief-task7-fix.md`, **lanciato e non ancora verificato** al
    momento del /clear: alla ripresa `git status`, build, `PhoneDiaryPageTests`, `MarkdownToolbarEditorTests`,
    Presentation `Journal*`, poi commit e CI.
  - Sul Galaxy: da provare (scrivere con la tastiera Samsung, `#tag`, barra, foto, chiusura con ✕ e Indietro).

**Livello:** Sonnet (Claude per la trappola IME monodirezionale su `TextBox`, ciclo vita/bozza e instradamento modifica; **agy**
per `MarkdownToolbarEditor` e layout `PhoneDiaryPage`).
**Fermarsi e salire:** digitare o usare la correzione automatica nel `TextBox` fa rimbalzare il cursore a inizio/fine riga o
duplica parole; oppure i suggerimenti `#tag` finiscono sotto la tastiera o fuori dallo schermo a 360 px.

**Files:**
- Create: `src/Recordum.Presentation/ViewModels/HabitScreen/Journal/MarkdownToolbarEditor.cs` (**nuovo** — helper puro
  `ToggleHeading`, `ToggleBold`, `ToggleItalic`, `ToggleBulletList`, `InsertHash`)
- Create: `src/Recordum.UI/Phone/PhoneDiaryPage.axaml(.cs)` (**nuovo** — `ContentPage` a tutto schermo, `SetHasNavigationBar=false`,
  `cornice.html` schermo 4: intestazione `✕` + nome diario + giorno/stato bozza + `Salva`, `TextBox` in serif `Font.Serif`,
  vassoio suggerimenti `#tag` alti ≥ 44 px sopra la barra, barra `H / B / I / • / # / camera / immagine`; **nessun**
  `KeyboardInsetTracker` proprio perché la pagina vive già dentro `NavigationHost.Margin` di `PhoneShell`)
- Create: `src/Recordum.UI/Phone/PhoneDiarySectionView.axaml(.cs)` (**nuovo** — sezione Diario di `PhoneHabitView` per
  `IsDiaryMode == true` al posto di `JournalDiaryView`/`DiaryEditor`: elenco voci del giorno in sola lettura con miniature/tag e
  pulsante `"Modifica"` che alza un evento per aprire `PhoneDiaryPage`, senza montare AvaloniaEdit sul telefono)
- Modify: `src/Recordum.Presentation/ViewModels/HabitScreen/Journal/JournalQuickEntryViewModel.cs` (espone
  `DraftStatus`: `Idle` / `Saving` / `Saved`, e `CapturePhotoAsync(text, caret, ct)` già dal Task 6)
- Modify: `src/Recordum.UI/Phone/PhoneHabitView.axaml(.cs)`, `PhoneHabitPage.cs`, `PhoneShell.axaml(.cs)` (gesto `Diary`:
  tocco sulla Home o comando "Scrivi" della pagina abitudine o "Modifica" da `PhoneDiarySectionView` spinge `PhoneDiaryPage`;
  `BuildDiarioHost` monta `PhoneDiarySectionView` per `IsDiaryMode == true` invece di `JournalComposerTemplate`; in
  `PhoneShell` `HandleBack()` intercetta `nav.CurrentPage is PhoneDiaryPage` passando dallo stesso percorso asincrono di `✕`
  — `FlushDraftAsync()` per una voce nuova e chiude subito, `PhoneConfirmationDialog` solo se `EditingEntry?.HasChanges == true`
  — e rilascia/dispone pulito al `Popped`/`Dispose`)
- Test: `tests/Recordum.Presentation.Tests/ViewModels/MarkdownToolbarEditorTests.cs` (**nuovo**),
  `tests/Recordum.UI.Tests/Phone/PhoneDiaryPageTests.cs` (**nuovo**, Review Focus 4, con PNG 360×780 con e senza tastiera)

**Interfaces — Consumes / Produces:**

```csharp
namespace Recordum.Presentation.ViewModels.HabitScreen.Journal;

public readonly record struct TextEditResult(string Text, int SelectionStart, int SelectionLength); // nuovo

public static class MarkdownToolbarEditor // nuovo
{
    public static TextEditResult ToggleHeading(string text, int selStart, int selLength);
    public static TextEditResult ToggleBold(string text, int selStart, int selLength);
    public static TextEditResult ToggleItalic(string text, int selStart, int selLength);
    public static TextEditResult ToggleBulletList(string text, int selStart, int selLength);
    public static TextEditResult InsertHash(string text, int selStart, int selLength);
}
```

**Decisioni (§10.2 e Review Focus 4):**
- **Nessuna riscrittura riflessa su `TextBox` mentre l'utente scrive:** il `TextChanged` del `TextBox` aggiorna
  `vm.ActiveText` (e `UpdateInlineQuery`) sotto guardia `_syncingFromView`, senza ri-settare `TextBox.Text` dal VM.
  `TextBox.Text` e `CaretIndex`/`SelectionLength` si scrivono dal code-behind **solo** su caricamento iniziale, cambio
  superficie (`EditingEntry`), azione della barra (`H`/`B`/`I`/`•`/`#`), scelta di `#tag`, o inserimento di foto (`InsertReferenceLines`).
- **Tastiera e `#tag`:** `PhoneShell` applica già `KeyboardInsetTracker` su `NavigationHost.Margin` per tutte le pagine nella
  pila `Today` (`PhoneShell.axaml.cs`), quindi `PhoneDiaryPage` non crea un secondo `KeyboardInsetTracker` (evita la doppia
  sottrazione di ~600 DIP su Galaxy S21): la barra `H / B / I / • / # / fotocamera / immagine` poggia esattamente sopra
  `InputPane.OccludedRect`, e i suggerimenti `#tag` stanno come fascia a misura di dito (`MinHeight=44`) appena sopra la barra.
- **Sezione Diario senza AvaloniaEdit e chiusura unica (`✕` / Indietro):** `PhoneHabitView` usa `PhoneDiarySectionView` per
  `IsDiaryMode == true` (mai `JournalDiaryView` / `DiaryEditor`), con evento verso `PhoneShell` per spingere `PhoneDiaryPage`
  su "Scrivi" o "Modifica". `PhoneDiaryPage.RequestCloseAsync()` (chiamato sia da `✕` sia da `PhoneShell.HandleBack()`)
  attende `FlushDraftAsync()` e chiude subito per una voce nuova, mentre solo se `EditingEntry?.HasChanges == true` chiede
  conferma con `PhoneConfirmationDialog`.

- [ ] **Step 1: test rossi** (`MarkdownToolbarEditorTests`): tutti e 5 gli helper con selezione vuota, parola selezionata,
  multi-riga e toggle avanti/indietro. `PhoneDiaryPageTests` (Review Focus 4): aprire `PhoneDiaryPage` da Home/HabitPage
  (gesto `Diary`, e via `"Modifica"` da `PhoneDiarySectionView` verificando assenza di `DiaryEditor`), verificare `Font.Serif`,
  scrivere testo lungo + `"#la"` → compaiono i suggerimenti a misura di dito (`≥ 44 px`), tocco su `#tag` inserisce e
  mantiene il cursore subito dopo, pulsanti `B` / `H` / `•` modificano al cursore, inserimento foto (galleria o camera fake)
  inserisce `[[foto:…]]`, nessuna riscrittura spuria sul VM durante la digitazione; chiudere e riaprire ripristina la bozza
  da `diary.draft.<id>`; premere sia `✕` sia `PhoneShell.HandleBack()` con `EditingEntry.HasChanges == true` → chiede
  conferma e non perde i cambi su "Annulla", mentre su bozza nuova attende `FlushDraftAsync()` senza dialog; simulare tastiera
  su `PhoneShell` (`OccludedRect`) → margine applicato una volta sola, barra e `#tag` stanno subito sopra la tastiera senza
  doppio vuoto; PNG chiaro+scuro 360×780.
- [ ] **Step 2:** implementare `MarkdownToolbarEditor`, stato bozza in `JournalQuickEntryViewModel`, `PhoneDiarySectionView` e
  `PhoneDiaryPage` (senza secondo `KeyboardInsetTracker`).
- [ ] **Step 3:** collegare l'apertura/modifica da `PhoneShell` (incluso `HandleBack()` su `PhoneDiaryPage`) e `PhoneHabitView`,
  rilascio in `Popped`/`Dispose`, rieseguire `Presentation` + `PhoneDiaryPageTests` e ispezionare i PNG.
- [ ] **Step 4:** commit `feat(phone): Diario a tutto schermo su TextBox serif, barra e #tag`.

---

### Task 8: Notifica fissa del timer, riallineamento all'apertura e apertura dall'intent (`OnCreate` / `OnNewIntent`) (§10.4)

**Livello:** Opus o Sonnet (Claude — Android `NotificationManager`, cronometro senza foreground service, ciclo vita `MainActivity`,
coordinamento con `LockOverlay`; mai agy senza guida su Android OS).
**Fermarsi e salire:** la notifica viene rimossa al primo riallineamento dopo un errore transitorio, si chiede
`POST_NOTIFICATIONS` all'avvio anziché al primo timer, oppure il tocco a app bloccata apre l'abitudine prima dello sblocco.

> **Com'è stato fatto** (2026-12-24, Claude e agy). Stesso comportamento, meno pezzi di quelli elencati qui sotto: `TimerNotification` (che cosa
> dice), `TimerNotifications` (quando e per chi: sta in `Recordum.UI`, provata con una tendina finta), `ITimerNotifier` con
> `AndroidTimerNotifier` (solo ciò che è di Android) e `PhoneStartupHost.OpenHabitWhenReady` al posto del router. Deciso scrivendolo: le notifiche
> si distinguono dal **tag**, che è l'id dell'abitudine, e non da un numero calcolato che due abitudini potrebbero avere uguale; a chi nasconde i
> contenuti delicati la schermata di blocco dice «Un timer è in corso», senza il nome; si riallinea anche se l'abitudine cambia nome, va nel
> cestino o arriva da un'unione; «Recordum · in corso» non c'è, perché il nome dell'app lo mette già Android.

**Files:**
- Create: `src/Recordum.UI/Phone/TimerNotificationPlanner.cs` (**nuovo** — logica pura `net10.0`: calcolo di
  `NotificationId` stabile per abitudine, `ChronometerWhenUtcMs = StartedAtMs + AccumulatedPausedMs`, stato in pausa,
  elenco id da annullare nel riallineamento)
- Create: `src/Recordum.UI/Phone/NotificationNavigationRouter.cs` (**nuovo** — logica pura testabile che tiene in coda
  `PendingHabitNodeId` finché `MainReady` e `!IsLocked`, poi invoca una sola volta il navigatore)
- Create: `src/Recordum.Android/Notifications/AndroidTimerNotificationCoordinator.cs` (**nuovo**)
- Modify: `src/Recordum.Android/MainActivity.cs` (`OnCreate`, `OnNewIntent` con `LaunchMode=SingleTop` estraggono
  `habitNodeId` da `recordum://timer/{guid}` per `NotificationNavigationRouter`, `OnResume` chiama `ReconcileAsync()` se
  `PhoneHost?.Services` è già pronto, `OnRequestPermissionsResult` richiama `ReconcileAsync()` se concesso `POST_NOTIFICATIONS`)
- Modify: `src/Recordum.Android/AndroidHead.cs` (`OnMainServicesReady(IServiceProvider services)` risolve
  `AndroidTimerNotificationCoordinator` — avviando sottoscrizioni sul bus e prima riconciliazione — e aggancia
  `NotificationNavigationRouter` a `PhoneStartupHost.MainReady` / `LockStateChanged` / `PhoneNavigator`)
- Modify: `src/Recordum.Android/Properties/AndroidManifest.xml` (`POST_NOTIFICATIONS`; **nessun** `FOREGROUND_SERVICE`)
- Modify: `scripts/android/check-manifest.sh` (verifica anche presenza di `android.permission.POST_NOTIFICATIONS` nel manifest unito)
- Modify: `src/Recordum.UI/Phone/PhoneStartupHost.cs` (espone `bool IsMainReady`, `bool IsLocked` e `event EventHandler? LockStateChanged;`
  oltre a `MainReady`, `Services` e `MainServicesReady` già introdotti al Task 5; `RebuildShell()` non perde un intent pendente
  in attesa di sblocco)
- Test: `tests/Recordum.UI.Tests/Phone/TimerNotificationPlannerTests.cs` (**nuovo**),
  `tests/Recordum.UI.Tests/Phone/NotificationNavigationRouterTests.cs` (**nuovo**, Review Focus 3)

**Interfaces — Consumes / Produces:**

```csharp
namespace Recordum.UI.Phone;

public sealed record TimerNotificationSpec( // nuovo
    int NotificationId, Guid HabitNodeId, string HabitName,
    long ChronometerWhenUtcMs, long StartedAtMs, bool IsPaused, string PausedElapsedDisplay);

public static class TimerNotificationPlanner // nuovo
{
    public const int NotificationTagSalt = 0x5243; // evita collisioni con altri id
    public static int StableIdFor(Guid habitNodeId);
    public static TimerNotificationSpec BuildSpec(ActiveTimer timer, string habitName, IClock clock);
    public static IReadOnlyList<int> OrphanNotificationIds(
        IEnumerable<int> postedIds, IReadOnlyList<ActiveTimer> activeTimers);
}

public sealed class NotificationNavigationRouter // nuovo: Review Focus 3
{
    public void Enqueue(Guid habitNodeId); // idempotente; da OnCreate e OnNewIntent
    public Task TryDispatchAsync(bool isMainReady, bool isLocked, Func<Guid, Task> navigateAsync);
}
```

**Decisioni (§10.4, §18, Sonda 3):**
- **Canale:** `"recordum_active_timer"` (`"Timer in corso"` / `"Running timers"`), importanza `NotificationImportance.Default` con
  **suono nullo (`SetSound(null, null)`) e vibrazione spenta (`EnableVibration(false)`)** → su Android `Low` verrebbe nascosta
  dalla schermata di blocco, invece così compare silenziosa sulla lock screen come in `fogli.html` schermo 5.
- **Cronometro vs pausa:** se `PausedAtMs is null`, `SetUsesChronometer(true)`, `SetShowWhen(true)` e
  `SetWhen(StartedAtMs + AccumulatedPausedMs)` (così `System.currentTimeMillis - when` segna il tempo attivo netto al secondo);
  se `PausedAtMs is not null`, `SetUsesChronometer(false)`, `SetShowWhen(false)` e testo statico `"12:40 · in pausa"` così il
  cronometro Android non continua a contare da fermo. **Nessun** pulsante `"Ferma"` (T7).
- **Permesso `POST_NOTIFICATIONS` (API 33+):** chiesto una sola volta in risposta al **primo evento `TimerStarted`** (flag
  locale su `SharedPreferences`, mai all'apertura dell'app); se l'utente nega, nessun errore né blocco del timer.
- **Riallineamento e tocco:** `ReconcileAsync` gira all'avvio appena `MainReady` e a ogni `MainActivity.OnResume` oltre che
  sugli eventi `TimerStarted`/`Paused`/`Resumed`/`Stopped`, usando `NotificationManager.GetActiveNotifications()` per
  togliere le notifiche orfane; ogni `PendingIntent` usa `PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable`
  con data URI `recordum://timer/{habitNodeId}` così due timer contemporanei non si scambiano l'intent; `OnCreate` e
  `OnNewIntent` alimentano `NotificationNavigationRouter`.

- [x] **Step 1: test rossi** (2026-12-24: `TimerNotificationsTests` e `PhoneOpenFromNotificationTests`, 17 rossi prima del codice) (`TimerNotificationPlannerTests`): due `ActiveTimer` danno `NotificationId` distinti e stabili;
  `AccumulatedPausedMs = 180_000` sposta `ChronometerWhenUtcMs` in avanti di 180 s così il netto coincide con l'elapsed;
  timer in pausa produce `IsPaused = true` e testo `PausedElapsedDisplay` congelato; `OrphanNotificationIds` trova solo gli
  id attivi non più presenti in `active_timer`. `NotificationNavigationRouterTests` (Review Focus 3): un intent arrivato prima
  di `MainReady` aspetta, mentre `isLocked == true` aspetta e non naviga ancora, appena `!isLocked` naviga **una volta sola**
  su `habitNodeId`, chiamate duplicate di `TryDispatchAsync` non riaprono la pagina.
- [x] **Step 2** (2026-12-24)**:** implementare `TimerNotificationPlanner`, `NotificationNavigationRouter`, `AndroidTimerNotificationCoordinator`,
  collegare eventi/riconciliazione in `AndroidHead.OnMainServicesReady`/`MainActivity` (`OnCreate`, `OnNewIntent`, `OnResume`,
  `OnRequestPermissionsResult`), `PhoneStartupHost` (`IsMainReady`, `IsLocked`, `LockStateChanged`), aggiungere
  `POST_NOTIFICATIONS` in `AndroidManifest.xml` e relativo controllo in `scripts/android/check-manifest.sh`.
- [ ] **Step 3:** build Android + `check-manifest.sh` verde (fatto il 2026-12-24); **resta il Galaxy**, `docs/CHECKLIST.md` §5. **Sul Galaxy** (Backup ora + `install-phone.sh`, app nuova o
  permesso revocato con `pm revoke`): aprire app senza timer → nessun riquadro permessi; premere `▶` su una sessione →
  chiede permesso notifica, comparsa notifica fissa col cronometro uguale alla barra; bloccare schermo → visibile senza suono
  come schermo 5; mettere in pausa → notifica si ferma sul tempo congelato; `am kill io.github.lufo336.recordum` → la
  notifica resta; tocco sulla notifica → riapre e spinge la pagina dell'abitudine (anche dietro il velo `"Blocca di nuovo"`,
  dopo lo sblocco!); `am force-stop` toglie la notifica → riaprire l'app la riallinea subito dal DB; premere `■` → la
  notifica sparisce.
- [x] **Step 4:** commit `feat(android): notifica fissa del timer con riallineamento e apertura da intent`.

---

### Task 9: Cartella del selettore (`IExternalFolderStore` / SAF) e backup automatico dal telefono (§10.5 e §10.6)

> **Superato il 2026-12-23** da `2026-12-23-backup-automatico-telefono.md`: non eseguirlo. Conta su una cartella di Drive scelta dal
> telefono, che la spec di «Unisci» (§3) dà per non disponibile, e il codice del backup nel frattempo è cambiato.

**Livello:** Opus o Sonnet (Claude — SAF `DocumentsContract` senza AndroidX, `BackupScheduler`/`BackupService`, pulizia
`SecureWipe`, ritenzione e guardia `SyncCatalog`; **agy** per adattamento XAML/label in `DataAndBackupPage` e sottotitolo in
`PhoneSettingsPage`).
**Fermarsi e salire:** la scelta di Drive falla per limiti del provider su `CreateDocument`/permessi persistenti, un backup
fallito scrive una riga in `backup_log`, oppure `RestoreKeepsDeviceSettingsTests` / `SyncCatalogGuardTests` diventa rosso.

> **Verifica onda 4:** il backup manuale (`"Backup ora"`) con `PhoneBackupSaveFileDialog` + `PhoneBackupPage` e il ripristino
> (`"Ripristina…"` con `PhoneOpenFileDialog` + `PhoneRestorePage`) sono già implementati e verificati nell'onda 4: **non si
> ripetono qui**.

**Files:**
- Create: `src/Recordum.Core/Abstractions/Services/IExternalFolderStore.cs` (**nuovo** — astratta per computer/telefono e
  pensata fin da ora per `ISyncFileStore` del passo 6!)
- Create: `src/Recordum.Data/Storage/LocalFileExternalFolderStore.cs` (**nuovo** — implementazione `net10.0` di default su
  `Directory`/`FileStream` per desktop e test)
- Create: `src/Recordum.Android/Storage/AndroidFolderPicker.cs` (**nuovo** — `ACTION_OPEN_DOCUMENT_TREE` +
  `TakePersistableUriPermission(Read | Write)`)
- Create: `src/Recordum.Android/Storage/AndroidSafFolderStore.cs` (**nuovo** — `DocumentsContract` senza AndroidX, copre
  scrittura sicura di un file nuovo per backup **e** `replaceExisting` / lettura lista per il futuro `ISyncFileStore`)
- Modify: `src/Recordum.UI/Bootstrap/AvaloniaShellServices.cs` (`AddRecordumDesktopShell` registra
  `IExternalFolderStore -> LocalFileExternalFolderStore`), `src/Recordum.Android/AndroidHead.cs` (registra esplicitamente
  `IFolderPicker -> AndroidFolderPicker` e `IExternalFolderStore -> AndroidSafFolderStore`, mai `TryAdd`),
  `src/Recordum.Android/MainActivity.cs` (`OnActivityResult` gestisce `RequestCodePickFolder = 1002` per
  `AndroidFolderPicker`, distinto da `RequestCodeCameraCapture = 1001`, e delega il resto a `base.OnActivityResult`),
  `src/Recordum.UI/Phone/PhoneShellServices.cs` (toglie `NullFolderPicker` — vedi guardia Task 10 e doppi headless!)
- Modify: `src/Recordum.Data/Backup/BackupScheduler.cs` (se `IExternalFolderStore.IsExternalTreeUri(folder)`, scrive `.recbak`
  cifrato in `paths.TempDirectory/recordum-autobk-{guid}.recbak`, usa `BackupOptions(BackupKind.Auto, LoggedPath, DeliverAsync)`
  e cancella sempre il temporaneo in `finally` con `SecureWipe.DeleteFile` perché `BackupService` non cancella `destinationPath`
  a consegna riuscita, oltre a spazzare orfani `recordum-autobk-*`), `src/Recordum.Data/Backup/BackupService.cs`
  (`ApplyRetentionAsync` cancella via `IExternalFolderStore.DeleteFileByNameAsync` quando il file è in una cartella SAF),
  `src/Recordum.Presentation/ViewModels/Backup/BackupHistoryViewModel.cs` (aggiunge `IAppSettingService` e
  `IExternalFolderStore` per leggere `backup.auto.path` e cancellare via `DeleteFileByNameAsync` in `DeleteAsync`),
  `src/Recordum.Presentation/ViewModels/Backup/BackupSettingsViewModel.cs` (`DisplayFolder` risolto via
  `IExternalFolderStore.ResolveDisplayLocationAsync`, `IsFolderReadOnly`)
- Modify: `src/Recordum.UI/Views/Settings/DataAndBackupPage.axaml`, `src/Recordum.UI/Phone/PhoneSettingsPage.axaml(.cs)`
  (sottotitolo di stato cartella/ultimo backup; la categoria resta `Strings.Settings_Category_Backup` allineata con
  `PhoneSettingsCategoryPage.Header` finché l'autore non decide alla Domanda 8)
- Test: `tests/Recordum.Data.Tests/Backup/AutoBackupExternalStoreTests.cs` (**nuovo**, Review Focus 5), aggiornamenti a
  `tests/Recordum.UI.Tests/Fixtures/PhoneTestDoubles.cs` (`LocalFileExternalFolderStore` + `NullFolderPicker` per i test
  headless telefono) / `tests/Recordum.Presentation.Tests/Fixtures/*` (`AddShellDoubles`) /
  `tests/Recordum.Presentation.Tests/Bootstrap/CoreCompositionTests.cs` (`typeof(IExternalFolderStore)` tra i servizi
  piattaforma) e chiamanti di `BackupHistoryViewModel`; riesecuzione di `RestoreKeepsDeviceSettingsTests` e `SyncCatalogGuardTests`

**Interfaces — Consumes / Produces:**

```csharp
namespace Recordum.Core.Abstractions.Services;

public sealed record StoredFolderEntry(string EntryId, string Name, DateTimeOffset LastModifiedUtc); // nuovo

/// Accesso astratto a una cartella (filesystem locale su desktop, tree URI SAF su Android) condiviso da
/// backup automatico (§10.5) e dal futuro ISyncFileStore (§10.6).
public interface IExternalFolderStore // nuovo
{
    bool IsExternalTreeUri(string? location);
    Task<string> ResolveDisplayLocationAsync(string location, CancellationToken ct = default);
    Task<IReadOnlyList<StoredFolderEntry>> ListFilesAsync(
        string folderLocation, string? extensionFilter = null, CancellationToken ct = default);
    Task<Stream> OpenReadAsync(string folderLocation, StoredFolderEntry entry, CancellationToken ct = default);
    /// Scrive un file nella cartella; per replaceExisting=true aggiorna/rimpiazza il file esistente (sync) evitando
    /// suffissi "(1)" dei provider SAF; su errore prima della fine cancella il documento parziale creato.
    Task<string> WriteFileAsync(
        string folderLocation, string fileName, bool replaceExisting, Func<Stream, Task> write, CancellationToken ct = default);
    Task<bool> DeleteFileByNameAsync(string folderLocation, string fileName, CancellationToken ct = default);
}
```

**Decisioni (§10.5, §10.6, `saf-drive-probe.md`):**
- **Una sola astrazione per §10.5 e §10.6:** `IExternalFolderStore` offre già `ListFilesAsync` (`extensionFilter` es.
  `".rcsync"`), `OpenReadAsync` e `WriteFileAsync(..., replaceExisting: true)` oltre a creazione/eliminazione di backup: nel
  passo 6 `ISyncFileStore` sul telefono sarà un piccolo adattatore di poche righe sopra `IExternalFolderStore`, senza
  riscrivere SAF.
- **Niente nuova chiave seed in `AppSettingSeed` (evita urti con `SyncCatalogGuardTests`):** `backup.auto.path` continua a
  contenere il percorso o il `content://…` URI locale (già in `SyncCatalog.LocalSettingKeys`, già preservato da
  `RestoreService`), e `IExternalFolderStore.ResolveDisplayLocationAsync` ricava al volo il nome leggibile della cartella
  (es. `"Drive › Backups"` oppure `DisplayName` da `DocumentsContract`) per la UI, con ripiego pulito in assenza di rete o
  permesso revocato.
- **`BackupLog.Path` su SAF:** salva `"<NomeCartella>/auto-yyyyMMdd-HHmmss.recbak"` (leggibile sia nello storico sia in
  Diagnostica) e sia `BackupService.ApplyRetentionAsync` sia `BackupHistoryViewModel.DeleteAsync` passano il nome file a
  `IExternalFolderStore.DeleteFileByNameAsync(configuredFolder, fileName)` quando `!File.Exists(row.Path)` e
  `IsExternalTreeUri(configuredFolder)` — nessuna colonna nuova da migrare in EF.
- **Drive e offline (`saf-drive-probe.md`):** `AndroidSafFolderStore.WriteFileAsync` scrive su `OpenOutputStream(docUri, "wt")`
  (veloce sulla cache locale di Drive anche in modalità aereo), e su qualsiasi eccezione di scrittura elimina l'eventuale
  documento parziale con `DocumentsContract.DeleteDocument`; in `BackupScheduler` la copia in `TempDirectory` è sempre
  distrutta con `SecureWipe` nel blocco `finally`.

- **Backup temporaneo e `BackupService`:** `BackupService.CreateAsync` elimina `destinationPath` solo in `catch`, non dopo
  un `DeliverAsync` riuscito: per questo `BackupScheduler` rimuove `paths.TempDirectory/recordum-autobk-{guid}.recbak` nel
  proprio blocco `finally` con `SecureWipe.DeleteFile`.
- **Nessun `TryAdd` nel core:** `IExternalFolderStore` è un servizio di piattaforma (come `IFolderPicker`) e sta fuori da
  `AddRecordumCore` (`CoreCompositionTests.Core_does_not_register_the_platform_services`): ogni testa (`AddRecordumDesktopShell`,
  `AndroidHead`, `AddShellDoubles`, `PhoneTestDoubles`) lo registra esplicitamente.

- [ ] **Step 1: test rossi** (`AutoBackupExternalStoreTests`, Review Focus 5): un `BackupScheduler` con fake
  `IExternalFolderStore` (`IsExternalTreeUri => true`): (a) esito riuscito consegna i byte, lascia `BackupLog` leggibile e
  cancella la copia temporanea in `TempDirectory` (`recordum-autobk-*` assente); (b) consegna in errore NON scrive `backup_log`
  e cancella comunque il temporaneo; (c) ritenzione con `retention_count = 2` chiama `DeleteFileByNameAsync` per il più
  vecchio al terzo backup (avanzando `FakeClock` oltre `frequency_days`); (d) `BackupHistoryViewModel.DeleteAsync` legge
  `backup.auto.path` via `IAppSettingService` e chiama `DeleteFileByNameAsync`; (e) `RestoreService` di un `.recbak` del
  computer mantiene `backup.auto.path` del telefono (`RestoreKeepsDeviceSettingsTests` e `SyncCatalogGuardTests` verdi).
- [ ] **Step 2:** implementare `IExternalFolderStore`, `LocalFileExternalFolderStore`, registrarlo in `AddRecordumDesktopShell`
  / `AddShellDoubles` / `PhoneTestDoubles` e aggiornare `CoreCompositionTests`; adattare `BackupScheduler` (pulizia `finally`
  con `SecureWipe`), `BackupService`, `BackupHistoryViewModel` (`IAppSettingService` + `IExternalFolderStore`) e
  `BackupSettingsViewModel` (`DisplayFolder` / `IsFolderReadOnly`).
- [ ] **Step 3:** implementare `AndroidFolderPicker` (`ACTION_OPEN_DOCUMENT_TREE` + `TakePersistableUriPermission`) e
  `AndroidSafFolderStore` (`DocumentsContract` senza AndroidX), cablare `MainActivity.OnActivityResult` (`RequestCodePickFolder = 1002`),
  registrare in `AndroidHead` e rimuovere `NullFolderPicker` da `PhoneShellServices` (aggiungendolo a `PhoneTestDoubles` per
  i test headless); aggiornare `DataAndBackupPage.axaml` (`DisplayFolder`, sola lettura per URI SAF).
- [ ] **Step 4:** build soluzione + suite `Data`/`Presentation`/`UI` verdi + build Android + `check-manifest.sh`. **Sul Galaxy**
  (Backup ora + `install-phone.sh`): scegliere una cartella su Google Drive (o locale) con `"Sfoglia…"`, impostare passphrase,
  toccare `"Prova"` → il `.recbak` compare nella cartella Drive e la riga dello storico è leggibile; poi impostare frequenza
  `0` giorni (altrimenti `BackupScheduler.RunDueAsync` torna `NotDue` finché `last_run_utc + frequency_days > UtcNow`) e
  verificare al backup successivo che la ritenzione elimini il vecchio; ripristino di un `.recbak` del computer lascia la
  cartella scelta sul telefono; riavvio del telefono conserva il permesso persistente (`RunDueAsync` all'avvio successivo riesce).
- [ ] **Step 5:** commit `feat(phone,data): backup automatico su cartella SAF e astrazione IExternalFolderStore`.

---

### Task 10: `IClipboard` Android (§11.1), "Copia i dettagli" pre-DI e guardia sulle astrazioni di host in `AndroidHead`

- [x] Fatto 2026-12-11 (agy, verifica Claude) in 6f9104ed: `AndroidClipboard`, `IAppHead.CopyToClipboardAsync`,
  `NullClipboard` solo nella shell del computer, guardia `DeferredToAndroidHead` (rosso provato togliendo `IClipboard`).
  `IFolderPicker`/`IExternalFolderStore` entrano nella guardia col Task 9. APK Release e `check-manifest` ok. Da
  provare sul Galaxy solo se capita una schermata d'errore ("Copia i dettagli").

**Livello:** Sonnet (Claude — codice Android `ClipboardManager`, `PhoneStartupHost`, e guardia statica/DI di
`PhoneShellServicesTests`; agy solo eventuale refactoring guidato).
**Fermarsi e salire:** la guardia DI accetta per errore un `Null*` al posto di un servizio che Android deve avere, oppure un
nuovo servizio viene aggiunto a `AvaloniaShellServices.AddRecordumDesktopShell()` senza essere coperto.

**Files:**
- Create: `src/Recordum.Android/Services/AndroidClipboard.cs` (**nuovo** — usa `ClipboardManager` + `ClipData.NewPlainText`)
- Modify: `src/Recordum.UI/Bootstrap/IAppHead.cs` (`Task<bool> CopyToClipboardAsync(string text)` per "Copia i dettagli"
  pre-DI), `src/Recordum.Desktop/DesktopHead.cs` (`false`),
  `src/Recordum.UI/App.axaml.cs` (passa `head.CopyToClipboardAsync` al costruttore di `PhoneStartupHost`),
  `src/Recordum.UI/Bootstrap/AvaloniaShellServices.cs` (sposta `IClipboard -> NullClipboard` dentro `AddRecordumDesktopShell`
  così ogni testa dichiara il suo `IClipboard` esplicitamente),
  `src/Recordum.Android/AndroidHead.cs` (registra `IClipboard -> AndroidClipboard` e implementa `CopyToClipboardAsync` con
  `ClipboardManager` per la schermata fatale pre-DI),
  `src/Recordum.UI/Phone/PhoneStartupHost.cs` (costruttore accetta `Func<string, Task<bool>>? copyToClipboard = null`;
  `ShowFatal` prova prima il callback della testa, poi ripiega su `TopLevel.Clipboard` in headless/desktop)
- Modify: `tests/Recordum.UI.Tests/Fixtures/PhoneTestDoubles.cs` (completa i doppi headless `NullClipboard`, `NullFolderPicker`,
  `NullCameraCapture`, `LocalFileExternalFolderStore` e li aggancia in `PrivateDbHost` / test `Phone/*` quando si usa
  `AddRecordumPhoneShell()`, evitando `InvalidOperationException` su `PhoneSettingsPage` / `PhoneStartupHostTests` senza
  rimettere `Null*` in `AddRecordumPhoneShell()`), `tests/Recordum.UI.Tests/Fixtures/FakeAppHead.cs` (`CopyToClipboardAsync`)
- Modify: `tests/Recordum.UI.Tests/Phone/PhoneShellServicesTests.cs` (aggiorna e rafforza la guardia, vedi sotto)

**Interfaces — Consumes / Produces:**

```csharp
// src/Recordum.Android/Services/AndroidClipboard.cs
namespace Recordum.Android.Services;
public sealed class AndroidClipboard(global::Android.Content.Context context) : IClipboard // nuovo
{
    public void SetText(string text);
}
```

**Decisioni (§11.1 e §14):**
- Sul computer (`spec §11.1`): `IClipboard` rimane `NullClipboard` dentro `AddRecordumDesktopShell()` (salvo diversa risposta
  dell'autore alle domande finali); sul telefono `AndroidHead.AddShellServices` registra `AndroidClipboard`.
- Guardia anti-dimenticanza in `PhoneShellServicesTests`: siccome `Recordum.UI.Tests` è `net10.0` e non può caricare l'assembly
  `net10.0-android`, il test:
  1. Confronta tutti i `ServiceType` di `AddRecordumAvaloniaCommon().AddRecordumDesktopShell()` più le astrazioni richieste
     dai ViewModel/Pagine del telefono (`ICameraCapture`, `IExternalFolderStore`, `IFolderPicker`, `IClipboard`, `IApplicationLifetime`,
     `IDeviceKeyAccess`): ciascuno deve stare in `AddRecordumPhoneShell()` (con implementazione reale, **non** `Null*` tranne
     l'elenco esplicito delle funzioni spente per contratto sul telefono: `IFolderOpener`, `IExportDialogLauncher`,
     `ISaveFileDialog`, `IScreenColorPicker`, `IEditorAvailability`, `NullClipboard` su Desktop) **oppure** nell'elenco chiuso
     `DeferredToAndroidHead`.
  2. Legge `src/Recordum.Android/AndroidHead.cs` dal repo e verifica che dentro `AddShellServices` esista una registrazione
     esplicita (`AddSingleton<...>` / `AddScoped<...>` — mai `TryAdd`) per **ogni** tipo di `DeferredToAndroidHead`
     (`IApplicationLifetime`, `IDeviceKeyAccess`, `ICameraCapture`, `IFolderPicker`, `IExternalFolderStore`, `IClipboard`).

- [ ] **Step 1: test rossi** (`PhoneShellServicesTests`): aggiungere la guardia su `DeferredToAndroidHead` vs `AndroidHead.cs` e
  l'asserzione anti-`Null*` su `AddRecordumPhoneShell()`; provare a commentare una registrazione finta / ripristinare e
  verificare che il test diventi rosso con un messaggio che nomina il tipo mancante; aggiungere test su `PhoneStartupHostTests`
  che "Copia i dettagli" invochi il callback di testa anche senza contenitore DI avviato.
- [ ] **Step 2:** implementare `AndroidClipboard`, spostare `IClipboard` in `AddRecordumDesktopShell` / `AndroidHead`,
  collegare il fallback pre-DI in `PhoneStartupHost.ShowFatal`.
- [ ] **Step 3:** eseguire `PhoneShellServicesTests`, `PhoneStartupHostTests`, `AvaloniaShellServicesTests`,
  `DeviceKeyAccessRegistrationTests` e build Android + `check-manifest.sh` → tutti verdi.
- [ ] **Step 4:** commit `feat(android,ui): IClipboard Android, copia errori pre-DI e guardia astrazioni host`.

---

### Task 11: Verifica del manifesto di `DOGFOODING.md` sul telefono a 360 × 780 e rifiniture visive

- [x] Fatto 2026-12-13 (agy pool Claude + Claude, dal Mac) in `75564456`: `PhoneDogfoodingManifestoTests` (18 casi, 9
  archetipi × chiaro/scuro, più `7b` sessione) — scritto da agy (Gemini a quota esaurita, pool Claude Sonnet); due difetti
  trovati: `ScaleMax` a 424 px nel foglio del valore (corretto con `MetricCellView.Stacked`, solo per le celle con scala,
  valori di base spostati negli stili perché un valore locale vinceva sullo stile; asserzione strutturale con rosso provato)
  e Salva del diario a 36 px (→ 40). PNG guardati da Claude. Suite UI: 1275/1278 sul Mac, i 3 rossi
  (`DiaryEditorKeyboardTests`, undo con Ctrl) sono rossi anche senza le modifiche (piattaforma macOS). I due dubbi dei PNG
  (Umore «Molto buono · 40», astinenza a 0:00:00 sulla riga) erano dei test, non dell'app: semina della scala finita
  nel ramo Decimal e orologio della Home che in headless non batte, corretti nel commit successivo. Nota minore: a 360 px
  il nome dell'astinenza si tronca («Smettere di f…») accanto all'orologio. Restano i PNG all'autore e la prova sul Galaxy.

**Livello:** Sonnet per i test end-to-end headless e fix mirati; **Haiku / agy** per generazione fixture/PNG; Claude rivede
tutti i PNG.
**Fermarsi e salire:** qualsiasi riga della tabella `docs/DOGFOODING.md` costringe a lasciare il telefono o a scrivere in una
vista del computer non adattata a 360 px.

**Files:**
- Create: `tests/Recordum.UI.Tests/Phone/PhoneDogfoodingManifestoTests.cs` (**nuovo** — esercita da codice e produce PNG a
  **360 × 780** chiaro e scuro per tutte le 9 righe di `docs/DOGFOODING.md`)
- Modify: eventuali rifiniture mirate emerse dai PNG in `src/Recordum.UI/Phone/` (`PhoneMeasuredSheet.axaml`,
  `PhoneSeriesSheet.axaml`, `PhoneStateSheet.axaml`, `PhoneRelapseSheet.axaml`, `PhoneQuickNoteSheet.axaml`,
  `PhoneDiaryPage.axaml`, `PhoneUndoToast.axaml`, `PhoneHabitView.axaml`, `PhoneSettingsPage.axaml.cs`)

**Interfaces:** nessuna nuova.

- [ ] **Step 1:** scrivere `PhoneDogfoodingManifestoTests`: fixture coi 9 archetipi del manifesto (`Routine del mattino`,
  `Attività generiche`, `Smettere di qualcosa`, `Evacuazioni`, `Lettura`, `Umore`, `Allenamento` con metriche+sessione,
  `Diario del cibo` Nota veloce, `Diario della giornata` Diario): provare ogni gesto dalla Home (e dove previsto dalla pagina
  dell'abitudine), verificando bersagli tattili (`MinHeight / Bounds.Height >= 40 px`), nessun testo troncato oltre bordo a
  360 px, chiaro e scuro, più Annulla per 5 s e fogli sopra tastiera.
- [ ] **Step 2:** eseguire `PhoneDogfoodingManifestoTests`, ispezionare ogni PNG generato (chiaro e scuro), correggere
  eventuali difetti di spaziature/contrasto/allineamento.
- [ ] **Step 3:** rieseguire tutta `Recordum.UI.Tests` → verde.
- [ ] **Step 4:** commit `test(ui): copertura completa del manifesto DOGFOODING.md su telefono a 360x780`.

---

### Task 12: Chiusura dell'onda 5

**Livello:** Opus per la review dell'intero branch; **Haiku** per documenti; autore + Claude sul Galaxy S21.

- [ ] **Step 1 — Checklist §5 sul Galaxy S21 (coi dati veri / flusso completo):** Backup ora prima di `install-phone.sh`
  (Release firmata, mai `adb uninstall`); completare e spuntare `docs/CHECKLIST.md` §5 "Telefono":
  1. Le **9 righe** di `docs/DOGFOODING.md` fatte dal telefono con le dita dell'autore: spunta, `+1`, `Inizia` astinenza,
     `▶`/`■` sessione, `"Annulla"` entro 5 s (incluso dopo `■`), valore numerico con virgola e `"per un altro giorno"`,
     a serie con precompilazione e timer in testa, Stato a un tocco, `"Segna la ricaduta"`, Nota veloce con foto, Diario in
     `TextBox` serif con **autocorrezione nativa Samsung/Gboard** e `#tag`.
  2. Fotocamera (`Scatta` senza permesso `CAMERA`, annullamento senza riga vuota anche uccidendo Recordum, foto ruotata dal
     sensore raddrizzata).
  3. Notifica del timer (`POST_NOTIFICATIONS` chiesto solo al primo timer, cronometro coerente, visibile su schermata di blocco
     senza suono né `"Ferma"`, sopravvive a `am kill`, tocco riapre l'abitudine dopo sblocco, `am force-stop` + riapertura
     riallinea dal DB).
  4. Backup automatico in cartella scelta dal selettore Google Drive (`"Prova"` + ritenzione + ripristino che conserva la
     cartella).
  5. Prove ricorrenti di §5 da rifare a ogni onda: tempo dall'icona alla Home (`startup … home=`, aggiornando spec §16 se
     cambiato), tastiera sopra fogli e diario, impronta/blocco schermo.
- [ ] **Step 2 — Guardie finali:** `scripts/android/check-manifest.sh` sull'APK Release unito (`0` permessi `INTERNET`/`CAMERA`,
  `allowBackup="false"`, `POST_NOTIFICATIONS` presente, `<queries>` camera).
- [ ] **Step 3 — Documenti (`Haiku` o Claude):**
  - `CLAUDE.md` §4 (`ICameraCapture`, `IExternalFolderStore`, `IClipboard` in `AndroidHead` e relativa guardia) e §7 (nuovi test
    del telefono e PNG 360 × 780).
  - `docs/ARCHITECTURE.md` (fogli dal basso unificati per Home e pagina abitudine, Diario `TextBox` + bozza, `ICameraCapture` su
    `MediaStore` senza `IS_PENDING`, notifica timer riallineata senza foreground service, `IExternalFolderStore` condiviso con
    il futuro sync).
  - `docs/ROADMAP.md`: aggiornare **"Dove siamo"** e spuntare il passo **5 ("Telefono: registrare tutto")** nella tabella
    `"Il percorso"`, segnando l'ingresso nel dogfooding vero dal telefono.
- [ ] **Step 4 — Suite e CI:** eseguire intere suite in locale (`Core`, `Data` con filtro portabile CI, `Plugins*`,
  `Presentation`, eseguibile `Recordum.UI.Tests` — annotare i totali nel registro) e verificare CI verde su Linux, Windows e
  Android.
- [ ] **Step 5 — Review dell'intero branch (`Opus` / multi-modello):** rivedere l'intero diff da `telefono-onda4..HEAD` (o
  `main..HEAD`), applicare ogni correzione con test rosso-poi-verde e rieseguire CI verde.
- [ ] **Step 6 — Chiusura con l'autore:** mostrare tutti i PNG (360 × 780, chiaro e scuro) di fogli, toast Annulla, Diario e
  Dati e backup all'autore; prova finale dell'autore sul Galaxy coi dati veri; PR verso `main` e merge dell'autore.

---

## Parole

> Le nuove chiavi vanno in `Strings.resx`, `Strings.it.resx` e `Strings.Designer.cs` (a mano, fuori da agy) e devono passare
> `GlossaryGuardTests` (`docs/GLOSSARY.md`: mai scrivere "gradino", "step", "lapse", "pulito", "serie" per streak). Dove una
> chiave esiste già con lo stesso testo (`Strings.Dialog_Cancel` / `Strings.Confirm_Delete` / `Strings.Abstinence_Start` /
> `Strings.Head_Abstinence_Lapse` / `Strings.HabitScreen_QuickAdd_Save` / `Strings.Home_StripHeader_Today` /
> `Strings.Startup_CopyDetails`), si riusa quella senza duplicare.

| Chiave | English | Italiano |
|---|---|---|
| `Phone_Undo_Action` | Undo | Annulla |
| `Phone_Undo_Checked` | {0} · done | {0} · fatto |
| `Phone_Undo_Counter` | {0} · {1} today | {0} · {1} oggi |
| `Phone_Undo_Session` | {0} · {1} | {0} · {1} |
| `Phone_Undo_Abstinence` | {0} · started | {0} · iniziata |
| `Phone_Sheet_AnotherDay` | for another day | per un altro giorno |
| `Phone_Sheet_Done` | Done | Fine |
| `Phone_Sheet_AddSet` | Add set {0} | Aggiungi la serie {0} |
| `Phone_Sheet_SetLabel` | Set {0} | Serie {0} |
| `Phone_Sheet_LoggedSetRow` | set {0} | serie {0} |
| `Phone_Sheet_RecordValue` | Log {0} {1} | Registra {0} {1} |
| `Phone_Sheet_Record` | Log | Registra |
| `Phone_Sheet_NotePlaceholder` | A note for this day… | Una nota per questo giorno… |
| `Phone_Sheet_StateHint` | One tap logs and closes. | Un tocco registra e chiude. |
| `Phone_Sheet_WritingOnDay` | Writing for {0} | Stai scrivendo per {0} |
| `Phone_Relapse_Title` | Log a relapse | Segna una ricaduta |
| `Phone_Relapse_FreeSince` | free for {0} | libero da {0} |
| `Phone_Relapse_When` | When | Quando |
| `Phone_Relapse_Now` | Now | Adesso |
| `Phone_Relapse_NowHint` | today at {0} | oggi alle {0} |
| `Phone_Relapse_Earlier` | Earlier… | Prima… |
| `Phone_Relapse_EarlierHint` | pick day and time | scegli giorno e ora |
| `Phone_Relapse_NoteHint` | A note, if you want… | Una nota, se vuoi… |
| `Phone_Relapse_Submit` | Log the relapse | Segna la ricaduta |
| `Phone_Relapse_Error_Future` | You can't log a relapse in the future. | Non puoi segnare una ricaduta nel futuro. |
| `Phone_Relapse_Error_BeforeStart` | The relapse time must be after the start of the period. | L'ora della ricaduta dev'essere dopo l'inizio del periodo. |
| `Phone_Diary_Write` | Write | Scrivi |
| `Phone_Diary_DraftSaved` | {0} · draft saved | {0} · bozza salvata |
| `Phone_Diary_DraftSaving` | {0} · saving… | {0} · salvataggio… |
| `Phone_Diary_TakePhoto` | Take photo | Scatta |
| `Phone_Diary_FromGallery` | From gallery | Dalla galleria |
| `Phone_Diary_PhotoCaptureFailed` | Couldn't read the photo from the camera. | Impossibile leggere la foto dalla fotocamera. |
| `Phone_Diary_CameraUnavailable` | No camera app is available on this device. | Nessuna app fotocamera disponibile su questo dispositivo. |
| `Phone_Timer_Notification_Channel` | Running timers | Timer in corso |
| `Phone_Timer_Notification_ChannelDesc` | Shown while a session or habit timer is running. | Mostrata finché un timer di sessione o abitudine è in corso. |
| `Phone_Timer_Notification_Header` | Recordum · running | Recordum · in corso |
| `Phone_Timer_Notification_Since` | since {0} | dalle {0} |
| `Phone_Timer_Notification_Paused` | {0} · paused | {0} · in pausa |
| `Phone_Backup_Auto_NoFolder` | No folder chosen yet (using private app folder) | Nessuna cartella scelta (usa quella privata dell'app) |

---

## Risposte dell'autore (2026-12-04)

Decise: valgono per l'esecuzione e non si riaprono. Le domande originali restano sotto, per il contesto.

1. Ricaduta: "Segna una ricaduta…" sul comando della pagina, "Segna la ricaduta" sul pulsante del foglio; la nota si
   salva come nota `Veloce` di quel giorno; "Prima…" chiede giorno **e** ora (dopo l'inizio del periodo, non nel futuro).
2. Barra Annulla: "{Abitudine} · fatto" (spunta), "{Abitudine} · {N} oggi" (+1), "{Abitudine} · {mm:ss}" (■),
   "{Abitudine} · iniziata" (Inizia); con un timer in corso la barra sta **sopra** la striscia del timer.
3. Diario: niente striscia di miniature per ora; col gesto Diario la Home apre direttamente `PhoneDiaryPage`, e una voce
   esistente toccata nella sezione Diario si riapre lì.
4. Foglio a serie: "Fine" (o scorrere giù) chiude **senza** registrare la riga precompilata; registra solo
   "Aggiungi la serie N".
5. Backup automatico sul telefono: l'interruttore resta **spento** finché non si sceglie una cartella col selettore; la
   cartella si mostra col nome leggibile, casella di sola lettura.
6. `IClipboard`: `NullClipboard` sul computer, Android solo sul telefono.
7. ▶/■ della sessione sulla riga: **solo sul telefono** (`SessionTimerFromHome` falso su `DesktopHead`).
8. La categoria resta "Backup" (nessun cambio di `Strings.Settings_Category_Backup`).

**Esecuzione:** come l'onda 4 — Claude scrive test rossi, brief e il codice delicato (Android, sicurezza, XAML con
trappole), agy il codice meccanico, review agy a ogni task; branch `telefono-onda5` da `telefono-onda4`.

## Domande per l'autore (storico)

Scelte di aspetto, parole o comportamento visibile lasciate aperte dalla spec (`docs/superpowers/specs/2026-11-24-telefono-onde-4-5-design.md`):

1. **Foglio "Segna la ricaduta" (`fogli.html` schermo 6):**
   - *Testo del pulsante:* `GLOSSARY.md` fissa `Segna una ricaduta…` come comando (sulla pagina abitudine), mentre il mockup del
     foglio scrive `Segna la ricaduta`. Vanno bene entrambe le forme (una sul comando della pagina abitudine, l'altra sul
     pulsante di invio del foglio)?
   - *Campo "Una nota, se vuoi…":* `AbstinencePeriod` oggi non ha una colonna note nel DB (e lo schema `SyncCatalog` è congelato
     per `unisci`). Vuoi salvare questa nota come una nota `Veloce` di quel giorno (visibile nella sezione Note dell'abitudine)
     oppure togliamo il campo nota dal foglio finché non tocca il modello?
   - *"Prima…" (`scegli giorno e ora`):* va bene mettere nel foglio sia il selettore del giorno sia l'orario (validato dopo
     l'inizio del periodo e non nel futuro), invece del solo giorno come sul computer?
2. **Testo e posizione della barra "Annulla" (`fogli.html` schermo 1):**
   - Per `+1` il mockup mostra `"Caffè · 3 oggi  Annulla"`. Che testo preferisci per spunta (`"Stretching · fatto"`?), stop `■`
     di sessione (`"Allenamento · 12:40"`?) e `Inizia` astinenza (`"Senza fumo · iniziata"`?)?
   - Quando un timer corre (`TimerStatusBar` in basso), confermi che il toast `"Annulla"` stia **sopra** la striscia del timer
     (così `⏸` e `■` restano sempre toccabili)?
3. **Diario sul telefono (`cornice.html` schermo 4):**
   - Nel `TextBox` puro, `[[foto:…]]` appare come riga di testo: vuoi anche una striscia orizzontale di miniature appena sotto o
     sopra la barra per vedere a colpo d'occhio (e togliere con `×`) le foto della voce prima di salvare?
   - Per un diario con gesto primario **Diario**, toccare l'icona a penna sulla Home apre direttamente `PhoneDiaryPage` a tutto
     schermo (senza spingere prima `PhoneHabitPage`), e nella sezione Diario della pagina abitudine toccare una voce esistente
     la riapre dentro `PhoneDiaryPage`?
4. **Foglio "A serie" (`fogli.html` schermo 3):**
   - Avendo già registrato serie 1 e 2, i campi sotto sono precompilati con i valori della serie 2 per fare prima: toccando
     `"Fine"` (o scorrendo giù il foglio) confermi che si chiuda **senza** registrare quella riga bozza, e che solo
     `"Aggiungi la serie N"` registri?
5. **Backup automatico nella cartella del selettore (`spec §10.5`):**
   - Prima che l'utente scelga una cartella con `"Sfoglia…"`, sul telefono il ripiego sulla cartella privata dell'app sparisce se
     mai disinstalla: preferisci disabilitare l'accensione del backup automatico finché non è stata scelta una cartella esterna, o
     lasciare l'accensione libera con solo il testo d'avviso `"usa quella privata dell'app"`?
   - In `DataAndBackupPage` sul telefono la vecchia casella scrivibile `FolderBox` può diventare di sola lettura mostrando il nome
     leggibile (es. `"Google Drive › Recordum"`) invece del testo `content://…`?
6. **`IClipboard` sul computer (`spec §11.1`):**
   - La spec dice `IClipboard` Null sul computer e Android sul telefono per `"Copia i dettagli"`: confermi di lasciare
     `NullClipboard` su `Recordum.Desktop` (toccando solo `AndroidHead`), oppure vuoi collegare `TopLevel.Clipboard` anche su
     `Recordum.Desktop` per Diagnostica?

7. **Sessione ▶/■ sulla riga anche sul computer? (aggiunta da Claude in revisione):**
   - Il Task 1 mette avvio/arresto della sessione dentro `CounterQuickActionHandler` dietro `QuickActionOptions.SessionTimerFromHome`
     (`true` su Android/telefono, `false` su `DesktopHead`). Vuoi ▶/■ sulla riga **anche sul computer** (basterà mettere
     `DesktopHead.SessionQuickActionOnHome => true`), oppure lasciarlo solo sul telefono?
8. **Nome della categoria "Backup" in Impostazioni (`PhoneSettingsPage`):**
   - Oggi la voce dell'elenco (`SettingsWindowViewModel.Categories`) e la barra della pagina (`PhoneSettingsCategoryPage.Header`)
     usano `Strings.Settings_Category_Backup` (`"Backup"`), mentre dentro la pagina il titolo è `"Dati e backup"`
     (`DataAndBackupPage`). Vuoi cambiare `Strings.Settings_Category_Backup` in `"Dati e backup"` su entrambe le teste
     (allineando anche i relativi test `PhoneSettingsPagesTests`) oppure lasciare `"Backup"` nell'elenco?

---

## Registro

Il registro dell'esecuzione (decisioni strada facendo, misure sul Galaxy S21, totali delle suite) sta in
`.superpowers/sdd/2026-12-04-telefono-onda-5/progress.md`.
