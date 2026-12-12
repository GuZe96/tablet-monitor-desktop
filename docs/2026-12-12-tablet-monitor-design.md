# Tablet Monitor: design del progetto

Data: 2026-12-12. Stato: bozza da approvare, poi piano di implementazione.

## 1. Intento e perché

Trasformare un tablet Android in un quarto monitor a tutti gli effetti di un PC Windows che ha già tre schermi. Il tablet deve comparire in Windows come un display vero (finestre trascinabili, posizione nel layout dei monitor, risoluzione propria), non come una copia di uno schermo esistente.

Perché un'app propria: nessun abbonamento, nessun account, nessun servizio esterno, controllo totale su latenza e qualità. L'uso previsto è da scrivania, come monitor secondario "funzionale" (documenti, chat, strumenti, codice; il video fluido è un bonus, non il centro).

## 2. Obiettivi, non-obiettivi, anti-obiettivi

**Obiettivi**
- Il tablet appare in Windows come monitor esteso (4º schermo), posizionabile nel layout.
- Collegamento automatico: se il tablet è collegato via USB si usa l'USB, altrimenti si usa il Wi-Fi, senza che l'utente scelga.
- Latenza percepita bassa (target: sotto i 60 ms su USB, sotto i 100 ms su Wi-Fi), 60 fps a risoluzione nativa del tablet o a 1080p.
- Avvio quasi senza interazione: il programma Windows avvia da solo l'app sul tablet.
- Riconnessione automatica se si stacca il cavo o cade il Wi-Fi.
- Touch del tablet come input per Windows (fase finale).

**Non-obiettivi**
- Bluetooth come canale video (banda insufficiente).
- Supporto iOS/iPadOS, macOS o Linux.
- Audio, HDR, più tablet contemporanei, accesso da Internet.
- Scrivere un driver di display da zero.

**Anti-obiettivi (sarebbe un fallimento anche se funziona)**
- Dipendere da un account, da un cloud o da un abbonamento.
- Richiedere root sul tablet o la "modalità test" di Windows.
- Un tablet che mostra solo una copia di un altro monitor.

## 3. Vincoli

- PC: Windows 10 o 11 x64 (consigliato Windows 11). Scheda video non nota: la codifica H.264 passa da Media Foundation, che usa l'encoder hardware di NVIDIA, AMD o Intel se presente e ricade su quello software altrimenti.
- Tablet: Android 11 o superiore (serve il debug wireless per il Wi-Fi). Modello e risoluzione non noti: l'app li comunica al PC all'avvio.
- Per il Wi-Fi serve aver attivato il debug wireless e fatto un solo abbinamento iniziale. Il debug wireless in Android può spegnersi o cambiare porta quando cambia rete: va previsto.
- Il driver di display virtuale richiede un'installazione una tantum con permessi di amministratore.
- Il Bluetooth non è usato per il video.

## 4. Approcci considerati

