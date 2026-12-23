# Passaggio — onda 4 del telefono, da riprendere al Task 7 (o dalle prove sul Galaxy)

Scritta da: Claude (Fedora), 2026-11-27. Serve a riprendere da un'altra macchina (VM Windows), dove la memoria di
Claude e il registro git-ignored `.superpowers/sdd/2026-11-24-telefono-onda-4/progress.md` non arrivano.
Da cancellare a fine onda (Task 14).

## Dove siamo

- Branch `telefono-onda4` (partito da `unisci`), pushato; ultimo commit di codice `cfd77a47`, CI verde su linux, android
  e windows. Il merge in `main` lo fa l'autore.
- Spec: `docs/superpowers/specs/2026-11-24-telefono-onde-4-5-design.md`; mockup `docs/design/2026-11-24-telefono-onde-4-5/`;
  sonde sul Galaxy: `docs/design/2026-11-24-telefono-sonde.md`; piano: `docs/superpowers/plans/2026-11-24-telefono-onda-4.md`.
- Fatti: **Task 1** WPF spenta (b2fd1c9f) · **Task 2** `Recordum.UI` libreria + testa `Recordum.Desktop` (f4184efd,
  6845286d) · **Task 3** `AppStartup` condivisa fuori dal thread UI, con `StartupTimeline` (4dc19067) · **Task 4**
  Steps 1, 2, 4: `src/Recordum.Android`, `PhoneStartupHost` provvisorio, `UnlockView` estratta, script di firma e
  d'installazione, controllo del manifest, job `android` in CI (cfd77a47).
- **Manca il Task 4 Step 3** (solo da Fedora, col Galaxy collegato): l'autore lancia `scripts/android/create-signing-key.sh`
  (password a mano, finisce nel portachiavi di Linux), poi `scripts/android/install-phone.sh` (chiede di aver fatto
  "Backup ora", non disinstalla mai); `adb logcat -s Recordum` per la riga `startup … home=`; 5 avvii a freddo
  (`am force-stop` + `am start -W -n io.github.lufo336.recordum/io.github.lufo336.recordum.MainActivity`), mediana nel
  §16 della spec.
- **Task 5 a codice** (2026-11-29, Windows): `d8eff1f9`, `b7b907ad`, `a15e2489`, due review Argon corrette. La cornice
  prende `HomeViewModel` + `TimerStatusBarViewModel`, **non** `MainWindowViewModel` (quello apriva schede del computer
  nascoste, mai liberate). Il tocco su una riga apre la pagina (`SelectedRow` non durante `IsRestoringSelection` e solo
  con la Home a schermo, `SelectedRowClicked`, `HabitActivationRequested`); un gruppo resta su oggi; un tocco su una figlia
  nella Panoramica apre la figlia; un gruppo nuovo apre Configura.
- **Task 6 a codice** (2026-11-29): `cc5c5d01`, `9099133a`, review Argon corretta. `SheetHost` (solo controlli,
  `ShowAsync(Control)`), `PhoneConfirmationDialog` con "Sì"/"No" (le parole della conferma del computer:
  `IConfirmationDialog` non passa un'etichetta; "Elimina definitivamente"/"Annulla" del mockup = cambiare l'interfaccia e
  i chiamanti). **Decisione dell'autore del 2026-11-29: "Elimina definitivamente"/"Annulla", cioè il verbo dell'azione
  sul pulsante distruttivo e "Annulla" sotto**, su telefono e computer. Da fare (prima o dentro il Task 7): un
  parametro `confirmLabel` in `IConfirmationDialog.ConfirmAsync` (o un overload), un verbo per ciascuno degli 11
  chiamanti in `src/Recordum.Presentation` (`grep ConfirmAsync(`), stringhe nuove in inglese e italiano, una "Annulla"
  comune; `AvaloniaConfirmationDialog` (`Views/Startup/ConfirmationWindow.cs`) e `PhoneConfirmationDialog` le mostrano;
  `FakeConfirmationDialog` e i test che cercano "Sì"/"No" si aggiornano. Le parole dei verbi le propone Claude e le
  rivede l'autore. Animazione di comparsa del foglio rimandata.
  **Fatto il 2026-11-29 (9c2e3b2e)**, parole approvate. Task 7: brief in `.superpowers/sdd/2026-11-24-telefono-onda-4/brief-task7.md` (git-ignored), da dare ad agy.
