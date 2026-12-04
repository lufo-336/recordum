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
  test DI per ciascuna testa e guardia in `PhoneShellServicesTests` su `AndroidHead.cs` (nessun `Null*` maschera un servizio
  obbligatorio sul telefono).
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

**Livello:** Sonnet (Claude — tocca Core, Data, trigger `sync_tombstone` e firme condivise; mai Haiku né agy).
**Fermarsi e salire:** un test esistente di `CounterQuickActionHandler`, `AbstinenceService` o `ActiveTimerService` cambia
semantica sul computer, o la cancellazione da Annulla salta i trigger dell'unione.

**Files:**
- Create: `src/Recordum.Presentation/ViewModels/Quick/QuickActionResult.cs` (**nuovo**)
- Create: `src/Recordum.Core/Abstractions/Services/ActiveTimerSnapshot.cs` (**nuovo**)
- Modify: `src/Recordum.Presentation/ViewModels/Quick/IQuickActionHandler.cs`,
  `ActionQuickActionHandler.cs`, `CounterQuickActionHandler.cs`, `AbstinenceQuickActionHandler.cs`,
  `OpenScreenQuickActionHandler.cs`
- Modify: `src/Recordum.Core/Abstractions/Services/IAbstinenceService.cs`,
  `src/Recordum.Data/Services/AbstinenceService.cs`
- Modify: `src/Recordum.Core/Abstractions/Services/IActiveTimerService.cs`,
  `src/Recordum.Data/Services/ActiveTimerService.cs`
- Modify: `src/Recordum.Core/Abstractions/Services/Dtos/HomeTreeRow.cs`,
  `src/Recordum.Data/Services/Queries/HabitTreeQueryService.cs`
- Test: `tests/Recordum.Data.Tests/Services/UndoStopSessionRestoresTimerAndTombstoneTests.cs` (**nuovo**),
  `tests/Recordum.Data.Tests/Services/AbstinenceInstantLapseTests.cs` (**nuovo**), aggiornamenti ai test di
  `QuickActionHandler` e `HabitTreeQueryService`

**Interfaces — Consumes / Produces:**

