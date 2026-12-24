# Architektur

## Leitentscheidungen

| Entscheidung | Begründung |
|---|---|
| **Unity 6 + C#** (auf Wunsch umgestellt) | Verbreitete Engine für 3D-Koop, gute Werkzeuge, Netcode-Paket von Unity. |
| **Engine-unabhängiger Kern** (`Nachtwache.Core`, `noEngineReferences: true`) | Alle Spielregeln, KI und das Protokoll sind reines C#. Dadurch sind sie ohne Unity testbar (`dotnet test`), deterministisch mit festem Seed und klar von der Darstellung getrennt. |
| **Host-autoritativ** | Der Host simuliert mit 20 Hz (`LobbyHost.Update` → `GameSession.Tick`). Clients senden nur Eingaben/Absichten; Gegner-KI, Türen, Gegenstände, Rätsel und Leben entscheidet ausschließlich der Host. Schummeln über manipulierte Clients wird dadurch stark begrenzt (Bewegung wird geprüft, Reichweiten serverseitig kontrolliert). |
| **Eigenes Binärprotokoll über NGO-„Named Messages“** | Netcode for GameObjects (NGO) dient nur als zuverlässiger/unzuverlässiger UDP-Transport. Es gibt keine NetworkObjects/Prefabs, die im Editor verdrahtet werden müssten – das Projekt funktioniert ohne händisch erstellte Szenen. Das Protokoll ist versioniert (`GameConst.ProtocolVersion`) und lehnt fehlerhafte Pakete ab (Längenlimits, NaN-/Inf-Prüfung). |
| **Client-Vorhersage mit identischem Code** | Der lokale Spieler bewegt sich sofort (`Movement.Step` + `MapData`-Kollision). Der Host prüft mit derselben Kollision und denselben Geschwindigkeitsgrenzen und schickt bei Abweichung ein `CorrectMsg`. |
| **Gitterbasierte Welt (1 Zelle = 1 m)** | Kollision, Sichtlinie (DDA), Navigation (A*/Dijkstra) und Level-Geometrie entstehen aus einer ASCII-Karte. Ein neues Level = neue `MapDef`. Unity-Physik wird nicht benötigt. |
| **Prozedurale Inhalte** | Meshes, Klänge und Musik werden zur Laufzeit erzeugt. Die Oberflächen-Texturen erzeugt `Tools/Textures/generate_textures.py` vorab (rund 30 MB unter `Resources/Nachtwache/Surfaces`, Importeinstellungen: `SurfaceTextureImport`). Keine Lizenzfragen. Mesh-UVs sind in Metern. |
| **IMGUI für die Oberfläche** | Kommt ohne Prefabs/Canvas-Setup aus und ist vollständig im Code. Für ein späteres Polishing kann sie gegen UI Toolkit/uGUI getauscht werden, ohne den Kern zu berühren. |

## Datenfluss

```
 Client (jeder Spieler, auch der Host selbst)          Host
 ─────────────────────────────────────────────          ─────────────────────────────────────
 LocalPlayer: Eingabe → Vorhersage ── InputMsg 20 Hz ─▶ LobbyHost.Handle → GameSession.OnInput
            E / G / R / 1-4 ─────── Interact/Drop/… ──▶  (Prüfung: Reichweite, Zustand, Inventar)
                                                        GameSession.Tick (20 Hz):
                                                          Spieler · Director · Enemy · Rätsel
 ClientGame ◀── SnapshotMsg (unzuverlässig, 20 Hz) ───   Positionen, Gegner, eigener Zustand
            ◀── PatchMsg (zuverlässig, nur Änderungen)   Türen, Gegenstände, Lampen, Objekte, Ziel
            ◀── EventMsg (zuverlässig)                   Geräusche, Schreckmomente, Meldungen
            ◀── CorrectMsg                               Positionskorrektur / Teleport
            ◀── GameEndMsg                               Ergebnis & Statistik
```

- **Solo** nutzt exakt denselben Pfad, nur ohne Sockets (`NetSession.StartSolo`).
- Der **Host-Spieler** ist Client 0 (= `NetworkManager.ServerClientId`) und spricht direkt mit
  `LobbyHost`; seine Nachrichten werden trotzdem kodiert/dekodiert, damit sich Host und
  Mitspieler identisch verhalten.
- Entfernte Spieler und der Gegner werden ~120 ms in der Vergangenheit **interpoliert**
  (`InterpBuffer`); Teleports werden nicht verschmiert.

## Module

### Kern (`Assets/Nachtwache/Scripts/Core`)
- `Map/MapDef`, `MansionMap` – Kartendaten: Gitter je Etage, Sondertüren, Treppen, Räume, Möbel,
  Lampen, Spawn-/Item-/Fangpunkte, Item-Regeln für garantierte Lösbarkeit.
