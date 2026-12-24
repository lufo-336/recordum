# Backup automatico del telefono: piano

> **Approvato il 2026-12-23**; Task 1–6 fatti il 2026-12-24, resta il Task 7 con l'autore. È il primo blocco verso la 1.0: le quattro settimane d'uso vero partono da qui.
> Sostituisce il Task 9 di `2026-12-04-telefono-onda-5.md` e chiude TEL5-26. Branch `telefono-backup`, nato da `desktop-v1`
> perché la PR 2 non è ancora in `main`.

**Obiettivo.** Una volta al giorno il telefono si fa da solo un backup cifrato su Google Drive. Niente DriveSync né altre app,
niente accesso a Google dentro Recordum, nessun permesso nuovo.

## Che cosa si vede

In Impostazioni › Dati e backup, sul telefono (immagine: `docs/design/2026-12-23-backup-telefono/mockup.png`):

| Voce | Che cosa fa |
|---|---|
| Backup automatico | acceso o spento |
| Ogni quanti giorni | 1, se non lo si cambia (sul computer resta 7) |
| Dove salvarli | «Scegli…» apre il selettore di Android due volte di seguito: si crea «Recordum telefono 1», poi «Recordum telefono 2», nella cartella di Drive che si vuole. Si fa una volta sola |
| Passphrase dei backup | si imposta in una pagina e resta nel portachiavi del telefono |
| Provalo | fa un backup subito e dice com'è andata |

Poi va da solo: alla prima apertura dopo 24 ore dall'ultimo, pochi secondi dopo la Home. Per tornare indietro si usa «Ripristina…» col
più recente dei due file, sul telefono o sul computer.

## Perché così

- **Due file che si alternano.** Riscrivere un file di Drive prima lo svuota: se Android chiude l'app a metà, quel file è perso e
  l'altro è buono. Si scrive sempre sul meno recente dei due.