```csharp
namespace Recordum.Presentation.ViewModels.Quick;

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

public sealed record QuickActionResult( // nuovo
    bool Handled, QuickActionOutcomeKind Kind, QuickActionUndoToken? Undo = null);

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

public sealed record TimerStopResult(Completion Completion, ActiveTimerSnapshot PreviousTimer); // nuovo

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
- `IQuickActionHandler.ExecuteAsync` restituisce `QuickActionResult` col token dell'entità appena creata (§10.1): l'Annulla
  sa l'id esatto da togliere senza indovinare "l'ultima riga", proteggendo dati vicini.
- Le note opzionali della ricaduta non aggiungono una colonna a `abstinence_periods` (`SyncCatalog` congelato per `unisci`):
  si salvano nel `PhoneRelapseSheet` tramite `INoteService.CreateAsync` come `NoteCategory.Veloce` ancorata al giorno.
- `HabitTreeQueryService` legge `HabitConfig` (`HasIntegratedTimer && TimerMode == TimerMode.Session`) e `ActiveTimers` nella
  stessa query in blocco della Home, senza query per riga.

- [ ] **Step 1: test rossi** (`UndoStopSessionRestoresTimerAndTombstoneTests`, Review Focus 1): avviare una sessione alle `t0`,
  mettere in pausa 5 min, riprendere, fermare con `StopWithSnapshotAsync` → `Completion` salvata, `ActiveTimer` rimosso;
  chiamare `ICompletionService.DeleteAsync(completion.Id)` + `IActiveTimerService.RestoreAsync(result.PreviousTimer)`:
  asserire che `sync_tombstone` contenga `completion.Id`, che `Completions` sia vuota, e che `ActiveTimer` abbia ancora
  `StartedAtMs == t0`, `AccumulatedPausedMs == 300_000` e durata attiva invariata (non ripartita da zero); verificare anche
  il caso "era in pausa al momento di `■`" (`PausedAtMs` conservato) e il rifiuto `TimerAlreadyActiveException` se nel
  frattempo un altro timer è partito. `AbstinenceInstantLapseTests`: `StartAsync` torna il `Guid` creato (o `null` al secondo
  tentativo), `LapseAtAsync` chiude al millisecondo esatto, lancia `ArgumentOutOfRangeException` sul futuro e
  `AbstinenceLapseBeforeStartException` prima di `StartedAtMs`. Rosso provato prima del codice.
- [ ] **Step 2:** implementare `QuickActionResult`, aggiornare `ActionQuickActionHandler` (restituisce `CompletionUndoToken`
  su nuova spunta; lascia invariata la conferma su spunta già presente → `Unchecked` senza token), `CounterQuickActionHandler`
  (se `TimerMode == Session`: se `day is null` e timer assente → `StartAsync` + `SessionStarted`; se timer attivo →
  `StopWithSnapshotAsync` + `SessionStopped` + token; se `day != null && day != today` → `OpenSheetOrScreen`; se non sessione
  e 0 metriche → `+1` + `CounterIncremented` + token; altrimenti `OpenSheetOrScreen`), `AbstinenceQuickActionHandler`
  (`StartAsync` torna `Guid?` → `AbstinenceStarted` + `AbstinenceStartUndoToken`), `OpenScreenQuickActionHandler`
  (`OpenSheetOrScreen`).
- [ ] **Step 3:** aggiornare `AbstinenceService`, `ActiveTimerService`, `HabitTreeQueryService` e tutti i chiamanti/test
  esistenti in Presentation (`QuickActionHandlerTests`, `HomeRowViewModelTests`). Eseguire `Recordum.Data.Tests` e
  `Recordum.Presentation.Tests` → tutti verdi.
- [ ] **Step 4:** commit `feat(core,data): QuickActionResult con token Annulla, LapseAtAsync e RestoreAsync del timer`.

---

### Task 2: Sessione (`▶` / `■`) e barra "Annulla" per 5 s dalla Home

**Livello:** Sonnet (Claude per `HomeViewModel`, `QuickLogIconConverter` e test rossi; **agy** per `UndoToastViewModel` e
vista/animazione discreta della barra in `PhoneShell`).
**Fermarsi e salire:** la riga Home sul computer apre una scheda per una Sessione invece di avviare/fermare, oppure il
timer di 5 s perde riferimento a `PhoneShell` dopo `RebuildShell`.

**Files:**
- Create: `src/Recordum.Presentation/ViewModels/Home/UndoToastViewModel.cs` (**nuovo**)
- Create: `src/Recordum.UI/Phone/PhoneUndoToast.axaml(.cs)` (**nuovo**)
- Modify: `src/Recordum.Presentation/ViewModels/HomeRowViewModel.cs` (`HasSessionTimer`, `IsSessionTimerRunning`,
  `QuickActionExecutedEventArgs` con `QuickActionResult`, refresh stato sessione)
- Modify: `src/Recordum.Presentation/ViewModels/HomeViewModel.cs` (`Subscribe` anche a `WellKnownEvents.TimerStarted` e
  `WellKnownEvents.TimerStopped`; `RecordRequestedFor` solo su `Kind == OpenSheetOrScreen`; `UndoRequested` / evento o
  esposizione pulita dell'ultimo `QuickActionResult` annullabile)
- Modify: `src/Recordum.UI/Converters/QuickLogIconConverter.cs` (o aggiunta di `QuickLogSessionIconConverter` + binding in
  `src/Recordum.UI/Views/Rows/HabitRow.axaml`: `Icon.Play` / `Icon.Square` quando `HasSessionTimer`)
- Modify: `src/Recordum.UI/Phone/PhoneShell.axaml(.cs)` (integra `PhoneUndoToast` sopra la barra in basso e sopra
  `_timerBar`, svuota/rilascia su `Dispose`)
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

**Decisioni:**
- `UndoToastViewModel` usa `IClock.UtcNow` e `ITickSourceFactory` (intervallo 250 ms o scadenza controllata con `IClock`), mai
  `Task.Delay`: scadenza deterministica nei test e zero perdite dopo `Dispose`.
- Testo di `fogli.html` schermo 1: per spunta, `+1` ("{Abitudine} · {N} oggi"), `■` ("{Abitudine} · {mm:ss}") e `Inizia`
  astinenza; toccare `▶` (avvia sessione, non registra ancora) **non** mostra Annulla (basta `■` o la striscia del timer,
  come in `fogli.html` didascalia 4).
- La barra "Annulla" si disegna **solo in `PhoneShell`** (sopra la barra del timer se visibile, sopra i tab altrimenti),
  così la finestra del computer resta invariata; un secondo tocco sostituisce subito il toast precedente e azzera i 5 s.

- [ ] **Step 1: test rossi** (`UndoToastViewModelTests`): `Show` rende visibile con messaggio atteso; avanzare `FakeClock` di
  `4,9 s` → resta visibile, a `5,0 s` sparisce da solo; secondo `Show` resetta la scadenza a nuovi `5,0 s`; eseguire
  `UndoCommand` durante l'attesa disattiva il comando mentre `IsUndoing`, chiama il servizio esatto (`DeleteAsync` per spunta/`+1`,
  `DeletePeriodAsync` per `Inizia`, `DeleteAsync` + `RestoreAsync` per `■`) e nasconde il toast; errore nel servizio non
  crashia. `PhoneHomeUndoAndSessionTests`: riga Sessione mostra `Icon.Play` poi `Icon.Square` al tocco, striscia
  `TimerStatusBar` compare sopra i tab; `■` registra e mostra `PhoneUndoToast` in cima alla Home (PNG chiaro+scuro 360×780).
- [ ] **Step 2:** aggiornare `HomeRowViewModel`, `HomeViewModel` e `HabitRow.axaml` / `QuickLogIconConverter`; verificare che
  tutti i test di `HomeViewModelTests` sul computer restino verdi.
- [ ] **Step 3:** scrivere `UndoToastViewModel` e `PhoneUndoToast`, collegare in `PhoneShell` (riattaccare/ricostruire pulito in
  `BuildShell` / `Dispose`). Verificare `PhoneHomeUndoAndSessionTests` e ispezionare i PNG `phone-home-undo-*` e
  `phone-home-session-*`.
- [ ] **Step 4:** commit `feat(phone): sessione ▶/■ sulla riga Home e toast Annulla 5 s`.

---

### Task 3: Coordinatore dei fogli (`PhoneSheetCoordinator`), foglio valore (`PhoneMeasuredSheet`) e foglio Stato (`PhoneStateSheet`)

**Livello:** Sonnet (Claude per `PhoneSheetCoordinator`, cambio giorno dentro il foglio, tastiera/fuoco e fix larghezza
comandi in `PhoneHabitView`; **agy** per il layout XAML di `PhoneMeasuredSheet` e `PhoneStateSheet` dai mockup).
**Fermarsi e salire:** aprire un foglio dalla Home cambia tab o spinge `PhoneHabitPage`, oppure la tastiera numerica copre
il pulsante di salvataggio su 360 × 780.

**Files:**
- Create: `src/Recordum.UI/Phone/PhoneSheetCoordinator.cs` (**nuovo**)
- Create: `src/Recordum.UI/Phone/PhoneMeasuredSheet.axaml(.cs)` (**nuovo**)
- Create: `src/Recordum.UI/Phone/PhoneStateSheet.axaml(.cs)` (**nuovo**, sostituisce `StateCommandView` nel foglio telefono)
- Modify: `src/Recordum.UI/Phone/PhoneShell.axaml(.cs)` (in `OnRowOpened`, con `_home.RecordRequestedFor == id` chiama
  `PhoneSheetCoordinator` e **resta sulla Home**, senza spingere `PhoneHabitPage`)
- Modify: `src/Recordum.UI/Phone/PhoneHabitView.axaml(.cs)` (in `OnRecordClick` usa `PhoneSheetCoordinator` con il proprio
  `HabitScreenViewModel`; in `RebuildCommand` sistema `CommandAlignment = Stretch` per i comandi in basso di onda 4)
- Test: `tests/Recordum.UI.Tests/Phone/PhoneMeasuredAndStateSheetTests.cs` (**nuovo**, con PNG 360×780 chiaro/scuro)

**Interfaces — Consumes / Produces:**

```csharp
namespace Recordum.UI.Phone;

