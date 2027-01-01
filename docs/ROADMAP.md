# Roadmap verso la v1.0

> Una pagina: dove siamo e cosa viene dopo. A fine sessione si aggiornano **"Dove siamo"** e gli stati del percorso.
> Qui non entra cronaca (sta in `docs/MILESTONES.md`) e non entrano checklist (stanno in `docs/CHECKLIST.md`).
> Il *perché* del prodotto è in `docs/PRODUCT.md`; i finding nel tracker `docs/phase-4-issues.md`.

## Dove siamo — 2026-12-31

- **In `main`** (`d27df7f0`, 2026-11-19): la shell Avalonia con Home, registrazione dei cinque tipi, creare e configurare,
  dati al sicuro (portachiavi, backup, ripristino), diario con tag e foto, la direzione visiva fino all'onda 3a, l'onda
  "Giornata", le scale continue.
- **Su `desktop-v1`, non ancora in `main`**: una catena sola che contiene per intero `unisci` (parte computer),
  `telefono-onda4`, `telefono-onda5` e il **desktop verso la v1.0**. La PR da `desktop-v1` porta tutto in `main`; il merge lo
  esegue l'autore. Schema dati **2.23**.
- **Su `telefono-backup`** (nato da `desktop-v1`): il **backup automatico del telefono**, a codice. Una volta al giorno, all'apertura, un
  backup cifrato in uno dei due file scelti su Drive, riletto prima di dirlo buono; l'ultimo file buono non si tocca mai. E il **backup a
  blocchi** (`.recbak` v2): poca memoria qualunque sia la dimensione dei dati, e un file rovinato che dice di essere rovinato. Le scelte
  del secondo (B1…B8, in fondo al piano) l'autore le ha confermate il 2026-12-24.
- **Provati sul Galaxy il 2026-12-24**, con l'autore: aggiornamento dell'app, backup automatico e a mano, ripristino sul telefono riescono, e i
  file del telefono si aprono sul PC. Restano il backup che parte da solo il giorno dopo e tre prove del ripristino (`docs/CHECKLIST.md` §5).
- **Il desktop** (piano `docs/superpowers/plans/2026-12-22-desktop-v1.md`, cronaca in `docs/MILESTONES.md`): a codice le
  Impostazioni a categorie, backup e ripristino, export, grafici del Dettaglio, Statistiche, diario a tutta finestra e
  obiettivo di un gruppo a scelta, più i difetti trovati usando l'app da utente nuovo (tracker, `DSK-*`). Nessuna schermata del
  computer dice più "in arrivo". Le scelte fatte lungo la strada, numerate, stanno in
  `docs/superpowers/plans/2026-12-22-desktop-v1-decisioni.md`.
- **Provato** coi test, coi PNG e con l'app vera sul Mac e, dal 2026-12-24, su **Windows**, dove fino a quel giorno non si apriva nemmeno
  (DSK-146): avvio, schermate principali, backup, ripristino, export. **Mai a schermo su Linux**. La sezione 6 di `docs/CHECKLIST.md`
  resta da fare sui due sistemi: quel giro lo ha fatto un programma, non una persona.
- **Dati veri**: finché le sezioni 1 e 2 di `docs/CHECKLIST.md` non sono fatte, la voce Recordum del menu apre la
  cartella dati vera — **non avviarla**.

### Il creatore, prima del resto (autore, 2026-12-29)

È il cuore dell'app e oggi non si capisce come interagiscono i pezzi. Tre decisioni prese (il tipo non è un problema di chi crea, i gruppi fanno
parte dell'esperienza, creatore e Configura in una schermata sola) e la mappa di com'è oggi stanno in `docs/manuali/creatore.md`. I mockup
sono fatti: l'anteprima completa è `docs/design/2026-12-30-creatore-mockups/prova.html`. I modi di segnare
(`modi.html`, lì accanto) sono confermati e l'anteprima rifatta così è approvata (2026-12-31). La strada scelta: dati nuovi, senza tipo, in
sei passi, con una guida dentro l'app. La spec è `docs/superpowers/specs/2026-12-31-abitudini-a-elementi-design.md`, **approvata il 2026-12-31**.

