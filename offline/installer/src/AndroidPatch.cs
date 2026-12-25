// Aenderungen ausserhalb des Spielcodes, damit die APK ohne adb installierbar ist.
using System;
using System.IO;
using System.Linq;
using System.Text;

namespace WarriorsOfflinePatcher
{
    static class AndroidPatch
    {
        const uint AttrTheme = 0x01010000, AttrLabel = 0x01010001, AttrName = 0x01010003, AttrScreenOrientation = 0x0101001e, AttrConfigChanges = 0x0101001f,
                   AttrValue = 0x01010024, AttrMinSdk = 0x0101020c, AttrTargetSdk = 0x01010270, AttrRequired = 0x0101028e,
                   AttrResizeable = 0x010104f6;
        const uint ThemeFullscreen = 0x0103006d; // @android:style/Theme.Holo.NoActionBar.Fullscreen
        const string GameActivity = "com.mindcandy.androidbridge.UnityPlayerNativeActivity";
        const string LauncherActivity = "org.warriorsoffline.ObbImportActivity"; // offline/launcher

        // - targetSdk 28 statt 22: Android 14+ installiert Apps unter 23 (15+: unter 24) nur per adb.
        //   28 ist zugleich das Maximum, bei dem Android nicht vor einer veralteten App warnt und
        //   die Speicherregeln von Android 10 noch nicht gelten.
        // - minSdk 21: erst ab Android 5 wird classes2.dex ohne Hilfsbibliothek geladen.
        // - Launcher ist die OBB-Import-Activity; sie startet danach das Spiel.
        // - Bisheriges Verhalten festschreiben, das am alten targetSdk hing: Seitenverhaeltnis 1,86:1,
        //   kein Split-Screen und die Apache-HTTP-Klassen fuer die eingebauten Werbe-SDKs.
        public static byte[] Manifest(byte[] original)
        {
            var m = new BinaryManifest(original);
            foreach (var n in m.Nodes.Where(n => n.Kind == BinaryManifest.StartElement))
            {
                if (m.Find(n, AttrTargetSdk) != null) m.Set(n, "targetSdkVersion", AttrTargetSdk, BinaryManifest.TypeInt, 28);
                if (m.Find(n, AttrMinSdk) != null) m.Set(n, "minSdkVersion", AttrMinSdk, BinaryManifest.TypeInt, 21);
            }

            int app = m.IndexOf(n => IsStart(m, n, "application"));
            m.Set(m.Nodes[app], "resizeableActivity", AttrResizeable, BinaryManifest.TypeBool, 0);

            int game = m.IndexOf(n => IsStart(m, n, "activity") && m.StringValue(n, AttrName) == GameActivity);
            int filter = m.IndexOf(n => IsStart(m, n, "intent-filter"), game);
            int filterEnd = m.EndOf(filter);
            if (filterEnd > m.EndOf(game)) throw new InvalidDataException("AndroidManifest.xml: Launcher-Eintrag fehlt");
            var launcherFilter = m.Nodes.GetRange(filter, filterEnd - filter + 1);
            m.Nodes.RemoveRange(filter, launcherFilter.Count);

            var gameNode = m.Nodes[game];
            var launcher = m.Element("activity");
            foreach (var id in new[] { AttrLabel, AttrScreenOrientation, AttrConfigChanges })
                launcher.Attributes.Add(m.Find(gameNode, id).Clone());

            var aspect = m.Element("meta-data");
            var http = m.Element("uses-library");
            var insert = new[] { launcher }.Concat(launcherFilter)
                .Concat(new[] { m.Element("activity", true), aspect, m.Element("meta-data", true), http, m.Element("uses-library", true) });
            m.Nodes.InsertRange(m.EndOf(game) + 1, insert);

            // erst nach dem Einfuegen setzen, damit verschobene String-Indizes ueberall ankommen
            m.SetString(launcher, "name", AttrName, LauncherActivity);
            m.Set(launcher, "theme", AttrTheme, BinaryManifest.TypeReference, ThemeFullscreen);
            m.SetString(aspect, "name", AttrName, "android.max_aspect");
            m.Set(aspect, "value", AttrValue, BinaryManifest.TypeFloat, BitConverter.SingleToUInt32Bits(1.86f));
            m.SetString(http, "name", AttrName, "org.apache.http.legacy");
            m.Set(http, "required", AttrRequired, BinaryManifest.TypeBool, 0);
            return m.ToArray();
        }

        static bool IsStart(BinaryManifest m, AxmlNode n, string name) =>
            n.Kind == BinaryManifest.StartElement && m.NameOf(n) == name;

        // Unity legt den Spielstand nur dann unter Android/data/<Paket>/files ab, wenn die Speicher-Berechtigung
        // erteilt ist, sonst im internen Speicher. Seit targetSdk 23 ist sie das nicht mehr automatisch: Der
        // Spielstand waere je nach Installation woanders und per adb nicht zu sichern. Der Ordner selbst braucht
        // seit Android 4.4 keine Berechtigung, also fragt Unity stattdessen nach einer, die immer erteilt ist.
        public static byte[] UnityLibrary(byte[] original)
        {
            byte[] search = Encoding.ASCII.GetBytes("android.permission.WRITE_EXTERNAL_STORAGE\0");
            byte[] replace = new byte[search.Length]; // Rest bleibt 0
            Encoding.ASCII.GetBytes("android.permission.INTERNET").CopyTo(replace, 0);

            var lib = (byte[])original.Clone();
            int at = lib.AsSpan().IndexOf(search);
            if (at < 0 || lib.AsSpan(at + 1).IndexOf(search) >= 0)
                throw new InvalidDataException("libunity.so: Speicher-Berechtigung nicht eindeutig gefunden");
            replace.CopyTo(lib, at);
            return lib;
        }
    }
}
