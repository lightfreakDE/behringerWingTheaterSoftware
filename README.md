# Wing Szenen

Web-Tool für Theaterproduktionen, in denen jeder Sprecher ein Headset hat und mit einer **Behringer Wing** gemischt wird. Statt für jede Szene Snapshots zu programmieren, beschreibst du einmal, wer in welcher Szene auf der Bühne ist. Das Tool belegt daraufhin die DCA-Gruppen der Wing automatisch und beschriftet sie mit den Rollennamen.

> **Stand:** Erste Tests an einer echten Wing Compact (Firmware 3.1) liefen erfolgreich. Probleme gab es beim Zusammenspiel von DCA-Gruppen und Mute-Gruppen. Dafür wurden Absicherungen eingebaut (siehe unten), die noch nicht an der Wing nachgeprüft sind. Ein längerer Einsatz im Theaterbetrieb steht noch aus. Teste die Software vor dem Live-Einsatz selbst, am besten mit einem vorher gesicherten Pult-Stand.

![Show-Ansicht](docs/screenshot-show.jpg)

## Funktionen

**Show-Ansicht**
- Zeigt die aktuelle Szene mit Szenennummer, Name und allen Rollen samt Schauspieler.
- Darunter die nächste Szene: wer **auf die Bühne kommt**, wer sie **verlässt** und wer **bleibt**.
- Ein großer Knopf schaltet zur nächsten Szene weiter.

**Besetzung**
- Liste der Schauspieler und der Rollen. Jede Rolle bekommt einen Eingangskanal der Wing.
- Gruppen für Rollen, die immer zusammen auftreten (zum Beispiel „Wachen“). Eine Gruppe teilt sich eine DCA.

**Szenen**
- Jede Szene hat eine frei vergebbare Szenennummer (zum Beispiel „3“ oder „2a“) und einen Namen. Die Reihenfolge beim Durchschalten richtet sich nach der Position in der Liste, nicht nach der Nummer.
- Pro Szene wählst du die auftretenden Rollen und Gruppen. Die Reihenfolge des Anklickens bestimmt die DCA-Reihenfolge.
- Eine Vorschau zeigt, welche Rolle auf welche DCA kommt und welche Rollen neu sind, bleiben oder abwesend sind. Dazu kommen Warnungen, etwa eine Rolle ohne Kanal.

**Verbindung zur Wing (OSC über UDP, Port 2223)**
- Bei einem Szenenwechsel wird jeder auftretenden Rolle eine DCA zugewiesen (über die Kanal-Tags `#D1` bis `#D16`), und die DCA wird mit dem Rollennamen beschriftet. Andere Tags der Kanäle, zum Beispiel Mute-Gruppen (`#M1` bis `#M8`), bleiben erhalten.
- Alle Rollen, die in der Szene nicht vorkommen, liegen auf einer Abwesend-DCA (Standard DCA 16), die immer stumm ist.
- Zwei Userbuttons der Wing schalten die Szenen vor und zurück. Das Tool richtet sie ein und erkennt den Druck über eine freie Mute-Gruppe als Signal. Belegte Mute-Gruppen erkennt es und verwendet sie nicht.
- Der Footer zeigt alle 16 DCAs nebeneinander mit Rollenname und Zustand (stumm oder offen). Er wird live von der Wing aktualisiert.

**Automix**
- Die Kanäle der Rollen, die in der Szene auf einer DCA liegen, werden einer Automix-Gruppe der Wing (X oder Y) hinzugefügt, die Kanäle abwesender Rollen daraus entfernt. Abschaltbar.
- Der Automix nutzt den Post-Insert des Kanals. Kanäle mit aktivem Effekt im Post-Insert werden nicht verändert.

**DCA-Verhalten beim Szenenwechsel** (im Tab „Pult“ einstellbar)
- *DCA-Nummern pro Rolle beibehalten:* Wer schon in der vorherigen Szene dabei war, bleibt auf seiner DCA. Aus: DCAs werden pro Szene neu ab 1 vergeben.
- *Neu auftretende Rollen starten stumm:* Das Mikro wird erst beim Auftritt geöffnet. Aus: sofort offen.
- *Rollen, die bleiben, behalten ihren Mute-Zustand.* Aus: Sie werden beim Wechsel geöffnet.

