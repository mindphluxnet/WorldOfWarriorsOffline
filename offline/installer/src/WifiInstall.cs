// Ablauf der Installation ueber WLAN: QR-Code im Fenster, Anleitung auf dem Handy, Fortschritt.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading;

namespace WarriorsOfflinePatcher
{
    static class WifiInstall
    {
        const string ApkName = "warriors-offline.apk";

        public static void Run(string apkPath, ObbSource obb)
        {
            Ui.Step(Ui.T("Installation über WLAN", "Installing over Wi-Fi"));
            ConsoleCancelEventHandler cleanup = (s, e) => obb?.Cleanup();
            Console.CancelKeyPress += cleanup; // auch bei Strg+C keine 1 GB im Temp-Ordner lassen
            try
            {
                var files = new List<FileOffer> { new FileOffer(ApkName, apkPath, "application/vnd.android.package-archive") };
                if (obb != null) files.Add(new FileOffer(Game.ObbName, obb.GetFile(), "application/octet-stream"));
                else Ui.Warn(Ui.T("Ohne OBB-Datei wird nur die APK angeboten. Die Spieldaten (OBB oder XAPK) müssen schon auf dem Handy sein.",
                                  "Without an OBB file only the APK is offered. The game data (OBB or XAPK) must already be on the phone."));

                using var server = Start(files);
                var urls = server.Urls();
                if (urls.Count == 0)
                    throw new UserException(Ui.T("Dieser Computer ist mit keinem lokalen Netzwerk verbunden.",
                                                 "This computer is not connected to a local network."));
                Ui.Info(Ui.T("Das Handy muss im selben WLAN sein wie dieser Computer.",
                             "The phone must be on the same Wi-Fi network as this computer."));
                Ui.Info(Ui.T("Scanne den Code mit der Kamera des Handys oder tippe die Adresse in den Browser (z. B. Chrome) ein.",
                             "Scan the code with the phone's camera or type the address into its browser (e.g. Chrome)."));
                Console.WriteLine();
                Ui.PrintQr(QrCode.Encode(urls[0]));
                Console.WriteLine();
                Ui.Ok(urls[0]);
                foreach (var url in urls.Skip(1)) Ui.Info(Ui.T("Falls das nicht geht: ", "If that does not work: ") + url);
                Ui.Info(Ui.T("Fragt die Firewall nach: Zugriff für private Netzwerke erlauben.",
                             "If the firewall asks: allow access for private networks."));
                Ui.Info(Ui.T("Alles Weitere steht auf der Seite, die sich am Handy öffnet.", "The page that opens on the phone explains the rest."));
                Ui.Info(Ui.T("Lass dieses Fenster offen, bis alles übertragen ist. Danach mit Enter beenden.",
                             "Keep this window open until everything is transferred. Then press Enter to finish."));
                Console.WriteLine();
                ShowProgress(files);
            }
            finally
            {
                Console.CancelKeyPress -= cleanup;
                obb?.Cleanup();
            }
        }

        static WifiTransfer Start(List<FileOffer> files)
        {
            try { return new WifiTransfer(files, PhonePage(files.Count > 1)); }
            catch (SocketException e)
            {
                throw new UserException(Ui.T("Der Download-Server konnte nicht starten: ", "The download server could not start: ") + e.Message);
            }
        }

        static void ShowProgress(List<FileOffer> files)
        {
            string shown = null;
            while (true)
            {
                bool done = files.All(f => f.Completed);
                string line = string.Join("   ", files.Select(f => (f.Name.EndsWith(".apk") ? "APK" : "OBB") + ": "
                    + (f.Completed ? "✓" : (f.Sent >> 20) + " / " + (f.Length >> 20) + " MB")));
                if (done) line += Ui.T("   Alles übertragen – Enter zum Beenden", "   All transferred – press Enter to finish");
                if (line != shown)
                {
                    if (Console.IsOutputRedirected) Console.WriteLine("   " + line);
                    else Console.Write("\r   " + line + new string(' ', Math.Max(0, (shown?.Length ?? 0) - line.Length)));
                    shown = line;
                }
                if (Console.IsInputRedirected) { if (done) break; }
                else if (Console.KeyAvailable && Console.ReadKey(true).Key == ConsoleKey.Enter)
                {
                    if (done || !files.Any(f => f.Sent > 0)) break;
                    Console.WriteLine();
                    if (Ui.Ask(Ui.T("Es ist noch nicht alles übertragen. Trotzdem beenden?", "Not everything is transferred yet. Finish anyway?"), false)) break;
                    shown = null;
                }
                Thread.Sleep(300);
            }
            Console.WriteLine();
        }