/// Apre in SheetHost il foglio giusto per il caso dell'abitudine. Se aperto dalla Home usa uno scope DI effimero sul
/// giorno della Home (restituisce true se ha registrato); se aperto da PhoneHabitPage riusa lo screen già caricato.
public sealed class PhoneSheetCoordinator // nuovo
{
    public Task<bool> OpenForHomeRowAsync(
        PhoneShell shell, IServiceScopeFactory scopes,
        Guid habitNodeId, DateOnly? day, HabitScreenViewModel? existing = null);
    public Task<bool> OpenForHabitScreenAsync(SheetHost sheet, HabitScreenViewModel screen, Control themeAnchor);
}
```

**Decisioni:**
- Il foglio **mostra sempre il giorno su cui si scrive**: "oggi" quando `SelectedDay == CurrentDay`, oppure pillola gialla di
  avviso (`Brush.Warning` / stile `.daychip` di `fogli.html`) quando `SelectedDay != CurrentDay` (sia arrivato dalla Home su un
  giorno passato, sia scelto nel foglio con "per un altro giorno").
- `"per un altro giorno"` apre dentro al foglio stesso il selettore data (`Calendar` con `DisplayDateEnd <= CurrentDay`), senza
  spingere una pagina sopra il foglio; cambiando giorno ricarica `Screen.SelectDayAsync(day)`.
- `PhoneMeasuredSheet` (`fogli.html` schermo 2): prima metrica numerica grande in alto (`Height=56`, `FontFeatures="+tnum"`,
  `TextInputOptions.ContentType="Number"`, fuoco automatico all'apertura del foglio, suffisso unità dentro il riquadro); se
  ci sono più metriche le impila una sotto l'altra; campo nota (`"Una nota per questo giorno…"`), pulsante a tutta larghezza
  col colore dell'abitudine (`"Registra …"`), e si chiude solo quando `SaveAsync` riesce con `ErrorMessage == null`.
- `PhoneStateSheet` (`cornice.html` schermo 2): scaglioni verticali alti ≥ 44 px con numero a sinistra ed etichetta, pieno
  col colore dell'abitudine per lo scaglione attivo di quel giorno; campo nota; un tocco sullo scaglione salva e **chiude
  subito il foglio** (chiude il difetto di coda dell'onda 4); con scale > 10 scaglioni o decimali liberi ripiega sulle celle.

- [ ] **Step 1: test rossi** (`PhoneMeasuredAndStateSheetTests`): tocco su icona rapida di `Lettura` (Contatore misurato) e
  `Umore` (Stato) dalla Home → `Sheet.IsOpen == true` e `Today.StackDepth == 1` (nessuna `PhoneHabitPage` spinta); da
  `PhoneHabitView` → il pulsante in basso apre lo stesso tipo di foglio; in `PhoneMeasuredSheet` scrivere `"35,5"` (cultura
  it-IT) e nota → registra `35.5m` sul giorno mostrato e chiude il foglio; toccare `"per un altro giorno"` → mostra chip del
  giorno passato nel foglio e registra `IsRetroactive == true`; in `PhoneStateSheet` il tocco sullo scaglione salva con
  eventuale nota e chiude il foglio; PNG chiaro+scuro 360×780 per entrambi. Rosso provato prima dei fogli nuovi.
- [ ] **Step 2:** implementare `PhoneSheetCoordinator`, allineare `RebuildCommand` e `OnRecordClick` in `PhoneHabitView`,
  instradare `OnRowOpened` in `PhoneShell` quando `recording == true`.
- [ ] **Step 3:** scrivere `PhoneMeasuredSheet` e `PhoneStateSheet` (verifica di focus e `TextInputOptions.ContentType`), far
  girare `PhoneMeasuredAndStateSheetTests`, ispezionare i PNG.
- [ ] **Step 4:** commit `feat(phone): coordinatore fogli, foglio Contatore con valore e foglio Stato`.

---

### Task 4: Foglio "A serie" con serie di oggi e precompilazione (`PhoneSeriesSheet`), e foglio ricaduta (`PhoneRelapseSheet`)

**Livello:** Sonnet (Claude per ViewModel `CounterSeriesQuickAddViewModel` + validazione orario ricaduta; **agy** per i due
layout XAML `PhoneSeriesSheet` e `PhoneRelapseSheet`).
**Fermarsi e salire:** cambiare `CounterSeriesQuickAddViewModel` rompe il flusso a batch del computer (`SeriesQuickAddViewTests`),
o due registrazioni consecutive a serie duplicano `SegmentIndex` / perdono la precompilazione.

**Files:**
- Create: `src/Recordum.UI/Phone/PhoneSeriesSheet.axaml(.cs)` (**nuovo**)
- Create: `src/Recordum.UI/Phone/PhoneRelapseSheet.axaml(.cs)` (**nuovo**)
- Modify: `src/Recordum.Presentation/ViewModels/HabitScreen/QuickAdd/CounterSeriesQuickAddViewModel.cs`
  (`TodayLoggedSets`, caricati per `CompletionDay`; `SaveCurrentSetAndContinueAsync()`, precompila la riga successiva coi
  valori dell'ultima serie di oggi; `BindTimerContext` o uso condiviso di `TimerControlViewModel` dello screen)
- Modify: `src/Recordum.Presentation/ViewModels/HabitScreen/QuickAdd/AbstinenceQuickAddViewModel.cs`
  (`LapseAtAsync(DateTimeOffset at, string? note, INoteService? ...)` oppure comando/metodo nel foglio che chiama
  `IAbstinenceService.LapseAtAsync` e `INoteService.CreateAsync` per l'eventuale nota `Veloce`)
- Modify: `src/Recordum.UI/Phone/PhoneSheetCoordinator.cs`, `PhoneHabitView.axaml(.cs)` (su telefono anche `HabitCase.Abstinence`
  in `CanLapse` apre `PhoneRelapseSheet` dal comando in basso al posto del `Flyout` desktop)
- Test: `tests/Recordum.Presentation.Tests/ViewModels/CounterSeriesPhoneModeTests.cs` (**nuovo**),
  `tests/Recordum.UI.Tests/Phone/PhoneSeriesAndRelapseSheetTests.cs` (**nuovo**, con PNG 360×780)

**Interfaces — Consumes / Produces:**

```csharp
namespace Recordum.Presentation.ViewModels.HabitScreen.QuickAdd;

