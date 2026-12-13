# Tablet Monitor

Un tablet Android come monitor aggiuntivo di Windows, via USB o Wi-Fi. Niente account, cloud o abbonamenti.

Per installarlo e usarlo passo per passo: [guida](docs/guida.md).

## Serve

- Windows 11 con GPU che codifica H.264 (senza, si usa l'encoder software, più pesante per la CPU).
- Tablet Android 11 o successivo, in orizzontale, con il debug USB acceso.
- Per compilare: .NET 10 SDK, Android Studio, Android platform-tools.

## Installare

Tablet collegato col cavo, poi da PowerShell:

    powershell -ExecutionPolicy Bypass -File scripts\installa.ps1

Il programma va in `%LOCALAPPDATA%\Programs\TabletMonitor` e parte con Windows. La prima volta chiede
l'amministratore per il [driver del monitor virtuale](docs/driver.md). Per il Wi-Fi: [docs/wifi.md](docs/wifi.md).

Se la cartella `android` non c'è (il repository del solo programma PC), scarica `TabletMonitor.apk`
dalla release dell'app Android e mettilo nella cartella principale prima di lanciare lo script.

## Versione portable

    powershell -ExecutionPolicy Bypass -File scripts\portabile.ps1

Crea `dist\TabletMonitor.exe`: un solo file, senza finestra, che si copia dove si vuole e si apre con un doppio clic.
Sul PC devono esserci già il driver del monitor virtuale e sul tablet l'app: li mette `installa.ps1`.
Le impostazioni restano in `%APPDATA%\TabletMonitor`.

## Usare

Collegato il tablet, il monitor compare da solo; la disposizione si cambia da Impostazioni > Schermo di
Windows e viene ricordata. Dopo ogni tocco il cursore del mouse torna dov'era. L'icona vicino all'orologio mostra lo stato e ha **Esci**.

Per Windows il tablet è un touchscreen vero: tocco, trascinamento, pressione lunga (clic destro, quando si alza il dito),
scorrimento e zoom con due dita fanno quello che fanno su un PC touch.

Il touch non agisce sulle finestre aperte come amministratore: Windows lo impedisce ai programmi normali.

## Impostazioni

Menu dell'icona > Impostazioni apre una finestra, da cui si abbina e si collega anche il tablet in Wi-Fi. Le impostazioni valgono dal prossimo avvio; i valori stanno in `%APPDATA%\TabletMonitor\settings.json`.

| Voce | Significato | Predefinito |
|---|---|---|
| `Width`, `Height` | risoluzione del monitor virtuale | quella del tablet |
| `X`, `Y` | posizione sul desktop | a destra, ricordata |
| `Fps` | fotogrammi al secondo, 1-60 | 60 |
| `BitrateMbit` | bitrate massimo; scende da sé se il collegamento non tiene | 20 |

## Se qualcosa non va

- Senza un terminale, il programma scrive in `%APPDATA%\TabletMonitor\log.txt`.
- Se manca `C:\VirtualDisplayDriver\vdd_settings.xml`, il programma lo ricrea dalla copia del driver.
- Monitor virtuale rimasto acceso: `TabletMonitor.exe --off`.
- Per provare senza installare: `scripts\prova.ps1`.

## Disinstallare

    powershell -ExecutionPolicy Bypass -File scripts\disinstalla.ps1

Toglie programma, avvio automatico, impostazioni, driver e, se il tablet è collegato, l'app.
Restano le chiavi di abbinamento di adb (`%USERPROFILE%\.android`).
