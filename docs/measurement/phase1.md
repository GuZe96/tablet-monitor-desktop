# Phase 1: test and measurements

## How to test

1. Tablet connected over USB.
2. `scripts\dev-run.ps1 -Monitor 2` (the 1920×1080 one; `0` or `1` for the others).
3. Open `stopwatch.html` on the streamed monitor, with the window maximised.
4. Photograph monitor and tablet together, 10 times, with a short shutter time.
5. For each photo: time on the monitor minus time on the tablet. Note the median below.
6. Check that the console shows about 60 fps. Ctrl+C to quit.

**Passed if:** smooth picture at 60 fps and latency noted (target under 60 ms).

## Automatic measurements (2026-12-12, USB, 1280×720, monitor 2)

| Stage | Time |
|---|---|
| Capture → encode (PC, NVIDIA NVENC) | 2–3 ms |
| Ping round trip (adb) | 2–4 ms |
| Decoding on the tablet (c2.unisoc.avc.decoder) | 27 ms |

Frames per second during the test: 50–57, with whatever was on the monitor (not the stopwatch).

Decoding is the largest part. `KEY_LOW_LATENCY` is set, the stream already declares
`max_num_reorder_frames=0`, and `KEY_OPERATING_RATE` at maximum changes nothing (tried).

## Real latency (to be filled in)

| Photos | Difference (ms) |
|---|---|
| median of 10 | not noted |

Tested and approved on 2026-12-12 without reporting the measured value.