public sealed record LoggedSeriesSummary(int Number, string SummaryText); // nuovo: "serie 1" · "10 ripetizioni · 40,0 kg"

// Aggiunte su CounterSeriesQuickAddViewModel (senza toccare SaveAsync esistente usato dal desktop):
public ObservableCollection<LoggedSeriesSummary> TodayLoggedSets { get; }
public int NextSetNumber => TodayLoggedSets.Count + 1;
public Task LoadDayAsync(CancellationToken ct = default); // carica le serie già salvate del CompletionDay e precompila Series[0]
public Task<bool> RecordNextSetAndContinueAsync(CancellationToken ct = default); // salva una serie, aggiorna TodayLoggedSets, precompila la prossima e resta aperto
```

**Decisioni:**
- Modalità "una serie alla volta" sul telefono (`RecordNextSetAndContinueAsync`): ogni tocco su `"Aggiungi la serie N"` scrive
  subito una `Completion` (niente serie perse se il telefono muore fra una serie e l'altra), ricarica `TodayLoggedSets`,
  incrementa `NextSetNumber`, lascia `Series[0]` precompilato coi valori appena salvati e **mantiene aperto il foglio** finché
  l'utente tocca `"Fine"`, lo scrim o Indietro. Il pulsante batch `SaveCommand` di desktop restano identici.
- Nel foglio "A serie" il cronometro dell'abitudine (`Screen.TimerControl`), se `IsActive`, sta nell'intestazione a destra
  col pulsante `■`; premere `■` ferma e registra la sessione mantenendo aggiornato il foglio.
- `PhoneRelapseSheet` (`fogli.html` schermo 6): sostituisce del tutto `Flyout` di `AbstinenceCommandView` sul telefono; il
  pulsante `"Segna la ricaduta"` usa lo stile neutro primario (`Ink`, **mai rosso**); `"Prima…"` mostra selettore giorno +
  `TimePicker` validato su `(StartedAtMs, Clock.UtcNow]`; rimuove il ramo provvisorio `abstinence.RequestLapsePrompt()` da
  `PhoneShell.OnRowOpened`.

- [ ] **Step 1: test rossi** (`CounterSeriesPhoneModeTests`): `LoadDayAsync` popola `TodayLoggedSets` in ordine cronologico del
  giorno scelto e precompila `Series[0]` dall'ultima serie; `RecordNextSetAndContinueAsync` salva, aggiorna `NextSetNumber`
  da 3 a 4 e conserva i valori precompilati; desktop `SaveAsync` invariato. `PhoneSeriesAndRelapseSheetTests`: dalla Home
  Allenamento apre `PhoneSeriesSheet` restando sulla Home, registra 2 serie consecutive senza chiudere il foglio poi chiude
  con `"Fine"`, mostra il timer attivo e `■`; Senza fumo in corso apre `PhoneRelapseSheet`, mostra `"libero da …"`, rifiuta
  ora futura o precedente all'inizio, salva nota opzionale come `NoteCategory.Veloce`, pulsante non rosso; PNG chiaro+scuro
  360×780.
- [ ] **Step 2:** estendere `CounterSeriesQuickAddViewModel` (`TodayLoggedSets`, precompilazione e `RecordNextSetAndContinueAsync`)
  e collegare la validazione di `AbstinenceQuickAddViewModel` / nota opzionale.
- [ ] **Step 3:** scrivere `PhoneSeriesSheet` e `PhoneRelapseSheet`, collegare in `PhoneSheetCoordinator` e `PhoneHabitView`,
  togliere `RequestLapsePrompt()` da `PhoneShell.OnRowOpened`. Eseguire tutti i test Presentation + UI e guardare i PNG.
- [ ] **Step 4:** commit `feat(phone): fogli Contatore a serie e Segna una ricaduta`.

---

### Task 5: `ICameraCapture` e scatto nella Galleria Android senza `CAMERA` né `IS_PENDING` (Sonda 4)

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
- Modify: `src/Recordum.UI/Bootstrap/AvaloniaShellServices.cs` (`AddRecordumDesktopShell`: registra `ICameraCapture -> NullCameraCapture`;
  `Recordum.UI.Tests/Phone/PhoneShellServicesTests` lo esige in `AndroidHead`), `src/Recordum.Android/AndroidHead.cs`
  (registra `ICameraCapture -> AndroidCameraCapture` e avvia lo sweep delle righe vuote allo startup),
  `src/Recordum.Android/MainActivity.cs` (`OnActivityResult` consegna il risultato dell'intent camera a `AndroidCameraCapture`),
  `src/Recordum.Android/Properties/AndroidManifest.xml` (`<queries>` per `ACTION_IMAGE_CAPTURE`, **nessun** `CAMERA`)
- Test: `tests/Recordum.UI.Tests/Phone/PendingCameraCaptureStoreTests.cs` (**nuovo**), verifica su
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
  `TempDirectory/cam-{guid}.jpg` su `Result.Ok`, pulizia immediata su `Result.Canceled`), collegare `MainActivity.OnActivityResult`,
  `AndroidHead`, `AndroidManifest.xml` (`<queries>` senza `CAMERA`).
- [ ] **Step 3:** suite `Data` (`SkiaPhotoImporterTests`) e `UI` (`PendingCameraCaptureStoreTests`) verdi; build Android Release + `check-manifest.sh`
  verde. **Sul Galaxy** (dopo Backup ora, `install-phone.sh`, anche con comando di prova temporaneo o subito dopo Task 6):
  scatta e annulla → 0 righe vuote nell'album `Recordum`; scatta in verticale (`Orientation=6`) → originale dritto/salvato in
  `Pictures/Recordum`, file temporaneo assente in `TempDirectory`.
- [ ] **Step 4:** commit `feat(android): ICameraCapture via MediaStore senza CAMERA né IS_PENDING`.

---

### Task 6: Foglio "Nota veloce con le foto" (`PhoneQuickNoteSheet`) e instradamento Diario/Nota veloce

**Livello:** Sonnet (Claude per aggiornamento `JournalQuickEntryViewModel` e test foto/camera; **agy** per `PhoneQuickNoteSheet`
XAML dai mockup `fogli.html` schermo 7).
**Fermarsi e salire:** la scelta di `Scatta` perde il file temporaneo prima dell'import D10 o lascia un file JPEG in chiaro in
`TempDirectory`; oppure `Scatta` resta visibile sul computer.

**Files:**
- Modify: `src/Recordum.Presentation/ViewModels/HabitScreen/Journal/JournalQuickEntryViewModel.cs`
  (aggiunge parametro `ICameraCapture? camera = null` con `[ActivatorUtilitiesConstructor]` per DI o default null per test
  esistenti; `bool CanCapturePhoto`, `[RelayCommand(CanExecute = nameof(CanCapturePhoto))] TakePhotoAsync`, e
  `Task<(string Text, int Caret)?> CapturePhotoAsync(string text, int caret, CancellationToken ct)` condiviso col diario;
  garanzia `SecureWipe.DeleteFile` in `finally` sul file temporaneo della camera; aggiunta `ImportPathSafeAsync` riusata da
  galleria e camera senza duplicare il mapping degli errori `PhotoImportException`)
- Modify: `src/Recordum.UI/Themes/Icons.axaml` (**nuove** chiavi `Icon.Camera`, `Icon.Image` da Lucide v0.511, verificate da
  `IconCatalogTests`)
- Create: `src/Recordum.UI/Phone/PhoneQuickNoteSheet.axaml(.cs)` (**nuovo** — `fogli.html` schermo 7, con `TagMenuController`
  a misura di dito, griglia/striscia `PendingPhotos` con `×`, pulsanti `Scatta` (`IsVisible={CanCapturePhoto}`) e `Dalla galleria`,
  selettore opzionale giorno, pulsante `Salva`)
- Modify: `src/Recordum.UI/Phone/PhoneSheetCoordinator.cs`, `PhoneHabitView.axaml(.cs)`, `PhoneShell.axaml(.cs)`
  (`OpenForHomeRowAsync` su `HabitType.Journal` legge la preferenza `JournalPrimaryGesture`: se `QuickNote` apre
  `PhoneQuickNoteSheet` sulla Home; `PhoneHabitView` usa `PhoneQuickNoteSheet` per `QuickNote` e apre la pagina diario per
  `Diary` dal Task 7)
- Test: `tests/Recordum.Presentation.Tests/ViewModels/JournalQuickEntryCameraTests.cs` (**nuovo**),
  `tests/Recordum.UI.Tests/Phone/PhoneQuickNoteSheetTests.cs` (**nuovo**, con PNG 360×780 chiaro/scuro)

**Decisioni:**
- `JournalQuickEntryViewModel` estrae un unico percorso `ImportFilesAsync(IEnumerable<string> paths, CancellationToken ct)` usato
  sia da `IOpenFileDialog` ("Dalla galleria") sia da `ICameraCapture` ("Scatta"): gestione errori HEIC/Troppi pixel/Troppo grande
  identica senza codice duplicato.
- Il file temporaneo della fotocamera viene sempre cancellato con `SecureWipe.DeleteFile` subito dopo `_photoImporter.ImportAsync`
  (anche se l'import fallisce su HEIC/dimensioni).
- Su Desktop (`ICameraCapture.IsAvailable == false`), `CanCapturePhoto == false` nasconde del tutto il pulsante `Scatta`.
- `Icon.Camera` e `Icon.Image` in `Icons.axaml` rispettano il contratto di `IconCatalogTests` (viewBox 24×24, `M` assoluto
  su ogni tratto).

- [ ] **Step 1: test rossi** (`JournalQuickEntryCameraTests`): `TakePhotoAsync` con fake `ICameraCapture(Captured(tempFile))`
  importa la foto in `PendingPhotos` (modalità QuickNote) **e cancella `tempFile`**; se `_photoImporter` lancia
  `PhotoImportException`, mostra lo stesso errore e cancella comunque `tempFile`; su `Cancelled` non cambia né testo né foto
  né errori; con `NullCameraCapture` (`IsAvailable == false`) `CanCapturePhoto` è falso. `PhoneQuickNoteSheetTests`: dalla
  Home un diario con gesto `QuickNote` apre `PhoneQuickNoteSheet` senza lasciare la Home; bottone `Scatta` presente con
  camera disponibile e assente con `NullCameraCapture`; aggiunta `#tag`, thumbnail in attesa e `Salva` chiudono il foglio e
  creano la voce; PNG 360×780 chiaro e scuro. Rosso provato prima delle modifiche.
