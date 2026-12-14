# World of Warriors Offline Patcher

Makes **World of Warriors 1.13.1** (Android) playable again without the shut-down servers.
The patcher contains **no game files**: you need your own copy of the game.

*Deutsche Anleitung weiter unten.*

## What you need

- The **XAPK of World of Warriors 1.13.1** (versionCode 145, about 1.1 GB, contains the APK and the OBB).
  The patcher checks the version and refuses any other one.
- A computer (Windows, macOS or Linux) and a USB cable.
- On the phone: **USB debugging** turned on
  (Settings › About phone › tap "Build number" 7 times › Developer options › USB debugging).
  Xiaomi/Redmi/POCO: also turn on "Install via USB".

## How to use

1. Unpack the ZIP and start `WarriorsOfflinePatcher` (Windows: `WarriorsOfflinePatcher.exe`).
2. Drag the XAPK into the window and press Enter.
3. Answer "Y" to install it right away on the connected phone.

The patcher will:
- back up your save game (into `Documents/WarriorsOfflinePatcher/Backups`),
- install the offline version (if an old version from the Play Store is installed, it asks before uninstalling it
  and restores your save game afterwards),
- copy the game data (OBB, about 1 GB) to the phone.

If adb (Android Platform Tools) is not installed, the patcher offers to download it from Google.

**macOS:** if macOS refuses to open the file, right-click it › Open, or run
`xattr -d com.apple.quarantine WarriorsOfflinePatcher` in Terminal.

Options for the command line: `WarriorsOfflinePatcher --help`.

---

## Deutsch

Macht **World of Warriors 1.13.1** (Android) ohne die abgeschalteten Server wieder spielbar.
Der Patcher enthält **keine Spieldateien** – du brauchst deine eigene Kopie des Spiels.

### Was du brauchst

- Die **XAPK von World of Warriors 1.13.1** (versionCode 145, ca. 1,1 GB, enthält APK und OBB).
  Der Patcher prüft die Version und lehnt andere ab.
- Einen Computer (Windows, macOS oder Linux) und ein USB-Kabel.
- Auf dem Handy: **USB-Debugging** eingeschaltet
  (Einstellungen › Über das Telefon › 7× auf „Build-Nummer“ tippen › Entwickleroptionen › USB-Debugging).
  Xiaomi/Redmi/POCO: zusätzlich „Über USB installieren“ einschalten.

### So geht's

1. ZIP entpacken und `WarriorsOfflinePatcher` starten (Windows: `WarriorsOfflinePatcher.exe`).
2. Die XAPK ins Fenster ziehen und Enter drücken.
3. Mit „J“ bestätigen, um direkt auf das verbundene Handy zu installieren.

Der Patcher sichert vorher deinen Spielstand (nach `Dokumente/WarriorsOfflinePatcher/Backups`), installiert die
Offline-Version (eine alte Play-Store-Version wird nur nach Rückfrage deinstalliert, der Spielstand danach
zurückgespielt) und kopiert die Spieldaten (OBB, ca. 1 GB) aufs Handy.

**macOS:** Falls macOS das Öffnen verweigert: Rechtsklick › Öffnen, oder im Terminal
`xattr -d com.apple.quarantine WarriorsOfflinePatcher`.
