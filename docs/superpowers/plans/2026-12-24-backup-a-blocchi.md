# Backup a blocchi (`.recbak` v2): piano

> Scritto ed eseguito nella notte del 2026-12-24 su richiesta dell'autore («prosegui il blocco nuovo… continua per la notte»): **non
> l'ha ancora letto**. Le scelte fatte senza di lui sono numerate in fondo (B1…B9), da confermare o cambiare. Branch `telefono-backup`.
> È il blocco dopo il backup automatico del telefono in `docs/ROADMAP.md`, punto 2; spec: `2026-10-21-wave-f2d-diary-design.md` §7.

**Obiettivo.** Un backup si crea e si ripristina usando sempre la stessa poca memoria, qualunque sia la dimensione dei dati, e un file
rovinato lo dice con parole giuste. Il formato si cambia adesso perché dopo la 1.0 ogni utente avrà file da leggere per sempre.

## La misura che ha deciso il piano

Database cifrato da 412 MiB, pieno di dati incomprimibili come le foto (PC Windows, 2026-12-24, sonda fuori dal repo):

| Passaggio | oggi | con `VACUUM INTO` e la chiave nell'indirizzo |
|---|---|---|
| backup: da cifrato a in chiaro | 11,2 s, picco 497 MiB | 2,5 s, picco 22 MiB |
| ripristino: da in chiaro a cifrato | 3,4 s, picco **930 MiB** | 2,5 s, picco 22 MiB |

La spec parlava solo della cifratura del file, che oggi tiene in memoria 3-4 volte l'archivio e si ferma a 2 GiB. Non bastava: anche
`PRAGMA rekey` ricostruisce il database in memoria, perché passando da in chiaro a cifrato cambiano i byte riservati di ogni pagina e
SQLite3MC tiene in memoria le copie temporanee (`TEMP_STORE=2`, su tutte le piattaforme). Sul telefono Android chiude chi ne usa troppa.

## Che cosa cambia per chi usa l'app

Niente nelle schermate. Tre frasi più giuste quando il ripristino non riesce: il file è rovinato o incompleto (oggi si dice «passphrase
errata o file danneggiato» anche quando la passphrase è giusta), non c'è spazio, il file viene da una versione più nuova.

## Il formato

- In testa gli stessi 41 byte di oggi, con versione 2. Poi 16 byte di controllo: un'autenticazione della sola testa, che dice se la
  passphrase è giusta prima di leggere il resto. Poi i blocchi da 1 MiB, uguali a quelli di «Unisci» (`docs/formats/sync-file.md` §1.1).
- L'archivio dentro non cambia. La versione 1 si legge per sempre, non si scrive più.
- Una pagina pubblica, `docs/formats/backup-file.md`: chi ha un backup e la sua passphrase deve poterlo aprire anche senza Recordum.

## Vincoli

- Schema fermo a 2.23, `SyncCatalog` e formato `.rcsync` invariati: `ChunkedEnvelopeTests` e `SyncFileCipherTests` restano come sono.
- I tre `.recbak` v1 già nel repo si ripristinano senza toccare le loro prove.
- File in chiaro solo in `TempDirectory`; la chiave del database non compare in nessun messaggio d'errore.
- Il database vivo e l'ultimo backup buono non si toccano finché la copia nuova non è intera e scritta sul disco.
- agy non tocca cifratura, chiavi, `.resx`, comandi di shell.

## Task 1: testi e prove rosse (Claude)

- Due testi nuovi con `tools/strings.py`: file rovinato, spazio finito. I codici di `RestoreException` sono `damaged` e `no_space`; una
  busta più nuova usa `incompatible_schema`, che ha già il suo testo.
- Prove dei Task 2-4, rosse per il motivo giusto.

## Task 2: la busta (Claude)

- `EnvelopeHeader` (nuovo): i 41 byte in testa letti, controllati e scritti in un posto solo; oggi il codice è in doppia copia e questa
  sarebbe la terza.
- `ChunkedAesGcmEnvelope`: il controllo della passphrase a richiesta (il `.rcsync` non lo usa), e un guasto distinto per «passphrase
  giusta, contenuto no».
- `AesGcmBackupCipher`: scrive la 2, legge la 1 e la 2. La scrittura della 1 si toglie.

