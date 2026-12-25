// Baut aus der Original-APK (1.13.1) die Offline-APK – gleiche Schritte wie offline/build.sh.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using Mono.Cecil;

namespace WarriorsOfflinePatcher
{
    static class Game
    {
        public const string Package = "com.mindcandy.warriors";
        public const string VersionName = "1.13.1";
        public const string ManagedDir = "assets/bin/Data/Managed/";
        public const string GameDll = ManagedDir + "Assembly-CSharp.dll";
        public const string OfflineDll = ManagedDir + "WarriorsOffline.dll";
        public const string UnityLib = "lib/armeabi-v7a/libunity.so";
        // SHA-256 der unveränderten Assembly-CSharp.dll aus 1.13.1 (versionCode 145)
        public const string GameDllSha256 = "fa7fdf0f0cf5ad962a3ad402be588341a1e9b834517b74a7ac40826ea292cb99";
        public const string ObbName = "main.145.com.mindcandy.warriors.obb";
        public const long ObbSize = 1073622826;
    }

    static class Patching
    {
        public static byte[] BuildOfflineApk(byte[] originalApk, Action<string> log)
        {
            var entries = ApkZip.Read(originalApk);
            var dllEntry = entries.FirstOrDefault(e => e.Name == Game.GameDll);
            if (dllEntry == null)
                throw new UserException(Ui.T("Das ist keine APK von World of Warriors.", "This is not a World of Warriors APK."));
            if (entries.Any(e => e.Name == Game.OfflineDll))
                throw new UserException(Ui.T("Diese APK ist bereits gepatcht. Bitte die Original-APK verwenden.",
                                             "This APK is already patched. Please use the original APK."));

            byte[] dll = dllEntry.GetUncompressed();
            if (Convert.ToHexString(SHA256.HashData(dll)).ToLowerInvariant() != Game.GameDllSha256)
                throw new UserException(Ui.T(
                    "Falsche Spielversion. Unterstützt wird nur World of Warriors " + Game.VersionName + " (versionCode 145).",
                    "Wrong game version. Only World of Warriors " + Game.VersionName + " (versionCode 145) is supported."));
            log(Ui.T("Spielversion " + Game.VersionName + " erkannt", "Detected game version " + Game.VersionName));

            byte[] offlineDll = Resource("WarriorsOffline.dll");
            byte[] patchedDll;
            using (var resolver = new ApkAssemblyResolver(entries))
            {
                var rp = new ReaderParameters { AssemblyResolver = resolver, InMemory = true };
                var asm = AssemblyDefinition.ReadAssembly(new MemoryStream(dll), rp);
                PatchCore.Stub(asm);
                var offline = AssemblyDefinition.ReadAssembly(new MemoryStream(offlineDll), rp);
                PatchCore.Full(asm, offline, s => { });
                var ms = new MemoryStream();
                asm.Write(ms);
                patchedDll = ms.ToArray();
            }
            log(Ui.T("Spielcode gepatcht", "Game code patched"));

            // alte Signatur raus, DLLs, Launcher und Manifest rein (unkomprimiert, wie im Original)
            var result = new List<ZipEntryRaw>();
            foreach (var e in entries)
            {
                if (e.Name.StartsWith("META-INF/", StringComparison.Ordinal)) continue;
                if (e.Name == "AndroidManifest.xml")
                    result.Add(ZipEntryRaw.Stored(e.Name, AndroidPatch.Manifest(e.GetUncompressed()), e.Time, e.Date));
                else if (e.Name == Game.UnityLib)
                    result.Add(ZipEntryRaw.Stored(e.Name, AndroidPatch.UnityLibrary(e.GetUncompressed()), e.Time, e.Date));
                else if (e.Name == "classes.dex")
                {
                    result.Add(e);
                    result.Add(ZipEntryRaw.Stored("classes2.dex", Resource("launcher.dex"), e.Time, e.Date));
                }
                else if (e.Name == Game.GameDll)
                {
                    result.Add(ZipEntryRaw.Stored(Game.GameDll, patchedDll, e.Time, e.Date));
                    result.Add(ZipEntryRaw.Stored(Game.OfflineDll, offlineDll, e.Time, e.Date));
                }
                else result.Add(e);
            }

            var (cert, key) = ApkSigner.LoadKey(Resource("signing.p12"), "warriors");
            byte[] apk = ApkSigner.Sign(result, cert, key);
            log(Ui.T("APK signiert", "APK signed"));
            return apk;
        }

        static byte[] Resource(string name)
        {
            using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(name)
                          ?? throw new InvalidOperationException("Ressource fehlt: " + name);
            var ms = new MemoryStream();
            s.CopyTo(ms);
            return ms.ToArray();
        }

        // Löst Referenzen (UnityEngine, mscorlib, ...) direkt aus der APK auf.
        sealed class ApkAssemblyResolver : IAssemblyResolver
        {
            readonly List<ZipEntryRaw> _entries;
            readonly Dictionary<string, AssemblyDefinition> _cache = new Dictionary<string, AssemblyDefinition>();

            public ApkAssemblyResolver(List<ZipEntryRaw> entries) { _entries = entries; }

            public AssemblyDefinition Resolve(AssemblyNameReference name) =>
                Resolve(name, new ReaderParameters { AssemblyResolver = this, InMemory = true });

            public AssemblyDefinition Resolve(AssemblyNameReference name, ReaderParameters parameters)
            {
                if (_cache.TryGetValue(name.Name, out var cached)) return cached;
                var e = _entries.FirstOrDefault(x => x.Name == Game.ManagedDir + name.Name + ".dll");
                if (e == null) throw new AssemblyResolutionException(name);
                var asm = AssemblyDefinition.ReadAssembly(new MemoryStream(e.GetUncompressed()),
                    new ReaderParameters { AssemblyResolver = this, InMemory = true });
                _cache[name.Name] = asm;
                return asm;
            }

            public void Dispose()
            {
                foreach (var a in _cache.Values) a.Dispose();
            }
        }
    }

    sealed class UserException : Exception
    {
        public UserException(string message) : base(message) { }
    }
}
