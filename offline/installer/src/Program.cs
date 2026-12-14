using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;

namespace WarriorsOfflinePatcher
{
    static class Program
    {
        static int Main(string[] args)
        {
            Console.OutputEncoding = Encoding.UTF8;
            bool interactive = args.Length == 0; // per Doppelklick gestartet -> Fenster am Ende offen halten
            int code;
            try { code = Run(args); }
            catch (UserException e) { Ui.Error(e.Message); code = 1; }
            catch (Exception e) { Ui.Error(Ui.T("Unerwarteter Fehler: ", "Unexpected error: ") + e); code = 1; }
            if (interactive) Ui.WaitEnter(Ui.T("Enter zum Beenden ", "Press Enter to exit "));
            return code;
        }

        static int Run(string[] args)
        {
            string input = null, output = null;
            bool apkOnly = false, install = false;
            for (int i = 0; i < args.Length; i++)
            {
                switch (args[i])
                {
                    case "--out": case "-o": output = args[++i]; break;
                    case "--apk-only": apkOnly = true; break;
                    case "--install": install = true; break;
                    case "--yes": case "-y": Ui.AssumeYes = true; break;
                    case "--lang": Ui.German = args[++i].StartsWith("de"); break;
                    case "--help": case "-h": PrintHelp(); return 0;
                    default:
                        if (args[i].StartsWith("-")) throw new UserException("Unknown option: " + args[i]);
                        input = args[i];
                        break;
                }
            }

            var version = typeof(Program).Assembly.GetName().Version;
            Console.WriteLine("World of Warriors Offline Patcher " + version.ToString(3));
            Console.WriteLine(Ui.T("Macht World of Warriors " + Game.VersionName + " ohne die abgeschalteten Server spielbar.",
                                   "Makes World of Warriors " + Game.VersionName + " playable without the shut-down servers."));

            if (input == null)
                input = Ui.Prompt(Ui.T("Ziehe die XAPK- (oder APK-)Datei von World of Warriors " + Game.VersionName + " in dieses Fenster und drücke Enter:",
                                       "Drag the World of Warriors " + Game.VersionName + " XAPK (or APK) file into this window and press Enter:"));
            input = Path.GetFullPath(Ui.CleanPath(input));
            if (!File.Exists(input)) throw new UserException(Ui.T("Datei nicht gefunden: ", "File not found: ") + input);

            Ui.Step(Ui.T("Datei prüfen", "Checking file"));
            var source = GameSource.Open(input);

            Ui.Step(Ui.T("Offline-APK bauen", "Building offline APK"));
            byte[] apk = Patching.BuildOfflineApk(source.Apk, Ui.Ok);
            output = Path.GetFullPath(output ?? Path.Combine(Path.GetDirectoryName(input), "warriors-offline.apk"));
            File.WriteAllBytes(output, apk);
            Ui.Ok(Ui.T("Gespeichert: ", "Saved: ") + output);

            if (apkOnly || !(install || Ui.Ask(Ui.T("Jetzt auf ein per USB verbundenes Android-Handy installieren?",
                                                    "Install it now on an Android phone connected via USB?"), true)))
            {
                PrintManual();
                source.Obb?.Cleanup();
                return 0;
            }

            Installer.Run(output, source.Obb);
            return 0;
        }

        static void PrintManual()
        {
            Ui.Step(Ui.T("Manuelle Installation", "Manual installation"));
            Ui.Info(Ui.T("1. warriors-offline.apk auf dem Handy installieren", "1. Install warriors-offline.apk on the phone"));
            Ui.Info(Ui.T("2. " + Game.ObbName + " nach Android/obb/" + Game.Package + "/ kopieren",
                         "2. Copy " + Game.ObbName + " to Android/obb/" + Game.Package + "/"));
            Ui.Info(Ui.T("Ab Android 14 lässt sich die APK nur per adb installieren – dafür den Patcher mit Installation verwenden.",
                         "On Android 14 and newer the APK can only be installed via adb – use the patcher's install option for that."));
        }

