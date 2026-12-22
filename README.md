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
- `TabletMonitor.exe`, from the [releases of this repository](https://github.com/GuZe96/tablet-monitor-desktop/releases/latest).
  It carries the tablet app inside and installs it for you.

## Installation

You only do this once.

### 1. Prepare the tablet

1. Open Settings, go to the tablet information and tap **Build number** seven times.
   The **Developer options** menu appears.
2. In Developer options turn on **USB debugging** (for the cable) and **Wireless debugging** (for Wi-Fi).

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

### 3. Put the app on the tablet

Connect the tablet (see below), double-click the icon next to the clock and press **Install the app on the tablet**.
When a new version of the program brings a new app, the button becomes **Update the app on the tablet**.

You can also do it by hand: copy [TabletMonitor.apk](https://github.com/GuZe96/tablet-monitor-android/releases/latest)
to the tablet, open it and confirm. If Android asks, allow installing from that app.

## First connection

### With the cable

1. Plug the tablet into the PC.
2. On the tablet accept the USB debugging request, ticking "Always allow from this computer".

After a few seconds the tablet shows the screen (the first time, after installing the app).

### Without the cable

PC and tablet must be on the same Wi-Fi network.

1. On the PC double-click the icon next to the clock and choose **Without a cable (Wi-Fi)**: a QR code appears.
2. On the tablet open **Wireless debugging**, tap **Pair device with QR code** and point the tablet at the PC.
3. Usually the tablet connects by itself. If it does not, open **Paired but it does not connect?**, type the
   address shown on the main Wireless debugging screen and press **Connect**.

If the camera does not read the code, open **The camera does not read it? Type a code**, tap **Pair device with
pairing code** on the tablet and copy the address and the 6 digits from there.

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

**Close.** Right-click the icon, **Exit**. The virtual monitor turns off. It also turns off by itself when the
tablet has been away for a minute, so that no window stays where you cannot see it.

## Settings

Double-click the icon next to the clock. The top line says whether the tablet is found and what to do if not.
**Save and apply** takes effect at once: the picture blinks while the tablet reconnects.

| Setting | Choices | Default |
|---|---|---|
| The tablet is | an extra monitor, or a copy of the main one | an extra monitor |
| Resolution | same as the tablet, or a fixed size | same as the tablet |
| Quality | best picture, balanced, light for weak Wi-Fi | balanced |

Under **Advanced** you can set width, height, frames per second and maximum bitrate yourself.

**Start with Windows** opens the program when you sign in. If you move `TabletMonitor.exe`, tick it again.

## Troubleshooting

**The tablet stays on "Waiting for your PC".**

1. Check that the program is open: the icon must be next to the clock.
2. Check that **Wireless debugging** is still on. Android may turn it off after a restart or a network change.
3. Open **Settings**: the line at the top says whether the PC sees the tablet and what to do.
4. Read the orange line on the tablet, if there is one: it says why the PC refused.
5. Try the USB cable.

**Wi-Fi does not find the tablet.** Guest networks and some company networks stop devices from seeing
each other. Use your home network or the cable.

**The virtual monitor stays on after closing.** From PowerShell, in the program folder:

```powershell
.\TabletMonitor.exe --off
```

**You need to see what is happening.** Right-click the icon, **Show the log**. The file is
`%APPDATA%\TabletMonitor\log.txt`; the one of the previous run is `log.old.txt`.

## Security

Wireless debugging lets paired PCs control the tablet. Keep it on only on networks you trust.

Install on the tablet only apps you trust. While the PC is not connected, a malicious app could pose as the PC,
receive the access token and later see the virtual monitor and send touches to it.

## If you have the source code

Building requires the .NET 10 SDK and Android platform-tools. The tablet app comes from its own
[repository](https://github.com/GuZe96/tablet-monitor-android): the scripts look for `TabletMonitor.apk` in the root
folder of this one, then in a `tablet-monitor-android` folder next to it. Without it everything else still works.

The tests run on GitHub at every push, and here with `dotnet test pc\TabletMonitor.Tests`.

### Install

With the tablet plugged in, from PowerShell:

    powershell -ExecutionPolicy Bypass -File scripts\install.ps1

The program goes to `%LOCALAPPDATA%\Programs\TabletMonitor` and starts with Windows. The first time it asks
for administrator rights for the [virtual monitor driver](docs/driver.md). For Wi-Fi: [docs/wifi.md](docs/wifi.md).

### Portable version

    powershell -ExecutionPolicy Bypass -File scripts\portable.ps1

Builds `dist\TabletMonitor.exe`: a single file, without a window, that you can copy anywhere and double-click.
It offers to install the virtual monitor driver if it is missing. Settings stay in `%APPDATA%\TabletMonitor`,
its copy of `adb` in `%LOCALAPPDATA%\TabletMonitor`.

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
| `CopyMain` | `true` shows a copy of the main monitor | `false` |
| `BitrateMbit` | maximum bitrate; lowers itself if the link cannot keep up | 20 |

## License

[MIT](LICENSE). The program bundles `adb` from the Android SDK Platform-Tools, which has its own notices
(`NOTICE.txt`). The virtual monitor driver and nefcon are downloaded by `scripts/install-driver.ps1` and are MIT too.
