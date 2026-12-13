# Tablet Monitor

Un tablet Android come monitor aggiuntivo di Windows, via USB o Wi-Fi. Niente account, cloud o abbonamenti.

Il PC crea un vero monitor virtuale e ne trasmette l'immagine al tablet, che rimanda indietro i tocchi:
Windows lo tratta come un secondo schermo touch, su cui trascinare finestre, leggere, scrivere o disegnare.
Il programma sta accanto all'orologio, usa il cavo quando c'è e il Wi-Fi quando lo stacchi, e tutto resta
nella tua rete.

Se ti è utile e vuoi sostenere il progetto:

<!-- Sostituire il link con la propria pagina: https://ko-fi.com/NOMEUTENTE -->
[![Sostienimi su Ko-fi](https://ko-fi.com/img/githubbutton_sm.svg)](https://ko-fi.com/)

## Cosa serve

- Un PC con Windows 11.
- Un tablet con Android 11 o successivo.
- Un cavo USB per collegarli, oppure la stessa rete Wi-Fi.
- Tre file:

| File | Dove si trova |
|---|---|
| `TabletMonitor.exe` | [release di questo repository](https://github.com/GuZe96/tablet-monitor-desktop/releases/latest) |
| `TabletMonitor.apk` | [release dell'app Android](https://github.com/GuZe96/tablet-monitor-android/releases/latest) |
| `installa-driver.ps1` | cartella [scripts](scripts) |

I repository sono privati: se la guida serve a un'altra persona, mandale i tre file.

## Installazione

Si fa una volta sola.

### 1. Preparare il tablet

1. Apri le Impostazioni, vai nelle informazioni sul tablet e tocca **Numero build** sette volte.
   Compare il menu **Opzioni sviluppatore**.
2. Nelle Opzioni sviluppatore accendi **Debug USB** (per il cavo) e **Debug wireless** (per il Wi-Fi).
3. Copia `TabletMonitor.apk` sul tablet, aprilo e conferma l'installazione.
   Se Android lo chiede, consenti l'installazione da quella app.

### 2. Installare il monitor virtuale sul PC

È il componente che fa credere a Windows di avere uno schermo in più.

1. Apri il menu Start, cerca **PowerShell**, scegli **Esegui come amministratore**.
2. Spostati nella cartella in cui hai messo `installa-driver.ps1`, per esempio:

```powershell
cd $HOME\Downloads
```

3. Lancia lo script:

```powershell
powershell -ExecutionPolicy Bypass -File .\installa-driver.ps1
```

Alla fine deve comparire `INSTALLAZIONE COMPLETATA`. Se compare anche `RIAVVIO NECESSARIO`, riavvia il PC.

Lo script scarica il driver, ne controlla firma e integrità e crea prima un punto di ripristino.
Se la protezione del sistema di Windows è disattivata si ferma senza installare nulla: attivala
(cerca "punto di ripristino" nel menu Start) e rilancialo.

### 3. Avviare il programma

Metti `TabletMonitor.exe` in una cartella a piacere e aprilo con un doppio clic.
Non si apre nessuna finestra: compare un'icona vicino all'orologio.

- Se Windows mostra l'avviso SmartScreen, scegli **Ulteriori informazioni** e poi **Esegui comunque**.
- Se Windows chiede il permesso di rete per `adb`, consenti solo sulle reti private.

## Primo collegamento

### Con il cavo

1. Collega il tablet al PC.
2. Sul tablet accetta la richiesta di debug USB, spuntando "Consenti sempre da questo computer".

Dopo pochi secondi il tablet mostra lo schermo.

### Senza cavo

PC e tablet devono essere sulla stessa rete Wi-Fi.

1. Sul tablet apri **Debug wireless** e tocca **Abbina dispositivo con codice di abbinamento**.
   Compaiono un indirizzo e un codice di 6 cifre: lascia aperto il riquadro.
2. Sul PC fai clic destro sull'icona vicino all'orologio e scegli **Impostazioni**.
3. Scrivi indirizzo e codice in **Indirizzo di abbinamento** e **Codice**, poi premi **Abbina**.
4. Di solito il tablet si collega da solo. Se non succede, scrivi in **Indirizzo (IP:porta)** quello
   mostrato nella schermata principale del Debug wireless (è diverso da quello di abbinamento) e premi **Collega**.

L'abbinamento si fa una volta sola.

## Uso di tutti i giorni

Apri `TabletMonitor.exe` e il tablet si collega. Se è collegato il cavo usa quello, altrimenti il Wi-Fi:
quando stacchi il cavo passa da solo al Wi-Fi in pochi secondi.

**Disporre lo schermo.** In Windows apri Impostazioni, Sistema, Schermo, e trascina il riquadro del
tablet dove si trova rispetto al monitor. La posizione viene ricordata.

**Usare il touch.** Windows lo considera un touchscreen vero:

| Gesto | Effetto |
|---|---|
| Tocco | clic |
| Pressione lunga, poi si alza il dito | clic destro |
| Trascinamento | trascina o seleziona |
| Due dita | scorrimento e zoom |

Il touch non agisce sulle finestre aperte come amministratore: è un limite di Windows.

**Chiudere.** Clic destro sull'icona, **Esci**. Il monitor virtuale si spegne.

## Impostazioni

Clic destro sull'icona, **Impostazioni**. Le modifiche valgono dal prossimo avvio.

| Voce | A cosa serve | Valore iniziale |
|---|---|---|
| Usa la risoluzione del tablet | se tolta, permette di scegliere larghezza e altezza | attiva |
| Fotogrammi al secondo | fluidità, da 1 a 60 | 60 |
| Bitrate massimo | qualità dell'immagine; abbassalo se il Wi-Fi è lento | 20 |

## Se qualcosa non va

**Il tablet resta su "in attesa del PC".**

1. Controlla che il programma sia aperto: deve esserci l'icona vicino all'orologio.
2. Controlla che il **Debug wireless** sia ancora acceso. Android può spegnerlo dopo un riavvio o un cambio di rete.
3. Apri **Impostazioni**: l'elenco in alto dice se il PC vede il tablet e in che stato è.
4. Prova con il cavo USB.

**Il Wi-Fi non trova il tablet.** Le reti per ospiti e alcune reti aziendali impediscono ai dispositivi
di vedersi. Usa la rete di casa o il cavo.

**Il monitor virtuale resta acceso dopo la chiusura.** Da PowerShell, nella cartella del programma:

```powershell
.\TabletMonitor.exe --off
```

**Serve capire cosa succede.** Il programma scrive un registro in `%APPDATA%\TabletMonitor\log.txt`.

## Sicurezza

Il Debug wireless permette ai PC abbinati di controllare il tablet. Tienilo acceso solo su reti di cui ti fidi.

## Per chi ha il codice sorgente

Per compilare servono .NET 10 SDK, Android Studio e Android platform-tools.

### Installare

Tablet collegato col cavo, poi da PowerShell:

    powershell -ExecutionPolicy Bypass -File scripts\installa.ps1

Il programma va in `%LOCALAPPDATA%\Programs\TabletMonitor` e parte con Windows. La prima volta chiede
l'amministratore per il [driver del monitor virtuale](docs/driver.md). Per il Wi-Fi: [docs/wifi.md](docs/wifi.md).

Se la cartella `android` non c'è (il repository del solo programma PC), scarica `TabletMonitor.apk`
dalla release dell'app Android e mettilo nella cartella principale prima di lanciare lo script.

### Versione portable

    powershell -ExecutionPolicy Bypass -File scripts\portabile.ps1

Crea `dist\TabletMonitor.exe`: un solo file, senza finestra, che si copia dove si vuole e si apre con un doppio clic.
Sul PC devono esserci già il driver del monitor virtuale e sul tablet l'app: li mette `installa.ps1`.
Le impostazioni restano in `%APPDATA%\TabletMonitor`.

### Disinstallare

    powershell -ExecutionPolicy Bypass -File scripts\disinstalla.ps1

Toglie programma, avvio automatico, impostazioni, driver e, se il tablet è collegato, l'app.
Restano le chiavi di abbinamento di adb (`%USERPROFILE%\.android`).

### Altro

- Se manca `C:\VirtualDisplayDriver\vdd_settings.xml`, il programma lo ricrea dalla copia del driver.
- Per provare senza installare: `scripts\prova.ps1`.

### Impostazioni nel file

I valori stanno in `%APPDATA%\TabletMonitor\settings.json`.

| Voce | Significato | Predefinito |
|---|---|---|
| `Width`, `Height` | risoluzione del monitor virtuale | quella del tablet |
| `X`, `Y` | posizione sul desktop | a destra, ricordata |
| `Fps` | fotogrammi al secondo, 1-60 | 60 |
| `BitrateMbit` | bitrate massimo; scende da sé se il collegamento non tiene | 20 |
