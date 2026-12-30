# Cronaca

> Che cosa si è fatto e che cosa ha insegnato, dal 2026-11-22. Prima di allora (Fase 3, onde fino a "Giornata" e le scale, dettagli
> dello schema per versione): `git show archivio-docs-2026-12-30:docs/MILESTONES.md`.

## "Unisci", parte computer (2026-11-22/24, branch `unisci`)

*Cosa*: due computer che scrivono sulla stessa cartella si scambiano i dati senza un server. Ogni dispositivo scrive il proprio
file cifrato (formato pubblico `recordum-sync`, `docs/formats/sync-file.md`) e unisce quelli degli altri: un'ora per ogni campo,
lapidi per le cancellazioni, il testo in conflitto si tiene in coda alla voce invece di perderlo. Impostazioni › Unisci, copia
prima del collegamento, unione che parte da sola. Le decisioni del 2026-11-24 (Ruling 21–25): busta a blocchi con memoria
costante, eco una volta sola quando un pari porta dati nuovi, la foto senza originale dice dove sta, "voci da sistemare" con
l'elenco.
*Cosa ha insegnato*: decidere per riga perdeva modifiche fatte a campi diversi; un'identità copiata insieme alla cartella dati
deve riconoscersi, o due dispositivi si credono lo stesso; la convergenza si prova fra permutazioni, non con un esempio.
*Non consegnato*: la prova a mano con l'autore e la parte telefono.

## Telefono, onde 4 e 5 (2026-11-24/2026-12-15, branch `telefono-onda4` e `telefono-onda5`)