- [ ] **Step 2:** aggiungere `Icon.Camera` / `Icon.Image` in `Icons.axaml` (`IconCatalogTests` verde), aggiornare
  `JournalQuickEntryViewModel` con `ICameraCapture` e helper condiviso d'importazione.
- [ ] **Step 3:** scrivere `PhoneQuickNoteSheet`, collegare in `PhoneSheetCoordinator`, `PhoneHabitView` e `PhoneShell`; eseguire
  `Presentation` + `PhoneQuickNoteSheetTests` + `IconCatalogTests` e guardare i PNG.
- [ ] **Step 4:** commit `feat(phone): foglio Nota veloce con fotocamera, galleria e suggerimenti #tag`.

---

### Task 7: Diario sul telefono a tutto schermo (`PhoneDiaryPage`), barra sopra tastiera e `#tag` da dito (§10.2)

**Livello:** Sonnet (Claude per la trappola IME monodirezionale su `TextBox`, ciclo vita/bozza e instradamento modifica; **agy**
per `MarkdownToolbarEditor` e layout `PhoneDiaryPage`).
**Fermarsi e salire:** digitare o usare la correzione automatica nel `TextBox` fa rimbalzare il cursore a inizio/fine riga o
duplica parole; oppure i suggerimenti `#tag` finiscono sotto la tastiera o fuori dallo schermo a 360 px.

