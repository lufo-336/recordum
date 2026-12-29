# «Unisci» sul telefono: piano

> **Da approvare** (2026-12-29). Chiude la parte telefono del passo 6 di `docs/ROADMAP.md` (spec
> `docs/superpowers/specs/2026-11-22-unisci-design.md`, sonda `docs/design/2026-11-22-saf-drive-probe.md`, formato
> `docs/formats/sync-file.md`). Branch `telefono-backup` (o branch dedicato dopo la PR 2).

**Obiettivo.** Unire abitudini, registrazioni, diario, note e foto fra il telefono Android e uno o più computer attraverso file
`.rcsync` cifrati scelti col selettore di sistema (Google Drive o memoria locale), usando lo stesso motore `SyncService` /
`SyncMerger` del computer, senza accesso a Google dentro Recordum, senza altre app e senza permessi nuovi nell'APK.

---

## Che cosa si vede

In *Impostazioni › Unisci* sul telefono (la voce oggi visibile ma spenta si accende e apre `SyncPage` dentro
`PhoneSettingsCategoryPage`, coi bersagli tattili da 44 px):

| Voce | Che cosa fa sul telefono |
|---|---|
| Unisci automaticamente | acceso di partenza; unisce all'apertura, a ogni ritorno nell'app dopo lo sblocco, ogni 5 minuti ad app aperta e scrive quando l'app va in secondo piano |
| Unisci ora | fa un giro completo subito |
| Unisci anche le foto | acceso di partenza; spento = tiene e invia solo le miniature, lasciando gli originali sul dispositivo dove sono nati |
| Stato e «N voci da sistemare» | identici al computer; toccare una voce da sistemare apre l'abitudine su quel giorno nella scheda *Oggi* |
| File di scambio *(al posto di «Cartella»)* | **Il file di questo telefono**: «Crea il file di questo telefono…» (`SaveFilePickerAsync`, nome proposto `recordum-<modello>-<id8>.rcsync`) oppure nome + posto (Google Drive / questo telefono / altrove) + «Cambia…». **I file degli altri dispositivi**: elenco dei `.rcsync` scelti (zero se si parte dal telefono, uno o più computer) con «Togli» su ciascuno e «Aggiungi file di un altro dispositivo…» (`OpenFilePickerAsync`, anche multiplo) |
| Frase dell'unione | due `SecretTextBox` (nuova + conferma, minimo 12 caratteri), salvata in `sync.passphrase` dentro il database cifrato |
| Collegamento *(finché manca il primo gesto)* | se non sono stati scelti file di altri dispositivi: «Comincia da questo dispositivo»; se c'è almeno un file altrui: «Parti dai dati degli altri» (consigliata) o «Tieni anche i dati di questo dispositivo». Prima di collegare fa sempre il backup locale `pre-sync-join-*.recbak` |
| Scollega questo dispositivo | azzera identità, base e configurazione locale e rilascia tutti i permessi SAF dei file scelti |

La sezione **«Apri il file di scambio in chiaro / Ricifra»** resta visibile solo sul computer (spec §6.5 e §9). Sotto «File di scambio»
una riga spiega il limite misurato nella sonda SAF: scritto senza rete, il file parte per Drive appena torna la rete o alla prima
apertura dell'app Google Drive.

---

## Decisioni tecniche e confini