*Cosa, onda 4*: la WPF si spegne (F8 anticipato, decisione dell'autore del 2026-11-24); `Recordum.UI` diventa una libreria con due
teste (`Recordum.Desktop`, `Recordum.Android`, `IAppHead`), l'avvio esce dal thread dell'interfaccia, il job `android` entra in CI
con la firma del dogfooding. Sul telefono: cornice con le pagine di Avalonia 12, fogli dal basso e conferma, pagina
dell'abitudine a sezioni, selettore, creatore e Impostazioni come pagine, portachiavi sul Keystore con impronta e blocco
schermo, ripristino e backup col selettore di Android, blocco e ripasso della passphrase, misure da dito.
*Cosa, onda 5 fino al 2026-12-15*: registrare tutto dal telefono — ▶/■ sulla riga con "Annulla", fogli per valore, serie, stato e
ricaduta, fotocamera senza permesso `CAMERA`, nota veloce con `#tag`, diario a tutto schermo —, il contatore a **sessioni con
durata** e la frequenza "Libera" (TEL5-1), la nota a tutto schermo (TEL5-16), le passphrase coperte anche per
l'accessibilità (TEL5-28), il manifesto di `DOGFOODING.md` provato a 360 × 780.
*Cosa ha insegnato*: le pagine di Avalonia reggono con tre regole — activity nuova → cornice nuova, `MoveTaskToBack` alla
radice, tastiera gestita con `InputPane` —; il telefono dell'autore ha solo il PIN, quindi l'accesso si sceglie (impronta,
blocco schermo, senza chiedere, passphrase ogni volta); i margini di sistema applicati due volte erano la causa comune di
TEL5-9, 14 e 15, e in headless non si vedevano: la prova vera è il telefono in mano; `TextBoxAutomationPeer` espone il testo
anche di un campo coperto.
*Non consegnato*: avvio sotto i 3 s e chiusura dell'onda 4, notifica del timer, backup automatico dal telefono e chiusura
dell'onda 5 (Task 8, 9, 12).

## Telefono, onda 5 — giro di correzioni dal Galaxy (2026-12-15/17, branch `telefono-onda5`)

Dodici correzioni dai finding TEL5 del giro largo via adb, scritte da Claude (agy non disponibile), una per commit,
ognuna col suo test provato rosso sul codice di prima: orari locali nel backup (TEL5-27), durata in minuti nei fogli
sessione (TEL5-17, scelta dell'autore), sessione aggiunta come intervallo che finisce adesso (TEL5-18), Cronologia con
durate e periodo su una riga (TEL5-20), conferma all'Indietro sul creatore (TEL5-21), nomi per l'accessibilità
(TEL5-22), quattro minori della Home (TEL5-25 a/b/d/e).
*Cosa ha insegnato*: un difetto di impaginazione si misura — l'idea ovvia (cinque segmenti uguali) tagliava «Settimana»
di 10 px, visto solo misurando la larghezza naturale dell'etichetta; TalkBack legge il nome del peer di automazione, e
senza `AutomationProperties.Name` Avalonia ripiega sul `ToString()` del contenuto: una guardia che interroga i peer
(`AccessibilityProbe`) ne ha trovati quindici in un colpo; un test con un fuso diverso da UTC è l'unico che distingue
l'ora locale (col default UTC del `FakeClock` il codice sbagliato passava).
*Non consegnato*: le decisioni rimandate (TEL5-19, testa della pagina in TEL5-20, TEL5-25 c/f/g, TEL5-29) e la prova sul
Galaxy di tutto il giro.


## Desktop verso la v1.0 (2026-12-22/23, branch `desktop-v1`)

Piano `docs/superpowers/plans/2026-12-22-desktop-v1.md`, scritto ed eseguito da Claude dal Mac su richiesta dell'autore ("portare
il desktop il più avanti possibile, con gli occhi di chi lo userà alla 1.0"). Le scelte fatte senza chiedere sono numerate in
`2026-12-22-desktop-v1-decisioni.md`.

*Cosa*: Impostazioni a categorie, le stesse pagine su computer e telefono; Dati e backup senza "Salva", con un ripristino che dice
che cosa fa; "Esporta…" di un'abitudine, di un gruppo o di tutto in PDF, pagina web, Markdown, CSV e JSON, rifatti da capo;
colonna Dettaglio e motore dei grafici disegnato con le primitive di Avalonia, senza pacchetti nuovi; Statistiche con i
grafici propri (Ctrl+4); diario a tutta finestra e a schermo intero, con "Diario" nella barra; l'obiettivo di un gruppo si
compone (quali abitudini contano, quante ne servono; schema 2.23); ogni abitudine e ogni gruppo si salva come modello; "Giorni del mese";
unità proprie corrette da Configura; mappa dell'anno e grafici che si leggono da tastiera e col lettore di schermo.
Centoquarantacinque difetti corretti strada facendo, elencati nel tracker (`DSK-*`).

*Cosa ha insegnato*: i difetti peggiori non li trovava nessuna suite — li ha trovati l'app vera, aperta su una cartella vuota e
usata da principiante. Il motore dei giorni di fila contava oggi come già perso (0 ogni mattina, da sempre); aprire
Configura riscriveva unità e scala, perché una casella a discesa senza il suo valore nell'elenco lo cancellava (ora ce n'è una
sola, `ChoiceBox`, con una guardia sugli axaml); "Mensile" non chiedeva i giorni e l'abitudine non tornava più. Una colonna
`Auto` o uno `StackPanel` orizzontale misurano i figli senza limite: niente va a capo, e "Salva" finisce fuori dalla finestra.
Sul Mac la cultura è inglese neozelandese, in CI americana: le date attese vanno scritte nell'ordine del paese, e Presentation si
rilancia in `en_US` prima di ogni push. Un'eccezione dentro un salvataggio in coda spegneva la coda in silenzio: chi scrive
deve dire quando non ci riesce. I percorsi che nessuno prova fino in fondo sono i più rotti: Cestino e Archivio
avevano sette difetti (uno cancellava senza chiedere), e "Unisci" fra due computer nuovi non arrivava in fondo.

*Review*: sei review indipendenti di Antigravity, quattro fino a `ce28b2cf` (dati, export e grafici, ViewModel, viste) e due sul
resto (logica, viste: nessun rilievo grave, quattro medi, cinque bassi). Ogni rilievo ricontrollato nel codice: quelli veri e che
pesano corretti con un test prima rosso, tre infondati, i piccoli rimandati.

*Non consegnato*: niente è stato visto a schermo su Windows e su Linux (`docs/CHECKLIST.md`, sezione 6) né sul Galaxy;
promemoria, tolleranza e timer di riposo, pausa, "Cerca" unico, cambio della passphrase; 41 cose minori rimandate, in fondo al
documento delle scelte.

## Telefono, backup automatico (2026-12-23/24, branch `telefono-backup`)

Piano `docs/superpowers/plans/2026-12-23-backup-automatico-telefono.md`, approvato dall'autore: contratti, testi, prove e pagina di
Claude, il giro del backup e i due file di Antigravity.

*Cosa*: una volta al giorno, all'apertura, il telefono scrive un backup cifrato in uno dei due file scelti una volta col selettore di
Android (di solito su Drive), lo rilegge e confronta l'impronta prima di dirlo buono; il turno dopo tocca all'altro, quindi l'ultimo
file buono non si tocca mai. «Dove salvarli» e la passphrase stanno in Impostazioni › Dati e backup, e la riga nell'elenco dice se
l'ultimo non è riuscito. Il controllo parte 10 secondi dopo l'avvio e a ogni ritorno nell'app. Sul computer i backup vanno dove andavano.

*Cosa ha insegnato*: DriveSync non serviva, bastavano due file: la domanda dell'autore ha tolto un'app intera dal percorso. Riscrivere
un documento di Android lo svuota prima, quindi la sicurezza sta nell'ordine (scrivi l'altro, rileggi, poi segna), non nel numero di
copie. Dopo un ripristino riuscito il database resta chiuso apposta: una prova che lo riapriva nello stesso processo aspettava per
sempre. Col PIN del telefono lo sblocco e il ritorno chiedevano due controlli di fila: l'ha mostrato la prova fatta col modo di sblocco
vero dell'autore, non quella con la passphrase.

