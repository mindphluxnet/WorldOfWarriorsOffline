# World of Warriors Offline

Fan-Projekt, das **World of Warriors 1.13.1** (Android) nach dem Abschalten der offiziellen Server wieder spielbar macht.
Der Server läuft direkt im Spiel: eine zusätzliche DLL (`WarriorsOffline.dll`) beantwortet alle Anfragen lokal.

**Spieler:** Lade den Patcher für dein System unter [Releases](../../releases) herunter und folge der
[Anleitung](offline/installer/README.md). Du brauchst deine eigene XAPK von 1.13.1, denn dieses Repo enthält keine Spieldateien.

## Aufbau

| Pfad | Inhalt |
|---|---|
| `offline/src/` | Offline-Server (C# 7, läuft auf Unity 4.6 / Mono) |
| `offline/patcher/PatchCore.cs` | Cecil-Patches für `Assembly-CSharp.dll` (Hook in `InternalRequest`, IAP → Münzen, …) |
| `offline/refs/` | Referenz-Assemblies der Spiel-DLLs, nur Signaturen ohne Code; zum Kompilieren |
| `offline/installer/` | Verteilbarer Patcher (.NET 8): patcht die APK des Spielers, signiert sie (v1+v2) und installiert sie per adb |
| `offline/keystore/` | Signaturschlüssel der Offline-APK (absichtlich öffentlich, damit Updates ohne Neuinstallation gehen) |

## Bauen

```bash
offline/build-dll.sh               # WarriorsOffline.dll (braucht Mono/mcs)
offline/installer/publish.sh       # Patcher für win/mac/linux (braucht .NET 8 SDK) -> offline/installer/dist
```

Nur mit eigenen Spieldateien unter `xapk/` (entpackte XAPK):

```bash
offline/build.sh                   # fertige APK direkt -> offline/build/warriors-offline.apk
offline/make-refs.sh               # offline/refs neu erzeugen (nur nötig, wenn sich PatchCore.Stub ändert)
```

## Release

Ein Tag `v*` (z. B. `git tag v1.0.0 && git push --tags`) startet die GitHub Action. Sie baut den Patcher
für alle Plattformen und hängt die ZIPs an ein neues Release.

---

*World of Warriors ist eine Marke von Mind Candy. Dieses Projekt steht in keiner Verbindung zu Mind Candy
und enthält keine Spieldateien.*
