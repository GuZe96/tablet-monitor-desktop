# Tablet Monitor: project design

Date: 2026-12-12. Status: draft to approve, then implementation plan.

## 1. Intent and why

Turn an Android tablet into a fully fledged fourth monitor of a Windows PC that already has three screens. The tablet must appear in Windows as a real display (windows can be dragged to it, it has a place in the monitor layout and its own resolution), not as a copy of an existing screen.

Why our own app: no subscription, no account, no external service, full control over latency and quality. The expected use is at a desk, as a secondary "working" monitor (documents, chat, tools, code; smooth video is a bonus, not the point).

## 2. Goals, non-goals, anti-goals

**Goals**
- The tablet appears in Windows as an extended monitor (4th screen), placeable in the layout.
- Automatic connection: if the tablet is plugged in over USB, USB is used, otherwise Wi-Fi, without the user choosing.
- Low perceived latency (target: under 60 ms over USB, under 100 ms over Wi-Fi), 60 fps at the tablet's native resolution or 1080p.
- Start with almost no interaction: the Windows program starts the app on the tablet by itself.
- Automatic reconnection if the cable is unplugged or Wi-Fi drops.
- Tablet touch as input for Windows (last phase).

**Non-goals**
- Bluetooth as a video channel (not enough bandwidth).
- iOS/iPadOS, macOS or Linux support.
- Audio, HDR, several tablets at once, access from the Internet.
- Writing a display driver from scratch.

**Anti-goals (it would be a failure even if it works)**
- Depending on an account, a cloud or a subscription.
- Requiring root on the tablet or Windows "test mode".
- A tablet that only shows a copy of another monitor.

## 3. Constraints

- PC: Windows 10 or 11 x64 (Windows 11 recommended). Graphics card unknown: H.264 encoding goes through Media Foundation, which uses the NVIDIA, AMD or Intel hardware encoder if present and falls back to the software one otherwise.
- Tablet: Android 11 or later (wireless debugging is needed for Wi-Fi). Model and resolution unknown: the app tells the PC at start.
- Wi-Fi requires wireless debugging to be enabled and one initial pairing. Android wireless debugging can turn off or change port when the network changes: this must be handled.
- The virtual display driver needs a one-time installation with administrator rights.
- Bluetooth is not used for video.

## 4. Approaches considered