*Review*: due di Antigravity, con due modelli. Il primo (Hydrogen) ha trovato solo una prova mancante; il secondo (Neon) un difetto grave, vero e
più vecchio di questo blocco: la cronologia dei backup viveva nello scope della pagina, quindi uscendo durante «Prova adesso» il backup
riuscito risultava fallito e l'app si chiudeva, anche sul computer. Più due piccoli, veri anche loro: tutti corretti con una prova prima
rossa. Un modello solo non bastava. Poi il codice è stato rotto apposta, una riga alla volta, in una copia del progetto: due rotture su
trenta non le vedeva nessuna prova; una non cambia niente, l'altra ora ha la sua. La suite lanciava sempre quattro gruppi dell'interfaccia
insieme e sul PC Windows finiva la memoria: adesso conta quella libera e dice quanti ne lancia.

*Non consegnato*: la prova sul Galaxy (Task 7 del piano, `docs/CHECKLIST.md` §5), che si fa con l'autore.

## Backup a blocchi e primo avvio su Windows (2026-12-24, branch `telefono-backup`)

Piano `docs/superpowers/plans/2026-12-24-backup-a-blocchi.md`, scritto ed eseguito nella stessa notte; le otto scelte (B1…B8) l'autore le ha
confermate lo stesso giorno.
Formato, prove, correzioni e misure di Claude; la pagina del formato, la prova oltre i 2 GiB, il lettore indipendente e le review di
Antigravity.

*Cosa*: il `.recbak` passa alla versione 2, cifrata a blocchi da 1 MiB. Backup e ripristino usano la stessa poca memoria con 2 e con 4 GiB
di dati; prima ne volevano fino a quattro volte i dati, e a 2 GiB si fermavano. Un file rovinato o copiato a metà dice di esserlo, invece
di dare la colpa alla passphrase; se manca lo spazio lo si sa prima di cominciare. La versione 1 si apre per sempre, e
`docs/formats/backup-file.md` spiega come leggere un backup senza Recordum.

*Cosa ha insegnato*: la spec parlava solo della cifratura del file, ma a tenere tutto in memoria era anche `PRAGMA rekey`: senza misurare, il
lavoro sarebbe finito a metà. Pubblicare l'app per darla all'autore ha scoperto che su Windows non si apriva proprio, con tutte le prove
verdi: le finestre finte non rispondono come quelle vere. Adesso una prova apre e chiude l'app vera. E una correzione a metà (DSK-1, il
backup fallito che cancella quello buono) sembra intera finché qualcuno non rifà la strada dall'inizio.

*Review*: due giri di Antigravity con due modelli, più il controllo di sicurezza automatico sui commit. Nel primo giro il difetto grave lo ha
visto solo Neon, come nel blocco scorso. Nel secondo, sulle correzioni, niente di grave e un difetto nato proprio lì: la pulizia
all'avvio si fidava delle date e poteva distruggere i file di un'unione partita insieme alla finestra. Ora l'elenco dei resti si fa prima
che l'app ne crei di suoi. Il codice rotto apposta in diciannove punti: diciotto li vedono le prove, l'ultimo non cambia niente.

*Provato nell'app vera*, su Windows e su dati finti, con un programma che la guida come farebbe un lettore di schermo: backup, file
tagliato, passphrase sbagliata, ripristino, riapertura; le schermate principali e ogni pagina delle Impostazioni; l'export nei cinque formati.

*Non consegnato*: la prova sul Galaxy (`docs/CHECKLIST.md` §5), Linux a schermo, un'icona per il computer.

## Aggiornare senza rischi, e il backup provato sul Galaxy (2026-12-24, branch `telefono-backup`)

