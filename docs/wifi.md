# Wi-Fi connection

## Only once

1. PC and tablet on the same network.
2. On the tablet: Settings > Developer options > **Wireless debugging**, on. Accept "Always allow on this network".
3. On the PC: icon next to the clock > Settings > **Without a cable (Wi-Fi)**.
4. On the tablet: **Pair device with QR code**, and point it at the PC.

The QR code holds a name and a password made up when the window opens. The tablet announces itself on the network
with that name (`_adb-tls-pairing._tcp`) and the program answers with `adb pair` and the password.
Without a camera: **Pair device with pairing code**, then type the address and code in Settings or in `scripts\pair-wifi.ps1`.

## Use

The program uses the cable if present, otherwise it looks for the tablet on the network (`adb mdns`) and then tries
the last address used (`%APPDATA%\TabletMonitor\wifi.txt`). Switching takes a few seconds.

## If it is not found

- Wireless debugging turns off when the tablet restarts or changes network: turn it on again.
  The pairing stays valid.
- The firewall or the network (guest, client isolation) can block discovery: try
  `adb mdns services`, which must list the tablet.
- Check with `adb devices` that the tablet shows as `device`.

## Security

Wireless debugging lets paired PCs control the tablet: keep it on only on trusted networks.
