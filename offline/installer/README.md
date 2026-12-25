# World of Warriors Offline Patcher

Makes **World of Warriors 1.13.1** (Android) playable again without the shut-down servers.
The patcher contains **no game files**: you need your own copy of the game.

*Deutsche Anleitung weiter unten.*

## What you need

- The **XAPK of World of Warriors 1.13.1** (versionCode 145, about 1.1 GB, contains the APK and the OBB).
  The patcher checks the version and refuses any other one.
- A computer (Windows or Linux) on the same Wi-Fi network as the phone. No cable, no developer options, no adb.
- An Android phone with Android 5 or newer that still runs 32-bit apps, and about 2.5 GB of free storage during the installation.

## How to use

1. Unpack the ZIP and start `WarriorsOfflinePatcher` (Windows: `WarriorsOfflinePatcher.exe`).
2. Drag the XAPK into the window and press Enter.
3. Choose how the game gets onto the phone:

**1) Over Wi-Fi (recommended).** Scan the QR code with the phone. The page that opens explains every step:
pause Play Protect, download and install the game, download the game data (about 1 GB), start the game.
On the first start the game asks for the game data: choose the downloaded `.obb` file. If the XAPK is already on the
phone, you can skip that download and choose the XAPK instead.

**2) With a USB cable (adb).** The patcher backs up your save game (into `Documents/WarriorsOfflinePatcher/Backups`),
installs the game and copies the game data. This needs **USB debugging** on the phone (Settings › About phone › tap
"Build number" 7 times › Developer options › USB debugging; Xiaomi/Redmi/POCO: also "Install via USB").
If adb is not installed, the patcher offers to download it from Google.

**3) Copy the files yourself**, e.g. with a memory card or a cloud: put `warriors-offline.apk` and the OBB or XAPK
on the phone, pause Play Protect, tap the APK and choose the OBB or XAPK on the first start.

**Your save game:** updates over an earlier offline version keep it. If the old version from the **Play Store** is still
installed, it has to be uninstalled first, which deletes its save. Use the USB way in that case: it backs the save up
and restores it.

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
- Einen Computer (Windows oder Linux) im selben WLAN wie das Handy. Kein Kabel, keine Entwickleroptionen, kein adb.
- Ein Handy ab Android 5, das noch 32-Bit-Apps ausführt, mit ca. 2,5 GB freiem Speicher während der Installation.

### So geht's

1. ZIP entpacken und `WarriorsOfflinePatcher` starten (Windows: `WarriorsOfflinePatcher.exe`).
2. Die XAPK ins Fenster ziehen und Enter drücken.
3. Auswählen, wie das Spiel aufs Handy kommt:

**1) Über WLAN (empfohlen).** Den QR-Code mit dem Handy scannen. Die Seite, die sich öffnet, erklärt jeden Schritt:
Play Protect pausieren, Spiel herunterladen und installieren, Spieldaten herunterladen (ca. 1 GB), Spiel starten.
Beim ersten Start fragt das Spiel nach den Spieldaten: die heruntergeladene `.obb`-Datei auswählen. Liegt die XAPK
schon auf dem Handy, kannst du dir diesen Download sparen und stattdessen die XAPK auswählen.

**2) Per USB-Kabel (adb).** Der Patcher sichert deinen Spielstand (nach `Dokumente/WarriorsOfflinePatcher/Backups`),
installiert das Spiel und kopiert die Spieldaten. Dafür muss am Handy **USB-Debugging** an sein (Einstellungen › Über das
Telefon › 7× auf „Build-Nummer“ tippen › Entwickleroptionen › USB-Debugging; Xiaomi/Redmi/POCO: zusätzlich „Über USB
installieren“). Fehlt adb, bietet der Patcher den Download von Google an.

**3) Dateien selbst kopieren**, z. B. per Speicherkarte oder Cloud: `warriors-offline.apk` und die OBB oder XAPK aufs
Handy legen, Play Protect pausieren, die APK antippen und beim ersten Start die OBB oder XAPK auswählen.

**Dein Spielstand:** Bei Updates einer früheren Offline-Version bleibt er erhalten. Ist noch die alte Version aus dem
**Play Store** installiert, muss sie vorher deinstalliert werden, und dabei geht ihr Spielstand verloren. Nimm dann den
Weg per USB: Er sichert den Spielstand und spielt ihn zurück.

**macOS:** Falls macOS das Öffnen verweigert: Rechtsklick › Öffnen, oder im Terminal
`xattr -d com.apple.quarantine WarriorsOfflinePatcher`.