1. **Un solo motore (`SyncService`), nessuna dipendenza diretta da `System.IO` fuori dallo store.**
   I cinque punti marcati `// ponytail:` in `SyncService.cs` (`GetStatusAsync`, `MayHavePeersAsync`, `RunCoreAsync`,
   `WriteOwnFileIfChangedAsync`, `OwnFileIsForeignAsync`) smettono di leggere `sync.folder`, `Directory.Exists`, `FileInfo` e
   `File.Exists` direttamente:
   - **`ISyncLocation`** (`Recordum.Core/Abstractions/ISyncLocation.cs`, nuovo):
     - `Task<ISyncFileStore?> TryOpenAsync(string ownFileName, CancellationToken ct)` — restituisce `null` finché manca la
       configurazione del posto (`sync.folder` vuota sul computer; file proprio non ancora scelto sul telefono);
     - `Task ClearAsync(CancellationToken ct)` — invocato da `DisconnectAsync`: sul computer cancella `sync.folder`, sul telefono
       rilascia i segnalibri SAF e cancella `sync.documents`.
   - **`ISyncFileStore`** (`Recordum.Core/Abstractions/ISyncFileStore.cs`): oltre a `ListPeerFilesAsync`, `OpenReadAsync` e
     `WriteOwnAsync`, espone:
     - `Task<bool> IsReachableAsync(CancellationToken ct)` — sul computer `Directory.Exists(folder)`; sul telefono `true` se non ci
       sono pari configurati (così un telefono col solo file proprio va in `FirstDevice`) o se i segnalibri dei pari si aprono (se un
       segnalibro scelto non risponde, vale `false` → `MayHavePeersAsync` resta prudente in `NeedsChoice`, mai scambiato per «nessun
       altro dispositivo»);
     - `Task<SyncOwnFileInfo?> InspectOwnAsync(CancellationToken ct)` (`record SyncOwnFileInfo(long SizeBytes, DateTimeOffset? LastModified)`
       + apertura in lettura del file proprio quando esiste con `SizeBytes > 0`): un documento SAF appena creato da 0 byte conta come
       non ancora scritto (`null`), evitando un falso `SameIdentity` al primo giro; per i giri successivi `OwnFileIsForeignAsync`
       legge l'impronta SHA-256 solo se il file esiste già, saltando la rilettura integrale quando dimensione e data coincidono con
       l'ultima scrittura verificata qui.

2. **Segnalibri SAF persistenti in `sync.documents` (`PhoneSyncDocuments`, sul modello di `PhoneBackupDocuments`).**
   - Chiave locale `sync.documents` in `app_settings` (fuori da `SyncCatalog.TravellingSettingKeys`: `RestoreService` la conserva fra
     le impostazioni del dispositivo, così un ripristino non porta né cancella i file collegati sul telefono).
   - Formato JSON: `{ own: { bookmark, name, place }?, peers: [{ id, bookmark, name }] }`.
   - Scelta del file proprio (`PickOwnAsync`): `SaveFilePickerAsync` sul thread UI (`PhoneShellServices.OnStorageAsync`),
     `KeepAsync()` per il permesso persistente; rifiuta se il segnalibro coincide con uno dei file degli altri (`SameFile`) o se il
     provider non concede un segnalibro riusabile (`NotReusable`, cancellando il file vuoto appena creato come in
     `PhoneBackupDocuments`). Sostituendo il file proprio, rilascia il vecchio segnalibro e azzera `sync.last_written_signature` così il
     nuovo file viene popolato subito.
   - Aggiunta/rimozione dei file degli altri (`AddPeersAsync`, `RemovePeerAsync`): `OpenFilePickerAsync` (`AllowMultiple = true`),
     `KeepAsync()` in lettura; ignora o segnala duplicati già in elenco e rifiuta il file proprio; `RemovePeerAsync` rilascia il
     segnalibro SAF rimosso.
   - Scrittura del file proprio (`WriteOwnAsync`): scrive sul documento SAF (`OpenWriteAsync`, modo `"wt"`), fa `FlushAsync` e
     **verifica l'impronta SHA-256 rileggendo il documento** con le attese `RereadAfter` (`1 s, 3 s, 6 s` per la cache di Drive),
     girando ogni eccezione Java/Android in `IOException` (trappola già pagata coi backup). Se un file di un pari non si apre durante
     un giro (caricamento Drive in corso o rete assente senza cache), l'`IOException` diventa `SyncPeerProblem.CannotOpen` senza
     fermare gli altri pari né perdere modifiche locali.

3. **Nome reale del telefono (`IAppHead.DeviceName`).**
   Su Android `Environment.MachineName` vale `"localhost"`. `IAppHead` espone `string DeviceName` (`DesktopHead` →
   `Environment.MachineName`; `AndroidHead` → `Android.OS.Build.Model` ripulito, con ripiego `"Android"` se vuoto), passato a
   `SyncService` in `RecordumServiceCollectionExtensions` / `AppComposition`: così nome del file suggerito, riga di Stato sul PC,
   origine delle foto e blocchi di conflitto del diario riportano il modello vero del telefono.