- **Due, non sette** come nello schermo 3d approvato: ogni file va scelto a mano. Le copie più vecchie le tiene Drive, che conserva le
  versioni di ogni file per 30 giorni o per 100 versioni ([guida](https://support.google.com/drive/answer/2409045)).
- **All'apertura, non di notte.** Ad app chiusa il database è chiuso a chiave: senza impronta o passphrase non si legge.
- **Poco codice nuovo.** Avalonia 12.1.2 sa già tenere il permesso su un documento (`SaveBookmarkAsync`) e riscriverlo da zero
  (`OpenWriteAsync`, modo `wt`). È letto nel suo sorgente, da confermare sul Galaxy. La stessa strada servirà ai file di «Unisci».

**Un limite resta.** Recordum non può sapere se Drive ha caricato il file: scritto senza rete, può restare in coda finché non si apre
l'app Drive (`docs/design/2026-11-22-saf-drive-probe.md`). La pagina lo dice.

**Da sapere prima del Task 3:** se nel selettore di *cartelle* del Galaxy c'è Drive. Se c'è, si sceglie la cartella una volta sola,
Recordum crea i file da sé con la data nel nome e tiene gli ultimi 7, come nello schermo 3d. Cambiano il Task 3 e una riga del 4.

## Vincoli

- Sul computer non cambia niente: le asserzioni di `BackupSchedulerTests` e `DataAndBackupPageTests` restano quelle di oggi.
- Schema fermo a 2.23. L'unica chiave nuova è `backup.auto.documents`, che resta del dispositivo (fuori da `TravellingSettingKeys`):
  un ripristino non deve portare sul telefono i file di un altro.
- `Recordum.UI` resta `net10.0`; nel manifest nessun permesso nuovo (`check-manifest.sh`).
- **Il file buono più recente non si tocca mai**: è la regola che ogni prova del Task 3 difende.
- agy non tocca `.resx`, `Strings.Designer.cs`, passphrase, comandi di shell né il telefono.

## Task 1: contratti, testi, prove rosse (Claude)

- [x] Fatto 2026-12-24 (Claude)

- `Recordum.Core/Backup/IAutoBackupDestination.cs` (nuovo): `NextAsync` dice dove va il prossimo backup, o null se nessuno l'ha ancora
  scelto. La risposta è `AutoBackupPlace`: il percorso su cui scrivere e le `BackupOptions` da usare.
- `BackupRunOutcome.NoPlace` (nuovo): acceso, ma manca il posto. Non è un errore e non spegne niente.
- `Recordum.Presentation/Services/IAutoBackupDocuments.cs` (nuovo): se la testa usa i due file, come si chiamano, come si scelgono.
  Esiti della scelta: fatta, annullata, due volte lo stesso file, posto che non si può riusare.
- Testi in inglese e in italiano con `tools/strings.py`. Le prove dei Task 2-5, rosse per il motivo giusto.

## Task 2: il giro del backup (agy, `Recordum.Data`)

- [x] Fatto 2026-12-24 (agy, riletto da Claude) — verifica: prove rosse sul codice rotto, riga per riga

- `Backup/FolderBackupDestination.cs` (nuovo): la cartella e il nome con la data che oggi decide `BackupScheduler`, spostati qui. La
  registra la testa del computer.
- `BackupScheduler`: chiede il posto solo quando il backup è dovuto e **prima** della passphrase, così un telefono mai configurato non si
  spegne da solo. Un errore di `NextAsync` vale come errore della cartella.
- Un giro alla volta: «Provalo» e il giro a tempo non devono scrivere insieme sullo stesso file. Chi aspetta rilegge se è ancora dovuto.
- `BackupService`: sul telefono un file riscritto lascia nella cronologia una riga sola, la più recente.

**Prove:** senza posto non legge la passphrase, non si spegne e non segna errori; una consegna fallita non lascia righe nella cronologia
e non sposta l'ultimo giro; due giri insieme fanno un backup solo; due backup con lo stesso nome lasciano una riga.

## Task 3: i due file (agy, `Recordum.UI/Phone`)

- [x] Fatto 2026-12-24 (agy, riletto da Claude) — verifica: come il Task 2

- `PhoneBackupDocuments.cs` (nuovo), nello stile di `PhoneBackupSaveFileDialog`: sceglie i due file e fa da `IAutoBackupDestination`.
  `IPickedDocument` impara a tenere il permesso, a riaprirsi da un segnalibro, a lasciarlo e a cancellarsi.
- In `backup.auto.documents`: i due segnalibri coi nomi, e quale dei due è l'ultimo buono.
- Consegna: copia nell'altro file, lo rilegge e confronta l'impronta SHA-256; solo allora quello diventa l'ultimo buono. La copia
  temporanea si cancella in ogni caso.
- Annullato il secondo selettore non cambia niente, e il file vuoto appena creato si cancella se il posto lo permette.

**Prove:** uno, due, uno; dopo una scrittura interrotta il giro seguente riprova sullo stesso file e l'altro resta identico byte per byte;
un file riletto più corto conta come non riuscito; una scelta nuova fatta durante un backup non viene sovrascritta; un backup vero,
consegnato a un file finto, si riapre con `RestoreService` e ha gli stessi conteggi.

**Trappole:** il selettore si prende dal thread dell'interfaccia, leggere e scrivere no; un'eccezione di Android durante la scrittura va
girata in `IOException`, o la pagina dice «errore» senza dire che cosa sistemare.

## Task 4: la pagina (agy per l'XAML, Claude per la passphrase)

- [x] Fatto 2026-12-24 (Claude) — verifica: prove a 360 × 780, immagini in chiaro e scuro guardate

- `DataAndBackupPage` è la stessa del computer: sul telefono il pannello compare, con la riga dei due file al posto di cartella e «Backup da
  tenere». Alla prima scelta la frequenza passa a 1, se è ancora quella di serie.
- `BackupSettingsViewModel`: l'avviso «manca il posto» e un testo per il file che non si riesce a scrivere; «Provalo» solo se c'è tutto.
- La pagina della passphrase, sul modello di `PhoneBackupPage` (oggi `ShowAutoBackupPassphraseAsync` sul telefono risponde sempre no).
- Nell'elenco delle Impostazioni, la riga dei backup dice se l'ultimo automatico non è riuscito.

**Prove:** la pagina a 360 × 780 coi comandi raggiungibili, quella del computer uguale a prima; immagini in chiaro e scuro per l'autore.

## Task 5: quando parte (Claude)

- [x] Fatto 2026-12-24 (Claude)

- Sul telefono il primo controllo arriva 10 secondi dopo la Home (sul computer restano 2 minuti), e se ne fa uno a ogni ritorno nell'app,
  dopo lo sblocco: Android congela le app in secondo piano e il controllo ogni mezz'ora non basta.
- Nel registro: durata e dimensione di ogni backup. Registrazioni per ciascuna testa con le loro prove; build Android e manifest.

## Task 6: controllo

- [x] Fatto 2026-12-24 (Claude) — verifica: due review di agy (Hydrogen e Neon) giudicate riga per riga, suite intera senza rossi, CI verde

Review di agy sull'intero branch, giudicata da Claude riga per riga; `py -3 tools/suite.py`; CI verde; ROADMAP, tracker, checklist §5.

## Task 7: sul Galaxy, con l'autore

- [ ] In corso dal 2026-12-24 (Claude con l'autore): riusciti i punti 1–4, manca il 5. Misure: 330 KB in 0,9–2,2 s, memoria da 357 a 436 MB.
  Senza rete il file resta sul telefono e parte insieme al backup dopo. Trovati lungo la strada TEL5-31, 33, 34 e 35 (corretti), 37 e 38 (aperti).

Prima: «Backup ora» sul telefono, e una copia della chiave di firma fuori dal PC: il file `.jks` e la sua password, che si rilegge come
spiega la testa di `scripts/android/create-signing-key.ps1`. Poi, col suo sì, l'aggiornamento con `install-phone.ps1`.

1. Scegliere i due file su Drive; riavviare il telefono; «Provalo» riesce ancora.
2. «Provalo» due volte: su Drive due file con ore diverse. Si misurano durata e memoria.
3. Uno dei due, preso da Drive, si apre sul PC in una cartella di prova: stesse abitudini, note e foto.
4. In modalità aereo, e con uno dei due file cancellato da Drive: la pagina dice la verità.
5. Il giorno dopo il backup è partito da solo.

**Fatto quando** 2, 3 e 5 riescono: quello è il primo giorno delle quattro settimane.

## Fuori da questo blocco

- Il backup a blocchi (blocco 2), fatto il 2026-12-24: `2026-12-24-backup-a-blocchi.md`.
- Un avviso nella Home se i backup non riescono da giorni: è una scelta d'interfaccia, da portare all'autore con un'immagine.