**Prove:** misure attorno al blocco (0, 1, uno in meno, giusto, uno in più); un file tagliato in **ogni** punto e un bit cambiato in
**ogni** byte non si aprono mai, e dicono la cosa giusta; blocchi scambiati, tolti, ripetuti o presi da un altro backup con la stessa
passphrase; passphrase sbagliata, che non scrive niente; versione 3; i file v1 buoni e rovinati; memoria costante in tutti e due i versi.

## Task 3: le copie del database (Claude)

- `DatabaseCopy` (nuovo, `Recordum.Data/Security`): da cifrato a in chiaro e da in chiaro a cifrato con `VACUUM INTO`, una pagina alla
  volta. La usano `BackupService` e `RestoreService` al posto di `rekey`.
- La copia cifrata nasce in `TempDirectory` (gli avanzi lì si puliscono all'avvio), si riapre con la chiave prima di prendere il posto di
  quella viva, e si scrive davvero sul disco: `VACUUM INTO` non lo fa da solo.

**Trappole misurate:** se la destinazione non si apre, SQLite scrive l'indirizzo **con la chiave** nel messaggio d'errore; un nome di cifrario
sbagliato non dà errore e il file nasce in un altro formato; i percorsi vanno codificati (`%`, `#`, `?`, accenti).

**Prove:** percorsi strani; nessuna chiave nell'eccezione; una copia che non si riapre non sostituisce i dati; la memoria di SQLite resta
bassa in un backup e in un ripristino.

## Task 4: spazio, avanzi, limiti (Claude)

- Il tetto fisso di 4 GiB in lettura si toglie: oggi un database più grande si salverebbe e non si potrebbe più ripristinare. Al suo
  posto, prima di estrarre si confronta la dimensione dichiarata con lo spazio libero.
- Ogni file in chiaro sparisce appena non serve più, non alla fine: il picco di disco scende di una volta la dimensione dei dati.
- L'anteprima di un ripristino distrugge la sua copia in chiaro come fa il ripristino; oggi la cancella e basta.
- Il file del backup si scrive sul disco prima di prendere il posto di quello di prima.
- La copia del database esce dal thread dell'interfaccia: su un archivio grande «Backup ora» bloccherebbe la finestra.

## Task 5: oltre i 2 GiB (agy scrive, Claude misura)

- Una prova `Category=Performance`, solo in locale: database vero oltre i 2 GiB, backup, ripristino, stessi dati, memoria sotto un tetto,
  tempi nel registro.

## Task 6: la pagina del formato (agy scrive, Claude controlla)

- `docs/formats/backup-file.md`, in inglese, nello stile di `sync-file.md`. Si controlla con un programma scritto da zero in un altro
  linguaggio, che segue solo la pagina e apre un backup vero.
- Un `.recbak` v2 di riferimento nel repo: le versioni di domani dovranno aprirlo.

## Task 7: controllo

Due review di agy con due modelli (nel blocco scorso uno solo non era bastato), giudicate riga per riga; il codice rotto apposta per vedere
che le prove se ne accorgono; `py -3 tools/suite.py`; CI verde; `CLAUDE.md` §6, `ARCHITECTURE.md`, ROADMAP, tracker, MILESTONES, checklist.

## Fuori da questo blocco

- La prova sul Galaxy: il telefono è scollegato. Si aggiunge a quelle già in lista (`docs/CHECKLIST.md` §5).
- Togliere del tutto i file in chiaro di passaggio, cifrando mentre si comprime: si può fare senza cambiare il formato.

## Scelte da rivedere

- **B1** · I 16 byte di controllo della passphrase, che «Unisci» non ha. Senza, su un file piccolo «passphrase sbagliata» e «file
  rovinato» restano indistinguibili, e chi ha un file tagliato a metà crede di aver perso la passphrase. Dopo la 1.0 non si aggiungono più.
- **B2** · Nessuna scelta di dimensione del blocco nel file: 1 MiB, fissata dalla versione.
- **B3** · I parametri che proteggono la passphrase restano quelli di oggi (Argon2id, 64 MiB, 4 giri); sono scritti nel file, si potranno
  alzare senza cambiare formato.
- **B4** · I file v1 si leggono come oggi, tutti in memoria: li ha solo l'autore, e sono piccoli.
- **B5** · Il controllo dello spazio vale per il ripristino. Il backup dice già l'errore del sistema.
