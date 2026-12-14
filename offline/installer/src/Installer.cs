// Installation per adb: Spielstand sichern, APK installieren, OBB kopieren, Spielstand zurückspielen.
using System;
using System.IO;
using System.Linq;

namespace WarriorsOfflinePatcher
{
    static class Installer
    {
        const string DataDir = "/sdcard/Android/data/" + Game.Package;
        const string FilesDir = DataDir + "/files";
        const string SaveFile = "WarriorsSaveGame.json";
        const string ObbDir = "/sdcard/Android/obb/" + Game.Package;
        const string ObbRemote = ObbDir + "/" + Game.ObbName;

        public static void Run(string apkPath, ObbSource obb)
        {
            Ui.Step(Ui.T("Verbindung zum Handy", "Connecting to the phone"));
            var adb = Adb.Obtain();
            adb.Run("start-server");
            SelectDevice(adb);
            int.TryParse(adb.Shell("getprop ro.build.version.sdk"), out int sdk);

            // 1) Spielstand sichern – vor jeder Änderung
            string backup = null;
            if (adb.Shell("[ -d " + FilesDir + " ] && echo yes") == "yes")
            {
                Ui.Step(Ui.T("Spielstand sichern", "Backing up save game"));
                backup = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                                      "WarriorsOfflinePatcher", "Backups", DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss"));
                Directory.CreateDirectory(backup);
                var (code, output) = adb.Run("pull", FilesDir, backup);
                if (code != 0)
                    throw new UserException(Ui.T("Sicherung fehlgeschlagen, es wurde nichts verändert:\n",
                                                 "Backup failed, nothing was changed:\n") + output);
                if (File.Exists(Path.Combine(backup, "files", SaveFile)))
                    Ui.Ok(Ui.T("Gesichert nach ", "Saved to ") + backup);
                else
                    Ui.Warn(Ui.T("Gesichert nach " + backup + " (kein Spielstand gefunden)",
                                 "Saved to " + backup + " (no save game found)"));
            }

            // 2) APK installieren
            Ui.Step(Ui.T("APK installieren", "Installing APK"));
            Ui.Info(Ui.T("Falls das Handy nachfragt: Installation dort bestätigen.",
                         "If the phone asks: confirm the installation there."));
            bool reinstalled = false;
            var result = Install(adb, apkPath, sdk);
            if (!result.Contains("Success"))
            {
                if (result.Contains("INSTALL_FAILED_UPDATE_INCOMPATIBLE") || result.Contains("signatures do not match")
                    || result.Contains("INSTALL_FAILED_VERSION_DOWNGRADE"))
                {
                    Ui.Warn(Ui.T("Auf dem Handy ist eine andere Version von World of Warriors installiert (z. B. aus dem Play Store).",
                                 "A different version of World of Warriors is installed on the phone (e.g. from the Play Store)."));
                    Ui.Warn(Ui.T("Sie muss zuerst deinstalliert werden. Dein Spielstand wird danach automatisch zurückgespielt.",
                                 "It has to be uninstalled first. Your save game will be restored automatically afterwards."));
                    if (!Ui.Ask(Ui.T("Alte Version jetzt deinstallieren?", "Uninstall the old version now?"), false))
                        throw new UserException(Ui.T("Abgebrochen. Am Handy wurde nichts verändert.", "Cancelled. Nothing was changed on the phone."));
                    var un = adb.Run("uninstall", Game.Package).output;
                    if (!un.Contains("Success")) throw new UserException(Ui.T("Deinstallation fehlgeschlagen:\n", "Uninstall failed:\n") + un);
                    reinstalled = true;
                    result = Install(adb, apkPath, sdk);
                }
                if (!result.Contains("Success"))
                {
                    string hint = "";
                    if (result.Contains("INSTALL_FAILED_USER_RESTRICTED"))
                        hint = Ui.T("\n\nDie Installation wurde am Handy abgelehnt. Bei Xiaomi/Redmi/POCO in den Entwickleroptionen\n" +
                                    "zusätzlich \"Über USB installieren\" aktivieren und die Nachfrage am Handy bestätigen.",
                                    "\n\nThe installation was rejected on the phone. On Xiaomi/Redmi/POCO also enable\n" +
                                    "\"Install via USB\" in the developer options and confirm the prompt on the phone.");
                    if (backup != null) hint += Ui.T("\n\nDein Spielstand liegt gesichert in ", "\n\nYour save game is backed up in ") + backup;
                    throw new UserException(Ui.T("Installation fehlgeschlagen:\n", "Installation failed:\n") + result + hint);
                }
            }
            Ui.Ok(Ui.T("Offline-Version installiert", "Offline version installed"));

            // 3) OBB (Spieldaten, ~1 GB) – bei Deinstallation wird sie mit gelöscht
            Ui.Step(Ui.T("Spieldaten (OBB)", "Game data (OBB)"));
            if (adb.Shell("stat -c %s " + ObbRemote + " 2>/dev/null") == Game.ObbSize.ToString())
                Ui.Ok(Ui.T("Bereits auf dem Handy vorhanden", "Already present on the phone"));
            else if (obb == null)
                Ui.Warn(Ui.T("Keine OBB-Datei angegeben und keine auf dem Handy gefunden – ohne sie startet das Spiel nicht.\n" +
                             "     Starte den Patcher mit der XAPK-Datei erneut.",
                             "No OBB file given and none found on the phone – the game will not start without it.\n" +
                             "     Run the patcher again with the XAPK file."));
            else
            {
                string local = obb.GetFile();
                try
                {
                    Ui.Info(Ui.T("Kopiere ca. 1 GB, das dauert ein paar Minuten ...", "Copying about 1 GB, this takes a few minutes ..."));
                    adb.Shell("mkdir -p " + ObbDir);
                    adb.RunVisible("push", local, ObbRemote);
                    if (adb.Shell("stat -c %s " + ObbRemote + " 2>/dev/null") != Game.ObbSize.ToString())
                        throw new UserException(Ui.T("OBB konnte nicht vollständig kopiert werden.", "The OBB could not be copied completely."));
                    Ui.Ok(Ui.T("OBB kopiert", "OBB copied"));
                }
                finally { obb.Cleanup(); }
            }

            // 4) Spielstand zurückspielen (nur nötig, wenn deinstalliert wurde)
            if (reinstalled && backup != null)
            {
                Ui.Step(Ui.T("Spielstand zurückspielen", "Restoring save game"));
                adb.Shell("mkdir -p " + DataDir);
                var (code, output) = adb.Run("push", Path.Combine(backup, "files"), DataDir + "/");
                if (code != 0 || (File.Exists(Path.Combine(backup, "files", SaveFile))
                                  && adb.Shell("[ -f " + FilesDir + "/" + SaveFile + " ] && echo yes") != "yes"))
                    throw new UserException(Ui.T("Zurückspielen fehlgeschlagen. Die Sicherung liegt in ", "Restore failed. The backup is in ")
                                            + backup + "\n" + output);
                Ui.Ok(Ui.T("Spielstand wiederhergestellt", "Save game restored"));
            }

            Ui.Step(Ui.T("Fertig!", "Done!"));
            if (Ui.Ask(Ui.T("Spiel jetzt auf dem Handy starten?", "Start the game on the phone now?"), true))
                adb.Run("shell", "monkey -p " + Game.Package + " -c android.intent.category.LAUNCHER 1");
        }