**In corso: il passo 1 («I dati»)**, approvato il 2027-01-01, sul branch `elementi-1-dati` (nato da `riordino-docs`). Il piano è
`docs/superpowers/plans/2026-12-31-abitudini-a-elementi-1-dati.md`: 19 task, e quelli fatti hanno `- [x] Fatto` sotto il titolo; quello che l'app perde per
strada è nel §7. Da quel branch l'app non apre più i dati delle versioni di prova: chiede se metterli da parte, e non va installata su PC o Galaxy. Il
passo 1 cambia archivio e formato di «Unisci»: vengono dopo il dogfooding coi dati veri (punto 7) e «Unisci» sul telefono (punto 3), e le prove sul Galaxy
del punto 2 che riguardano la registrazione si rifanno sulla pagina nuova (passo 2).

### Si riprende da qui: quel che manca alla 1.0

L'autore (2026-12-23) vuole arrivare alla 1.0 sul computer **e** su Android, con attenzione e qualità. In quest'ordine,
col 7 che corre accanto agli altri. Il prompt con cui si riprende, dal PC Windows, è
`docs/superpowers/plans/2026-12-23-verso-la-1.0.md`.

1. **In `main`**: la PR da `desktop-v1`, aperta il 2026-12-23, porta anche "Unisci" e il telefono. Il merge lo fa l'autore,
   con "Create a merge commit" (i documenti citano i singoli commit). **Da sola porta un'app che su Windows non si apre** (DSK-146): la
   correzione è su `telefono-backup`, da unire subito dopo.
