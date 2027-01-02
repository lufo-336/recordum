# Recordum — contesto per Claude Code

> **Perché** esiste: `docs/PRODUCT.md`. **Dove siamo**: `docs/ROADMAP.md`. Questo file dice **come si lavora** qui: le
> regole e le trappole già pagate. La cronaca delle sessioni sta in `docs/MILESTONES.md`, non qui. **Com'è fatta oggi** una parte dell'app:
> `docs/manuali/` (il creatore: `creatore.md`); chi la cambia aggiorna il manuale. Un documento citato che non c'è sta nel tag
> `archivio-docs-2026-12-30` (`docs/README.md`).

## 1. Cos'è

Editor di abitudini offline, cifrato, senza account: cinque tipi (azione, contatore, astinenza, diario, stato) che si
compongono in gruppi. Serve chi vuole *capire* la propria vita (salute, allenamento, scrittura, astinenza, diario), non
gamificarla. Autore: Luca Foglia (ITS, Torino). Licenza MIT. Namespace `Recordum`.

## 2. Principi (non negoziabili)

1. **Offline-first**: dati sul dispositivo; la sync passerà dal cloud dell'utente. Un server nostro è un'ipotesi lontana
   anni e solo opzionale: l'app non ne dipenderà mai.
2. **Nessun account obbligatorio.**
3. **Privacy by default**: AI spenta al primo avvio; niente esce dal dispositivo senza consenso informato.
4. **Complessità per composizione**: gruppi di abitudini semplici, mai opzioni gonfiate sulla singola abitudine.
5. **Profondità senza intimidazione**: uso base in 30 s, il resto con progressive disclosure.
6. **Open source**, niente paywall sulle funzioni base.
7. **English-first**: ogni stringa utente in `.resx` dalla prima riga (inglese, poi italiano).
8. **Template = composizione salvata**: se un template fa X, l'utente può fare X nel builder, e ogni composizione si salva
   come template (guardia: `BuilderTemplateParityTests`; un template nuovo vuole una fixture lì).

In dubbio: privacy > convenienza · composizione > opzioni · profondità nascosta > schermata che nasconde funzioni ·
esplicito > implicito (soprattutto cascade e mapping EF).

## 3. Dove siamo

