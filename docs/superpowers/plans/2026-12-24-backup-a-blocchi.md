# Backup a blocchi (`.recbak` v2): piano

> Scritto ed eseguito il 2026-12-24 su richiesta dell'autore («prosegui il blocco nuovo… continua per la notte»), che lo stesso giorno ha
> **confermato le otto scelte** numerate in fondo (B1…B8). Branch `telefono-backup`. È il blocco dopo il backup automatico del telefono in
> `docs/ROADMAP.md`, punto 2; spec: `2026-10-21-wave-f2d-diary-design.md` §7.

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

**A lavoro finito** (dati e foto veri per l'app, incomprimibili; compilazione di sviluppo, stesso PC):

| Dati | backup | ripristino | picco di SQLite | memoria in più del processo |
|---|---|---|---|---|
| 2,12 GiB | 93 s | 55 s | 5 e 6 MiB | 61 e 143 MiB |
| 4,31 GiB | 193 s | 103 s | 5 e 6 MiB | 54 e 142 MiB |

Il doppio dei dati, il doppio del tempo, la stessa memoria. Si rifà con `RECORDUM_BIG_BACKUP_GIB=<GiB>` e `BackupPerformanceTests`.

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

- [x] Fatto 2026-12-24 (Claude): `a127ef32`, `905305fc`.

- Due testi nuovi con `tools/strings.py`: file rovinato, spazio finito. I codici di `RestoreException` sono `damaged` e `no_space`; una
  busta più nuova usa `incompatible_schema`, che ha già il suo testo.
- Prove dei Task 2-4, rosse per il motivo giusto.

## Task 2: la busta (Claude)

- [x] Fatto 2026-12-24 (Claude): `a127ef32`.

- `EnvelopeHeader` (nuovo): i 41 byte in testa letti, controllati e scritti in un posto solo; oggi il codice è in doppia copia e questa
  sarebbe la terza.
- `ChunkedAesGcmEnvelope`: il controllo della passphrase a richiesta (il `.rcsync` non lo usa), e un guasto distinto per «passphrase
  giusta, contenuto no».
- `AesGcmBackupCipher`: scrive la 2, legge la 1 e la 2. La scrittura della 1 si toglie.

**Prove:** misure attorno al blocco (0, 1, uno in meno, giusto, uno in più); un file tagliato in **ogni** punto e un bit cambiato in
**ogni** byte non si aprono mai, e dicono la cosa giusta; blocchi scambiati, tolti, ripetuti o presi da un altro backup con la stessa
passphrase; passphrase sbagliata, che non scrive niente; versione 3; i file v1 buoni e rovinati; memoria costante in tutti e due i versi.

## Task 3: le copie del database (Claude)

- [x] Fatto 2026-12-24 (Claude): `905305fc`.

- `DatabaseCopy` (nuovo, `Recordum.Data/Security`): da cifrato a in chiaro e da in chiaro a cifrato con `VACUUM INTO`, una pagina alla
  volta. La usano `BackupService` e `RestoreService` al posto di `rekey`.
- La copia cifrata nasce accanto al database vivo (`.restore-new-*`, stesso disco: lo scambio è una rinomina), si riapre con la chiave
  prima di prenderne il posto, e si scrive davvero sul disco: `VACUUM INTO` non lo fa da solo. Gli avanzi si puliscono all'avvio.

**Trappole misurate:** se la destinazione non si apre, SQLite scrive l'indirizzo **con la chiave** nel messaggio d'errore; un nome di cifrario
sbagliato non dà errore e il file nasce in un altro formato; i percorsi vanno codificati (`%`, `#`, `?`, accenti).

**Prove:** percorsi strani; nessuna chiave nell'eccezione; una copia che non si riapre non sostituisce i dati; la memoria di SQLite resta
bassa in un backup e in un ripristino.

## Task 4: spazio, avanzi, limiti (Claude)

- [x] Fatto 2026-12-24 (Claude): `905305fc`, `50bc57fb`.

- Il tetto fisso di 4 GiB in lettura si toglie: oggi un database più grande si salverebbe e non si potrebbe più ripristinare. Al suo
  posto, prima di estrarre si confronta la dimensione dichiarata con lo spazio libero.
- Ogni file in chiaro sparisce appena non serve più, non alla fine: il picco di disco scende di una volta la dimensione dei dati.
- L'anteprima di un ripristino distrugge la sua copia in chiaro come fa il ripristino; oggi la cancella e basta.
- Il file del backup si scrive sul disco prima di prendere il posto di quello di prima.
- La copia del database esce dal thread dell'interfaccia: su un archivio grande «Backup ora» bloccherebbe la finestra.

## Task 5: oltre i 2 GiB (agy scrive, Claude misura)

- [x] Fatto 2026-12-24 (agy, poi Claude): la tabella qui sopra. Gira solo a richiesta: scrive il quadruplo dei dati e dura minuti.

- Una prova `Category=Performance`, solo in locale: database vero oltre i 2 GiB, backup, ripristino, stessi dati, memoria sotto un tetto,
  tempi nel registro.

## Task 6: la pagina del formato (agy scrive, Claude controlla)

- [x] Fatto 2026-12-24 (agy, poi Claude): un lettore in Python scritto da un altro modello partendo solo dalla pagina ha aperto i tre file
  buoni e rifiutato i quattordici rovinati, ciascuno col motivo giusto.

- `docs/formats/backup-file.md`, in inglese, nello stile di `sync-file.md`. Si controlla con un programma scritto da zero in un altro
  linguaggio, che segue solo la pagina e apre un backup vero.
- Un `.recbak` v2 di riferimento nel repo: le versioni di domani dovranno aprirlo.

## Task 7: controllo

- [x] Fatto 2026-12-24 (agy, poi Claude): due giri di review con Neon e Hydrogen, corretti in `50bc57fb` e `1496a0a0` (la pulizia
  all'avvio); diciannove modifiche sbagliate fatte apposta, diciotto viste, una che non cambia niente. L'app pubblicata, aperta su Windows
  su dati finti: backup, file tagliato, passphrase sbagliata, ripristino, riapertura.

Due review di agy con due modelli (nel blocco scorso uno solo non era bastato), giudicate riga per riga; il codice rotto apposta per vedere
che le prove se ne accorgono; `py -3 tools/suite.py`; CI verde; `CLAUDE.md` §6, `ARCHITECTURE.md`, ROADMAP, tracker, MILESTONES, checklist.

## Fuori da questo blocco

- La prova sul Galaxy (`docs/CHECKLIST.md` §5): dal 2026-12-24 backup e ripristino sul telefono riescono, e la passphrase sbagliata non tocca
  niente. Restano un file di versione 1, uno tagliato a metà e uno fatto dal PC.
- Togliere del tutto i file in chiaro di passaggio, cifrando mentre si comprime: si può fare senza cambiare il formato.
- Un backup che finisce di copiare i dati nell'istante esatto in cui un ripristino riesce resta ad aspettare il database, coi dati in chiaro
  accanto, finché l'app non si chiude (cioè subito dopo). Li distrugge l'avvio seguente. Leggere prima quello che gli serve bloccherebbe la
  finestra.

## Scelte, confermate dall'autore il 2026-12-24

- **B1** · I 16 byte di controllo della passphrase, che «Unisci» non ha. Senza, su un file piccolo «passphrase sbagliata» e «file
  rovinato» restano indistinguibili, e chi ha un file tagliato a metà crede di aver perso la passphrase. Dopo la 1.0 non si aggiungono più.
- **B2** · Nessuna scelta di dimensione del blocco nel file: 1 MiB, fissata dalla versione.
- **B3** · I parametri che proteggono la passphrase restano quelli di oggi (Argon2id, 64 MiB, 4 giri); sono scritti nel file, si potranno
  alzare senza cambiare formato.
- **B4** · I file v1 si leggono come oggi, tutti in memoria: li ha solo l'autore, e sono piccoli.
- **B5** · Il controllo dello spazio vale per il ripristino. Il backup dice già l'errore del sistema.
- **B6** · Nella cartella temporanea del sistema l'app non pulisce più niente: su Linux un altro utente può metterci un collegamento, e la
  pulizia ne sovrascriverebbe la destinazione. Dal 2026-09-25 gli avanzi nascono solo nella cartella dati; ora si tolgono al riavvio, non
  dopo un'ora.
- **B7** · Se i dati non ci starebbero, lo dice già l'anteprima del ripristino, anche a chi voleva solo guardare che cosa c'è nel file.
- **B8** · Un ripristino chiesto mentre un backup sta copiando i dati aspetta fino a dieci secondi, poi dice che l'app è occupata.