- **Da provare sul Galaxy, da Fedora** (nessun test headless lo vede):
  - Task 4 Step 3 (sopra); Task 5 Step 3: la Home nella barra, un tocco su una riga apre la pagina, indietro la chiude;
    "Non conservare attività" → l'app riaperta ridisegna la cornice (`RebuildShell` mette una cornice **nuova dentro la
    stessa radice** `ContentControl`: la sonda aveva provato una cornice nuova, non questo caso esatto; se lo schermo resta
    vuoto, `RebuildShell` deve rifare anche la radice e ripassare da `attach`);
  - Task 6 Step 3: un foglio con un `TextBox` numerico sta sopra la tastiera; chiudendolo la tastiera si chiude e le
    pagine non saltano; con la tastiera aperta da un campo di una pagina, le pagine si alzano (il margine ora sta su
    `NavigationHost`, l'altezza da `TopLevel.ClientSize`); ruotare con un foglio aperto.
- **Prossimo senza telefono: Task 7** (la pagina dell'abitudine a sezioni): `PhoneHabitPage` oggi ospita la
  `HabitScreenView` del computer.
- Suite UI intera su questa VM Windows: 2 rossi in `HabitBuilderViewTests` già sul commit di partenza `e1ea15a9`
  (cultura italiana della macchina: "Ore" invece di "Hours"); in CI (inglese) verdi.

## Cosa è provvisorio e il Task 5 sostituisce

- Fatto al Task 5: `PhoneStartupHost` mostra `PhoneShell`; `AndroidHead.AddShellServices` usa `AddRecordumPhoneShell()`.
  Segnaposto Null ancora registrati dal telefono per backup e file (`NullBackupDialogLauncher`, `NullBackupSaveFileDialog`,
  `NullOpenFileDialog`, `NullFolderPicker`, `NullFolderOpener`): li sostituisce il Task 9.

## Decisioni dell'autore (non riaprirle)

Impronta + passphrase di ripiego; Sicurezza con i modi d'apertura (T10: impronta, blocco schermo, senza chiedere,
passphrase); blocca di nuovo dopo 5 min; recenti coperte; ripasso della passphrase spento di default; finestre →
pagine/fogli; "Annulla" 5 s; notifica del timer senza "Ferma"; lo scatto finisce nella Galleria; cornice con
`TabbedPage`/`NavigationPage` di Avalonia 12; ApplicationId `io.github.lufo336.recordum`; RSA-OAEP per il Keystore.

## Trappole già pagate in quest'onda

- **Test mirati**: `dotnet test … -- --filter-class` passa da vstest e **ignora il filtro** (gira tutta la suite UI, ~30 min,
  e su Fedora ha finito la memoria). Usare l'eseguibile: su Windows
  `tests\Recordum.UI.Tests\bin\Debug\net10.0\win-x64\Recordum.UI.Tests.exe -class <Namespace.Classe>`
  (su Linux `…/linux-x64/Recordum.UI.Tests`). `--blame-hang` non vede i test xunit v3: `-longRunning N`.
- La suite UI intera dura ~30 min con tratti lunghi senza output: non è un blocco. `HomePerformanceTests` può andare
  rosso solo sotto il carico della suite (verde da solo).
- `Dispatcher.UIThread.InvokeAsync(Func<Task<T>>)` esiste in Avalonia 12.1.2: i ponti di `AppStartup` verso l'host lo usano.
- `App` non tiene `AppStartup` in un campo (CA1001): variabile locale, `Exit` aspetta `DisposeAsync` (12 s).
- Android: le librerie hanno il RID dell'host (`Directory.Build.props`), quindi `Recordum.Android.csproj` mette CS8012 in
  `NoWarn` e referenzia **ogni** progetto direttamente con `GlobalPropertiesToRemove="RuntimeIdentifier;SelfContained"`
  (i transitivi ricevevano `android-arm64`, NETSDK1047). Il progetto **non** è in `Recordum.slnx`: la build della
  soluzione non chiede il workload Android. `Process.StartElapsedRealtime` è una proprietà.
- `IsDefaultLocation` su Android: `RecordumOptions.Default()` (la cartella sta in `FilesDir/.local/share/Recordum`).
- `check-manifest.sh` legge solo `*/android/manifest/AndroidManifest.xml` (il manifest unito, non quello pre-unione).
- Dal worktree `recordum-gio11` su Fedora l'hook guard-main legge il branch della cartella principale: `git -C <worktree>`.
- Telefono: mai `adb uninstall`; niente tocchi adb né screenshot, solo intent. Dal Task 9 build firmate con la chiave del
  dogfooding e precedute da "Backup ora".

## Antigravity (agy)

L'autore vuole usare agy il più possibile: Hydrogen (`gemini-4-hydrogen-high`) scrive da un brief, Argon
(`gemini-4-argon-high`) fa la review; `agy_run.py --role write|review --prompt-file … --timeout 2400s` in background.
Nel brief: vietare la shell (un comando negato annulla la sessione), nominare gli strumenti, "leggi SOLO dentro il
repository" (niente memoria di Claude), mai dargli `.resx` né `*.Designer.cs` (le stringhe le aggiunge Claude via
shell). Sulla VM Windows agy e la skill ci sono (2026-11-29): Hydrogen ha scritto il Task 5 in 262 s e il Task 6 in
146 s; i brief stanno in `.superpowers/sdd/2026-11-24-telefono-onda-4/brief-task{5,6}.md`. Su Windows lanciare
`agy_run.py` con `PYTHONIOENCODING=utf-8` (altrimenti la stampa del resoconto cade su un "≤"). Hydrogen scrive comunque
la nota di passaggio nella memoria di Claude, anche se il brief lo vieta. I test che lui non deve toccare sono un buon
argine: le API di Avalonia sbagliate le ha corrette il compilatore, i difetti di disegno le review Argon.