| | Approach | Pros | Cons |
|---|---|---|---|
| **A (chosen)** | Native Windows app (C#) + already signed open source virtual display driver + Android app (Kotlin), linked through an ADB tunnel | Low latency, full control, no subscriptions | More initial work; the driver is a component not written by us |
| B | Like A, but capture and encoding handed to FFmpeg | Very quick prototype | External dependency, less control; useful only as a spike |
| C | Tablet as a web client (WebRTC in the browser) | No Android app | Higher latency, no app of our own |
| Discarded | Display driver written from scratch | No dependency | Needs driver signing or test mode; a project in itself |

Choice made together with the user: **A**, with automatic USB/Wi-Fi selection.

## 5. Architecture

```
 Windows PC                                         Android tablet
┌─────────────────────────────┐                  ┌──────────────────────┐
│ Virtual display driver      │                  │ Kotlin app           │
│  (monitor 4, IddCx)         │                  │  - TCP connection    │
│        │ frame              │                  │    to 127.0.0.1:PORT │
│        ▼                    │   adb reverse    │  - MediaCodec H.264  │
│ Capture (that monitor only) │  ◄────────────►  │  - SurfaceView       │
│        ▼                    │  (USB or Wi-Fi)  │    full screen       │
│ Hardware H.264 encoder      │                  │  - touch events      │
│        ▼                    │                  └──────────────────────┘
│ TCP server on PORT          │
│ ADB manager (auto USB/WiFi) │
└─────────────────────────────┘
```

### 5.1 Windows components (C#, .NET 8)
1. **Virtual display manager**: creates/removes the virtual monitor with the external driver, sets resolution and refresh rate taken from the tablet, places it in the layout (by default to the right of the last monitor, configurable).
2. **Capture**: captures only the virtual monitor (Windows.Graphics.Capture or Desktop Duplication, the builder's choice after a short spike), with the mouse pointer.
3. **Encoder**: hardware H.264 through Media Foundation, adaptive bitrate, keyframes on request.
4. **Server**: TCP socket listening on localhost, protocol of section 6.
5. **ADB manager**: uses the platform-tools `adb.exe` included in the package (Apache 2.0 licence). Periodically checks the devices; if there is a tablet over USB it uses it, otherwise it tries the last known Wi-Fi address. For both it runs `adb reverse tcp:PORT tcp:PORT` and then starts the app (`adb shell am start`). A single code path for USB and Wi-Fi.
6. **Interface**: system tray icon with state (searching, connected over USB, connected over Wi-Fi), start with Windows, minimal settings (position, resolution, fps, bitrate).

### 5.2 Android components (Kotlin)
- Full screen activity, screen always on, system bars hidden.
- TCP client to 127.0.0.1:PORT (the `adb reverse` tunnel takes it to the PC), with automatic reconnection.
- Decoding with MediaCodec in low latency mode, rendering to a Surface.
- Sends the PC the screen resolution, density and refresh rate in the handshake.
- Last phase: sends touch events.

### 5.3 Virtual display driver (external dependency)
An already signed open source Indirect Display (IddCx) driver is used; there are public projects on GitHub (for example Virtual-Display-Driver by VirtualDrivers/MikeTheTech, MIT licence). To check in the plan: licence, signing status of the chosen release, how the resolution is configured from outside, compatibility with the PC's Windows version. A recent Windows 11 is recommended. Plan B if the chosen driver does not work: another signed open source IDD, not writing our own driver.

## 6. Protocol (proposal)

A TCP stream with length-prefixed messages:
- **Handshake (tablet → PC)**: protocol version, width, height, density, refresh rate, supported codecs.
- **Config (PC → tablet)**: stream parameters (actual resolution, fps, H.264 SPS/PPS).
- **Frame (PC → tablet)**: timestamp, keyframe flag, H.264 data.
- **Control (both ways)**: keyframe request, ping/pong to estimate latency, close.
- **Touch (tablet → PC)**: touch identifier, state, coordinates normalised 0–1 (last phase).

## 7. Phases and success criteria

1. **Capture and streaming spike (no driver)**: an existing real monitor is shown on the tablet over USB. Success: smooth picture, measured latency, capture→encode→network→decode pipeline proven.
2. **Virtual monitor**: driver installation, monitor 4 visible in Windows, windows dragged to it, capture of that monitor only at the tablet's resolution. Success: the tablet behaves as an extended monitor.
3. **Automatic USB/Wi-Fi connection**: ADB manager, automatic app start, reconnection. Success: unplugging the cable switches to Wi-Fi (if already paired) without any action, and back.
4. **Touch and finishing**: touch input mapped to the virtual monitor, tray icon, settings, start with Windows, installer. Success: stable daily use for hours.

## 8. Risks

- Virtual driver: dependency on a third party project; Windows updates may break compatibility.
- Android wireless debugging: changes port or turns off at every network change; sometimes pairing again is needed.
- Latency over Wi-Fi: typically worse and variable; adaptive bitrate and a 5 GHz network.
- Unknown graphics card: the hardware encoder may behave differently between vendors.
- Tablet battery drain: use with the charger plugged in is expected.

## 9. Left to the builder

- Choice between Windows.Graphics.Capture and Desktop Duplication after the spike.
- Library or API to resize and position the virtual monitor.
- Protocol format details, port, buffer and jitter handling.
- Project structure, tests, installer.
- .NET 8 and Kotlin are the default proposal, changeable if technical reasons come up.

## 10. Decisions taken by Claude (to confirm)

- C#/.NET 8 for the PC, Kotlin for Android.
- A single transport path: `adb reverse` over both USB and Wi-Fi, instead of a direct LAN connection. A direct LAN connection with mDNS discovery remains a future optimisation if Wi-Fi through ADB turns out too slow.
- Phases in the order of section 7, with touch last.
- `adb.exe` (platform-tools) is included in the distribution.