        static string Install(Adb adb, string apk, int sdk)
        {
            // Android 14+ blockiert Apps mit altem targetSdk (22) – adb darf das umgehen.
            var args = sdk >= 34
                ? new[] { "install", "-r", "--bypass-low-target-sdk-block", apk }
                : new[] { "install", "-r", apk };
            return adb.Run(args).output;
        }

        static void SelectDevice(Adb adb)
        {
            while (true)
            {
                var devices = adb.Devices();
                var ready = devices.Where(d => d.state == "device").ToList();
                if (ready.Count == 1)
                {
                    adb.Serial = ready[0].serial;
                    Ui.Ok(Ui.T("Verbunden: ", "Connected: ") + ready[0].model);
                    return;
                }
                if (ready.Count > 1)
                {
                    for (int i = 0; i < ready.Count; i++) Ui.Info((i + 1) + ") " + ready[i].model + " (" + ready[i].serial + ")");
                    if (int.TryParse(Ui.Prompt(Ui.T("Welches Gerät?", "Which device?")).Trim(), out int n) && n >= 1 && n <= ready.Count)
                    {
                        adb.Serial = ready[n - 1].serial;
                        return;
                    }
                    continue;
                }

                if (devices.Any(d => d.state == "unauthorized"))
                    Ui.Warn(Ui.T("Bitte am Handy \"USB-Debugging zulassen\" bestätigen.",
                                 "Please confirm \"Allow USB debugging\" on the phone."));
                else
                {
                    Ui.Warn(Ui.T("Kein Handy gefunden. So geht's:", "No phone found. Here is how:"));
                    Ui.Info(Ui.T("1. Einstellungen > Über das Telefon: 7x auf \"Build-Nummer\" (Xiaomi: \"MIUI/OS-Version\") tippen",
                                 "1. Settings > About phone: tap \"Build number\" 7 times (Xiaomi: \"MIUI/OS version\")"));
                    Ui.Info(Ui.T("2. Entwickleroptionen: \"USB-Debugging\" einschalten (Xiaomi zusätzlich \"Über USB installieren\")",
                                 "2. Developer options: turn on \"USB debugging\" (Xiaomi: also \"Install via USB\")"));
                    Ui.Info(Ui.T("3. Handy per USB-Kabel verbinden und die Nachfrage am Handy bestätigen",
                                 "3. Connect the phone with a USB cable and confirm the prompt on the phone"));
                }
                Ui.WaitEnter(Ui.T("Enter drücken, um es erneut zu versuchen (Strg+C bricht ab) ",
                                  "Press Enter to try again (Ctrl+C to cancel) "));
            }
        }
    }
}