4. **Quando parte sul telefono (`AndroidHead` e `PhoneStartupHost`).**
   - `AndroidHead.RunsSync => true`: `AppStartup` avvia `SyncSchedulerHost` dopo la Home (come sul computer).
   - `PhoneStartupHost.NotifyResumedAsync()` e `OnLockUnlocked`: subito accanto a `CheckBackup()`, chiamano
     `SyncSchedulerHost.Nudge()` (cooldown di 30 s già integrato).
   - `PhoneStartupHost.NotifyPaused()`: poiché Android può terminare il processo in background senza mai chiamare
     `AppStartup.DisposeAsync()`, all'uscita dall'app — **dopo** `await FlushOpenNoteAsync()`, così l'ultima nota appena scritta è già
     nel database — avvia `SyncSchedulerHost.Nudge(now: true)` in secondo piano (sulla copia locale di Drive 200 KB impiegano ~50 ms;
     se il sistema congela prima della promozione dell'hash, il giro successivo al rientro completa la scrittura in modo idempotente).

---

## Vincoli

- **Sul computer non cambia niente**: formato `.rcsync`, `FolderSyncFileStore`, `SyncSettingsViewModelTests` e `SyncPage` su desktop
  mantengono lo stesso comportamento e gli stessi controlli (compresi «Apri in chiaro» e «Ricifra»).
- **Schema fermo a 2.23**: nessuna migrazione EF; `sync.documents` è una chiave dinamica locale (la guardia `SyncCatalogTests` resta
  verde).
- **`Recordum.Presentation` e `Recordum.UI` restano `net10.0`** (`PlatformNeutralityTests`); nell'APK nessun permesso nuovo
  (`check-manifest.sh`: vietati `INTERNET`, `CAMERA`, `FOREGROUND_SERVICE`).
- **Abitudine delle copie di sicurezza**: `pre-sync-join-*.recbak` viene scritto nella `BackupsDirectory` locale prima di ogni
  `JoinAsync`; per non restare invisibile sul telefono oltre il necessario o confondersi con `pre-restore-*`, verificare nel Task 4 che
  il messaggio di conferma sul telefono dica chiaramente che i dati locali vengono prima salvati in un backup protetto dalla frase
  dell'unione.

---

## Task

### Task 1: contratti, nome dispositivo, stringhe e prove rosse (Claude)

- `Recordum.Core/Abstractions/ISyncLocation.cs` (nuovo) e ampliamento di `ISyncFileStore.cs` (`IsReachableAsync`, `InspectOwnAsync`,
  `OpenOwnReadAsync`).
- `Recordum.Presentation/Services/IPhoneSyncDocuments.cs` (nuovo) + implementazione `NullPhoneSyncDocuments` (`IsAvailable => false`)
  per la testa computer, così `CLAUDE.md` §4 (due teste + test DI) è rispettato dal primo commit.
- `IAppHead.DeviceName` su `DesktopHead`, `AndroidHead` e `FakeAppHead`.
- Stringhe EN/IT tramite `tools/strings.py` (etichette e spiegazioni di file proprio, elenco file altri dispositivi, errori di file
  uguale / permesso non riusabile, avviso coda offline di Drive).
- Prove rosse per i Task 2–5.

### Task 2: `SyncService` e `FolderSyncLocation` senza `System.IO` diretto (agy, `Recordum.Data`)

- `Recordum.Data/Sync/FolderSyncLocation.cs` (nuovo) + completamento di `FolderSyncFileStore` (`IsReachableAsync`,
  `InspectOwnAsync`, `OpenOwnReadAsync`).
- `SyncService`: usa `ISyncLocation` invece di leggere `sync.folder` e `System.IO` direttamente; un file proprio da 0 byte appena
  creato dal selettore SAF non viene scambiato per `SameIdentity`; `DisconnectAsync` delega a `location.ClearAsync(ct)`.
- **Prove**: tutte le suite `Sync*Tests` esistenti invariate + prove su `SyncService` con uno store in memoria senza alcuna cartella su
  disco (primo dispositivo con 0 pari, collegamento `StartFromOthers` e `KeepThisDeviceToo`, file proprio da 0 byte alla creazione,
  pari temporaneamente illeggibile → `CannotOpen`, `DisconnectAsync` pulisce lo store).

### Task 3: `PhoneSyncDocuments` su SAF (agy, `Recordum.UI/Phone`)

- `Recordum.UI/Phone/PhoneSyncDocuments.cs` (nuovo): persistenza in `sync.documents`, `PickOwnAsync`, `AddPeersAsync`,
  `RemovePeerAsync`, `TryOpenAsync`, `ClearAsync`, scrittura con verifica SHA-256 e `RereadAfter`, conversione delle eccezioni della
  piattaforma in `IOException`, pulizia del file vuoto se `KeepAsync()` rifiuta.
- **Prove**: scelta file proprio + due pari, rifiuto stesso file (proprio = pari, o stesso pari due volte), rimozione di un pari
  rilascia solo il suo segnalibro, `ClearAsync` li rilascia tutti, rilettura SHA-256 ritardata/troncata su scrittura propria, unione
  end-to-end a tre dispositivi (`FolderSyncLocation` del PC + `PhoneSyncDocuments` finto del telefono che si scambiano i byte veri dei
  `.rcsync`, foto e diario compresi).

### Task 4: `SyncSettingsViewModel` e `SyncPage` su telefono 360 × 780 (agy + verifica visiva)

- `SyncSettingsViewModel`: supporta `IPhoneSyncDocuments` accanto a `IFolderPicker` (`UsesFiles`, comandi `ChooseOwnFileCommand`,
  `AddPeerFilesCommand`, `RemovePeerFileCommand`, `CanUsePlainTools => !UsesFiles`); cambiando il file proprio o aggiungendo il primo
  pari aggiorna subito `JoinState` e richiama `AfterConfiguring()` (`InSight` sul riquadro di collegamento o avvio automatico se già
  collegato).
- `SyncPage.axaml`: mostra «File di scambio» quando `UsesFiles` è vero, «Cartella» e «Apri in chiaro / Ricifra» quando è falso; nessun
  `StackPanel` orizzontale che tagli i pulsanti a 360 px (`Grid ColumnDefinitions="*,Auto"` con `TextTrimming` sui nomi lunghi dei file
  `.rcsync`).
- **Prove**: `SyncSettingsViewModelTests` (modalità cartella e modalità file) + prova UI telefono a `360 × 780` in chiaro e scuro
  (nessun comando fuori finestra, `SecretTextBox` per la frase, navigazione da «Voci da sistemare» alla scheda *Oggi*, PNG verificati).

### Task 5: testa Android e ciclo di vita (Claude)

- `PhoneShellServices`: registrazione di `PhoneSyncDocuments` (`ISyncLocation` + `IPhoneSyncDocuments`).
- `AvaloniaShellServices`: registrazione di `FolderSyncLocation` + `NullPhoneSyncDocuments`.
- `AndroidHead`: `RunsSync => true`, `DeviceName` da `Build.Model`.
- `PhoneStartupHost`: `Nudge()` al rientro/sblocco; `FlushOpenNoteAsync()` seguito da `Nudge(now: true)` in `NotifyPaused()`.
- **Prove**: `AvaloniaShellServicesTests`, `PhoneShellServicesTests`, `PhoneStartupHostTests` (pausa salva la nota aperta prima del giro
  d'unione; nessun giro parte dietro il blocco prima dello sblocco); `dotnet build src/Recordum.Android/Recordum.Android.csproj -c Release`
  + `check-manifest.sh`.

### Task 6: revisione del blocco e suite completa

- Revisione indipendente dell'intero diff su tutti i punti di perdita dati, corse pausa/ripresa e permessi SAF; `py -3 tools/suite.py`
  verde; aggiornamento di `docs/ROADMAP.md`, `docs/phase-4-issues.md` e `docs/CHECKLIST.md`.

### Task 7: prova vera fra Galaxy e PC su Google Drive, con l'autore

Prima: «Backup ora» sul telefono e conferma dell'autore prima di `scripts/android/install-phone.ps1`.

1. Dal PC (cartella di prova `--data-dir` puntata a Google Drive): collegare il primo dispositivo con abitudini, diario e una foto.
2. Dal Galaxy: *Impostazioni › Unisci* → creare il file del telefono nella stessa cartella di Drive, aggiungere il `.rcsync` del PC,
   scrivere la frase dell'unione e scegliere «Parti dai dati degli altri» (o «Tieni anche i dati di questo dispositivo»): verificare che
   sul telefono compaiano tutte le abitudini e sul PC compaia il modello del Galaxy nello Stato.
3. Registrare dal telefono e scrivere una voce di diario da entrambi prima che Drive sincronizzi: verificare che nulla vada perso, che
   il conflitto di testo compaia in «Voci da sistemare» e che riavviando il telefono i permessi SAF restino validi.
