# Tablet Monitor

> **Tablet Monitor is two apps that only work together: install both.**

| Part | Runs on | Download |
|---|---|---|
| **PC program** (you are here) | Windows 11 | [TabletMonitor.exe](https://github.com/GuZe96/tablet-monitor-desktop/releases/latest) |
| [**Tablet app**](https://github.com/GuZe96/tablet-monitor-android) | Android 11 or later | [TabletMonitor.apk](https://github.com/GuZe96/tablet-monitor-android/releases/latest) |

An Android tablet as an extra Windows monitor, over USB or Wi-Fi. No accounts, no cloud, no subscriptions.

The PC creates a real virtual monitor and streams its picture to the tablet, which sends your touches back:
Windows treats it as a second touchscreen, where you can drag windows, read, write or draw.
The program sits next to the clock, uses the cable when it is there and Wi-Fi when you unplug it, and everything
stays inside your network.

**Beta:** tested so far on one PC and one tablet. If something does not work, please open an issue.

If you find it useful, you can buy me a coffee:

[![Buy me a coffee](https://img.shields.io/badge/Buy%20me%20a%20coffee-Ko--fi-ff5e5b?logo=ko-fi&logoColor=white)](https://ko-fi.com/guze96)

## What you need

- A PC with Windows 11.
- A tablet with Android 11 or later.
- A USB cable to connect them, or both on the same Wi-Fi network.
- Two files:

| File | Where to find it |
|---|---|
| `TabletMonitor.exe` | [releases of this repository](https://github.com/GuZe96/tablet-monitor-desktop/releases/latest) |
| `TabletMonitor.apk` | [releases of the Android app](https://github.com/GuZe96/tablet-monitor-android/releases/latest) |

## Installation

You only do this once.

### 1. Prepare the tablet

1. Open Settings, go to the tablet information and tap **Build number** seven times.
   The **Developer options** menu appears.
2. In Developer options turn on **USB debugging** (for the cable) and **Wireless debugging** (for Wi-Fi).
3. Copy `TabletMonitor.apk` to the tablet, open it and confirm the installation.
   If Android asks, allow installing from that app.

### 2. Start the program on the PC

Put `TabletMonitor.exe` in any folder and double-click it.

The first time it asks: **"The virtual monitor is not installed. Install it now?"** This is the component
that makes Windows believe it has one more screen. Choose **Yes** and confirm the administrator request.
When it says the virtual monitor is installed (or asks you to restart the PC), you are done.

It downloads the driver, checks its signature and integrity and creates a restore point first.
If Windows System Protection is off it stops without installing anything: turn it on
(search for "restore point" in the Start menu) and open the program again.

No window stays open: an icon appears next to the clock.

- If Windows shows the SmartScreen warning, choose **More info** and then **Run anyway**.
- If Windows asks for network permission for `adb`, allow private networks only.

## First connection

### With the cable

1. Plug the tablet into the PC.
2. On the tablet accept the USB debugging request, ticking "Always allow from this computer".

After a few seconds the tablet shows the screen.

### Without the cable

PC and tablet must be on the same Wi-Fi network.

1. On the tablet open **Wireless debugging** and tap **Pair device with pairing code**.
   An address and a 6-digit code appear: leave the box open.
2. On the PC double-click the icon next to the clock and choose **Without a cable (Wi-Fi)**.
3. Type the address and code into **Address** and **Code**, then press **Pair**.
4. Usually the tablet connects by itself. If it does not, open **Paired but it does not connect?**, type the
   address shown on the main Wireless debugging screen (it differs from the pairing one) and press **Connect**.

You only pair once.

## Everyday use

Open `TabletMonitor.exe` and the tablet connects. It uses the cable if plugged in, otherwise Wi-Fi:
when you unplug the cable it switches to Wi-Fi by itself within a few seconds.

**Arrange the screen.** In Windows open Settings, System, Display, and drag the tablet's box to where it
sits relative to your monitor. The position is remembered.

**Use touch.** Windows treats it as a real touchscreen:

| Gesture | Effect |
|---|---|
| Tap | click |
| Long press, then lift your finger | right click |
| Drag | drag or select |
| Two fingers | scroll and zoom |

Touch does not work on windows opened as administrator: this is a Windows limit.

**Close.** Right-click the icon, **Exit**. The virtual monitor turns off.

## Settings

Double-click the icon next to the clock. The top line says whether the tablet is found and what to do if not.
**Save and apply** takes effect at once: the picture blinks while the tablet reconnects.

| Setting | Choices | Default |
|---|---|---|
| Resolution | same as the tablet, or a fixed size | same as the tablet |
| Quality | best picture, balanced, light for weak Wi-Fi | balanced |

Under **Advanced** you can set width, height, frames per second and maximum bitrate yourself.

## Troubleshooting

**The tablet stays on "Waiting for your PC".**

1. Check that the program is open: the icon must be next to the clock.
2. Check that **Wireless debugging** is still on. Android may turn it off after a restart or a network change.
3. Open **Settings**: the line at the top says whether the PC sees the tablet and what to do.
4. Try the USB cable.

**Wi-Fi does not find the tablet.** Guest networks and some company networks stop devices from seeing
each other. Use your home network or the cable.

**The virtual monitor stays on after closing.** From PowerShell, in the program folder:

```powershell
.\TabletMonitor.exe --off
```

**You need to see what is happening.** The program writes a log in `%APPDATA%\TabletMonitor\log.txt`.

## Security

Wireless debugging lets paired PCs control the tablet. Keep it on only on networks you trust.

Install on the tablet only apps you trust. While the PC is not connected, a malicious app could pose as the PC,
receive the access token and later see the virtual monitor and send touches to it.

## If you have the source code

Building requires the .NET 10 SDK, Android Studio and Android platform-tools.

### Install

With the tablet plugged in, from PowerShell:

    powershell -ExecutionPolicy Bypass -File scripts\install.ps1

The program goes to `%LOCALAPPDATA%\Programs\TabletMonitor` and starts with Windows. The first time it asks
for administrator rights for the [virtual monitor driver](docs/driver.md). For Wi-Fi: [docs/wifi.md](docs/wifi.md).

If there is no `android` folder (this repository holds only the PC program), download `TabletMonitor.apk`
from the Android app release and put it in the root folder before running the script.

### Portable version

    powershell -ExecutionPolicy Bypass -File scripts\portable.ps1

Builds `dist\TabletMonitor.exe`: a single file, without a window, that you can copy anywhere and double-click.
The tablet needs the app; the program offers to install the virtual monitor driver if it is missing.
Settings stay in `%APPDATA%\TabletMonitor`.

### Uninstall

    powershell -ExecutionPolicy Bypass -File scripts\uninstall.ps1

Removes the program, automatic start, settings, driver and, if the tablet is connected, the app.
The adb pairing keys remain (`%USERPROFILE%\.android`).

### Other

- If `C:\VirtualDisplayDriver\vdd_settings.xml` is missing, the program recreates it from the driver's copy.
- To try without installing: `scripts\dev-run.ps1`.

### Settings file

Values are stored in `%APPDATA%\TabletMonitor\settings.json`.

| Item | Meaning | Default |
|---|---|---|
| `Width`, `Height` | virtual monitor resolution | the tablet's |
| `X`, `Y` | position on the desktop | on the right, remembered |
| `Fps` | frames per second, 1-60 | 60 |
| `BitrateMbit` | maximum bitrate; lowers itself if the link cannot keep up | 20 |

## License

[MIT](LICENSE). The program bundles `adb` from the Android SDK Platform-Tools, which has its own notices
(`NOTICE.txt`). The virtual monitor driver and nefcon are downloaded by `scripts/install-driver.ps1` and are MIT too.