| | Approccio | Pro | Contro |
|---|---|---|---|
| **A (scelto)** | App nativa Windows (C#) + driver di display virtuale open source già firmato + app Android (Kotlin), collegate tramite tunnel ADB | Latenza bassa, controllo totale, niente abbonamenti | Più lavoro iniziale; il driver è un componente non scritto da noi |
| B | Come A, ma cattura e codifica delegate a FFmpeg | Prototipo rapidissimo | Dipendenza esterna, meno controllo; utile solo come spike |
| C | Tablet come client web (WebRTC nel browser) | Nessuna app Android | Latenza più alta, nessuna app propria |
| Scartato | Driver di display scritto da zero | Nessuna dipendenza | Richiede firma driver o modalità test; progetto a sé |

Scelta fatta insieme all'utente: **A**, con selezione automatica USB/Wi-Fi.

## 5. Architettura

```
 PC Windows                                         Tablet Android
┌─────────────────────────────┐                  ┌──────────────────────┐
│ Driver display virtuale     │                  │ App Kotlin           │
│  (monitor 4, IddCx)         │                  │  - connessione TCP   │
│        │ frame              │                  │    a 127.0.0.1:PORT  │
│        ▼                    │   adb reverse    │  - MediaCodec H.264  │
│ Cattura (solo quel monitor) │  ◄────────────►  │  - SurfaceView       │
│        ▼                    │  (USB o Wi-Fi)   │    a schermo intero  │
│ Encoder H.264 hardware      │                  │  - eventi touch      │
│        ▼                    │                  └──────────────────────┘
│ Server TCP su PORT          │
│ Gestore ADB (auto USB/WiFi) │
└─────────────────────────────┘
```

### 5.1 Componenti Windows (C#, .NET 8)
1. **Gestore display virtuale**: crea/rimuove il monitor virtuale con il driver esterno, imposta risoluzione e frequenza prese dal tablet, lo posiziona nel layout (di default a destra dell'ultimo monitor, configurabile).
2. **Cattura**: cattura solo il monitor virtuale (Windows.Graphics.Capture o Desktop Duplication, a scelta del builder dopo un breve spike), con puntatore del mouse.
3. **Encoder**: H.264 hardware via Media Foundation, bitrate adattivo, keyframe su richiesta.
4. **Server**: socket TCP in ascolto su localhost, protocollo di sezione 6.
5. **Gestore ADB**: usa `adb.exe` di platform-tools incluso nel pacchetto (licenza Apache 2.0). Controlla periodicamente i dispositivi; se c'è un tablet via USB usa quello, altrimenti prova l'ultimo indirizzo Wi-Fi noto. Per entrambi esegue `adb reverse tcp:PORT tcp:PORT` e poi avvia l'app (`adb shell am start`). Un solo percorso di codice per USB e Wi-Fi.
6. **Interfaccia**: icona nella barra di sistema con stato (cercando, connesso via USB, connesso via Wi-Fi), avvio con Windows, impostazioni minime (posizione, risoluzione, fps, bitrate).

### 5.2 Componenti Android (Kotlin)
- Activity a schermo intero, schermo sempre acceso, barre di sistema nascoste.
- Client TCP verso 127.0.0.1:PORT (il tunnel `adb reverse` lo porta al PC), con riconnessione automatica.
- Decodifica con MediaCodec in modalità a bassa latenza, rendering su Surface.
- Invia al PC la risoluzione, la densità e la frequenza dello schermo nell'handshake.
- Fase finale: invia eventi touch.

### 5.3 Driver di display virtuale (dipendenza esterna)
Si usa un driver Indirect Display (IddCx) open source già firmato, di cui esistono progetti pubblici su GitHub (ad esempio Virtual-Display-Driver di VirtualDrivers/MikeTheTech, licenza MIT). Da verificare nel piano: licenza, stato di firma della release scelta, come si configura la risoluzione dall'esterno, compatibilità con la versione di Windows del PC. Windows 11 recente è consigliato. Piano B se il driver scelto non va: un altro IDD open source firmato, non la scrittura di un driver proprio.

## 6. Protocollo (proposta)

Un flusso TCP con messaggi a lunghezza prefissata:
- **Handshake (tablet → PC)**: versione protocollo, larghezza, altezza, densità, frequenza, codec supportati.
- **Config (PC → tablet)**: parametri del flusso (risoluzione effettiva, fps, SPS/PPS H.264).
- **Frame (PC → tablet)**: timestamp, flag keyframe, dati H.264.
- **Controllo (bidirezionale)**: richiesta keyframe, ping/pong per stima della latenza, chiusura.
- **Touch (tablet → PC)**: identificatore del tocco, stato, coordinate normalizzate 0–1 (fase finale).

## 7. Fasi e criteri di successo

1. **Spike di cattura e flusso (senza driver)**: un monitor reale esistente viene mostrato sul tablet via USB. Successo: immagine fluida, latenza misurata, pipeline cattura→encode→rete→decode dimostrata.
2. **Monitor virtuale**: installazione driver, monitor 4 visibile in Windows, trascinamento di finestre, cattura solo di quel monitor con risoluzione del tablet. Successo: il tablet si comporta come un monitor esteso.
3. **Collegamento automatico USB/Wi-Fi**: gestore ADB, avvio automatico dell'app, riconnessione. Successo: staccare il cavo passa al Wi-Fi (se già abbinato) senza interventi, e viceversa.
4. **Touch e rifinitura**: input touch mappato sul monitor virtuale, icona nella barra di sistema, impostazioni, avvio con Windows, installer. Successo: uso quotidiano stabile per ore.

## 8. Rischi

- Driver virtuale: dipendenza da un progetto terzo; aggiornamenti di Windows possono rompere la compatibilità.
- Debug wireless Android: cambia porta o si spegne a ogni cambio di rete; serve ri-abbinamento a volte.
- Latenza su Wi-Fi: tipicamente peggiore e variabile; bitrate adattivo e rete a 5 GHz.
- Scheda video non nota: l'encoder hardware potrebbe comportarsi diversamente tra produttori.
- Consumo batteria del tablet: previsto l'uso con alimentazione collegata.

## 9. Lasciato al builder

- Scelta tra Windows.Graphics.Capture e Desktop Duplication dopo lo spike.
- Libreria o API per ridimensionare e posizionare il monitor virtuale.
- Dettagli di formato del protocollo, porta, gestione del buffer e del jitter.
- Struttura dei progetti, test, installer.
- Scelta di .NET 8 e Kotlin è indicata come proposta di default, modificabile se emergono motivi tecnici.

## 10. Decisioni prese da Claude (da confermare)

- C#/.NET 8 per il PC, Kotlin per Android.
- Un solo percorso di trasporto: `adb reverse` sia su USB sia su Wi-Fi, invece di una connessione LAN diretta. Una connessione LAN diretta con scoperta mDNS resta un'ottimizzazione futura se il Wi-Fi via ADB risulta troppo lento.
- Fasi nell'ordine della sezione 7, con touch per ultimo.
- Include in distribuzione `adb.exe` (platform-tools).