Piani `docs/superpowers/plans/2026-12-24-aggiornamento-sicuro.md` e Task 7 di `2026-12-23-backup-automatico-telefono.md`. Codice di Claude (dati
e sicurezza non si danno ad altri modelli), una review di Antigravity in sola lettura, prove sul telefono fatte insieme all'autore.

*Cosa*: quando cambia lo schema, l'app aggiorna una copia del database e la mette al suo posto con un solo rinomina; quello di prima resta fra i
backup. Chiudere l'app nel momento sbagliato non la blocca più (DSK-157: prima, da lì in poi non si apriva). Poi quattro correzioni nate
dalle prove: la tastiera non tocca più le passphrase (TEL5-33), l'impronta si richiede a ogni rientro (TEL5-34), uscire da Dati e backup durante un
backup non chiude l'app (TEL5-31), e nel registro del telefono ogni riga esce una volta sola (TEL5-35).

*Provato sul Galaxy*, app installata sopra quella di prima, dati al loro posto:
- aggiornamento da 2.21 a 2.23 fermato a metà: riaperta, l'app ha finito in 0,6 s e la Home era quella di prima;
- backup automatico, 330 KB in 1–2 s: due file che si alternano, anche dopo un riavvio, senza rete, con un file finito nel cestino di Drive e poi
  rimesso a posto; quello buono non è mai stato toccato;
- i file del telefono si aprono sul PC con le stesse abitudini, note e foto;
- backup a mano e ripristino sul telefono stesso: torna tutto com'era, impostazioni comprese, e il backup automatico funziona ancora.

*Cosa ha insegnato*: il difetto peggiore non stava nel backup, stava nella tastiera. Per Android i campi coperti erano campi qualunque: correggeva le
parole sotto i pallini, e la passphrase salvata non era quella scritta. L'ha scoperto solo il giro intero, telefono → Drive → PC: le prove
automatiche, che non hanno una tastiera, erano verdi. Senza rete il file resta sul telefono e parte insieme al backup dopo: per questo la pagina
dice di aprire Drive. E una promessa scritta nell'app va seguita fino in fondo: la copia di sicurezza prima di un ripristino c'è davvero, ma sul
telefono nessuno può raggiungerla (TEL5-38).

*Una seconda revisione* dell'aggiornamento, la sera, con un altro modello: niente di grave, ma due difetti bassi che valeva la pena di togliere
(DSK-160, un database pieno preso per nuovo; TEL5-39, il blocco che si alzava da solo). Nessuno dei due si vedeva usando l'app.

*Non consegnato*: il backup che parte da solo il giorno dopo; tre prove del ripristino (un file di versione 1, uno tagliato a metà, uno fatto dal
PC); TEL5-38.

## La notifica del timer (2026-12-24, branch `telefono-backup`)

Task 8 di `docs/superpowers/plans/2026-12-04-telefono-onda-5.md`. Il lato Android è di Antigravity (Sonnet), che
aveva scritto anche una prima stesura della logica; prove, testi, riallineamento e apertura dopo lo sblocco sono di Claude.

*Cosa*: finché un timer corre, sul telefono c'è una notifica col nome dell'abitudine e il cronometro, anche ad app chiusa; in pausa il tempo si ferma;
toccandola si apre quell'abitudine, dopo lo sblocco se serve. Il permesso si chiede al primo timer, non all'apertura. Il cronometro lo disegna
Android, quindi l'app non deve restare sveglia per farlo.

*Con lei*, due difetti che si potevano correggere e provare senza il telefono: con la tastiera aperta la riga in cui si scrive resta in vista (TEL5-4),
e «Dati e backup» aperta si aggiorna quando un backup parte da solo (TEL5-32).

*E due difetti sui dati*, letti nel codice durante l'aggiornamento sicuro e lasciati da parte: un ripristino interrotto nel momento sbagliato, su
Windows, faceva ripartire l'app con un database vuoto (DSK-158); una versione vecchia apriva e scriveva i dati di una più nuova (DSK-159). Il primo
non si è rattoppato: si è tolto il momento sbagliato, scambiando il database per ultimo e con una rinomina sola.

*E il registro*: i guasti che l'app assorbe senza fermarsi (55 punti) nelle versioni installate non lasciavano traccia; ora il motivo si scrive
(F2a-5). Serve alle quattro settimane d'uso vero: un difetto visto una volta sola si potrà almeno leggere.

*Non consegnato*: come si vede tutto questo davvero, sul Galaxy (`docs/CHECKLIST.md` §5).