**Files:**
- Create: `src/Recordum.Presentation/ViewModels/HabitScreen/Journal/MarkdownToolbarEditor.cs` (**nuovo** — helper puro
  `ToggleHeading`, `ToggleBold`, `ToggleItalic`, `ToggleBulletList`, `InsertHash`)
- Create: `src/Recordum.UI/Phone/PhoneDiaryPage.axaml(.cs)` (**nuovo** — `ContentPage` a tutto schermo, `SetHasNavigationBar=false`,
  `cornice.html` schermo 4: intestazione `✕` + nome diario + giorno/stato bozza + `Salva`, `TextBox` in serif `Font.Serif`,
  vassoio suggerimenti `#tag` alti ≥ 44 px sopra la barra, barra `H / B / I / • / # / camera / immagine`, `KeyboardInsetTracker`
  sul margine in basso)
- Modify: `src/Recordum.Presentation/ViewModels/HabitScreen/Journal/JournalQuickEntryViewModel.cs` (espone
  `DraftStatus`: `Idle` / `Saving` / `Saved`, e `CapturePhotoAsync(text, caret, ct)` già dal Task 6)
- Modify: `src/Recordum.UI/Phone/PhoneHabitView.axaml(.cs)`, `PhoneShell.axaml(.cs)` (gesto `Diary`: tocco sulla Home o
  comando "Scrivi" della pagina abitudine o "Modifica" su una voce nella sezione Diario spinge `PhoneDiaryPage`; in `PhoneShell`
  rilascia e dispone pulito al `Popped`/`Dispose`; conferma con `PhoneConfirmationDialog` su `✕` solo quando
  `EditingEntry?.HasChanges == true` — una nuova bozza resta salvata e chiude subito!)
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
- **Tastiera e `#tag`:** `KeyboardInsetTracker.TrackMargin(this)` riduce la pagina sopra `InputPane.OccludedRect` (sonda 1),
  così la barra `H / B / I / • / # / fotocamera / immagine` poggia esattamente sopra la tastiera, e i suggerimenti `#tag`
  stanno come fascia/elenco a misura di dito (`MinHeight=44`) appena sopra la barra.
- **Bozza sempre sicura:** `JournalQuickEntryViewModel` salva già in `diary.draft.<id>` tramite `app_settings`; in chiusura con
  `✕` di una voce nuova si aspetta `FlushDraftAsync()` senza chiedere conferma; solo se si sta modificando una voce già
  salvata con cambi pendenti (`EditingEntry.HasChanges`) si chiede con `PhoneConfirmationDialog`.

- [ ] **Step 1: test rossi** (`MarkdownToolbarEditorTests`): tutti e 5 gli helper con selezione vuota, parola selezionata,
  multi-riga e toggle avanti/indietro. `PhoneDiaryPageTests` (Review Focus 4): aprire `PhoneDiaryPage` da Home/HabitPage
  (gesto `Diary`), verificare `Font.Serif`, scrivere testo lungo + `"#la"` → compaiono i suggerimenti a misura di dito (`≥ 44 px`),
  tocco su `#tag` inserisce e mantiene il cursore subito dopo, pulsanti `B` / `H` / `•` modificano al cursore, inserimento foto
  (galleria o camera fake) inserisce `[[foto:…]]`, nessuna riscrittura spuria sul VM durante la digitazione; chiudere e
  riaprire ripristina la bozza da `diary.draft.<id>`; simulare tastiera (`OccludedRect`) → barra e `#tag` restano sopra
  la tastiera; PNG chiaro+scuro 360×780.
- [ ] **Step 2:** implementare `MarkdownToolbarEditor`, stato bozza in `JournalQuickEntryViewModel`, e costruire `PhoneDiaryPage`.
- [ ] **Step 3:** collegare l'apertura/modifica da `PhoneShell` e `PhoneHabitView`, rilascio in `Popped`/`Dispose`, rieseguire
  `Presentation` + `PhoneDiaryPageTests` e ispezionare i PNG.
- [ ] **Step 4:** commit `feat(phone): Diario a tutto schermo su TextBox serif, barra e #tag`.

---

