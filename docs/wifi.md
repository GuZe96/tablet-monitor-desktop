# Collegamento via Wi-Fi

## Una volta sola

1. PC e tablet sulla stessa rete.
2. Sul tablet: Impostazioni > Opzioni sviluppatore > **Debug wireless**, acceso. Accettare "Consenti sempre su questa rete".
3. **Abbina dispositivo con codice di abbinamento**, lasciando aperto il riquadro.
4. Sul PC: icona vicino all'orologio > Impostazioni (oppure `scripts\abbina-wifi.ps1`), poi inserire l'indirizzo e il codice del riquadro.

## Uso

Il programma usa il cavo se c'è, altrimenti cerca il tablet in rete (`adb mdns`) e poi prova l'ultimo
indirizzo usato (`%APPDATA%\TabletMonitor\wifi.txt`). Il passaggio richiede pochi secondi.

## Se non lo trova

- Il debug wireless si spegne al riavvio del tablet o al cambio di rete: riaccenderlo.
  L'abbinamento resta valido.
- Il firewall o la rete (ospiti, isolamento dei client) possono bloccare la ricerca: provare
  `adb mdns services`, che deve elencare il tablet.
- Controllare con `adb devices` che il tablet compaia come `device`.

## Sicurezza

Il debug wireless permette ai PC abbinati di controllare il tablet: tenerlo acceso solo su reti fidate.
