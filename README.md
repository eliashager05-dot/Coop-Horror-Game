# Nachtwache

Ein kooperatives First-Person-Horrorspiel für **1–4 Spieler**, gebaut mit **Unity 6**.
Ein Team paranormaler Ermittler wird in einem verlassenen Herrenhaus eingeschlossen. Ihr sucht
Hinweise und Gegenstände, löst Rätsel (einige nur gemeinsam), weicht dem *Hohlen* aus, brecht
den Fluch mit einem Ritual im Keller – und flieht zusammen durch das Hauptportal.

Spielerisch angelehnt an Koop-Horror wie *Pacify*, aber vollständig eigenständig: eigene Welt,
eigene Figur, eigene Karte, eigene Rätsel. Es gibt keine fremden Assets – Modelle, Klänge
und die Musik werden **zur Laufzeit prozedural erzeugt**, die Oberflächen-Texturen stammen aus dem
eigenen Generator `Tools/Textures/generate_textures.py`.

---

## Schnellstart

1. **Unity Hub** installieren und **Unity 6 (6000.0.x LTS)** hinzufügen
   (Projekt ist auf `6000.0.32f1` eingestellt, jede 6000.0.x-Version funktioniert).
2. Im Hub: *Add → Add project from disk* → diesen Ordner wählen und öffnen.
   Unity lädt die Pakete (Netcode for GameObjects, Unity Transport, Input System).
   - Fragt Unity, ob die *Input-System-Backends* aktiviert werden sollen: **Yes** (Editor startet neu).
     Das Spiel funktioniert mit beiden Eingabesystemen.
3. Beim ersten Öffnen richtet sich das Projekt selbst ein (Menü *Nachtwache → Projekt einrichten*):
   Szene `Assets/Nachtwache/Scenes/Main.unity` wird erzeugt und in die Build-Liste eingetragen.
4. **Play drücken.** Das Spiel baut sich in *jeder* Szene selbst auf (Bootstrap per
   `RuntimeInitializeOnLoadMethod`) – es müssen keine Prefabs oder Objekte zugewiesen werden.

### Zusammen spielen
- **Host:** Hauptmenü → *Partie hosten*. Die Lobby zeigt die lokalen IP-Adressen. Port **7777/UDP**.
- **Mitspieler:** IP des Hosts eintragen (optional `ip:port`) → *Beitreten* → *Bereit*.
- Der Host wählt die Schwierigkeit und startet, sobald alle bereit sind.
- Im selben Netzwerk (LAN) funktioniert das direkt. Übers Internet braucht der Host eine
  Portweiterleitung für UDP 7777 oder ein gemeinsames VPN (z. B. Tailscale/ZeroTier).
- **Zum Testen auf einem Rechner:** einen Build erstellen (siehe unten), Build starten
  und hosten, im Editor mit `127.0.0.1` beitreten.

### Windows-Build zum Teilen
- Im Editor: Menü *Nachtwache → Windows-Build erstellen* → `Builds/Windows/Nachtwache.exe`.
- Ohne geöffneten Editor: `.\Tools\Unity\run-unity.ps1 build` baut den Player und packt ihn als
  `Builds/Nachtwache-Windows.zip` (ohne die `*_DoNotShip`-Debugordner). Diese ZIP an Mitspieler
  weitergeben: entpacken, `Nachtwache.exe` starten. Die `.exe` ist nicht signiert, Windows
  SmartScreen fragt deshalb beim ersten Start nach (*Weitere Informationen → Trotzdem ausführen*).

### Steuerung
| Taste | Aktion |
|---|---|
| W A S D / Maus | Bewegen / Umsehen |
| Shift | Sprinten (Ausdauer, laut) |
| Strg oder C | Schleichen (leise) |
| E | Interagieren · **halten**: Mitspieler befreien / dich selbst befreien |
| F | Taschenlampe (Batterie) |
| 1–4 / Mausrad | Inventarplatz wählen |
| R / Linksklick | Gegenstand benutzen (Batterie, geweihtes Salz) |
| G | Gegenstand ablegen |
| E auf Mitspieler | ausgewählten Gegenstand übergeben |
| Tab | Spielerliste · Esc: Pause / Fenster schließen · V: Push-to-Talk (Sprachchat in der Nähe) |

---

## Was ist enthalten (spielbarer Prototyp)