- `Map/MapData` – Abfragen, Kollision (Kreis gegen Zellen), Treppenhöhen, Sichtlinie.
- `Map/NavGraph` – Navigation über Etagen (Treppen), Türkosten, Distanzfelder für das Hören.
- `Sim/World` – dynamischer Weltzustand (Türen, Items, Notizen, Lampen, Rätselobjekte) +
  Änderungs-Patches.
- `Sim/GameSession` – Regeln: Eingaben, Interaktionen, Inventar, Rätsel, Ritual, Gefangennahme,
  Befreiung, Tod, Flucht, Siegbedingungen, Zielanzeige.
- `Sim/Enemy` – Zustandsautomat des Hohlen (Wahrnehmung, Jagd, Suche, Schrankkontrolle …).
- `Sim/Director` – Spannungsbogen, inszenierte Beobachtung, Zufallsereignisse.
- `Net/*` – Paketformat und alle Nachrichtentypen.
- `Lobby/LobbyHost` – Beitritt (Versions-/Größenprüfung, Namensbereinigung), Bereitschaft,
  Schwierigkeit, Start, Host-Wechsel in der Lobby, fester Simulationstakt, Fehlerisolation.

### Unity-Schicht (`Assets/Nachtwache/Scripts/Game`)
- `Bootstrap` – startet das Spiel in jeder Szene.
- `GameApp` – Ablauf: Menü → Lobby → Partie → Ergebnis; Cursor, Ping, Fehleranzeige.
- `Net/NetSession` – Solo/Host/Client, NGO zur Laufzeit erzeugt; `Net/VoiceChat` – Nähe-Sprachchat (`ProximityVoiceChat`: Mikrofon → `VoiceCodec` → Host-Weiterleitung nach `GameSession.CanHear` → 3D-Wiedergabe je Mitspieler).
- `ClientGame` – spiegelt den Host-Zustand, verarbeitet Ereignisse, steuert Lampen und Musik.
- `Player/LocalPlayer` – Ego-Steuerung, Vorhersage, Kopfwippen, Taschenlampe, Interaktionsziele,
  Versteck-/Gefangenen-/Zuschauerkamera. `Player/InputAdapter` – neues und altes Eingabesystem.
- `View/*` – `LevelBuilder` (kombinierte Meshes je Material), `PropFactory`, `DoorView`,
  `LampView` (Flackern bei Gegnernähe, Licht-Culling), `ItemView`/`NoteView`, `EntityViews`
  (Gegner, Mitspieler, Interpolation), `Gfx` (Texturen/Materialien, Built-in oder URP).
- `Audio/SoundBank` – Synthese aller Klänge; `Audio/AudioDirector` – 3D-Pool, Verdeckung durch
  Wände/Etagen (Tiefpass), Hall je Etage, Musikebenen.
- `UI/*` – Stile, Symbol-Glyphen, HUD, Einstellungen.

## Erweiterbarkeit

- **Neuer Gegenstand:** Eintrag in `Items.All`, ggf. Verhalten in `GameSession.OnUse`, Modell in `ItemView`.
- **Neues Rätsel:** Prop mit `Id` in der Karte, Fall in `GameSession.OnInteract`, Zustand in
  `ObjectsState` (Protokoll), Darstellung in `PropView`/`ClientGame.ApplyObjects`.
- **Neue Karte:** `MapDef` anlegen und in `Maps` registrieren; Level-Geometrie entsteht automatisch.
- **Internet-Matchmaking:** `NetSession.StartHost/StartClient` auf Unity Relay umstellen
  (`UnityTransport.SetRelayServerData`), der Rest bleibt unverändert.
- **Anderer Sprach-Backend:** `IVoiceChat` implementieren (z. B. Vivox oder Opus) und in `GameApp` statt
  `ProximityVoiceChat` erzeugen.
- **Wiederverbinden:** `LobbyHost` trennt Mitspieler-Id (stabil, Spieler-Id in der `GameSession`) von der
  Transport-Verbindung. Ein Client schickt im `HelloMsg` ein zufälliges Token; nach einem Abbruch hält
  `GameSession.DisconnectPlayer` den Platz `GameConst.RejoinGrace` Sekunden frei, `RejoinPlayer` schickt den
  kompletten Weltzustand erneut (`GameStartMsg.Rejoin`).

## Fehlerbehandlung

- Ungültige/fehlerhafte Pakete werden verworfen (`NetMessage.Decode` → `null`).
- Ausnahmen in der Simulation brechen die Partie kontrolliert ab und führen zurück in die Lobby.
- Verbindungsabbruch, Zeitüberschreitung, volle Lobby, falsche Version und laufende Partien
  werden mit verständlichen Meldungen angezeigt.
- Der Host prüft jede Eingabe (Geschwindigkeit, Wände, Etagenwechsel, Reichweiten, Zustand).