### Task 8: Notifica fissa del timer, riallineamento all'apertura e apertura dall'intent (`OnCreate` / `OnNewIntent`) (§10.4)

**Livello:** Opus o Sonnet (Claude — Android `NotificationManager`, cronometro senza foreground service, ciclo vita `MainActivity`,
coordinamento con `LockOverlay`; mai agy senza guida su Android OS).
**Fermarsi e salire:** la notifica viene rimossa al primo riallineamento dopo un errore transitorio, si chiede
`POST_NOTIFICATIONS` all'avvio anziché al primo timer, oppure il tocco a app bloccata apre l'abitudine prima dello sblocco.

**Files:**
- Create: `src/Recordum.UI/Phone/TimerNotificationPlanner.cs` (**nuovo** — logica pura `net10.0`: calcolo di
  `NotificationId` stabile per abitudine, `ChronometerWhenUtcMs = StartedAtMs + AccumulatedPausedMs`, stato in pausa,
  elenco id da annullare nel riallineamento)
- Create: `src/Recordum.UI/Phone/NotificationNavigationRouter.cs` (**nuovo** — logica pura testabile che tiene in coda
  `PendingHabitNodeId` finché `MainReady` e `!IsLocked`, poi invoca una sola volta il navigatore)
- Create: `src/Recordum.Android/Notifications/AndroidTimerNotificationCoordinator.cs` (**nuovo**)
- Modify: `src/Recordum.Android/MainActivity.cs` (`OnCreate`, `OnNewIntent` con `LaunchMode=SingleTop`, `OnResume` chiama
  `ReconcileAsync()`, `OnRequestPermissionsResult` richiama `ReconcileAsync()` se concesso `POST_NOTIFICATIONS`)
- Modify: `src/Recordum.Android/Properties/AndroidManifest.xml` (`POST_NOTIFICATIONS`; **nessun** `FOREGROUND_SERVICE`)
- Modify: `src/Recordum.UI/Phone/PhoneStartupHost.cs` (espone stato/eventi `MainReady` + `IsLocked` per
  `NotificationNavigationRouter`; `RebuildShell()` non perde un intent pendente in attesa di sblocco)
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

- [ ] **Step 1: test rossi** (`TimerNotificationPlannerTests`): due `ActiveTimer` danno `NotificationId` distinti e stabili;
  `AccumulatedPausedMs = 180_000` sposta `ChronometerWhenUtcMs` in avanti di 180 s così il netto coincide con l'elapsed;
  timer in pausa produce `IsPaused = true` e testo `PausedElapsedDisplay` congelato; `OrphanNotificationIds` trova solo gli
  id attivi non più presenti in `active_timer`. `NotificationNavigationRouterTests` (Review Focus 3): un intent arrivato prima
  di `MainReady` aspetta, mentre `isLocked == true` aspetta e non naviga ancora, appena `!isLocked` naviga **una volta sola**
  su `habitNodeId`, chiamate duplicate di `TryDispatchAsync` non riaprono la pagina.
- [ ] **Step 2:** implementare `TimerNotificationPlanner`, `NotificationNavigationRouter`, `AndroidTimerNotificationCoordinator`,
  collegare eventi/riconciliazione in `AndroidHead`/`MainActivity` (`OnCreate`, `OnNewIntent`, `OnResume`,
  `OnRequestPermissionsResult`) e `PhoneStartupHost`, aggiungere `POST_NOTIFICATIONS` in `AndroidManifest.xml`.
- [ ] **Step 3:** build Android + `check-manifest.sh` verde. **Sul Galaxy** (Backup ora + `install-phone.sh`, app nuova o
  permesso revocato con `pm revoke`): aprire app senza timer → nessun riquadro permessi; premere `▶` su una sessione →
  chiede permesso notifica, comparsa notifica fissa col cronometro uguale alla barra; bloccare schermo → visibile senza suono
  come schermo 5; mettere in pausa → notifica si ferma sul tempo congelato; `am kill io.github.lufo336.recordum` → la
  notifica resta; tocco sulla notifica → riapre e spinge la pagina dell'abitudine (anche dietro il velo `"Blocca di nuovo"`,
  dopo lo sblocco!); `am force-stop` toglie la notifica → riaprire l'app la riallinea subito dal DB; premere `■` → la
  notifica sparisce.
- [ ] **Step 4:** commit `feat(android): notifica fissa del timer con riallineamento e apertura da intent`.

---

### Task 9: Cartella del selettore (`IExternalFolderStore` / SAF) e backup automatico dal telefono (§10.5 e §10.6)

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
- Modify: `src/Recordum.Presentation/Bootstrap/RecordumServiceCollectionExtensions.cs` (registra
  `LocalFileExternalFolderStore` di default via `TryAdd`), `src/Recordum.Android/AndroidHead.cs` (sostituisce
  `IFolderPicker -> AndroidFolderPicker` e `IExternalFolderStore -> AndroidSafFolderStore`),
  `src/Recordum.UI/Phone/PhoneShellServices.cs` (toglie `NullFolderPicker` — vedi guardia Task 10!)
- Modify: `src/Recordum.Data/Backup/BackupScheduler.cs` (se `IExternalFolderStore.IsExternalTreeUri(folder)`, scrive `.recbak`
  cifrato in `paths.TempDirectory/recordum-autobk-{guid}.recbak`, usa `BackupOptions(BackupKind.Auto, LoggedPath, DeliverAsync)`
  e spazza orfani `recordum-autobk-*` con `SecureWipe`), `src/Recordum.Data/Backup/BackupService.cs` (`ApplyRetentionAsync`
  cancella via `IExternalFolderStore.DeleteFileByNameAsync` quando il file è in una cartella SAF),
  `src/Recordum.Presentation/ViewModels/Backup/BackupHistoryViewModel.cs` (usa anche `IExternalFolderStore` su `DeleteAsync`),
  `src/Recordum.Presentation/ViewModels/Backup/BackupSettingsViewModel.cs` (`DisplayFolder` risolto via
  `IExternalFolderStore.ResolveDisplayLocationAsync`, `IsFolderReadOnly`)