        static void PrintHelp()
        {
            Console.WriteLine(@"WarriorsOfflinePatcher [file] [options]

  file            World of Warriors 1.13.1 XAPK, or APK (OBB next to it)
  -o, --out PATH  where to write the patched APK (default: next to the input)
  --apk-only      only build the APK, do not install
  --install       install via adb without asking
  -y, --yes       answer all questions with yes
  --lang de|en    language");
        }
    }

    // Original-APK und OBB aus einer XAPK oder einer einzelnen APK
    sealed class GameSource
    {
        public byte[] Apk;
        public ObbSource Obb;

        public static GameSource Open(string path)
        {
            var src = new GameSource();
            try
            {
                using var zip = ZipFile.OpenRead(path);
                if (zip.GetEntry("AndroidManifest.xml") != null)
                {
                    src.Apk = File.ReadAllBytes(path);
                    var dir = Path.GetDirectoryName(path);
                    var obb = new[]
                    {
                        Path.Combine(dir, Game.ObbName),
                        Path.Combine(dir, Game.Package, Game.ObbName),
                        Path.Combine(dir, "Android", "obb", Game.Package, Game.ObbName),
                    }.FirstOrDefault(File.Exists);
                    if (obb != null && new FileInfo(obb).Length == Game.ObbSize) src.Obb = new FileObb(obb);
                    else if (obb != null) Ui.Warn(Ui.T("OBB-Datei hat die falsche Größe und wird ignoriert: ", "OBB file has the wrong size and is ignored: ") + obb);
                    Ui.Ok("APK: " + Path.GetFileName(path));
                }
                else
                {
                    var apkEntry = zip.GetEntry(Game.Package + ".apk")
                                   ?? zip.Entries.SingleOrDefault(e => e.FullName.EndsWith(".apk") && !e.FullName.Contains('/'));
                    if (apkEntry == null)
                        throw new UserException(Ui.T("In der Datei wurde keine World-of-Warriors-APK gefunden.",
                                                     "No World of Warriors APK was found in the file."));
                    using (var s = apkEntry.Open())
                    {
                        var ms = new MemoryStream((int)apkEntry.Length);
                        s.CopyTo(ms);
                        src.Apk = ms.ToArray();
                    }
                    Ui.Ok("XAPK: " + Path.GetFileName(path));
                    var obbEntry = zip.Entries.FirstOrDefault(e => e.Name == Game.ObbName);
                    if (obbEntry == null)
                        Ui.Warn(Ui.T("Keine OBB-Datei in der XAPK.", "No OBB file in the XAPK."));
                    else if (obbEntry.Length != Game.ObbSize)
                        Ui.Warn(Ui.T("OBB-Datei hat die falsche Größe und wird ignoriert.", "OBB file has the wrong size and is ignored."));
                    else src.Obb = new XapkObb(path, obbEntry.FullName);
                }
            }
            catch (InvalidDataException)
            {
                throw new UserException(Ui.T("Keine gültige XAPK- oder APK-Datei.", "Not a valid XAPK or APK file."));
            }
            if (src.Obb != null) Ui.Ok("OBB: " + Game.ObbName);
            return src;
        }
    }

    abstract class ObbSource
    {
        public abstract string GetFile();
        public virtual void Cleanup() { }
    }

    sealed class FileObb : ObbSource
    {
        readonly string _path;
        public FileObb(string path) { _path = path; }
        public override string GetFile() => _path;
    }

    sealed class XapkObb : ObbSource
    {
        readonly string _xapk, _entry;
        string _temp;
        public XapkObb(string xapk, string entry) { _xapk = xapk; _entry = entry; }

        public override string GetFile()
        {
            Ui.Info(Ui.T("Entpacke OBB aus der XAPK ...", "Extracting OBB from the XAPK ..."));
            var dir = Path.Combine(Path.GetTempPath(), "WarriorsOfflinePatcher");
            Directory.CreateDirectory(dir);
            _temp = Path.Combine(dir, Game.ObbName);
            using var zip = ZipFile.OpenRead(_xapk);
            zip.GetEntry(_entry).ExtractToFile(_temp, true);
            return _temp;
        }

        public override void Cleanup()
        {
            if (_temp != null && File.Exists(_temp)) File.Delete(_temp);
        }
    }
}
