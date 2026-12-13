# Wi-Fi connection

## Only once

1. PC and tablet on the same network.
2. On the tablet: Settings > Developer options > **Wireless debugging**, on. Accept "Always allow on this network".
3. **Pair device with pairing code**, leaving the box open.
4. On the PC: icon next to the clock > Settings (or `scripts\abbina-wifi.ps1`), then enter the address and code from the box.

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