- **Ein komplettes Herrenhaus** auf 3 Ebenen (Keller, Erdgeschoss, Dachboden) mit Eingangshalle,
  Wohnzimmer, Küche, Speisekammer, Schlafzimmern, Bibliothek, Fluren, Weinkeller, Heizungsraum,
  Krypta, Ritualkammer, Dachkammern, Kinderzimmer, abgeschlossenen Räumen, einer Geheimkammer
  hinter einem Bücherregal und einem Geheimgang hinter der Wandvertäfelung. Mehrere Wege
  verbinden die Bereiche.
- **Vollständiger Spielablauf:** 3 Schlüssel + Sicherung zufällig (aber garantiert lösbar)
  verteilt → Symbolschloss über verstreute Notizen → Strom/Gitter → Hebelrätsel (zu zweit
  deutlich leichter) → 3 Siegelfragmente auf den Altar → Ritual (der Hohle greift an) →
  Portal öffnet sich → gemeinsame Flucht. Sieg/Niederlage mit Auswertung.
- **Der Hohle** (Gegner-KI, nur auf dem Host): Zustände *Passiv, Beobachten, Suchen, Jagen,
  Angreifen, Rückzug, Betäubt*; reagiert auf Lärm (Schritte, Türen, Sprint, Mikrofon), Sicht,
  Taschenlampen im Gesicht, geöffnete Türen und Spielerpositionen; durchsucht Schränke; wird mit
  dem Spielfortschritt aggressiver. Ein *Director* steuert Spannung, Beobachtungs-Momente und
  zufällige Ereignisse (Flüstern, Klopfen, Spieluhr, ausfallendes Licht, zuschlagende Türen …).
- **Die Puppe** (zweiter Gegner): eine lebensgroße Porzellanpuppe aus dem Kinderzimmer. Sie erwacht mit dem
  ersten Siegelfragment und bewegt sich **nur, solange niemand hinsieht** – dann aber schnell. Gegenmittel:
  im Blick behalten, sich gegenseitig decken, Türen schließen (sie kann keine öffnen), ihr lange ins Gesicht
  leuchten oder Salz streuen. Jedes Mal, wenn man wieder hinsieht, steht sie ein wenig anders da.
- **Gefangennahme-Szene:** Wird man gepackt, reißt es den Blick zum Gesicht des Angreifers, man wird zu ihm
  gezogen, zu Boden gerissen, alles wird schwarz – und man erwacht dort, wo man hingeschleppt wurde.
- **Kurzes Tutorial:** In der ersten Minute erklären Tipps Schritt für Schritt Bewegung, Taschenlampe, Lärm,
  Interaktion, Ziel und Sprachchat; danach erscheinen einmalige Hinweise, wenn etwas Neues passiert (erster
  Blick auf den Hohlen oder die Puppe, gefangen, Batterie schwach, Ritual). Abschaltbar: *Einsteiger-Tipps*.
- **Sprachchat in der Nähe:** [V] halten (oder Sprachaktivierung in den Einstellungen). Mitspieler hört man
  nur in Reichweite, gedämpft durch Wände und Stockwerke – und der Hohle hört mit. Verlorene und Entkommene
  hören alle, können aber nur untereinander sprechen.
- **Wiederverbinden:** Bricht die Verbindung eines Mitspielers ab, bleibt sein Ermittler (mit Inventar und
  Leben) 2 Minuten im Haus stehen, vom Hohlen unbehelligt. Das Spiel verbindet sich automatisch neu und setzt
  die Partie fort.
- **Koop:** Gegenstände übergeben, Hebel gleichzeitig ziehen, Gefangene befreien (E halten),
  Ritual geht schneller mit mehr Spielern, Zuschauen nach Tod/Flucht.
- **Atmosphäre:** dunkle Beleuchtung mit Schatten, flackernde Lampen in der Nähe des Hohlen,
  Nebel, Staubpartikel, 3D-Klang mit Verdeckung durch Wände und Hall je Etage, dynamische
  Musik-Ebenen (Drone → Spannung → Jagd, Herzschlag, Ritualgesang).
- **UI:** Hauptmenü, Lobby, Einstellungen, Steuerung, Ziele, Ausdauer/Batterie, Inventar,
  Interaktionshinweise, Notizen, Symbolschloss, Spielerliste, Pause, Game-Over/Sieg.

---

## Projektstruktur