## Sessione del 2026-11-30 (VM Windows, Claude + agy)

- **Fatti e pushati**: Task 7 (`6427190d`), Task 8a Impostazioni (`122b95e1`), Task 8b selettore e creatore (`97440425`),
  Task 10 portachiavi Android (`bd938bff`, anticipato prima del 9 su richiesta dell'autore). Ognuno: Hydrogen scrive da un
  brief, Argon rivede, Hydrogen corregge, Claude compila, prova il rosso, guarda i PNG. Brief e review in
  `.superpowers/sdd/2026-11-24-telefono-onda-4/` (git-ignored; quelli dell'8a sono andati persi col worktree).
- **Script Windows del telefono**: `scripts/android/{create-signing-key,install-phone,check-manifest}.ps1` (password DPAPI,
  `-GeneratePassword`, `-NoBackupPrompt`, `-Reinstall`). La chiave di firma della VM è in `%LOCALAPPDATA%\Recordum\signing`;
  sul telefono c'è l'APK firmato con questa chiave. **`install-phone.sh` ha lo stesso difetto corretto nel .ps1**:
  `dotnet publish` rifiuta `--no-incremental` (MSB1001): sostituire con `dotnet clean -c Release` prima della publish.
- **Memoria della VM** (13,7 GB visibili): la publish Android (illink) con un agy accanto supera il limite e Claude Code
  chiude i processi in background. Prima: `dotnet build-server shutdown`, e lanciare con
  `UseSharedCompilation=false MSBUILDDISABLENODEREUSE=1 DOTNET_CLI_USE_MSBUILD_SERVER=0`, da sola.
- **Galaxy**: Task 10 provato a metà: primo avvio con passphrase e casella "Apri col blocco schermo" spuntata, poi 5 avvii
  aperti con l'impronta (misure nella spec §16: dallo sblocco alla Home 3,15 s, `container`→`core-init` ≈ 2,3 s).
  Restano dello Step 3 del Task 10: annullare il riquadro → passphrase → Riprova; impronta aggiunta → riga gialla.
  Restano le prove a mano dei Task 5, 6, 7 (una registrazione vera da una pagina), 8 (il + della Home, le Impostazioni).
- **CI rossa su linux** (run 46336098179): `AppStartupTests.Declined_unlock_passes_the_declined_mode_as_proposed_mode_to_UnlockViewModel(ScreenLock)`
  — la casella dice "Apri con l'impronta" invece di "Apri col blocco schermo": su linux `stored.Declined` arriva null, quindi
  `declinedMode` non passa. Il codice di `AppStartup`/`UnlockViewModel` sembra giusto: indagare perché il rifiuto del
  `DecliningSecretStore` non arriva (su Windows il test è saltato: lo sblocco è DPAPI). Non mergiare prima.
- **Decisioni dell'autore**: Impostazioni del telefono = elenco dalle categorie del ViewModel (niente dizionario
  condiviso); sblocco: l'utente sceglie il modo, PIN del telefono/impronta invece di una passphrase lunga ogni volta
  (niente PIN proprio dell'app: debole a un attacco offline).
- **Aperti di disegno**: comandi di contatore e sessione non a tutta larghezza; il foglio non si chiude da solo dopo una
  registrazione; titolo della categoria ripetuto nelle pagine Impostazioni; "Backup" invece di "Dati e backup" nell'elenco.
- **Prossimo**: sistemare il rosso di CI; Task 10 Step 3 (resto); Task 9 (file, ripristino, backup); Task 11 (Sicurezza,
  dove si sceglie fra i quattro modi).

## Sessione del 2026-11-30 pomeriggio (VM Windows, Claude + agy)

- **CI linux sistemata** (`9701a73c`): il test `Declined_unlock_…` creava solo salt e file vuoto (stato `NeedsCreation`,
  portachiavi mai chiamato); ora inizializza il database; gira anche su Windows. CI verde su tutti e tre i job.
- **Task 10, Step 3**: provato sul Galaxy "annulla il riquadro → passphrase con *sblocco annullato* → Riprova → Home".
  Resta "impronta aggiunta → riga gialla", rimandata dall'autore alla checklist di chiusura (Task 14): va **aggiunta**
  un'impronta (toglierne una non invalida la chiave; le due di prova si possono togliere e rimettere).
- **Task 9 a codice**: `89f85af8` (ripristino tiene le chiavi locali, Neon high scrittore, 242 s; le funzioni dell'unione
  vanno registrate sulla connessione in chiaro), `1c2d0a47` (contratto `BackupSaveTarget`, selettori del telefono via
  `IPickedDocument` sullo StorageProvider di Avalonia, pagine Backup/Ripristina, `IsAvailable` su cartelle; Hydrogen),
  `d22d32c7` (SecureWipe sulle copie), `be94393b` (review Argon 6 punti + Neon 8 punti, tutti veri, corretti; la
  consegna ora gira dentro `BackupService` prima dello storico). Test toccati verdi; brief e review in
  `.superpowers/sdd/2026-11-24-telefono-onda-4/` (`brief-task9*.md`, `review-task9-*.md`).
- **Da fare per chiudere il Task 9**: CI di `d8189b8f` (la run di `1c2d0a47` era rossa su linux solo per `KeyringStartupIntegrationTests`, che usava una chiave locale come segnaposto del ripristino: corretto alla cieca, gira solo su Linux con libsecret); rosso della freccia in alto (`SetIsBackButtonEnabled`) non ancora
  provato a mano; **Step 3 sul Galaxy**: publish/installa con `install-phone.ps1` (da sola, niente agy accanto),
  "Backup ora" su Drive col selettore, poi ripristino del `.recbak` del computer → Home dei dati veri, Compatta. Da lì
  ogni installazione è preceduta da un "Backup ora".
- **Noto, non del Task 9**: 5 test del creatore (sessioni) falliscono su una macchina in italiano ("Lavoro" invece di
  "Work"): manca `TestCulture.Pin()`; in CI passano.
- **Prossimo dopo il 9**: Task 11 (Sicurezza, i quattro modi d'apertura).

## Sessione del 2026-11-30 sera (Fedora, Claude + agy)

- **Chiave di firma del dogfooding: ora è quella di Fedora** (`~/.local/share/recordum-signing/`, password casuale nel
  portachiavi, `secret-tool lookup service recordum-signing`). Il PC Windows (non la VM: quella non si usa più) non era
  a portata: su richiesta dell'autore l'app è stata disinstallata e reinstallata con la chiave nuova (dati del telefono
  persi, erano di prova). **Per installare dal PC Windows**: copiare lì il `.jks` di Fedora e salvarne la password in
  `recordum-dogfood.pass.dpapi`, altrimenti `INSTALL_FAILED_UPDATE_INCOMPATIBLE`.
- `install-phone.sh` era rotto come lo era il `.ps1` (`dotnet publish --no-incremental`): ora `dotnet clean` prima
  (`f6cd8f22`).
- **Step 3 del Task 9 fatto, con dati demo** (decisione dell'autore: i dati veri arrivano col dogfooding della v1.0).
  Backup del computer da `--data-dir ~/recordum-demo-telefono --seed-demo` su Drive (`~/gdrive`, rclone), ripristino dal
  telefono col selettore → Home coi dati, Compatta; "Backup ora" dal telefono su Drive; freccia in alto ok.
- **Due difetti trovati e corretti** (`b1f2f49e`, provati sul Galaxy): il backup del telefono usciva
  `….recbak.recbak` (il selettore di Avalonia su Android aggiunge `DefaultExtension`); dopo il ripristino l'app
  spariva (KillProcess): ora `RestartActivity` in un processo `:restart` la riapre da sola (scelta dell'autore), e in
  quel processo `App` parte senza testa per non prendere il lock dei dati.
- **Proposta dell'autore** (per il Task 14 o prima): al primo avvio di un'installazione pulita offrire "Ripristina un
  backup" accanto a "Crea la passphrase" (oggi il ripristino sta solo in Impostazioni › Dati e backup).
- **Da chiarire**: salvando il backup dal computer in una cartella nuova di Drive (`provatelefono1`) il file è finito
  nella radice; forse la cartella non era stata aperta nel selettore, forse un difetto del dialog del computer.
- Il cavo USB del Galaxy cade spesso su Fedora (tre volte in un'ora): cambiare cavo o porta.
- **Prossimo**: Task 11 (Sicurezza, i quattro modi d'apertura).

## Sessione del 2026-11-30 notte (Fedora): Task 11 a metà

- CI di b1f2f49e verde (linux, android, windows).
- "Blocca di nuovo" = velo sopra la cornice, DB aperto (spec §8.4): nessuna domanda all'autore.
- Test rossi scritti da Claude (Presentation: `AccessPolicyTests`, `SecurityPreferencesTests`,
  `SecuritySettingsViewModelTests`, `PassphraseReminderViewModelTests`, `AppLockViewModelTests`, `Fixtures/SecurityDoubles.cs`;
  Data: `PassphraseCheckTests`; UI: `Phone/SecurityPageTests`), verificati rossi (tipi mancanti). Stringhe EN/IT (34) e
  accessor messi. Adattati `SettingsWindowViewModelTests` e `PhoneSettingsPagesTests` (Sicurezza apribile).
- Brief: `.superpowers/sdd/2026-11-24-telefono-onda-4/brief-task11.md` (git-ignored). agy (Hydrogen) ha scritto tutto in
  6 min **senza lanciare build né test**. Claude ha tolto il suo `NullDeviceKeyAccess` (TryAdd nel telefono: rompeva
  `DeviceKeyAccessRegistrationTests` e nascondeva una registrazione mancante).
- Il codice NON è committato: è nell'albero di lavoro di Fedora (`git status`). Aggiunta di Claude: il ripasso non compare
  con "Passphrase ogni volta" (da confermare con l'autore).
- **Prossimo**: i comandi della sezione "Verifica" del brief (build soluzione, test delle classi, eseguibile UI con
  `-class`, build Android), guardare i PNG `phone-security-*`, `phone-lock-*`, `phone-reminder-*`, review Argon, leggere il
  diff di `MainActivity.cs`, `PhoneShell.axaml.cs`, `PhoneStartupHost.cs`; poi Galaxy (blocco dopo 1 min, recenti coperte,
  ripasso acceso a mano), commit `feat(phone): Sicurezza, blocca di nuovo, app recenti, ripasso della passphrase`.

### Aggiornamento, stessa notte: Task 11 verificato e committato

- Build della soluzione e della testa Android pulite. Verdi: Presentation 73/73 (classi nuove + `SettingsWindowViewModelTests`),
  `PassphraseCheckTests` 8/8, UI `SecurityPageTests` 14/14, `PhoneStartupHostTests` 5/5, `PhoneSettingsPagesTests` 16/16,
  `DeviceKeyAccessRegistrationTests` 4/4. PNG guardati (`phone-security-*`, `phone-security-relock-light`, `phone-lock-*`,
  `phone-reminder-*`): conformi ai mockup 2a/2b/1d.
- Correzioni di Claude al codice di agy: via `NullDeviceKeyAccess`; due `using` in `PhoneShell.axaml.cs`; in `MainActivity`
  l'iscrizione a `HideInRecentsChanged` anche da `OnResume` (`SubscribeRecents`). I test UI attesi in italiano
  (`TestCulture.Pin()` fissa it-IT).
- **Review Argon lanciata ma non letta** (`.superpowers/sdd/2026-11-24-telefono-onda-4/review-task11.md`, rapporto in
  `/tmp/agy-review-report.md` se c'è ancora, altrimenti rilanciarla con `agy_run.py --role review --prompt-file` su
  `git diff <commit del Task 11>^..`).
- **Da fare**: leggere la review e correggere; Step 3 sul Galaxy (Backup ora, `install-phone.sh`, blocco dopo 1 minuto,
  recenti coperte, screenshot possibile, ripasso acceso a mano: i tocchi li fa l'autore, Claude guarda i log); chiedere
  all'autore se va bene che il ripasso non compaia con "Passphrase ogni volta" (aggiunta di Claude, non nel piano).
- **Revisione di sicurezza automatica su dbeb874c (4 punti, da trattare alla ripresa, prima della prova sul Galaxy):**
  1. *Vero, da correggere*: `PhoneStartupHost.InitializeMainAsync` arma il velo solo se Home e timer si caricano; un
     guasto lì lascia il velo spento (fail-open). Armare e caricare `SecurityPreferences` in un blocco a parte, prima.
  2. *Vero, da decidere con l'autore*: cambiare il modo d'apertura verso uno più debole (Senza chiedere, o via da
     Passphrase ogni volta) e allungare "Blocca di nuovo" non chiede conferma. La spec §8.1 già prevede "può chiedere una
     volta l'impronta o la passphrase": proposta `ConfirmUserAsync` / `PassphraseCheck` prima di abbassare.
  3. *Scelta già fatta*: sotto API 33 le recenti non si coprono; `FLAG_SECURE` bloccherebbe gli screenshot che l'autore
     usa (spec §8.4). Eventuale: nascondere la riga sotto la 33.
  4. *Basso*: nessun limite ai tentativi di passphrase sul velo; ogni tentativo costa ~1 s di Argon2id e la passphrase è
     ≥12 caratteri. Eventuale: attesa crescente dopo qualche errore.
- **Review Argon del Task 11 letta** (ALTA 0, MEDIA 3, BASSA 1; rapporto in
  `.superpowers/sdd/2026-11-24-telefono-onda-4/review-task11-report.md`, git-ignored). Le tre MEDIA sembrano vere, da
  correggere con un test rosso ciascuna:
  1. `AppLockViewModel`: corse fra pausa/ripresa e le attese (passphrase giusta che finisce mentre l'app è in secondo
     piano → sbloccata senza pausa ricordata; `OnPaused` durante `GetModeAsync` in `OnResumedAsync`).
  2. Velo su: la cornice sotto resta abilitata e col fuoco (tastiera, Tab). Disabilitare cornice e ripasso mentre
     `IsLocked` e dare il fuoco al campo del velo.
  3. `SecurityPage`: `RadioButton` OneWay; se `SetModeAsync` fallisce la UI resta sul modo fallito (il ViewModel non
     notifica). Riaffermare la selezione forzando la notifica, o gestire `IsChecked` dal comando.

## Sessione del 2026-11-30 tarda notte (Fedora): correzioni del Task 11

Decisioni dell'autore (non riaprirle):
- **Abbassare la protezione chiede conferma**: passare a un modo d'apertura più debole (Passphrase ogni volta > Impronta >
  Blocco schermo > Senza chiedere) o allungare "Blocca di nuovo" chiede l'impronta/PIN (`ConfirmUserAsync`) se il modo
  corrente è Impronta/Blocco schermo, la passphrase (foglio) se è Passphrase ogni volta. Alzare resta libero.
- **Il ripasso resta nascosto con "Passphrase ogni volta"** (aggiunta di Claude confermata).
- **Sotto API 33 la riga "Nascondi nelle app recenti" non compare**; **attesa crescente dopo 5 passphrase sbagliate** sul
  velo e sul foglio di conferma (in memoria, non persistita).
Piano: test rossi di Claude, codice ad agy (brief `brief-task11-fix.md`), poi review e Galaxy.
- **Fatto**: test rossi e5836160, codice 599e1cd6 (agy Hydrogen, 4 min; Claude ha tolto un costruttore
  doppio e rifatto il test del guasto della Home: con SQLite le query di EF finiscono in modo sincrono, il primo test
  passava anche sul codice vecchio; ora un `IActiveTimerService` che fallisce, provato rosso sul vecchio). Verdi:
  Presentation 118/118, UI `SecurityPageTests` 22/22, `PhoneStartupHostTests` 5/5, `PhoneSettingsPagesTests` 16/16, build
  Android. PNG `phone-security-confirm-{light,dark}` guardati. `IDeviceKeyAccess` ha due membri nuovi:
  `CanHideInRecents`, `IsConfirmingUser`.
- **Resta**: review Argon delle correzioni (`review-task11-fix-report.md`), poi Step 3 sul Galaxy (blocco dopo 1 min,
  recenti coperte, ripasso acceso a mano, abbassare da Blocco schermo → riquadro del PIN, 5 passphrase sbagliate sul velo).
- **Review delle correzioni**: i Gemini di agy sono **a quota esaurita fino al ~2026-12-03** (Argon, Neon, Hydrogen); review
  fatta col pool Claude (`--pool claude`, Sonnet 193 s): 0 ALTA, 1 MEDIA, 3 BASSA, tutte vere, e due coincidono con la
  revisione di sicurezza automatica. Corrette in e7ad7efe con un test rosso ciascuna: `PassphraseAttempts` singleton (un
  solo conto degli errori per velo, foglio e ripasso), pausa durante un riquadro di Impostazioni registrata con al più 1
  minuto di grazia, guasto del riquadro = conferma mancata, il velo chiude il foglio aperto sotto. Verdi: Presentation
  123/123, UI `SecurityPageTests` 23/23, `PhoneStartupHostTests` 5/5, `PhoneSettingsPagesTests` 16/16, Android.
- **Prossimo**: CI di e7ad7efe, poi Step 3 del Task 11 sul Galaxy (elenco sopra), poi Task 12.

## Sessione del 2026-12-01 (Fedora, Claude; agy solo col pool Claude)

- CI di e7ad7efe verde (linux, windows, android).
- **Task 12 a codice** (a2f3c75d GIO-11, b4e9be20 misure, 7133386b correzioni della review Sonnet: 0 ALTA, 0 MEDIA,
  2 BASSA corrette). `HomeRowsMetrics.Touch` (ereditata, accesa da `PhoneShell`): sul telefono Compatta = righe 40,
  comando 32, celle 22; il comando ha 40 × 40 d'area attiva (template `Button.quicklog.touch` con bordo trasparente di
  4 px), la freccia del gruppo 40 × 40. **Scelta di Claude da confermare coi PNG**: righe 40 invece dei 38 del mockup
  (sennò l'area di 40 non ci sta); il nome del gruppo nella riga si sposta di 14 px. La panoramica del gruppo sul
  telefono accorcia la striscia secondo la larghezza: nomi interi a 360 px. PNG nuovi: `phone-home-compact-*`,
  `phone-group-overview-*`. Il test dei nomi del gruppo con "≥ 4 lettere" passava già (il Task 7 aveva tolto le due
  lettere): è diventato "nome intero", rosso provato.
- GIO-11 a `fixed` nel tracker.
- **Prossimo**: Step 3 dei Task 11 (e 12: guardare la Home sul Galaxy) quando l'autore collega il
  telefono; poi Task 13 (avvio sotto i 3 s, serve il telefono per misurare).
- **Fine sessione 2026-12-01**: CI di 7133386b verde (linux, windows, android). Ci si ferma qui su richiesta
  dell'autore. Alla ripresa: Galaxy collegato → `install-phone.sh`, Step 3 dei Task 11 e 12 (i tocchi li fa l'autore,
  Claude guarda i log), poi Task 13. Da confermare con l'autore guardando i PNG: righe 40 invece di 38 sul telefono.

## Sessione del 2026-12-04 (Fedora, Claude + agy Gemini, senza telefono)

- Quota di Gemini su agy tornata. **Task 14 Step 2 anticipato**: CLAUDE.md §3/§4/§7/§10 e `ARCHITECTURE.md` con la
  testa Android (b67c06ab, scritti da Hydrogen, nomi verificati nel repo). Resta per il Task 14: ROADMAP "Dove siamo".
- **Review preliminare dell'intero branch** (Hydrogen XHigh, `98060e93..HEAD`, report git-ignored in
  `.superpowers/sdd/2026-11-24-telefono-onda-4/review-branch-pre13-report.md`): 1 ALTA, 3 MEDIA, 1 BASSA, tutte vere,
  corrette in 507bc55d (Android da Claude, tastiera e ripristino da agy; rosso provato per i test nuovi).
- **Da provare sul Galaxy allo Step 3** (il codice Android non ha test automatici):
  1. Modo "Impronta" + "Blocca di nuovo": aggiungere un'impronta dalle impostazioni, tornare nell'app → il velo
     **non** si apre con l'impronta (chiave invalidata), chiede la passphrase; all'avvio successivo si ripropone
     l'impronta.
  2. Sicurezza → "Passphrase ogni volta", chiudere e riaprire → allo sblocco la casella "Ricorda" è **spenta**;
     spuntarla a mano riporta il modo protetto.
  3. Modo "Impronta", togliere tutte le impronte tenendo il PIN → allo sblocco si propone il blocco schermo e,
     confermato, la chiave si salva col blocco schermo (non resta spento lo sblocco rapido).
  4. Primo avvio / sblocco con la tastiera aperta: conferma, errore e Sblocca restano visibili (si scorre); lo stesso
     sul velo e sul ripasso.
- **Prossimo**: Galaxy collegato → `install-phone.sh`, Step 3 dei Task 11 e 12 più le quattro prove sopra, poi Task 13.
