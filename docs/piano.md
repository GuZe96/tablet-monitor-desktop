# Tablet Monitor: piano di implementazione

> Per chi esegue: skill superpowers:executing-plans, **una fase alla volta**. Alla fine di ogni fase ci si ferma, si mostra come provarla e si aspetta il via libera. Commit a ogni task.

**Obiettivo:** il tablet Android diventa un 4º monitor esteso di Windows, via USB o Wi-Fi, senza servizi esterni.

**Architettura:** programma Windows (C#) che cattura il monitor virtuale, codifica in H.264 e serve un flusso TCP su localhost; app Android (Kotlin) che lo raggiunge con `adb reverse` e lo decodifica con MediaCodec; driver IddCx di terzi per il monitor.

**Stack:** C#/.NET 10 (vedi D1), Vortice.Windows (D3D11, Media Foundation), Windows.Graphics.Capture, xUnit; Kotlin, minSdk 30, MediaCodec, JUnit; adb (platform-tools).

**Spec:** [2026-12-12-tablet-monitor-design.md](2026-12-12-tablet-monitor-design.md)

## Situazione rilevata (12/12/2026)

| Cosa | Stato |
|---|---|
| Windows | 11 Pro 26H2, build 26300.10075 |
| GPU | RTX 5070 Ti (driver 32.0.16.2140) e Radeon integrata; CPU Ryzen 7 9800X3D |
| Già presenti | Java 21, git, winget, ffmpeg 9.0.1, Python 3.12 |
| **Mancano** | SDK .NET, adb, Android SDK (nessun Android Studio), Gradle |
| Tablet | collegato, interfaccia ADB vista da Windows; modello e risoluzione da leggere con adb |
| Da sapere | esiste già un dispositivo "Virtual Desktop Monitor" (dell'app Virtual Desktop) in errore: non lo tocchiamo |

## Decisioni da approvare

**D1. .NET 10 al posto di .NET 8.** Il documento indica .NET 8, ma il suo supporto è terminato il 10/11/2026. .NET 10 è l'LTS attuale (fino a novembre 2028) e per questo progetto non cambia nulla nel codice. Il piano assume .NET 10.

**D2. Driver: [Virtual-Display-Driver](https://github.com/VirtualDrivers/Virtual-Display-Driver) di VirtualDrivers.**

| Verifica | Esito |
|---|---|
| Licenza | MIT |
| Firma | release x64 firmata tramite SignPath Foundation; la firma del pacchetto scaricato va controllata prima di installare |
| Compatibilità | Windows 10 e 11 |
| Configurazione da fuori | `C:\VirtualDisplayDriver\vdd_settings.xml` (risoluzioni, frequenze, numero di monitor) e named pipe `\\.\pipe\MTTVirtualDisplayPipe` (`RELOAD_DRIVER`, `SETDISPLAYCOUNT n`, `PING`; testo UTF-16) |
| Rischio 1 | [issue 531](https://github.com/VirtualDrivers/Virtual-Display-Driver/issues/531), proprio sulla build 26300: il driver può cadere (Code 43) quando si cambia la topologia dei monitor. La correzione è su `master` ma **non** nell'ultima release, 26.12.3 (3/12/2026) |
| Rischio 2 | la pipe è scrivibile da qualsiasi utente locale del PC |

Scelta proposta: all'inizio della fase 2 si installa la prima release che contiene la correzione (commit `e0fc5ef`); se non è ancora uscita, la 26.12.3, sapendo che noi non spegniamo i monitor fisici (il caso che scatena il crash). Niente compilazione dal sorgente: servirebbe la firma. Piano B: un altro IDD firmato, da verificare in quel momento.

**D3. Cattura con Windows.Graphics.Capture** (include il puntatore, su Windows 11 il bordo giallo si disattiva). Se la latenza misurata in fase 1 non è buona, si passa a Desktop Duplication, dietro la stessa interfaccia.

## Vincoli globali

- Nessun account, cloud o abbonamento; nessuna modalità test di Windows; nessun root; nessun driver scritto da zero.
- PC: Windows 10/11 x64. Tablet: Android 11 o superiore.
- Latenza percepita: sotto 60 ms su USB, sotto 100 ms su Wi-Fi. 60 fps a risoluzione nativa o 1080p.
- Server solo su `127.0.0.1`. Porta predefinita `29500`.
- Decisioni confermate: touch come mouse; un solo PC e un solo utente (script di installazione, niente installer); tablet solo in orizzontale.

## Struttura

```
pc/TabletMonitor/          programma Windows
  Program.cs               argomenti e avvio
  Protocol.cs              messaggi
  Capture.cs               monitor → texture
  Encoder.cs               texture → H.264
  StreamServer.cs          sessione TCP
  VirtualDisplay.cs        (fase 2)
  AdbManager.cs            (fase 3)
  Input.cs, Tray.cs        (fase 4)
pc/TabletMonitor.Tests/
android/app/src/main/java/it/tabletmonitor/
  MainActivity.kt  Protocol.kt  Connection.kt  VideoDecoder.kt  TouchSender.kt
scripts/                   setup, prova, installazione
```

## Protocollo

Ogni messaggio: `u32 lunghezza del payload`, `u8 tipo`, payload. Interi **big-endian**. Lunghezza massima 8 MiB, oltre si chiude la connessione.

| Tipo | Nome | Verso | Payload |
|---|---|---|---|
| 1 | Hello | tablet → PC | `u16 versione=1, u32 larghezza, u32 altezza, u32 dpi, u16 fps, u8 codec (bit0=H.264), 16 byte token` |
| 2 | Config | PC → tablet | `u32 larghezza, u32 altezza, u16 fps, SPS/PPS Annex B` |
| 3 | Frame | PC → tablet | `u64 timestamp µs, u8 flag (bit0=keyframe), dati Annex B` |
| 4 | KeyframeRequest | tablet → PC | vuoto |
| 5 / 6 | Ping / Pong | entrambi | `u64 timestamp µs del mittente` |
| 7 | Bye | entrambi | vuoto |
| 8 | Touch | tablet → PC | `u8 id, u8 stato (0 giù, 1 muove, 2 su, 3 annullato), f32 x, f32 y` (0–1) |

**Token** (aggiunta rispetto al documento): senza, qualsiasi app sul tablet potrebbe collegarsi alla porta di `adb reverse` e vedere lo schermo. Il PC genera 16 byte casuali, li salva in `%APPDATA%\TabletMonitor\token` e li passa con `am start --es token <hex>`; l'app li memorizza; un Hello con token diverso viene chiuso.

## Casi da non sbagliare

Ognuno ha un test nel task indicato.

1. Schermo fermo: la cattura non produce frame, chi si (ri)collega deve comunque vedere subito l'immagine (task 1.4).
2. Tablet con schermo spento, app in background o rete lenta: il PC scarta frame e riparte da un keyframe, senza accumulare ritardo né memoria (1.4).
3. Dati estranei, token sbagliato o secondo client: rifiutati, la sessione attiva continua (1.4).
4. Risoluzione dispari o oltre i limiti del decoder del tablet: arrotondata o ridotta in proporzione (1.3, 2.2).
5. Cambio risoluzione, monitor che sparisce, schermata UAC: la cattura si ricrea, il programma non si chiude (1.3, 2.3).

---

## Fase 1: spike di cattura e flusso (senza driver)

Un monitor reale viene mostrato sul tablet via USB. È una copia: va bene solo per lo spike.

### 1.0 Strumenti
**File:** `scripts/setup.ps1`, `.gitignore`
- [ ] Installare con winget, **dopo il tuo ok ai download**: `Microsoft.DotNet.SDK.10`, `Google.PlatformTools`, `Google.AndroidStudio` (porta SDK e sdkmanager; le licenze Android le accetti tu)
- [ ] Installare piattaforma e build-tools Android stabili più recenti; creare il wrapper Gradle e fissare le versioni in `android/gradle/libs.versions.toml`
- [ ] Verificare: `dotnet --list-sdks` mostra 10.x; `adb devices` mostra il tablet come `device`
- [ ] Leggere e annotare in `docs/tablet.md`: `adb shell getprop ro.product.model`, `ro.build.version.release`, `wm size`, `wm density`, decoder H.264 e supporto low latency
- [ ] Commit

### 1.1 Protocollo
**File:** `Protocol.cs`, `Protocol.kt`, `ProtocolTests.cs`, `ProtocolTest.kt`, `docs/vettori-protocollo.md`
**Produce:**
- C#: `record Message(byte Type, byte[] Payload)`; `static ValueTask<Message?> Protocol.ReadAsync(Stream, CancellationToken)`; `static ValueTask Protocol.WriteAsync(Stream, byte type, ReadOnlyMemory<byte>, CancellationToken)`; `record Hello(...)` con `static Hello Parse(ReadOnlySpan<byte>)`
- Kotlin: `data class Message(val type: Int, val payload: ByteArray)`; `fun DataInputStream.readMessage(): Message?`; `fun DataOutputStream.writeMessage(type: Int, payload: ByteArray)`
- [ ] Test sugli stessi vettori nei due linguaggi: Ping con timestamp 1 = `00 00 00 08 05 00 00 00 00 00 00 00 01`; un Hello 2560×1600; lunghezza 8 MiB + 1 → errore; flusso troncato → `null`
- [ ] Vederli fallire, implementare, `dotnet test` e `gradlew testDebugUnitTest` verdi
- [ ] Commit

### 1.2 App Android
**File:** `MainActivity.kt`, `Connection.kt`, `VideoDecoder.kt`, manifest
**Consuma:** 1.1. **Produce:** APK `it.tabletmonitor`, extra `token` e `port`
- [ ] Activity orizzontale, immersiva, `FLAG_KEEP_SCREEN_ON`, `SurfaceView`
- [ ] `Connection`: ciclo connetti → Hello → leggi, ritenta ogni secondo
- [ ] `VideoDecoder.configure(width, height, csd, surface)` / `submit(frame, ptsUs)`: `KEY_LOW_LATENCY`, output renderizzato subito; arretrato oltre 3 frame → scarta fino al prossimo keyframe e invia `KeyframeRequest`
- [ ] Prova senza cattura: `scripts/replay.py` serve con il protocollo un `.h264` generato da ffmpeg (`testsrc2`, risoluzione del tablet, 60 fps). Atteso: animazione fluida sul tablet
- [ ] Commit

### 1.3 Cattura ed encoder
**File:** `Capture.cs`, `Encoder.cs`, `Program.cs`, `app.manifest` (per-monitor DPI aware)
**Produce:**
- `Capture(int monitorIndex, ID3D11Device)`; `event Action<ID3D11Texture2D, long timestampUs> Frame`; `(int Width, int Height) Size`
- `Encoder(ID3D11Device, int width, int height, int fps, int bitrate)`; `byte[] ParameterSets`; `void Encode(ID3D11Texture2D, long timestampUs, bool forceKeyframe)`; `event Action<byte[], long, bool keyframe> Encoded`
- `static (int, int) Encoder.FitSize(int w, int h, int maxW, int maxH)`
- [ ] Test `FitSize`: `(1919,1081,4096,2304)` → `(1918,1080)`; `(3840,2160,2560,1600)` → `(2560,1440)`
- [ ] D3D11 sull'adattatore che pilota il monitor scelto; BGRA→NV12 con `VideoProcessorBlt`; MFT H.264 hardware, low latency, CBR 20 Mbit/s, senza B-frame, keyframe a richiesta
- [ ] Verifica: `dotnet run -- --list` elenca i monitor; `--record prova.h264 --monitor 0 --seconds 5`, poi `ffprobe prova.h264` mostra h264 alla risoluzione attesa e il video si vede; il log dice quale encoder è stato usato
- [ ] Commit

### 1.4 Server e flusso dal vivo
**File:** `StreamServer.cs`, `Program.cs`, `StreamServerTests.cs`, `scripts/prova-fase1.ps1`
**Consuma:** 1.1, 1.3. **Produce:** `StreamServer(int port, byte[] token, IFrameSource source)`, `Task RunAsync(CancellationToken)`, `event Action<Hello> ClientConnected`; `IFrameSource` (config, frame codificati, richiesta keyframe) per testare senza GPU
- [ ] Test con sorgente finta: chi si collega riceve Config e poi un keyframe anche se non arrivano nuovi frame; client che non legge → coda limitata a 3 e ripartenza da keyframe; token errato e byte casuali → chiusura; secondo client valido → sostituisce il primo, uno non valido no
- [ ] Implementare; conservare l'ultima texture per ricodificarla come keyframe
- [ ] `prova-fase1.ps1 -Monitor 0`: compila, `adb install -r`, `adb reverse tcp:29500 tcp:29500`, `am start` con il token, avvia il server
- [ ] Commit

### 1.5 Misura
**File:** `docs/misura/cronometro.html`, `docs/misura/fase1.md`
- [ ] Log ogni 5 s: fps, tempo di cattura→encode, bitrate, andata e ritorno Ping
- [ ] Latenza reale: cronometro in millisecondi sul monitor catturato, foto di monitor e tablet insieme, mediana di 10 foto
- [ ] Commit. **Stop.**

**Come la proverai:** `scripts\prova-fase1.ps1`, muovi finestre sul monitor scelto, scatta le foto. **Superata se:** immagine fluida a 60 fps e latenza annotata (obiettivo sotto 60 ms).

---

## Fase 2: monitor virtuale

### 2.1 Driver
**File:** `scripts/installa-driver.ps1`, `scripts/rimuovi-driver.ps1`
- [ ] Creare un punto di ripristino; scaricare la release scelta (D2), controllare SHA-256 e `Get-AuthenticodeSignature`; fermarsi se la firma non è valida
- [ ] Installazione con permessi di amministratore, una volta sola; verificare che Windows mostri il monitor e scriverne in `docs/driver.md` l'identificativo hardware e i permessi di `C:\VirtualDisplayDriver`
- [ ] Commit

### 2.2 Gestione del monitor
**File:** `VirtualDisplay.cs`, `VirtualDisplayTests.cs`
**Produce:** `Task<DisplayInfo> VirtualDisplay.EnableAsync(int width, int height, int fps, CancellationToken)`; `void SetPosition(Point?)` (null = a destra dell'ultimo monitor); `Task DisableAsync()`
- [ ] Test sulle funzioni pure: aggiunta di una risoluzione al file XML senza perdere il resto e senza duplicati; posizione predefinita con monitor a coordinate negative
- [ ] Attivazione: XML → `RELOAD_DRIVER`/`SETDISPLAYCOUNT 1` → attendere il monitor → modalità e posizione con `SetDisplayConfig`. All'uscita il monitor si stacca dal desktop con `SetDisplayConfig`, così le finestre non restano su uno schermo invisibile (`SETDISPLAYCOUNT 0` non serve: con 0 il driver 26.12.3 crea comunque un monitor)
- [ ] Commit

### 2.3 Flusso dal monitor virtuale
**File:** `Program.cs`, `Capture.cs`
- [ ] All'Hello: abilita il monitor con la risoluzione del tablet e cattura solo quello; su cambio di topologia o perdita della cattura, ricrea cattura ed encoder e reinvia Config
- [ ] Verifica: trascinare finestre, cambiare risoluzione da Impostazioni, aprire un prompt UAC
- [ ] Commit. **Stop.**

**Superata se:** Windows mostra un monitor in più, ci trascini le finestre e il tablet le mostra a risoluzione nativa.

---

## Fase 3: collegamento automatico USB/Wi-Fi

### 3.1 Scelta del dispositivo
**File:** `AdbManager.cs`, `AdbManagerTests.cs`
**Produce:** `record AdbDevice(string Serial, bool Usb, string State)`; `static IReadOnlyList<AdbDevice> ParseDevices(string)`; `static AdbDevice? Select(IReadOnlyList<AdbDevice>)`
- [ ] Test: USB e Wi-Fi insieme → USB; `unauthorized` e `offline` ignorati; emulatori ignorati; lista vuota → `null`
- [ ] Commit

### 3.2 Ciclo di connessione
**Produce:** `Task AdbManager.RunAsync(CancellationToken)`, `event Action<LinkState> StateChanged` (`Searching`, `Usb`, `Wifi`)
- [ ] Ogni 2 s: seleziona, `adb -s <serial> reverse`, avvia l'app; senza USB cerca con `adb mdns services` (porta che cambia) e poi prova l'ultimo indirizzo salvato
- [ ] `adb.exe` e DLL copiati accanto al programma, con la licenza
- [ ] App: mostrata anche sopra il blocco schermo; "in attesa del PC" quando non c'è flusso
- [ ] Commit

### 3.3 Abbinamento Wi-Fi
**File:** `scripts/abbina-wifi.ps1`, `docs/wifi.md`
- [ ] Guida una tantum (`adb pair ip:porta codice`) e cosa fare se il debug wireless si spegne
- [ ] Commit. **Stop.**

**Superata se:** staccando il cavo passa al Wi-Fi entro 10 s senza interventi, riattaccandolo torna all'USB; latenza Wi-Fi annotata (obiettivo sotto 100 ms). Se ADB su Wi-Fi è troppo lento, si ridiscute la connessione LAN diretta.

---

## Fase 4: touch e rifinitura

### 4.1 Touch come mouse
> Sostituito il 12/12/2026, su richiesta, da un touch vero (`InjectSyntheticPointerInput`): i gesti li riconosce Windows.
> Il cursore si sposta comunque, quindi viene rimesso al suo posto quando le dita si alzano.
**File:** `TouchSender.kt`, `Input.cs`, `InputTests.cs`
**Produce:** `void Input.Handle(Touch t, Rectangle monitor)`
- [ ] Test sul riconoscimento (eventi mouse restituiti da una funzione pura): tocco → click; trascinamento; pressione ferma 500 ms → click destro; due dita → scorrimento; `annullato` e disconnessione rilasciano il pulsante
- [ ] Iniezione con `SendInput` in coordinate assolute sul desktop virtuale; test di mappatura con monitor a coordinate negative
- [ ] **Decisione con te:** finestre da amministratore (eseguire il programma elevato, oppure accettare che il touch lì non funzioni)
- [ ] Commit

### 4.2 Barra di sistema e impostazioni
**File:** `Tray.cs`, `Settings.cs`
- [ ] Icona con stato; posizione, risoluzione, fps, bitrate in `%APPDATA%\TabletMonitor\settings.json`; file mancante o corrotto → valori predefiniti; una sola istanza
- [ ] Commit

### 4.3 Robustezza
- [ ] Bitrate adattivo (scende se la coda si riempie, risale con calma); encoder software se manca l'hardware, provato forzandolo con un argomento
- [ ] Commit

### 4.4 Installazione
**File:** `scripts/installa.ps1`, `scripts/disinstalla.ps1`, `README.md`
- [ ] Pubblicazione autosufficiente, APK, driver, avvio con Windows; la disinstallazione toglie tutto
- [ ] Prova di più ore con stacco del cavo e sospensione del PC
- [ ] Commit. **Stop.**

**Superata se:** uso quotidiano stabile per ore, dal PC acceso senza toccare nulla.

---

## Note di esecuzione (fase 1)

Scostamenti dal piano, decisi durante il lavoro:

- `FitSize` e la lettura di SPS/PPS stanno in `H264.cs`; `CaptureSource.cs` unisce cattura ed encoder.
- Il messaggio Config nasce dal primo keyframe (SPS/PPS), quindi la sorgente non deve esporli.
- `scripts/replay.py` non serve: il server vero è stato verificato con un client di prova sul PC.
- Se cambia la risoluzione del monitor catturato, l'immagine viene riscalata alla stessa uscita (può deformarsi). Si risolve nel task 2.3.

- Le versioni Android stanno nei file `build.gradle.kts`, senza `libs.versions.toml` (una sola dipendenza, di test).
- L'app usa la porta fissa 29500, senza extra `port`: con un extra, un'altra app potrebbe farle inviare il token altrove.
- L'arretrato del decoder si rileva quando non ha buffer di ingresso liberi, non contando 3 frame: alcuni decoder ne trattengono più di 3 per conto loro.
- Anticipati dalla fase 3: l'app si mostra sopra il blocco schermo e scrive "In attesa del PC".
- Limite noto del token: un'app malevola sul tablet che occupi la porta 29500 mentre il PC non è collegato può riceverlo. Per chiuderlo serve un'autenticazione a sfida (da valutare in fase 4).

Stato (12/12/2026): fase 1 scritta e provata dal vivo. Approvata; il valore di latenza non è stato annotato ([misura/fase1.md](misura/fase1.md)).
## Note di esecuzione (fase 2)

- Il dispositivo si crea con nefcon: lo zip del driver non basta.
- Il monitor si attacca e stacca con `ChangeDisplaySettingsEx`, più semplice di `SetDisplayConfig`.
- Su cambio o perdita del monitor la sessione si chiude e il tablet si ricollega in circa un secondo, invece di reinviare Config.
- Windows.Graphics.Capture non avvisa quando il monitor viene staccato: lo controlla un timer ogni secondo.
- `TabletMonitor.exe --off` stacca il monitor rimasto acceso se la finestra è stata chiusa senza Ctrl+C.
- `scripts/prova-fase1.ps1` è diventato `scripts/prova.ps1`.
- La posizione scelta da Impostazioni non viene ricordata al riavvio del programma (fase 4).
- Dieci cicli stacca/riattacca senza Code 43. Non provati: prompt UAC, cambio di risoluzione da Impostazioni, riavvio del PC.

Stato (12/12/2026): fase 2 scritta e provata dal vivo, in attesa della tua prova.

Fase 2 (12/12/2026): la 26.12.3 è ancora l'ultima release del driver, quindi la correzione `e0fc5ef` non è inclusa.

## Note di esecuzione (fase 3)

- `AdbManager` controlla anche che il tunnel esista ancora e che il dispositivo abbia la nostra app.
- Passando da un collegamento all'altro il server chiude la sessione, così il tablet si ricollega su quello nuovo.
- "Mostrata sopra il blocco schermo" e "In attesa del PC" c'erano già dalla fase 1.
- `--no-adb` disattiva la gestione automatica. `prova.ps1` non apre più il tunnel da sé.

Stato (12/12/2026): fase 3 scritta, test automatici superati. Via USB provata dal vivo (app avviata dal programma, tunnel rifatto dopo la rimozione); Wi-Fi e distacco del cavo confermati dall'utente; latenza Wi-Fi non annotata.

## Note di esecuzione (fase 4)

- Windows Forms per l'icona; gli using automatici di `System.Windows.Forms` e `System.Drawing` sono tolti per evitare nomi ambigui.
- "Impostazioni" apre il file JSON nel Blocco note: nessuna finestra dedicata. Vale dal prossimo avvio.
- Bitrate adattivo in `BitrateControl.cs`; encoder software provato con `--software` (4,7 ms per frame a 3440x1440 su questa CPU).
- Il programma si installa in `%LOCALAPPDATA%\Programs\TabletMonitor`, senza installer.
- Aperto: finestre da amministratore (ora il touch lì non agisce) e autenticazione a sfida del token.

Stato (12/12/2026): 4.1-4.3 scritte, test automatici superati. Dal vivo (input simulati con adb): pressione lunga e trascinamento funzionano; avvio in sottofondo e seconda istanza rifiutata. Da provare a mano: due dita, menu dell'icona, installa.ps1 e disinstalla.ps1, prova di più ore.
