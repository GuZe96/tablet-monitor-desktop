# Tablet Monitor: implementation plan

> For whoever executes it: superpowers:executing-plans skill, **one phase at a time**. At the end of each phase stop, show how to test it and wait for the go-ahead. Commit at every task.

**Goal:** the Android tablet becomes a 4th extended monitor of Windows, over USB or Wi-Fi, without external services.

**Architecture:** Windows program (C#) that captures the virtual monitor, encodes it in H.264 and serves a TCP stream on localhost; Android app (Kotlin) that reaches it through `adb reverse` and decodes it with MediaCodec; third party IddCx driver for the monitor.

**Stack:** C#/.NET 10 (see D1), Vortice.Windows (D3D11, Media Foundation), Windows.Graphics.Capture, xUnit; Kotlin, minSdk 30, MediaCodec, JUnit; adb (platform-tools).

**Spec:** [2026-12-12-tablet-monitor-design.md](2026-12-12-tablet-monitor-design.md)

## Situation found (2026-12-12)

| Item | State |
|---|---|
| Windows | 11 Pro 26H2, build 26300.10075 |
| GPU | RTX 5070 Ti (driver 32.0.16.2140) and integrated Radeon; CPU Ryzen 7 9800X3D |
| Already there | Java 21, git, winget, ffmpeg 9.0.1, Python 3.12 |
| **Missing** | .NET SDK, adb, Android SDK (no Android Studio), Gradle |
| Tablet | connected, ADB interface seen by Windows; model and resolution to be read with adb |
| Worth knowing | a "Virtual Desktop Monitor" device (from the Virtual Desktop app) already exists in error state: we do not touch it |

## Decisions to approve

**D1. .NET 10 instead of .NET 8.** The design says .NET 8, but its support ended on 2026-11-10. .NET 10 is the current LTS (until November 2028) and nothing changes in the code for this project. The plan assumes .NET 10.

**D2. Driver: [Virtual-Display-Driver](https://github.com/VirtualDrivers/Virtual-Display-Driver) by VirtualDrivers.**

| Check | Result |
|---|---|
| Licence | MIT |
| Signature | x64 releases signed through SignPath Foundation; the signature of the downloaded package must be checked before installing |
| Compatibility | Windows 10 and 11 |
| Configuration from outside | `C:\VirtualDisplayDriver\vdd_settings.xml` (resolutions, refresh rates, monitor count) and named pipe `\\.\pipe\MTTVirtualDisplayPipe` (`RELOAD_DRIVER`, `SETDISPLAYCOUNT n`, `PING`; UTF-16 text) |
| Risk 1 | [issue 531](https://github.com/VirtualDrivers/Virtual-Display-Driver/issues/531), exactly on build 26300: the driver can fail (Code 43) when the monitor topology changes. The fix is on `master` but **not** in the latest release, 26.12.3 (2026-12-03) |
| Risk 2 | the pipe is writable by any local user of the PC |

Proposed choice: at the start of phase 2 install the first release containing the fix (commit `e0fc5ef`); if it is not out yet, 26.12.3, knowing that we do not turn off the physical monitors (the case that triggers the crash). No building from source: it would need signing. Plan B: another signed IDD, to be checked then.

**D3. Capture with Windows.Graphics.Capture** (includes the pointer, on Windows 11 the yellow border can be turned off). If the latency measured in phase 1 is not good, switch to Desktop Duplication, behind the same interface.

## Global constraints

- No account, cloud or subscription; no Windows test mode; no root; no driver written from scratch.
- PC: Windows 10/11 x64. Tablet: Android 11 or later.
- Perceived latency: under 60 ms over USB, under 100 ms over Wi-Fi. 60 fps at native resolution or 1080p.
- Server only on `127.0.0.1`. Default port `29500`.
- Confirmed decisions: touch as mouse; a single PC and a single user (install scripts, no installer); tablet in landscape only.

## Structure

```
pc/TabletMonitor/          Windows program
  Program.cs               arguments and start
  Protocol.cs              messages
  Capture.cs               monitor → texture
  Encoder.cs               texture → H.264
  StreamServer.cs          TCP session
  VirtualDisplay.cs        (phase 2)
  AdbManager.cs            (phase 3)
  Input.cs, Tray.cs        (phase 4)
pc/TabletMonitor.Tests/
android/app/src/main/java/it/tabletmonitor/
  MainActivity.kt  Protocol.kt  Connection.kt  VideoDecoder.kt  TouchSender.kt
scripts/                   setup, test, installation
```

## Protocol

Every message: `u32 payload length`, `u8 type`, payload. **Big-endian** integers. Maximum length 8 MiB, beyond that the connection is closed.

| Type | Name | Direction | Payload |
|---|---|---|---|
| 1 | Hello | tablet → PC | `u16 version=1, u32 width, u32 height, u32 dpi, u16 fps, u8 codec (bit0=H.264), 16 byte token` |
| 2 | Config | PC → tablet | `u32 width, u32 height, u16 fps, SPS/PPS Annex B` |
| 3 | Frame | PC → tablet | `u64 timestamp µs, u8 flags (bit0=keyframe), Annex B data` |
| 4 | KeyframeRequest | tablet → PC | empty |
| 5 / 6 | Ping / Pong | both | `u64 sender timestamp µs` |
| 7 | Bye | both | empty |
| 8 | Touch | tablet → PC | `u8 id, u8 state (0 down, 1 move, 2 up, 3 cancelled), f32 x, f32 y` (0–1) |

**Token** (added with respect to the design): without it, any app on the tablet could connect to the `adb reverse` port and see the screen. The PC generates 16 random bytes, saves them in `%APPDATA%\TabletMonitor\token` and passes them with `am start --es token <hex>`; the app stores them; a Hello with a different token is closed.

## Cases not to get wrong

Each has a test in the task indicated.

1. Still screen: capture produces no frames, whoever (re)connects must still see the picture at once (task 1.4).
2. Tablet with screen off, app in background or slow network: the PC drops frames and restarts from a keyframe, without piling up delay or memory (1.4).
3. Stray data, wrong token or second client: rejected, the active session continues (1.4).
4. Odd resolution or beyond the tablet decoder limits: rounded or scaled down proportionally (1.3, 2.2).
5. Resolution change, monitor disappearing, UAC screen: capture is recreated, the program does not close (1.3, 2.3).

---

## Phase 1: capture and streaming spike (no driver)

A real monitor is shown on the tablet over USB. It is a copy: fine only for the spike.

### 1.0 Tools
**Files:** `scripts/setup.ps1`, `.gitignore`
- [ ] Install with winget, **after your ok to the downloads**: `Microsoft.DotNet.SDK.10`, `Google.PlatformTools`, `Google.AndroidStudio` (brings the SDK and sdkmanager; you accept the Android licences)
- [ ] Install the most recent stable Android platform and build-tools; create the Gradle wrapper and pin versions in `android/gradle/libs.versions.toml`
- [ ] Verify: `dotnet --list-sdks` shows 10.x; `adb devices` shows the tablet as `device`
- [ ] Read and note in `docs/tablet.md`: `adb shell getprop ro.product.model`, `ro.build.version.release`, `wm size`, `wm density`, H.264 decoder and low latency support
- [ ] Commit

### 1.1 Protocol
**Files:** `Protocol.cs`, `Protocol.kt`, `ProtocolTests.cs`, `ProtocolTest.kt`, `docs/protocol-vectors.md`
**Produces:**
- C#: `record Message(byte Type, byte[] Payload)`; `static ValueTask<Message?> Protocol.ReadAsync(Stream, CancellationToken)`; `static ValueTask Protocol.WriteAsync(Stream, byte type, ReadOnlyMemory<byte>, CancellationToken)`; `record Hello(...)` with `static Hello Parse(ReadOnlySpan<byte>)`
- Kotlin: `data class Message(val type: Int, val payload: ByteArray)`; `fun DataInputStream.readMessage(): Message?`; `fun DataOutputStream.writeMessage(type: Int, payload: ByteArray)`
- [ ] Tests on the same vectors in both languages: Ping with timestamp 1 = `00 00 00 08 05 00 00 00 00 00 00 00 01`; a 2560×1600 Hello; length 8 MiB + 1 → error; truncated stream → `null`
- [ ] See them fail, implement, `dotnet test` and `gradlew testDebugUnitTest` green
- [ ] Commit

### 1.2 Android app
**Files:** `MainActivity.kt`, `Connection.kt`, `VideoDecoder.kt`, manifest
**Consumes:** 1.1. **Produces:** APK `it.tabletmonitor`, extras `token` and `port`
- [ ] Landscape, immersive activity, `FLAG_KEEP_SCREEN_ON`, `SurfaceView`
- [ ] `Connection`: loop connect → Hello → read, retry every second
- [ ] `VideoDecoder.configure(width, height, csd, surface)` / `submit(frame, ptsUs)`: `KEY_LOW_LATENCY`, output rendered at once; backlog over 3 frames → drop until the next keyframe and send `KeyframeRequest`
- [ ] Test without capture: `scripts/replay.py` serves with the protocol an `.h264` generated by ffmpeg (`testsrc2`, tablet resolution, 60 fps). Expected: smooth animation on the tablet
- [ ] Commit

### 1.3 Capture and encoder
**Files:** `Capture.cs`, `Encoder.cs`, `Program.cs`, `app.manifest` (per-monitor DPI aware)
**Produces:**
- `Capture(int monitorIndex, ID3D11Device)`; `event Action<ID3D11Texture2D, long timestampUs> Frame`; `(int Width, int Height) Size`
- `Encoder(ID3D11Device, int width, int height, int fps, int bitrate)`; `byte[] ParameterSets`; `void Encode(ID3D11Texture2D, long timestampUs, bool forceKeyframe)`; `event Action<byte[], long, bool keyframe> Encoded`
- `static (int, int) Encoder.FitSize(int w, int h, int maxW, int maxH)`
- [ ] `FitSize` test: `(1919,1081,4096,2304)` → `(1918,1080)`; `(3840,2160,2560,1600)` → `(2560,1440)`
- [ ] D3D11 on the adapter driving the chosen monitor; BGRA→NV12 with `VideoProcessorBlt`; hardware H.264 MFT, low latency, CBR 20 Mbit/s, no B-frames, keyframes on request
- [ ] Verify: `dotnet run -- --list` lists the monitors; `--record sample.h264 --monitor 0 --seconds 5`, then `ffprobe sample.h264` shows h264 at the expected resolution and the video plays; the log says which encoder was used
- [ ] Commit

### 1.4 Server and live stream
**Files:** `StreamServer.cs`, `Program.cs`, `StreamServerTests.cs`, `scripts/phase1-run.ps1`
**Consumes:** 1.1, 1.3. **Produces:** `StreamServer(int port, byte[] token, IFrameSource source)`, `Task RunAsync(CancellationToken)`, `event Action<Hello> ClientConnected`; `IFrameSource` (config, encoded frames, keyframe request) to test without a GPU
- [ ] Test with a fake source: a new client gets Config and then a keyframe even if no new frames arrive; a client that does not read → queue limited to 3 and restart from a keyframe; wrong token and random bytes → closed; a second valid client → replaces the first, an invalid one does not
- [ ] Implement; keep the last texture to re-encode it as a keyframe
- [ ] `phase1-run.ps1 -Monitor 0`: build, `adb install -r`, `adb reverse tcp:29500 tcp:29500`, `am start` with the token, start the server
- [ ] Commit

### 1.5 Measurement
**Files:** `docs/measurement/stopwatch.html`, `docs/measurement/phase1.md`
- [ ] Log every 5 s: fps, capture→encode time, bitrate, Ping round trip
- [ ] Real latency: millisecond stopwatch on the captured monitor, photos of monitor and tablet together, median of 10 photos
- [ ] Commit. **Stop.**

**How you will test it:** `scripts\phase1-run.ps1`, move windows on the chosen monitor, take the photos. **Passed if:** smooth picture at 60 fps and latency noted (target under 60 ms).

---

## Phase 2: virtual monitor

### 2.1 Driver
**Files:** `scripts/install-driver.ps1`, `scripts/remove-driver.ps1`
- [ ] Create a restore point; download the chosen release (D2), check SHA-256 and `Get-AuthenticodeSignature`; stop if the signature is not valid
- [ ] Install with administrator rights, only once; check that Windows shows the monitor and write in `docs/driver.md` the hardware identifier and the permissions of `C:\VirtualDisplayDriver`
- [ ] Commit

### 2.2 Monitor management
**Files:** `VirtualDisplay.cs`, `VirtualDisplayTests.cs`
**Produces:** `Task<DisplayInfo> VirtualDisplay.EnableAsync(int width, int height, int fps, CancellationToken)`; `void SetPosition(Point?)` (null = right of the last monitor); `Task DisableAsync()`
- [ ] Tests on the pure functions: adding a resolution to the XML file without losing the rest and without duplicates; default position with monitors at negative coordinates
- [ ] Activation: XML → `RELOAD_DRIVER`/`SETDISPLAYCOUNT 1` → wait for the monitor → mode and position with `SetDisplayConfig`. On exit the monitor is detached from the desktop with `SetDisplayConfig`, so windows do not stay on an invisible screen (`SETDISPLAYCOUNT 0` is not needed: with 0 the 26.12.3 driver creates a monitor anyway)
- [ ] Commit

### 2.3 Stream from the virtual monitor
**Files:** `Program.cs`, `Capture.cs`
- [ ] On Hello: enable the monitor at the tablet resolution and capture only that one; on topology change or capture loss, recreate capture and encoder and send Config again
- [ ] Verify: drag windows, change resolution from Settings, open a UAC prompt
- [ ] Commit. **Stop.**

**Passed if:** Windows shows one more monitor, you drag windows there and the tablet shows them at native resolution.

---

## Phase 3: automatic USB/Wi-Fi connection

### 3.1 Device selection
**Files:** `AdbManager.cs`, `AdbManagerTests.cs`
**Produces:** `record AdbDevice(string Serial, bool Usb, string State)`; `static IReadOnlyList<AdbDevice> ParseDevices(string)`; `static AdbDevice? Select(IReadOnlyList<AdbDevice>)`
- [ ] Test: USB and Wi-Fi together → USB; `unauthorized` and `offline` ignored; emulators ignored; empty list → `null`
- [ ] Commit

### 3.2 Connection loop
**Produces:** `Task AdbManager.RunAsync(CancellationToken)`, `event Action<LinkState> StateChanged` (`Searching`, `Usb`, `Wifi`)
- [ ] Every 2 s: select, `adb -s <serial> reverse`, start the app; without USB search with `adb mdns services` (changing port) and then try the last saved address
- [ ] `adb.exe` and DLLs copied next to the program, with the licence
- [ ] App: shown above the lock screen too; "waiting for the PC" when there is no stream
- [ ] Commit

### 3.3 Wi-Fi pairing
**Files:** `scripts/pair-wifi.ps1`, `docs/wifi.md`
- [ ] One-time guide (`adb pair ip:port code`) and what to do if wireless debugging turns off
- [ ] Commit. **Stop.**

**Passed if:** unplugging the cable switches to Wi-Fi within 10 s without any action, plugging it back returns to USB; Wi-Fi latency noted (target under 100 ms). If ADB over Wi-Fi is too slow, the direct LAN connection is discussed again.

---

## Phase 4: touch and finishing

### 4.1 Touch as mouse
> Replaced on 2026-12-12, on request, by real touch (`InjectSyntheticPointerInput`): Windows recognises the gestures.
> The cursor moves anyway, so it is put back when the fingers lift.
**Files:** `TouchSender.kt`, `Input.cs`, `InputTests.cs`
**Produces:** `void Input.Handle(Touch t, Rectangle monitor)`
- [ ] Recognition tests (mouse events returned by a pure function): tap → click; drag; still press 500 ms → right click; two fingers → scroll; `cancelled` and disconnection release the button
- [ ] Injection with `SendInput` in absolute coordinates on the virtual desktop; mapping test with monitors at negative coordinates
- [ ] **Decision with you:** administrator windows (run the program elevated, or accept that touch does not work there)
- [ ] Commit

### 4.2 System tray and settings
**Files:** `Tray.cs`, `Settings.cs`
- [ ] Icon with state; position, resolution, fps, bitrate in `%APPDATA%\TabletMonitor\settings.json`; missing or corrupt file → default values; a single instance
- [ ] Commit

### 4.3 Robustness
- [ ] Adaptive bitrate (goes down if the queue fills, climbs back slowly); software encoder if there is no hardware, tested by forcing it with an argument
- [ ] Commit

### 4.4 Installation
**Files:** `scripts/install.ps1`, `scripts/uninstall.ps1`, `README.md`
- [ ] Self-contained publish, APK, driver, start with Windows; uninstall removes everything
- [ ] Test of several hours with cable unplugging and PC sleep
- [ ] Commit. **Stop.**

**Passed if:** stable daily use for hours, from a switched-on PC without touching anything.

---

## Execution notes (phase 1)

Deviations from the plan, decided during the work:

- `FitSize` and SPS/PPS reading are in `H264.cs`; `CaptureSource.cs` joins capture and encoder.
- The Config message comes from the first keyframe (SPS/PPS), so the source does not need to expose them.
- `scripts/replay.py` is not needed: the real server was verified with a test client on the PC.
- If the resolution of the captured monitor changes, the picture is rescaled to the same output (it may be distorted). Solved in task 2.3.

- Android versions are in the `build.gradle.kts` files, without `libs.versions.toml` (a single dependency, for tests).
- The app uses the fixed port 29500, without the `port` extra: with an extra, another app could make it send the token elsewhere.
- The decoder backlog is detected when it has no free input buffers, not by counting 3 frames: some decoders hold more than 3 on their own.
- Brought forward from phase 3: the app shows above the lock screen and says "Waiting for the PC".
- Known limit of the token: a malicious app on the tablet occupying port 29500 while the PC is not connected can receive it. Closing it needs challenge authentication (to be evaluated in phase 4).

Status (2026-12-12): phase 1 written and tested live. Approved; the latency value was not noted ([measurement/phase1.md](measurement/phase1.md)).

## Execution notes (phase 2)

- The device is created with nefcon: the driver zip alone is not enough.
- The monitor is attached and detached with `ChangeDisplaySettingsEx`, simpler than `SetDisplayConfig`.
- On monitor change or loss the session closes and the tablet reconnects in about a second, instead of sending Config again.
- Windows.Graphics.Capture does not report when the monitor is detached: a timer checks every second.
- `TabletMonitor.exe --off` detaches the monitor left on if the window was closed without Ctrl+C.
- `scripts/phase1-run.ps1` became `scripts/dev-run.ps1`.
- The position chosen from Settings is not remembered when the program restarts (phase 4).
- Ten detach/attach cycles without Code 43. Not tested: UAC prompt, resolution change from Settings, PC restart.

Status (2026-12-12): phase 2 written and tested live, waiting for your test.

Phase 2 (2026-12-12): 26.12.3 is still the latest driver release, so fix `e0fc5ef` is not included.

## Execution notes (phase 3)

- `AdbManager` also checks that the tunnel still exists and that the device has our app.
- When switching from one link to another the server closes the session, so the tablet reconnects on the new one.
- "Shown above the lock screen" and "Waiting for the PC" were already there since phase 1.
- `--no-adb` turns off automatic management. `dev-run.ps1` no longer opens the tunnel itself.

Status (2026-12-12): phase 3 written, automated tests passed. Tested live over USB (app started by the program, tunnel rebuilt after removal); Wi-Fi and unplugging confirmed by the user; Wi-Fi latency not noted.

## Execution notes (phase 4)

- Windows Forms for the icon; the automatic usings of `System.Windows.Forms` and `System.Drawing` are removed to avoid ambiguous names.
- "Settings" opens the JSON file in Notepad: no dedicated window. Applies from the next start.
- Adaptive bitrate in `BitrateControl.cs`; software encoder tested with `--software` (4.7 ms per frame at 3440x1440 on this CPU).
- The program installs in `%LOCALAPPDATA%\Programs\TabletMonitor`, without an installer.
- Open: administrator windows (touch currently does nothing there) and challenge authentication of the token.

Status (2026-12-12): 4.1-4.3 written, automated tests passed. Live (inputs simulated with adb): long press and drag work; background start and second instance rejected. To try by hand: two fingers, icon menu, install.ps1 and uninstall.ps1, a test of several hours.