- Modify: `src/Recordum.UI/Views/Settings/DataAndBackupPage.axaml`, `src/Recordum.UI/Phone/PhoneSettingsPage.axaml(.cs)`
  (se onda 4 mostrava "Backup", allinea etichetta `"Dati e backup"` e sottotitolo di stato cartella/ultimo backup)
- Test: `tests/Recordum.Data.Tests/Backup/AutoBackupExternalStoreTests.cs` (**nuovo**, Review Focus 5), riesecuzione di
  `RestoreKeepsDeviceSettingsTests` e `SyncCatalogGuardTests`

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

- [ ] **Step 1: test rossi** (`AutoBackupExternalStoreTests`, Review Focus 5): un `BackupScheduler` con fake
  `IExternalFolderStore` (`IsExternalTreeUri => true`): (a) esito riuscito consegna i byte, lascia `BackupLog` leggibile e
  cancella la copia temporanea in `TempDirectory` (`recordum-autobk-*` assente); (b) consegna in errore NON scrive `backup_log`
  e cancella comunque il temporaneo; (c) ritenzione con `retention_count = 2` chiama `DeleteFileByNameAsync` per il più
  vecchio al terzo backup; (d) `BackupHistoryViewModel.DeleteAsync` chiama `DeleteFileByNameAsync`; (e) `RestoreService`
  di un `.recbak` del computer mantiene `backup.auto.path` del telefono (`RestoreKeepsDeviceSettingsTests` e
  `SyncCatalogGuardTests` verdi).
- [ ] **Step 2:** implementare `IExternalFolderStore`, `LocalFileExternalFolderStore`, adattare `BackupScheduler`,
  `BackupService`, `BackupHistoryViewModel` e `BackupSettingsViewModel` (`DisplayFolder` / `IsFolderReadOnly`).
- [ ] **Step 3:** implementare `AndroidFolderPicker` (`ACTION_OPEN_DOCUMENT_TREE` + `TakePersistableUriPermission`) e
  `AndroidSafFolderStore` (`DocumentsContract` senza AndroidX), registrare in `AndroidHead` e rimuovere `NullFolderPicker` da
  `PhoneShellServices`; aggiornare `DataAndBackupPage.axaml` (`DisplayFolder`, sola lettura per URI SAF).
- [ ] **Step 4:** build soluzione + suite `Data`/`Presentation`/`UI` verdi + build Android + `check-manifest.sh`. **Sul Galaxy**
  (Backup ora + `install-phone.sh`): scegliere una cartella su Google Drive (o locale) con `"Sfoglia…"`, impostare passphrase,
  toccare `"Prova"` → il `.recbak` compare nella cartella Drive e la riga dello storico è leggibile; al secondo test la
  ritenzione elimina il vecchio; ripristino di un `.recbak` del computer lascia la cartella scelta sul telefono; riavvio del
  telefono conserva il permesso persistente (`RunDueAsync` all'avvio successivo riesce).
- [ ] **Step 5:** commit `feat(phone,data): backup automatico su cartella SAF e astrazione IExternalFolderStore`.

---

### Task 10: `IClipboard` Android (§11.1), "Copia i dettagli" pre-DI e guardia sulle astrazioni di host in `AndroidHead`

**Livello:** Sonnet (Claude — codice Android `ClipboardManager`, `PhoneStartupHost`, e guardia statica/DI di
`PhoneShellServicesTests`; agy solo eventuale refactoring guidato).
**Fermarsi e salire:** la guardia DI accetta per errore un `Null*` al posto di un servizio che Android deve avere, oppure un
nuovo servizio viene aggiunto a `AvaloniaShellServices.AddRecordumDesktopShell()` senza essere coperto.

**Files:**
- Create: `src/Recordum.Android/Services/AndroidClipboard.cs` (**nuovo** — usa `ClipboardManager` + `ClipData.NewPlainText`)
- Modify: `src/Recordum.UI/Bootstrap/IAppHead.cs` (o parametro/delegato opzionale in `PhoneStartupHost` così "Copia i
  dettagli" nella schermata d'errore fatale funziona anche **prima** che il contenitore DI esista!),
  `src/Recordum.UI/Bootstrap/AvaloniaShellServices.cs` (sposta `IClipboard -> NullClipboard` dentro `AddRecordumDesktopShell`
  così ogni testa dichiara il suo `IClipboard` esplicitamente),
  `src/Recordum.Android/AndroidHead.cs` (registra `IClipboard -> AndroidClipboard` e fornisce `CopyToClipboard` pre-DI per
  `PhoneStartupHost`),
  `src/Recordum.UI/Phone/PhoneStartupHost.cs` (`ShowFatal` usa prima il delegato di testa / `ClipboardManager` su Android, poi
  ripiega su `TopLevel.Clipboard` in headless/desktop)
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
> chiave esiste già con lo stesso testo (`Strings.Confirm_Cancel` / `Strings.Confirm_Delete` / `Strings.Abstinence_Start` /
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

## Domande per l'autore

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
   - Il Task 1 mette avvio/arresto della sessione dentro `CounterQuickActionHandler`, che è condiviso: oggi sul computer il
     tocco su una sessione fa +1 cieco o apre la scheda. Vuoi ▶/■ sulla riga **anche sul computer** (stesso comportamento,
     meno codice), oppure solo sul telefono (il gestore riceve dalla testa se avviare il timer)?

---

## Registro

Il registro dell'esecuzione (decisioni strada facendo, misure sul Galaxy S21, totali delle suite) sta in
`.superpowers/sdd/2026-12-04-telefono-onda-5/progress.md`.