**Absicherung beim Schreiben auf die Wing**
- Die Wing bestätigt Schreibzugriffe über OSC nicht, und UDP kann Pakete verlieren. Das Tool liest Tags, DCA-Namen, DCA-Mutes und Automix-Einstellungen nach dem Schreiben zurück und wiederholt sie bei Bedarf.
- Kann es die Tags eines Kanals nicht lesen, überspringt es den Kanal und meldet das, statt blind zu schreiben.
- Nach jedem Szenenwechsel warnt ein Hinweis oben, wenn ein Kanal auf einer **offenen DCA** trotzdem stumm bleibt, weil der Kanal selbst stumm ist oder eine seiner Mute-Gruppen aktiv ist. DCA und Mute-Gruppe schalten unabhängig voneinander.

**Fehlersuche**
- „Wing suchen“ findet Pulte im lokalen Netz.
- „Verbindung prüfen“ (Tab „Pult“) testet Netzwerk, Ping, Wing-Suche und OSC und speichert einen Bericht (`wing-diagnose.txt`). Bei einer fehlgeschlagenen Verbindung entsteht der Bericht automatisch.

**Datensicherheit**
- Die IP der Wing wird gemerkt.
- Beim Start legt das Tool eine Kopie der `show.json` im Ordner `backups` ab (die letzten 20).
- Ein komplett leerer Stand ersetzt nie ein gefülltes Projekt.

**Testmodus**
- Ein eingebauter Wing-Simulator (Knopf „Testmodus starten“) erlaubt es, alles ohne Pult auszuprobieren, inklusive simulierter Userbutton-Drücke.

## Voraussetzungen an der Wing

- Rechner und Wing befinden sich im selben Netzwerk.
- Am Pult ist OSC nicht gesperrt (Setup → Remote → Remote Lock).
- Zwei freie Mute-Gruppen für die Userbuttons, in denen kein Kanal und kein Bus liegt (Standard: 6 und 7, im Tab „Pult“ änderbar).
- Vor dem ersten Szenenwechsel den Pult-Stand sichern, zum Beispiel als Snapshot. Das Tool ändert Kanal-Tags, DCA-Namen und -Zustände, Mute-Gruppen-Signale, den Automix und die Userbuttons.

## Installation und Start

**Fertige Version (Windows):** Auf der Seite [Releases](../../releases) die Zip-Datei herunterladen, entpacken und `WingScenes.exe` starten. .NET muss nicht installiert sein. Das Konsolenfenster muss offen bleiben, solange das Tool läuft.

**Aus dem Quellcode:** Voraussetzung ist das .NET 10 SDK.

```
dotnet run
```

Die Oberfläche öffnet sich unter `http://localhost:5080` und ist auch im lokalen Netz erreichbar, zum Beispiel vom Tablet. Beim ersten Start fragt die Windows-Firewall eventuell nach; für den Zugriff aus dem Netz müssen private Netzwerke erlaubt sein.

Die Daten liegen in `show.json` neben dem Programm. Mit der Umgebungsvariable `WINGSCENES_DATA` kann ein anderer Pfad gesetzt werden. Jede Kopie des Programms hat ihre eigene `show.json`.

Ohne Wing: In der Oberfläche auf „Testmodus starten“ klicken. Alternativ lässt sich der Simulator getrennt starten:

```
dotnet run -- --sim
```

## Bekannte Einschränkungen

- Pro Szene sind höchstens 15 Rollen oder Gruppen möglich, weil eine DCA für die Abwesenden reserviert ist.
- Die Wing nennt für den Automix 16 Kanäle. Bei mehr aktiven Kanälen warnt das Tool im Protokoll.
- Ob die Wing ein per DCA stummes Mikro im Automix berücksichtigt, ist nicht geprüft. Neu auftretende Rollen sind standardmäßig stumm und liegen trotzdem im Automix.
- Keine Authentifizierung: Jeder im selben Netz kann das Tool bedienen.