2. **Telefono, chiudere l'onda 5** (piano `docs/superpowers/plans/2026-12-04-telefono-onda-5.md`). Serve una macchina con l'Android
   SDK e con la chiave che firma l'app sul Galaxy: oggi è il PC Windows, da un'altra la chiave va copiata prima.
   - sul Galaxy c'è l'app del 2026-12-24 (schema 2.23, come il computer). Un APK nuovo si installa con `scripts/android/install-phone.ps1`,
     avvisando prima (`adb install -r`, mai `adb uninstall`);
   - prova sul Galaxy: Alan Wake II ricreato con "Sessioni con durata" (TEL5-1), poi TEL5-2, 3, 5, 6, 17, 18, 20, 21, 22, 25 (a, b,
     d, e, g), 29 e 30; PNG del manifesto (`phone-manifesto-*`) con l'autore;
   - **backup automatico** (TEL5-26): a codice il 2026-12-24 su `telefono-backup`, due file su Drive che si alternano, senza DriveSync.
     Provato sul Galaxy lo stesso giorno (Task 7 del piano `docs/superpowers/plans/2026-12-23-backup-automatico-telefono.md`): riesce anche dopo un
     riavvio, senza rete e dopo aver perso e rimesso a posto uno dei file; tutti aperti sul PC. Lì è venuto fuori che la tastiera cambiava
     le passphrase (TEL5-33, corretto). **Resta il backup che parte da solo il giorno dopo**; e una copia della chiave di firma fuori dal PC;
   - **backup a blocchi** (`.recbak` v2): fatto il 2026-12-24, piano `docs/superpowers/plans/2026-12-24-backup-a-blocchi.md`. Sul telefono
     backup a mano e ripristino riescono; restano tre file da provare lì: uno di versione 1, uno tagliato a metà, uno fatto dal PC;
   - **prima dei dati veri, TEL5-38**: a codice il 2026-12-29 (scelta A dell'autore: «Torna a prima del ripristino» sotto «Ripristina» in
     Dati e backup, copie conservate 30 giorni), da provare sul Galaxy con l'app nuova;
   - **notifica del timer** (Task 8): a codice il 2026-12-24 (rivista e irrobustita il 2026-12-29). Resta da provare sul Galaxy con l'app nuova (`docs/CHECKLIST.md` §5);
   - **TEL5-4** (il campo coperto dalla tastiera) e **TEL5-32** (la pagina dei backup che non si aggiorna): a codice il 2026-12-24, da provare con
     la stessa app nuova;
   - **TEL5-24** (pulsanti principali col colore grigio) e **TEL5-19** (durate uniformi a parole): a codice il 2026-12-29 sulle scelte approvate
     dall'autore, da vedere sul Galaxy; restano TEL5-23 (tema chiaro) e il **Task 12** (chiusura). Dell'onda 4 restano l'avvio sotto i 3 s e gli Step 3
     (`docs/superpowers/plans/2026-11-27-telefono-onda-4-passaggio.md`);
   - **valutazione di UI e UX del telefono, fatta da Claude** (chiesta dall'autore il 2026-12-24): a onda 5 chiusa, e di nuovo quando ci
     sono le funzioni del punto 3. Si rifà la giornata di `docs/DOGFOODING.md` schermata per schermata, in chiaro e in scuro, con gli
     occhi di chi apre l'app per la prima volta; ne esce una lista in ordine di peso, coi mockup per ciò che decide l'autore;
   - **valutazione delle prestazioni, coi miglioramenti che ne escono** (chiesta dall'autore il 2026-12-24): avvio, Home, apertura di
     un'abitudine, scrittura, backup e memoria, misurati sul Galaxy e sul computer con un archivio realistico. L'**avvio** viene prima di
     ogni funzione nuova: il 2026-11-30 servivano ≈ 3,7 s più l'impronta; il 2026-12-24, dal registro, 3,1–3,3 s dopo l'impronta e 4,9 s
     appena riacceso il telefono.
3. **Telefono, quel che una 1.0 deve avere** (discusso il 2026-11-10, ribadito il 2026-12-23, completato con l'autore il 2026-12-24). In
   quest'ordine:
   - **aggiornare l'app senza rischiare i dati**, anche sul computer (era E17 del piano di luglio): fatto il 2026-12-24, piano
     `docs/superpowers/plans/2026-12-24-aggiornamento-sicuro.md`. Si aggiorna una copia, e quella di prima resta fra i backup. Chiude anche
     DSK-157: chiudere l'app mentre preparava il database la bloccava per sempre. Provato sul Galaxy lo
     stesso giorno, fermando l'app a metà dell'aggiornamento. La sera, le due cose vicine che restavano: anche un ripristino scambia il
     database in un colpo solo (DSK-158), e una versione vecchia rifiuta i dati di una più nuova (DSK-159);
   - **"Unisci"**, prima fra le funzioni perché è quella che può fare più danni ai dati (piano pronto, da rivedere e approvare
     dopo il passo 1 del creatore: `docs/superpowers/plans/2026-12-29-unisci-telefono.md` — file scelti dal selettore di sistema, non una cartella; il motore è lo stesso del computer);
   - **un primo avvio meno duro**: oggi chiede subito una passphrase di 12 caratteri e nessuno propone il backup; la Home avvisa se i
     backup non riescono da giorni;
   - **"Statistiche" che funzioni senza computer**: il riepilogo settimanale, che era nella 1.1;
   - **l'export dal telefono**: CSV, JSON, Markdown e pagina web (il PDF resta al computer);
   - **"Cerca"** fra nomi, voci e note; **i promemoria**, da spuntare già dalla notifica.
4. **Computer**: sezione 6 della checklist su Windows (sul PC c'è un'anteprima pronta da aprire, nella cartella `recordum-anteprima`
   accanto al repository) e su Linux; "Unisci" su due computer e col cloud vero (sul Mac, fra tre dispositivi finti, funziona dal
   2026-12-23). I difetti che ne escono, e le decisioni qui sotto. Per la 1.0 restano anche "Cerca"
   unico, pausa (senza, un'influenza azzera i giorni di fila) e cambio della passphrase, confermati dall'autore il 2026-12-24.
   Al cambio della passphrase, le copie `pre-update-*` fra i backup restano con quella di prima: vanno rifatte o tolte.
5. **Pulizia di ciò che è pubblico** (chiesta dall'autore il 2026-12-23): dopo il merge in `main` e prima di qualunque pacchetto. Prima
   un piano e una copia completa del repository; niente si cancella e niente si riscrive senza il suo sì.
   - *Rami*: `unisci`, `unisci-spec`, `telefono-onda4` e `telefono-onda5` sono già per intero in `desktop-v1`;
     `telefono-onda5-task7-fix` e `spike/telefono-sonda` hanno commit loro, da guardare; `davide/test` è di un'altra persona.
   - *Storia*: 1733 commit. Tenerla com'è, o ripartire in pubblico da una storia nuova con quella intera in un archivio privato.
   - *Documenti*: riordinati il 2026-12-30 (branch `riordino-docs`): restano i piani aperti e le spec valide, il resto sta intero nel tag
     `archivio-docs-2026-12-30` (`docs/README.md`). Resta da decidere che cosa serve a chi arriva (in inglese, aggiornato) e da togliere ciò
     che è personale, anche dal tag.
   - *Pagina*: descrizione e argomenti, README con le immagini, come si contribuisce, come si segnala un problema di sicurezza; via le
     promesse su AI, marketplace dei plugin e server nostro (autore, 2026-12-24).
6. **Verso il pubblico**: un numero di versione solo (oggi il computer dice 1.0.0, che è il valore di serie, e il telefono 0.4);
   un'icona per il computer (c'è solo quella del telefono: finestre e collegamenti hanno quella generica del sistema);
   il .NET aggiornato sulla macchina che fa i pacchetti, perché ci finisce dentro (il 2026-12-24 il PC Windows era a 10.0.10, sei
   aggiornamenti di sicurezza indietro);
   pacchetti per Windows e Linux che non chiedano .NET già installato (oggi c'è solo `install-linux.sh`, che lo chiede) e APK firmato
   con la chiave della pubblicazione; primo avvio per chi non sa niente; revisione di sicurezza. Tre cose che mancavano da questo elenco
   (2026-12-24):
   - **la chiave di firma**: decidere prima dei dati veri se quella di oggi resta anche per la 1.0; cambiarla dopo vuol dire disinstallare;
   - **la registrazione presso Google**, che può fare solo l'autore (documento, prova di residenza, 25 dollari). Nel 2027 ogni app
     Android dovrà avere uno sviluppatore verificato, [anche se scaricata da un sito](https://developer.android.com/developer-verification/guides.md.txt):
     [da gennaio nei grandi negozi, entro marzo negli altri](https://ppc.land/google-wants-a-name-behind-every-android-app-by-march-2027/),
     poi i download diretti, senza una data. Senza, chi installa passa dalla modalità sviluppatore e da
     [24 ore d'attesa](https://developer.android.com/developer-verification/guides/faq.md.txt);
   - **un canale che avvisi degli aggiornamenti**: l'app non va in rete, quindi chi ha la 1.0 non saprebbe mai di una correzione. Sul
     telefono un negozio di app libere ([IzzyOnDroid](https://izzyondroid.org/docs/general/AppInclusionPolicy/): fino a circa 30 MB, l'APK ne pesa 26);
     sul computer da decidere, insieme alla firma per Windows.
7. **Dati protetti e dogfooding** (autore), in parallelo e il prima possibile: le quattro settimane, confermate il 2026-12-23,
   decidono la data. Cominciano il giorno in cui il backup del telefono parte da solo (punto 2). **Sul telefono si riparte da zero**
   (autore, 2026-12-24): le abitudini si ricreano a mano e i dati del PC non ci passano; quelle di prova si cestinano dopo le prove del
   backup, che ne hanno bisogno. Sul computer prima le sezioni 1 e 2 della checklist, poi `install-linux.sh`.

## Il percorso

| # | Passo | Stato | Esce quando |
|---|---|---|---|
| 1 | **Chiudere 3a** | ✓ | PNG guardati dall'autore, merge |
| 2 | **Onda "Giornata"** — la Home col giorno corrente e la testa su una riga; la tastiera; voce e nota; le parole (`docs/GLOSSARY.md` con la guardia); i difetti B1–B6 della revisione; la fixture "manifesto" coi PNG della Home piena; le righe della Home a scelta in Impostazioni › Aspetto, tre versioni (Compatta, Segni, Larga) su computer e telefono | ✓ | PNG della Home piena in chiaro e scuro, nelle tre versioni; CI verde |
| 3 | **Dati protetti → ★ dogfooding sul computer** (prova generale; in parallelo al telefono) | ☐ | sezioni 1 e 2 della checklist; `install-linux.sh` |
| 4 | **Testa Android** — `Recordum.UI` diventa libreria con due teste (`Recordum.Desktop`, `Recordum.Android`); avvio fuori dal thread UI con la schermata d'attesa; la cornice (barra in basso, pagine, fogli dal basso); portachiavi di Android e impronta | a codice; resta l'avvio sotto i 3 s | l'APK apre la Home dei dati veri; tempo dall'icona alla Home misurato |
| 5 | **Telefono: registrare tutto** — i cinque tipi, il diario in un campo di testo con la barra, la fotocamera, il timer in background → **★ dogfooding vero**, sul telefono (si riparte da zero: autore, 2026-12-24) | in corso: restano notifica del timer, backup dal telefono, chiusura | il manifesto di `DOGFOODING.md` coperto dal telefono |
| 6 | **"Unisci"** — sincronizzazione attraverso una cartella: ogni dispositivo scrive il proprio file cifrato e unisce quello dell'altro; lapidi per le cancellazioni. Parte telefono dopo la testa Android | parte computer a codice, da provare a mano | spec approvata; due dispositivi che scrivono e non perdono niente, provato con test |
| 7 | **In parallelo al dogfooding**: Impostazioni a categorie, backup, diario a tutta finestra, export, grafici del Dettaglio, Statistiche e builder dei grafici — poi promemoria (telefono) · pausa · "Cerca" unico · cambia passphrase | la prima metà a codice sul computer (2026-12-23), da provare a schermo; il resto ☐ | ogni onda: review di branch, CI verde, PNG |
| 8 | **Verso il pubblico** — verità sul core e tempi d'avvio; APK firmato e pacchetti per Windows e Linux; onboarding; revisione di sicurezza; beta | ☐ | i criteri qui sotto |

Dopo due settimane di dogfooding si rivede lo scope con i dati dell'uso vero.
**Alla 1.1**: per primo un widget nella schermata iniziale del telefono; poi modalità Calendario, "Cosa dice il gruppo", palette dei
comandi, cattura rapida globale, import CSV, risparmio e "voglia resistita", routine ordinata.
**Dopo, senza data** (autore, 2026-12-24): tolleranza della serie, timer di riposo e le altre funzioni oggi nascoste (GIO-21); PDF e
grafici personalizzati sul telefono. **Non più promessi**: marketplace dei plugin, AI, server nostro.

## Chi esegue

- **Haiku**: solo i task che il piano marca *meccanici* (stringhe, fixture e PNG, porting ripetitivi, documenti). Mai Data,
  migrazioni, sicurezza, `DayBoundary`, firme condivise.
- **Sonnet**: i task normali, e la review di ogni task (in un agente diverso da chi ha scritto).
- **Opus**: la review dell'intero branch e le correzioni non banali; le banali tornano a chi ha scritto.
- Ogni piano porta per task: livello, file, test rossi-poi-verdi, e quando fermarsi e salire di livello.

## Decisioni

| # | Decisione | Stato |
|---|---|---|
| D8 | Repository pubblico o privato | **pubblico**, e l'autore lo sa (2026-12-23); va ripulito prima dei pacchetti (punto 5), e la revisione di sicurezza è ancora da fare |
| — | Promemoria nella v1.0 del computer | aperta — dopo due settimane di dogfooding (sul telefono servono) |
| D6 | Builder dei grafici e Statistiche | **nella v1.0** (2026-11-10); a codice sul computer il 2026-12-22 |
| D1, D11 | Dove vivono i dati | superate il 2026-11-10: il telefono è la casa dei dati, il computer unisce |

**Da decidere, emerse costruendo desktop e telefono** (fra parentesi dove si legge di più):

- *Dati*: backup automatico acceso di serie, oggi spento; se sul telefono "Elimina" nello storico dei backup debba togliere
  anche il file, oggi toglie la riga e lo dice (TEL5-29); obiettivi su una metrica di scala non convertiti dalla 2.20 (nessuna strada di oggi ne crea uno).
- *Modello*: l'intensità della mappa di un contatore misurato, oggi uguale per 1 L e per 12 L (W2V-5; consiglio: il totale del
  giorno); obiettivo di un'astinenza; se una registrazione aggiunta il giorno dopo debba contare nei giorni di fila di
  partenza; scrittura cronometrata nel diario.
- *Funzioni nascoste perché non fanno ancora niente*: **dopo la 1.0** (autore, 2026-12-24) tolleranza della serie, timer di riposo e
  richiesta automatica (GIO-21), conto alla rovescia, modelli di export; il cambio della passphrase (F2c-9) invece entra nella 1.0.
- *Interfaccia*: nella Home stretta a 340 px i nomi si riducono a due lettere (quattro giorni invece di cinque, orologio
  dell'astinenza senza secondi, o elenco più largo); il cursore di una scala parte dal minimo con "Salva" già acceso; se
  svuotare le caselle dopo aver registrato; una pagina di riepilogo già pronta anche nelle Statistiche del computer; obiettivo di
  un'azione già dal creatore; come si ritira la testa sul telefono, il menu dell'elenco e la conferma rossa (TEL5-20, 25 c/f); com'è fatto l'avviso nella Home quando i backup del telefono non riescono da giorni.
- *Pubblicazione*: onboarding, pacchetti, numero di versione.

Ancora valide: D2 (niente promemoria prima del dogfooding), D3 (su Linux lo sblocco dal portachiavi), D4 (merge in
`main` a ogni onda), D5 (piani di decisioni, interfacce e test), D7 (su Linux la barra del titolo di sistema), D9
(SQLite3MC, formato SQLCipher 4), D10 (foto ridimensionate e senza metadati). Il testo: revisione del 2026-09-25.

## Criteri di rilascio

Si rilascia quando è vero tutto questo, verificato e non presunto:

- **Funziona**: grafici del Dettaglio sensati per i cinque tipi; export leggibili; template che si spiegano da soli;
  builder con anteprima fedele; impostazioni complete; ogni template ricostruibile a mano.
- **Regge**: backup e restore robusti anche oltre i 2 GiB e con file rovinati; aggiornamento da una versione all'altra
  senza perdere dati; due dispositivi che uniscono senza perdere né resuscitare niente; Home sotto i 500 ms e avvio sotto
  i 3 s su un archivio realistico, **anche sul telefono**; CI verde.
- **È sicura**: revisione di sicurezza senza problemi gravi aperti (compresi portachiavi di Android e "unisci"); nessun
  file in chiaro fuori dalla cartella dati.
- **Si installa**: uno sconosciuto la installa e la usa senza aiuto su Windows, Linux e Android.
- **È finita**: nella build pubblica nessuna superficie dice "in arrivo".
- **È usata**: l'autore l'ha usata ogni giorno per almeno quattro settimane, e le questioni di modello aperte sono state
  decise dall'uso o rimandate esplicitamente.

## Regole del percorso

- Fino al dogfooding conta solo ciò che serve all'uso quotidiano.
- I difetti di dati e di sicurezza si correggono sempre, anche fuori onda.
- Ciò che si disegna da qui in poi si disegna per computer e telefono insieme.
- Ogni onda chiusa entra in `main` (il merge lo esegue l'autore).

## Riferimenti

- Desktop verso la v1.0: piano `docs/superpowers/plans/2026-12-22-desktop-v1.md`, scelte numerate
  `docs/superpowers/plans/2026-12-22-desktop-v1-decisioni.md`
- Telefono: spec `docs/superpowers/specs/2026-11-24-telefono-onde-4-5-design.md`, piano `2026-12-04-telefono-onda-5.md`; sonde `docs/design/2026-11-24-telefono-sonde.md`
- "Unisci": spec `docs/superpowers/specs/2026-11-22-unisci-design.md`, piano `2026-11-22-unisci.md`; formato `docs/formats/sync-file.md`
- Revisione e percorso del 2026-11-10: `docs/superpowers/specs/2026-11-10-v1-ux-review-and-path-design.md`
- Mockup: `docs/design/2026-11-10-giornata-mockups/`, `docs/design/2026-11-10-telefono-mockups/`
- Direzione visiva: `docs/superpowers/specs/2026-10-28-ux-direction-design.md`
- Revisione del 2026-09-25 (D1–D11, E1–E21): `docs/superpowers/specs/2026-09-25-avalonia-v1-plan-review.md`
- Abitudini a elementi: spec `docs/superpowers/specs/2026-12-31-abitudini-a-elementi-design.md`, piano del passo 1
  `docs/superpowers/plans/2026-12-31-abitudini-a-elementi-1-dati.md`
- Com'è fatto oggi il creatore, e che cosa ha deciso l'autore: `docs/manuali/creatore.md`
- Documenti archiviati (piani chiusi, spec superate): tag `archivio-docs-2026-12-30`, istruzioni in `docs/README.md`
- Checklist: `docs/CHECKLIST.md` · Tracker: `docs/phase-4-issues.md` · Cronaca: `docs/MILESTONES.md`
