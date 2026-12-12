# Fase 1: prova e misure

## Come provare

1. Tablet collegato via USB.
2. `scripts\prova.ps1 -Monitor 2` (quello 1920×1080; `0` o `1` per gli altri).
3. Aprire `cronometro.html` sul monitor trasmesso, a finestra ingrandita.
4. Fotografare insieme monitor e tablet, 10 volte, con un tempo di scatto breve.
5. Per ogni foto: tempo sul monitor meno tempo sul tablet. Annotare la mediana qui sotto.
6. Controllare che la console mostri circa 60 fps. Ctrl+C per uscire.

**Superata se:** immagine fluida a 60 fps e latenza annotata (obiettivo sotto 60 ms).

## Misure automatiche (12/12/2026, USB, 1280×720, monitor 2)

| Tratto | Tempo |
|---|---|
| Cattura → encode (PC, NVIDIA NVENC) | 2–3 ms |
| Andata e ritorno di un ping (adb) | 2–4 ms |
| Decodifica sul tablet (c2.unisoc.avc.decoder) | 27 ms |

Frame al secondo durante la prova: 50–57, con il contenuto che c'era sul monitor (non il cronometro).

La decodifica è la voce principale. `KEY_LOW_LATENCY` è impostato, il flusso dichiara già
`max_num_reorder_frames=0`, e `KEY_OPERATING_RATE` al massimo non cambia nulla (provato).

## Latenza reale (da compilare)

| Foto | Differenza (ms) |
|---|---|
| mediana di 10 | non annotata |

Provata e approvata il 12/12/2026 senza riportare il valore misurato.
