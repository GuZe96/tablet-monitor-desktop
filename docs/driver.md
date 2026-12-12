# Driver del monitor virtuale

Installato il 12/12/2026 con `scripts\installa-driver.ps1` (da amministratore), rimosso con `scripts\rimuovi-driver.ps1`.

| Cosa | Valore |
|---|---|
| Driver | [Virtual-Display-Driver](https://github.com/VirtualDrivers/Virtual-Display-Driver) 26.12.3 x64, MIT, firmato SignPath Foundation |
| Creazione del dispositivo | [nefcon](https://github.com/nefarius/nefcon) 1.21.1, MIT, firmato Nefarius |
| ID hardware | `Root\MttVDD` (istanza `ROOT\DISPLAY\0001`) |
| Nome in Windows | "Virtual Display Driver"; monitor "VDD by MTT" |
| File installati | `C:\Program Files\TabletMonitor\driver` |
| Configurazione | `C:\VirtualDisplayDriver\vdd_settings.xml` |

Permessi di `C:\VirtualDisplayDriver`: gli utenti autenticati possono modificare il contenuto, quindi il programma
non ha bisogno dell'amministratore per aggiungere risoluzioni; per lo stesso motivo può farlo qualsiasi
programma dell'utente.

Prima dell'installazione viene creato un punto di ripristino.