v1.0 in arrivo **su Avalonia** (`Recordum.Desktop` per Windows/Linux e `Recordum.Android` per l'APK Android); la WPF è
spenta (2026-11-24, rimossa dal repo). Checklist a schermo dell'autore: `docs/CHECKLIST.md`. Stato e prossimo
passo: `docs/ROADMAP.md` — **a fine sessione si aggiorna quella pagina**, non si aggiunge cronaca qui. Il tipo delle abitudini sta per sparire: prima
di toccare dati, creatore, Configura o pagina dell'abitudine si legge `docs/superpowers/specs/2026-12-31-abitudini-a-elementi-design.md`. Findings: tracker
`docs/phase-4-issues.md` (stati `reported / verified / triaged / in-progress / fixed / verified-fixed`).

## 4. Architettura

| Progetto | Ruolo |
|---|---|
| `Recordum.Core` | dominio e astrazioni (`IClock`, `DayBoundary`, contratti di sicurezza). C# puro. |
| `Recordum.Data` | EF Core + SQLite3MC (formato SQLCipher 4), servizi, query, migrazioni, backup/restore. |
| `Recordum.Plugins.Contracts` / `.Plugins` | contratti e host in-process dei plugin first-party. |
| `Recordum.Presentation` | `net10.0`, **zero UI**: ViewModel (CommunityToolkit.Mvvm), `Strings`, servizi portabili, bootstrap (`AddRecordumCore`, `CoreInitializer`, `RecordumOptions`). Referenzia Data: i ViewModel usano i servizi di query direttamente. |
| `Recordum.UI` | libreria **Avalonia 12** (`net10.0`): viste, `Phone/` (cornice telefono), `AppStartup` condiviso, `IAppHead`. |
| `Recordum.Desktop` | testa del computer (Windows, Linux): `Program`, `DesktopHead` (DPAPI/`libsecret`, finestre, sync). |
| `Recordum.Android` | testa del telefono (`net10.0-android`, `minSdk` 30, APK): `RecordumAndroidApplication`, `MainActivity`, `AndroidHead` (`AndroidKeystoreSecretStore`/`BiometricGate`, SAF). |
| `Plugins.ChartEngine` / `.ExportEngine` | grafici (geometria pura in `Layout`, disegnata da `Recordum.UI/Charts` e trovata con `ChartHost.Registry`) ed export (PDF, HTML, MD, JSON, CSV); li referenzia solo `Recordum.Desktop`. |

Dettagli: `docs/ARCHITECTURE.md`. Autorità tecnica: il codice, le migrazioni e `ARCHITECTURE.md`; per il sistema plugin,
provenance e cifratura la spec `docs/superpowers/specs/2026-05-13-plugin-system-design.md` (§2.4, §11). I `.docx` di un
tempo non fanno più testo.

**Il confine di Presentation lo impone il compilatore**: TFM `net10.0`, mai `-windows` né `-android` (quell'errore è il
confine che lavora); `NoWpfReferenceTests` e `PlatformNeutralityTests` asseriscono `TargetPlatformAttribute` null sulle
librerie condivise. Un ViewModel che ha bisogno dell'host lo chiede tramite un'astrazione (`ITickSource`,
`IApplicationLifetime`, `IClipboard`, `IEditorAvailability`, `IConfirmationDialog`, `IDeviceKeyAccess`, dialog e launcher)
e non legge mai un pennello da un dizionario di risorse (dichiara un'intenzione, es. `MarkerTint`). Le differenze fra
teste passano da `IAppHead` (opzioni, `ISecretStore`, `StoredKeyCap`, `DefaultHomeRows`, `AddShellServices`, `RunsSync`,
`ProposedUnlockMode`, misure/log): `DesktopHead` usa `RecordumOptions.Resolve`, `HomeRows.Comfortable` e avvia la sync;
`AndroidHead` usa `RecordumOptions.Default()` (`FilesDir`), `HomeRows.Compact`, `StoredKeyCap` infinito e `RunsSync`
falso. Ogni astrazione nuova: una per testa (Desktop, Android) e un test della registrazione DI
(`AvaloniaShellServicesTests`, `PhoneShellServicesTests`, `DeviceKeyAccessRegistrationTests`) — un servizio mancante
compila e muore all'avvio.

**Plugin**: un servizio che crea entità per conto di un plugin lo fa dentro uno scope con `IPluginContext.PluginId`
valorizzato; le funzioni first-party (grafici, export) passano da `IExtensionPoint`, senza scorciatoie.

## 5. Dominio e dati — invarianti

- Tutto è un `HabitNode` (albero via `parent_id`): abitudine o gruppo. **Astinenza** = periodi in `abstinence_period`
  (`IAbstinenceService`), non completion. **Sessione** = un elemento Tempo senza nome né unità, non un
  sesto tipo; gli intervalli sono i Tempi di un blocco.
- **Il giorno di un istante si chiede a `DayBoundary`** (da `IResetTimeResolver`: reset dell'abitudine → dei gruppi →
  `daily_reset_time`). Si risolve **una volta** in cima all'operazione e si passa giù; per più abitudini la versione
  batch. Una retroattiva si stampiglia a `NoonOf(giorno)`. Mai `DateOnly.FromDateTime(clock.UtcNow…)`, mai finestre a
  mezzanotte UTC (`DayDerivationGuardTests`, `DayBoundaryParityTests`). `reset_time` non è versionato: cambiarlo
  reinterpreta lo storico.
- **Mai `DateTime.UtcNow/Now`**: il tempo passa da `IClock`.
- `TimestampInterceptor` compila `CreatedAt`, `UpdatedAt`, `UpdatedAtMs` e `CreatedByPluginId`: i servizi non li scrivono.
- **Il ponte** (`Recordum.Core.Bridge`, `Recordum.Data/Bridge`): le schermate di oggi ricevono copie delle righe, mai le righe. In Presentation e UI un nome
  doppio (`Completion`, `HabitNode`…) è la forma vecchia (`BridgeAliases.cs`); il codice nuovo non passa di lì (`BridgeUsageGuardTests` può solo scendere).
- Scale: gli scaglioni (`scale_anchors`) sono l'unica fonte dei nomi; il valore salvato è il valore vero in `value_decimal`.
- `active_timer`: un solo timer per abitudine (UNIQUE), ed è il perno del recupero dopo un crash. Sa quale elemento e quale giro misura; i tempi già presi
  stanno in `record_drafts` (una bozza per abitudine, solo di questo dispositivo). Fermarlo scrive la registrazione e toglie tutti e due in un salvataggio solo.
- `HabitConfigHistory` fotografa ogni modifica della config (tranne id, timestamp, `quick_complete`, `ai_data_sharing`,
  `reset_time`, `streak_broken_at`).
- SQLite: booleani INTEGER 0/1; date TEXT ISO 8601; `updated_at_ms`/`completed_at_ms` INTEGER Unix ms (LWW per la sync);
  enum TEXT + CHECK; JSON in TEXT. `Note` ha solo `updated_at_ms`.
- `created_by_plugin_id` solo sulle entità top-level (`habit_node`, `habit_template`, `export_template`, `chart`), mai
  sugli eventi figli. Soft delete solo su `HabitNode` (filtro globale; `IgnoreQueryFilters()` per cestino e diagnostica).
- snake_case; cascade e indici sempre espliciti in Fluent API. Schema **3.0**, una migrazione sola (`InitialSchema`, che fino alla fine del passo 1 si rigenera); i dati 1.x e 2.x si rifiutano senza toccarli. Chi scrive `HabitConfig`/`Goal` fuori dai
  servizi si porta il proprio gate (`ValidateCrossFields`, `ck_goal_period_consistency`).
- **Unisci (`SyncCatalog`)**: ogni tabella nuova (e colonna, chiave di `app_settings` o indice unico) va classificata in
  `SyncCatalog` (la guardia lo impone), dicendo di chi è un pezzo (`OwnerColumns`: lo segue, e torna con lui) e chi la tiene in vita (`UsedBy`: cancellata
  altrove ma usata qui, resta); un CHECK su più colonne vuole la sua regola in `RowRules`, o due modifiche buone unite fermano l'unione. Chi cambia un valore, un
  giro o un testo passa da `RecordingRows.Touch`, o la correzione se ne va con una cancellazione più vecchia. Le scritture su tabelle che viaggiano passano dai trigger (un build senza
  `SyncConnectionInterceptor` non può scrivere: "no such function"); una migrazione che ricostruisce `sync_tombstone`
  toglie prima i `trg_sync_*`; durante l'unione `SyncConnectionState.Applying` va acceso solo sulla connessione aperta da EF.
  L'unione non passa dai servizi e non pubblica `habit.*` né `completion.*`: chi tiene dati a schermo ascolta anche `app.data.merged`.
- **Migrazioni**: `dotnet ef migrations add <Nome> --project src/Recordum.Data --startup-project src/Recordum.Data`
  (startup = Data). Nel file generato aggiungere `#pragma warning disable CA1861` dopo `#nullable disable`. Un
  bump di `schema_version` tocca 8 riferimenti nei test, nomi dei metodi compresi. Mai editare a mano `*.Designer.cs` e
  `*ModelSnapshot.cs` di EF. All'avvio le applica `DatabaseUpdater`, su una copia che poi prende il posto del database: mai
  `MigrateAsync` diretto nell'app. EF mette un lucchetto nel database a ogni chiamata, anche a vuoto, e lo aspetta senza scadenza (DSK-157).
  I dati di uno `schema_version` più alto si rifiutano: tornando su un branch più vecchio serve un'altra `--data-dir`.

## 6. Sicurezza e dati dell'utente

- Chiave del DB sempre da `IDbKeyProvider`: DPAPI su Windows; altrove passphrase Argon2id dietro `CachingKeyProvider`
  (l'interceptor chiede la chiave a ogni connessione). Passphrase persa = dati persi. La frase dell'unione sta in
  `sync.passphrase`, mai fuori dal DB.
- All'avvio, in quest'ordine: `RecordumOptions.Resolve(args, env)` (`--data-dir` / `RECORDUM_DATA_DIR`),
  `DataDirectoryLock.TryAcquire`, `ReconcileOrphans()`, `DetectState()`. Un salt esistente non si tronca mai.
- Passphrase sbagliata si riconosce con una **lettura** (`SqliteException` 26), non con l'apertura; `ClearAllPools()` fra
  i tentativi (una connessione in pool già chiavata ignora la chiave sbagliata).
- Su Unix cartella dati 0700; i file in chiaro di backup/restore solo in `TempDirectory`, mai nella temp di sistema
  (`SystemTempGuardTests`). `--seed-demo` rifiuta la cartella dei dati veri.
- Provider: `SQLite3MC.PCLRaw.bundle` (D9), un solo bundle SQLitePCLRaw nel grafo (`.Sqlite.Core`, mai `.Sqlite`). Il
  formato dei file resta **SQLCipher 4**: ogni chiave passa da `CipherPragmas` (senza, MC usa ChaCha20 e un DB di oggi
  risponde 26 come una passphrase sbagliata). Da cifrato a in chiaro e ritorno si passa da `DatabaseCopy` (`VACUUM INTO` con la
  chiave nell'indirizzo), mai da `rekey` né `sqlcipher_export`: `rekey` tiene in memoria tutto il database. Quell'indirizzo contiene la
  chiave e SQLite lo ripete nei suoi errori: passano solo i codici. Il `.recbak` è un formato pubblico (`docs/formats/backup-file.md`),
  versione 2; la 1 si legge per sempre, e i suoi file di prova non si possono rifare. Un journal
  caldo del bundle di prima MC non lo annulla (lo scarta): `install-linux.sh` rifiuta di aggiornare sopra un `-journal`.
  La guardia di SEC-1 (`SqlCipherProviderGuardTests`: `sqlite3mc_version` c'è, SQLite ≥ 3.50) deve restare verde.
- Prima di rendere pubblico qualcosa: `/security-review`.

## 7. Test

- **Un test di regressione si prova contro il codice rotto**: si rompe, si vede il rosso, si ripristina.
- Un parametro di stato nuovo va provato con un caso in cui il **default** risponde diverso (il "parametro muto").
- Un difetto di conversione o formattazione **si misura**, non si deduce.
- Test che confrontano etichette localizzate: fissare la cultura (in inglese alcune etichette coincidono con l'enum). La CI gira
  in inglese americano, il PC Windows in italiano: Presentation deve passare in tutte e due (`tools/suite.py veloci` lo fa).
- Su Windows, per leggere un file che SQLite tiene aperto: `FileShare.ReadWrite`.
- Una classe che chiama `SqliteConnection.ClearAllPools()`, o fa girare l'avvio, sta in una raccolta senza parallelismo (`SqlCipherPoolCollection`,
  `SqlitePoolCollection`): può far sparire la connessione che un'altra prova sta aprendo (`ObjectDisposedException`, misurato). Meglio `ClearPool`.
- Test che dipendono da DPAPI: `[Trait("Category", "WindowsOnly")]`; su Linux `--filter "Category!=WindowsOnly"`.
- Filtri `dotnet test` per **nome di classe**, e controllare il totale eseguito: un filtro vuoto sembra verde.
- Quando cambia una firma, l'elenco dei chiamanti lo dà il compilatore, non un `grep`: un `new(...)` senza tipo li nasconde.
- **Avalonia**: `InitializeComponent()`, mai `AvaloniaXamlLoader.Load(this)`; `x:DataType` su ogni view e template
  (binding compilati); un controllo che resta 0x0 in headless di solito ha perso il suo tema (il "priming" di un tempo
  copriva lo `StyleInclude` di AvaloniaEdit mancante in `App.axaml`); dopo un'azione `RunJobs()` +
  `ForceRenderTimerTick()`, e un PNG non prova niente senza un'asserzione strutturale; un `[Fact]` che
  tocca tipi Avalonia va reso `[AvaloniaFact]`; l'assembly UI gira senza parallelismo. `Recordum.UI.Tests` è xunit v3
  (serve `using Xunit;`, mai referenziare `Presentation.Tests`).
- **Telefono (360 × 780)**: viste e cornice mobile si provano in `tests/Recordum.UI.Tests/Phone/` con
  `new Window { Width = 360, Height = 780, Content = ... }`, costruendo `PhoneShell(home, timer, factory[, scopes])` su
  `new PrivateDbHost(..., s => s.AddRecordumPhoneShell())` + `home.LoadCommand.ExecuteAsync(null)` + `PrivateDbHost.Pump()`
  (oppure `PhoneStartupHost` + `ShowMain` per blocco/ripasso, `HomeRowsMetrics.SetTouch(..., true)` per i bersagli tattili,
  `TestCulture.Pin()` per etichette `it-IT`).
- **Dopo un ripristino riuscito** il cancello del database resta chiuso apposta (l'app esce): una prova che rilegge i dati apre un
  secondo host sulla stessa cartella (`PrivateDbHost` con `dataDirectory`), sennò aspetta per sempre.
- **Un'attesa si misura in secondi, mai in giri**: 200 giri da 10 ms sono 3 s, e in CI la macchina intera può rallentare per dieci. Se
  scade, il messaggio dice che cosa si vede (`PhoneBackupPagesTests.UntilAsync`): lento e guasto non sono la stessa cosa.
- **Finestre su un database di classe**: `MainWindow` si apre con `ShellFixture.OpenMainWindowAsync`, che alla chiusura libera Home e
  schede. Un ViewModel rimasto in ascolto si rilegge a ogni evento delle prove dopo, e la suite rallenta sempre di più (da 1 a 5 s a prova).
- **Test UI mirati**: eseguire il binario (`tests/Recordum.UI.Tests/bin/Debug/net10.0/<rid>/Recordum.UI.Tests[.exe] -class <Namespace.Classe>`):
  `dotnet test … -- --filter-class` passa da vstest, ignora il filtro e lancia l'intera suite (~30 min). `--blame-hang` non
  vede xunit v3: usare `-longRunning N`.

## 8. Trappole di interfaccia già pagate

- Un `ContentControl` con `ContentTemplate` statico costruisce il template anche con `Content` null o nascosto: serve un
  selettore che torni null o un `Content` davvero null. Verificare cercando nell'intera view.
- Mai svuotare una collezione che è `ItemsSource` bindata two-way senza sospendere la persistenza e riaffermare il valore
  dopo (`4d01f9c`: dati azzerati).
- `AsyncRelayCommand.ExecuteAsync` non consulta `CanExecute`: la guardia va anche dentro il metodo.
- La cultura si fissa una volta per processo, quindi cambiarla richiede il riavvio. Avalonia con binding compilati usa la
  cultura del thread.
- Le tendine sono `ctl:ChoiceBox` legata con `Value`, mai `<ComboBox`: quella di serie, senza il suo valore nell'elenco, lo cancella
  dai dati appena si apre la schermata.
- Una colonna `Auto` e uno `StackPanel` orizzontale misurano i figli senza limite: niente va a capo né si accorcia, e l'ultimo
  pulsante esce dalla finestra. `IsVisible` legato a un percorso che può essere null vuole `FallbackValue=False`.
- Una pagina è più alta della finestra: la scritta che risponde a un gesto prende `beh:InSight.WhenShown="True"` (le `settingserror`
  ce l'hanno dallo stile), o chi ha premuto in fondo non vede che qualcosa non è riuscito.
- Un controllo che disegna testo da sé prende il carattere da `TextElement.GetFontFamily(this)`, mai `FontFamily.Default`.
- Un segreto si scrive in un `SecretTextBox`, mai in un `TextBox` con `PasswordChar`: per la tastiera del telefono quello è un campo qualunque,
  e correggeva le passphrase sotto i pallini (TEL5-33). Un backup non è provato finché il suo file non si è aperto su un'altra macchina.
- Una finestra può ricevere `OnPropertyChanged` mentre `InitializeComponent` la costruisce, coi controlli ancora null: su Windows lo fa la
  barra del titolo, e l'app non partiva con tutte le prove verdi. Le finestre headless non rispondono al sistema: l'avvio vero lo prova
  `RealStartupTests`.

## 9. Come si lavora

- **Branch**: si lavora su un branch; il merge in `main` lo esegue l'autore (da una sessione Claude l'aggiornamento di
  `main` è bloccato). L'hook `guard-main.js` legge il branch *prima* del comando: cambiare branch in una chiamata separata.
- Aggiornato un `.md` → commit e push subito sul branch di lavoro.
- **Attrezzi** (`tools/`, Python senza dipendenze): `suite.py` compila e lancia le prove come la CI, Presentation anche in `en_US`
  (`veloci`, `data`, `ui`, o `ui <Classe>…`), e dice solo i rossi; `strings.py <file.tsv>` scrive una stringa nei due `.resx` e nell'accessor.
- **Hook del progetto** (`.claude/hooks/`): niente commit o push su `main`; niente modifiche a mano ai file generati da
  EF; cancellare i dati dell'utente (cartella dati, `.recbak`) chiede conferma.
- **Stringhe**: `Strings.resx` + `Strings.it.resx` + accessor in `src/Recordum.Presentation/Resources/Strings.Designer.cs`,
  che è mantenuto a mano e si edita **solo via shell** (l'hook `guard-generated.js` blocca Edit/Write sui `*.Designer.cs`).
- **Piani**: decisioni, interfacce, obblighi di test e trappole — non codice da ricopiare. Ogni onda si chiude con una
  review dell'intero branch (trova ciò che le review per task non vedono) e con la CI verde.
- **Macchine**: Fedora (sviluppo quotidiano), VM Windows (controlli a schermo), Mac secondario. Cosa viaggia e cosa
  no: `docs/dev-environment-sync.md`. Il plugin `superpowers` va installato su ogni macchina.

## 10. Build, test, CI

```bash
export DOTNET_ROOT="$HOME/.dotnet" PATH="$HOME/.dotnet:$HOME/.dotnet/tools:$PATH"   # Linux, SDK utente
dotnet build Recordum.slnx -p:EnableWindowsTargeting=true
dotnet test tests/Recordum.Data.Tests --filter "Category!=WindowsOnly"                # Linux
```

- **Mai `-p:UseAppHost=false` da riga di comando**: è già il default in `Directory.Build.props`, e da riga di comando
  rompe `Recordum.UI.Tests` (xunit v3 vuole l'apphost). RID per host (win-x64 / linux-x64), `SelfContained=false`.
- Versioni dei pacchetti **esatte** in `Directory.Packages.props` (niente wildcard: SEC-1 è nato da uno). EF Core 10.
- `TreatWarningsAsErrors` è globale: un warning nuovo rompe la build.
- **Android (fuori da `Recordum.slnx`)**: `dotnet build src/Recordum.Android/Recordum.Android.csproj -c Release` (default
  `RecordumRid=android-arm64`, `-p:RecordumRid=android-x64` per emulatore; mai `-r` sulla soluzione).
  - **Installazione**: `scripts/android/install-phone.sh` (Windows: `install-phone.ps1`) chiede conferma di «Backup ora»,
    esige un solo device `adb`, lancia `dotnet clean -c Release` prima di `dotnet publish -c Release` (`publish` rifiuta
    `--no-incremental`, e l'incrementale dopo modifiche al solo manifest ha dato `UnsatisfiedLinkError` su `n_onCreate`),
    verifica il manifest con `check-manifest.sh` e aggiorna con `adb install -r` (**mai `adb uninstall`**: cancella i dati).
  - **Firma**: la chiave del dogfooding sta **fuori dal repo** (`~/.local/share/recordum-signing/recordum-dogfood.jks`,
    alias `recordum`, creata con `create-signing-key.sh`); `install-phone.sh` legge la password con `secret-tool lookup
    service recordum-signing` (Windows: `%LOCALAPPDATA%\Recordum\signing\recordum-dogfood.jks` + `.pass.dpapi`). Chiave
    diversa → `INSTALL_FAILED_UPDATE_INCOMPATIBLE`.
  - **Trappole `.csproj`/APK**: `<Using Remove="Android.App;Android.Widget;Android.OS;Android.Runtime;Android.Content;Android.Views" />`
    contro collisioni con Avalonia; `GlobalPropertiesToRemove="RuntimeIdentifier;SelfContained"` su **tutti** i
    `ProjectReference` (anche i transitivi, sennò `NETSDK1047`) più `NoWarn` `CS8012`; Debug APK pesa il doppio (~44 vs
    ~20,8 MiB: sul telefono solo Release firmata `*-Signed.apk` da `publish/`); `check-manifest.sh` controlla il manifest
    **unito** (`*/android/manifest/AndroidManifest.xml` in `obj/Release`, vietati `INTERNET`, `CAMERA` e `FOREGROUND_SERVICE`, obbligatori
    `android:allowBackup="false"` e `POST_NOTIFICATIONS`); con poca RAM su `illink` fare `dotnet build-server shutdown` e compilare da sola con
    `UseSharedCompilation=false MSBUILDDISABLENODEREUSE=1 DOTNET_CLI_USE_MSBUILD_SERVER=0`.
- **CI** (`.github/workflows/ci.yml`): job `linux` (suite portabili), `windows` (le stesse più `WindowsOnly`; in tutti e due la suite UI
  gira in quattro processi insieme, `telefono`, `abitudine`, `configura` e `resto`: una classe in una cartella nuova finisce in `resto` da sé) e `android`
  (`ubuntu-latest`, `dotnet workload install android`, JDK 21 `temurin`, `dotnet build src/Recordum.Android/Recordum.Android.csproj -c Release`,
  `check-manifest.sh`); PNG headless negli artefatti; i push di sola documentazione non la fanno partire. I test di
  prestazioni (`Category=Performance`) non girano in CI: su un runner condiviso i tempi oscillano; si eseguono in locale.
  Un push che tocca `.github/workflows/` vuole lo scope `workflow` nel token di `gh`.
- **La CI usa l'ultimo .NET 10.0.x, ogni macchina quello che ha**: una prova verde sul PC (10.0.10) era rossa là (10.0.16), perché .NET
  aveva cambiato comportamento. Per provarla qui basta quel runtime scompattato in una cartella:
  `dotnet test <progetto> -- RunConfiguration.DotNetHostPath=<cartella>/dotnet.exe`.
- La regola `Backup*/` del `.gitignore` di Visual Studio esclude qualunque cartella `Backups/`.
- VM Windows su Google Drive: `git status` può mostrare file modificati che non lo sono; si sblocca con
  `git checkout -- <file>`.

## 11. Linguaggio visivo

Serio ma caldo; tipografia e spazio; serif (Source Serif 4) per diario e marchio; il colore identifica un'abitudine (barra
di 4 px sulla riga, heatmap a 5 gradini), non decora; icone Lucide, mai emoji nell'interfaccia; chiaro e scuro curati
uguali; movimento contenuto; niente gamification. Editor delle abitudini a tre livelli: sempre visibili nome, tipo, colore,
icona; sezioni chiuse per il resto; opzioni rare dietro "Avanzate". Dettagli: `docs/PRODUCT.md` §"Come si presenta".
