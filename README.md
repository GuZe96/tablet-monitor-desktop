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

If you find it useful and want to support the project:

[![Support me on Ko-fi](https://ko-fi.com/img/githubbutton_sm.svg)](https://ko-fi.com/guze96)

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

### 2. Install the virtual monitor on the PC

This is the component that makes Windows believe it has one more screen.

1. Open the Start menu, search for **PowerShell**, choose **Run as administrator**.
2. Paste this command and press Enter. You do not need to download anything first: it downloads
   [`install-driver.ps1`](scripts/install-driver.ps1) from this repository to a temporary folder and runs it.

```powershell
$f="$env:TEMP\install-driver.ps1"; irm https://raw.githubusercontent.com/GuZe96/tablet-monitor-desktop/main/scripts/install-driver.ps1 -OutFile $f; powershell -ExecutionPolicy Bypass -File $f
```

At the end you should see `INSTALLATION COMPLETE`. If you also see `RESTART REQUIRED`, restart the PC.

The script downloads the driver, checks its signature and integrity and creates a restore point first.
If Windows System Protection is off it stops without installing anything: turn it on
(search for "restore point" in the Start menu) and run it again.

### 3. Start the program

Put `TabletMonitor.exe` in any folder and double-click it.
No window opens: an icon appears next to the clock.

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
2. On the PC right-click the icon next to the clock and choose **Settings**.
3. Type the address and code into **Pairing address** and **Code**, then press **Pair**.
4. Usually the tablet connects by itself. If it does not, type into **Address (IP:port)** the one shown on the
   main Wireless debugging screen (it differs from the pairing one) and press **Connect**.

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

Right-click the icon, **Settings**. Changes apply from the next start.

| Item | What it does | Initial value |
|---|---|---|
| Use the tablet resolution | when unticked, you can choose width and height | ticked |
| Frames per second | smoothness, 1 to 60 | 60 |
| Maximum bitrate | picture quality; lower it if Wi-Fi is slow | 20 |

## Troubleshooting

**The tablet stays on "Waiting for the PC".**

1. Check that the program is open: the icon must be next to the clock.
2. Check that **Wireless debugging** is still on. Android may turn it off after a restart or a network change.
3. Open **Settings**: the list at the top tells you whether the PC sees the tablet and in which state.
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
The PC must already have the virtual monitor driver and the tablet the app: `install.ps1` installs both.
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
(`NOTICE.txt`). The virtual monitor driver and nefcon are downloaded by `install-driver.ps1` and are MIT too.
