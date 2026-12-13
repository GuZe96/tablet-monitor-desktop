# Virtual monitor driver

Installed on 2026-12-12 with `scripts\installa-driver.ps1` (as administrator), removed with `scripts\rimuovi-driver.ps1`.

| Item | Value |
|---|---|
| Driver | [Virtual-Display-Driver](https://github.com/VirtualDrivers/Virtual-Display-Driver) 26.12.3 x64, MIT, signed by SignPath Foundation |
| Device creation | [nefcon](https://github.com/nefarius/nefcon) 1.21.1, MIT, signed by Nefarius |
| Hardware ID | `Root\MttVDD` (instance `ROOT\DISPLAY\0001`) |
| Name in Windows | "Virtual Display Driver"; monitor "VDD by MTT" |
| Installed files | `C:\Program Files\TabletMonitor\driver` |
| Configuration | `C:\VirtualDisplayDriver\vdd_settings.xml` |

Permissions of `C:\VirtualDisplayDriver`: authenticated users can change its content, so the program
does not need administrator rights to add resolutions; for the same reason any program of the user can do it.

A restore point is created before installation.