```
Assets/Nachtwache/
  Scripts/Core/      Engine-unabhängiger Spielkern (reines C#, keine UnityEngine-Referenz)
    Map/             Kartendaten (ASCII), Kollision, Sichtlinie, Navigation (A*)
    Sim/             GameSession (Regeln, Rätsel, Leben), Enemy (KI), Director (Pacing), World
    Net/             Binäres Netzwerkprotokoll (alle Nachrichten)
    Lobby/           LobbyHost: Beitritt, Bereitschaft, Start, 20-Hz-Simulation
  Scripts/Game/      Unity-Schicht (Darstellung, Eingabe, Audio, UI, Transport)
    Net/             NetSession (Solo/Host/Client über Netcode for GameObjects), Sprachchat
    View/            Prozedurale Level-, Möbel-, Tür-, Lampen-, Gegner- und Spieler-Darstellung
    Player/          First-Person-Controller mit Vorhersage, Taschenlampe, Interaktion
    Audio/           Klangsynthese + Audio-Director (Musikebenen, Verdeckung, Hall)
    UI/              IMGUI-Menüs und HUD
  Tests/EditMode/    NUnit-Tests des Kerns (laufen im Unity Test Runner und per dotnet)
  Editor/            Einmalige Projekteinrichtung
Tools/               .NET-Projekte, um Kern und Tests ohne Unity zu bauen
docs/                Architektur und Spieldesign
```

## Tests

- **In Unity:** *Window → General → Test Runner → EditMode → Run All*.
- **Unity im Batchmode** (Editor-Pfad über `UNITY_EXE`, Standard `E:\Unity\Editor\Unity.exe`):
  `.\Tools\Unity\run-unity.ps1 compile`, `… tests`, `… screenshots` oder `… build`. `tests` schreibt
  `Logs/editmode-results.xml`; `screenshots` startet eine Solo-Partie und legt Bilder von
  Eingangshalle, Keller und Gegner in `Screenshots/` ab (auch im Menü *Nachtwache → Screenshots aufnehmen*).
- **Ohne Unity** (z. B. CI): `dotnet test Tools/CoreTests` – 42 Tests, u. a. ein kompletter
  automatisierter Spieldurchlauf bis zum Sieg, Gefangennahme/Befreiung, KI-Verhalten,
  Lobby/Beitritt/Host-Wechsel, Wiederverbinden, Puppen-Verhalten, Sprach-Codec/-Weiterleitung und Schutz gegen fehlerhafte Pakete.

---

## Ehrlicher Stand / Grenzen

| Bereich | Status |
|---|---|
| Spielkern (Regeln, KI, Rätsel, Lobby, Protokoll) | fertig, automatisiert getestet |
| Unity-Schicht (Grafik, Steuerung, Audio, UI, Netzwerk) | kompiliert in Unity 6000.0.32f1 ohne Fehler und Warnungen; eine Solo-Partie startet im Editor (automatisierter Screenshot-Lauf ohne Fehler im Log). Steuerung, Audio und Mehrspieler über das Netzwerk wurden noch **nicht von Hand** durchgespielt; Helligkeit, Lichtstärken und Lautstärken brauchen evtl. Feintuning. |
| Internet-Spiel | nur direkte IP (LAN, Portweiterleitung, VPN). Unity Relay/Lobby-Dienste sind nicht angebunden (Andockstelle: `NetSession`). |
| Wiederverbinden | Mitspieler können nach einem Verbindungsabbruch innerhalb von 2 Minuten automatisch wieder einsteigen. Neue Spieler können einer laufenden Partie weiterhin nicht beitreten. |
| Host verlässt das Spiel | Partie endet für alle (kein Host-Wechsel auf Transportebene) |
| Sprachchat | Nähe-Sprachchat über die eigene Verbindung (16 kHz, IMA-ADPCM, ~64 kbit/s pro Sprecher, über den Host weitergeleitet). Noch nicht von Hand mit echten Mikrofonen getestet; Lautstärke ggf. nachjustieren. |
| Grafik | eigene PBR-Oberflächen (Farbe, Normalen, Metall/Verdeckung/Glätte) in echter Größe auf prozeduralen Modellen; keine Künstler-Assets/Animationen |
| Builds | Windows-64-Bit-Build per Menü oder `run-unity.ps1 build`; startet bis ins Hauptmenü ohne Fehler. Partie und Mehrspieler im Build noch nicht von Hand getestet |
| Inhalte | eine Karte, zwei Gegner (der Hohle, die Puppe) |

Details: [docs/ARCHITEKTUR.md](docs/ARCHITEKTUR.md) · [docs/GAMEDESIGN.md](docs/GAMEDESIGN.md)