        // Seite, die der Browser des Handys zeigt
        static string PhonePage(bool withObb)
        {
            int n = 0;
            string H(string s) => WebUtility.HtmlEncode(s);
            string Step(string title, string body, string button = null, string href = null) =>
                $"<section><h2><span>{++n}</span>{H(title)}</h2><p>{H(body)}</p>"
                + (button != null ? $"<a class=\"btn\" href=\"{href}\">{H(button)}</a>" : "") + "</section>";

            string page = "<!doctype html><html><head><meta charset=\"utf-8\">"
                + "<meta name=\"viewport\" content=\"width=device-width, initial-scale=1\"><title>World of Warriors Offline</title><style>"
                + "body{font-family:sans-serif;background:#111;color:#ddd;margin:0;padding:16px;line-height:1.45}"
                + "h1{font-size:1.3em;color:#fff}h2{font-size:1.1em;color:#fff;margin:0 0 6px}p{overflow-wrap:anywhere}"
                + "h2 span{display:inline-block;width:1.6em;height:1.6em;line-height:1.6em;text-align:center;border-radius:50%;"
                + "background:#e0a030;color:#111;margin-right:8px}"
                + "section{background:#1d1d1d;border-radius:10px;padding:14px;margin:12px 0}.warn{border:2px solid #e0a030}"
                + ".btn{display:block;text-align:center;background:#e0a030;color:#111;font-weight:bold;text-decoration:none;"
                + "padding:14px;border-radius:8px;margin-top:10px}</style></head><body><h1>World of Warriors Offline</h1>";

            page += "<section class=\"warn\"><p>" + H(Ui.T(
                "Ist auf diesem Handy noch das alte World of Warriors aus dem Play Store installiert? Dann musst du es vorher "
                + "deinstallieren, und dabei geht dein alter Spielstand verloren. Willst du ihn behalten, brich hier ab und wähle im Patcher "
                + "die Installation per USB: Sie sichert ihn. Eine frühere Offline-Version einfach drüber installieren, der Spielstand bleibt.",
                "Is the old World of Warriors from the Play Store still installed on this phone? Then you have to uninstall it first, "
                + "and that deletes your old save game. To keep it, stop here and choose the USB installation in the patcher: it backs the save up. "
                + "Install over an earlier offline version without uninstalling; your save is kept.")) + "</p></section>";
            page += Step(Ui.T("Play Protect pausieren", "Pause Play Protect"),
                Ui.T("Google Play Protect blockiert das Spiel sonst („Unsichere App blockiert“), weil es für eine ältere Android-Version gebaut ist. Play Store öffnen, "
                     + "oben rechts auf das Profilbild tippen → Play Protect → Zahnrad → „Apps mit Play Protect scannen“ pausieren. "
                     + "Nach der Installation wieder einschalten.",
                     "Otherwise Google Play Protect blocks the game (\"Unsafe app blocked\") because it was built for an older Android version. Open the Play Store, tap your "
                     + "profile picture (top right) → Play Protect → gear → pause \"Scan apps with Play Protect\". Turn it back on after installing."));
            page += Step(Ui.T("Spiel installieren", "Install the game"),
                Ui.T("Herunterladen und die Datei danach öffnen. Warnt der Browser vor der Datei, trotzdem herunterladen. Beim ersten Mal "
                     + "musst du dem Browser erlauben, Apps zu installieren.",
                     "Download the file, then open it. If the browser warns about the file, download it anyway. The first time you have to "
                     + "allow the browser to install apps."),
                Ui.T("Spiel herunterladen (45 MB)", "Download the game (45 MB)"), ApkName);
            if (withObb)
                page += Step(Ui.T("Spieldaten herunterladen", "Download the game data"),
                    Ui.T("Ca. 1 GB. Warte, bis der Download fertig ist. Bei einem Update oder wenn die XAPK des Spiels schon auf dem Handy liegt, "
                         + "kannst du diesen Schritt überspringen.",
                         "About 1 GB. Wait until the download has finished. Skip this step for an update, or if the game's XAPK is already on the phone."),
                    Ui.T("Spieldaten herunterladen (1 GB)", "Download the game data (1 GB)"), Game.ObbName);
            page += Step(Ui.T("Spiel starten", "Start the game"),
                Ui.T("Beim ersten Start fragt das Spiel nach den Spieldaten: auf „Datei auswählen“ tippen und " + Game.ObbName
                     + " im Ordner Download wählen (oder die XAPK). Danach startet das Spiel, und du kannst die heruntergeladenen Dateien löschen.",
                     "On the first start the game asks for the game data: tap \"Choose file\" and pick " + Game.ObbName
                     + " in the Download folder (or the XAPK). Then the game starts and you can delete the downloaded files."));
            return page + "</body></html>";
        }
    }
}
