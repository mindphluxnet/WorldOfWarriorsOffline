using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;

namespace WarriorsOfflinePatcher
{
    sealed class Adb
    {
        public readonly string Exe;
        public string Serial;

        Adb(string exe) { Exe = exe; }

        static string ExeName => OperatingSystem.IsWindows() ? "adb.exe" : "adb";
        static string CacheDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WarriorsOfflinePatcher");

        // Sucht adb, lädt es bei Bedarf (nach Rückfrage) von Google herunter.
        public static Adb Obtain()
        {
            var found = Find();
            if (found != null) return new Adb(found);

            Ui.Warn(Ui.T("adb (Android Platform Tools) wurde nicht gefunden.", "adb (Android Platform Tools) was not found."));
            if (!Ui.Ask(Ui.T("Die offiziellen Platform Tools jetzt von Google herunterladen (ca. 7 MB)?",
                             "Download the official Platform Tools from Google now (about 7 MB)?"), true))
                throw new UserException(Ui.T("Ohne adb ist keine automatische Installation möglich.",
                                             "Automatic installation is not possible without adb."));
            return new Adb(Download());
        }

        static string Find()
        {
            var candidates = new List<string>();
            var env = Environment.GetEnvironmentVariable("ADB");
            if (!string.IsNullOrEmpty(env)) candidates.Add(env);
            candidates.Add(Path.Combine(AppContext.BaseDirectory, "platform-tools", ExeName));
            candidates.Add(Path.Combine(AppContext.BaseDirectory, ExeName));
            candidates.Add(Path.Combine(CacheDir, "platform-tools", ExeName));
            foreach (var dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator))
                if (dir.Length > 0) candidates.Add(Path.Combine(dir, ExeName));
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            foreach (var sdk in new[]
            {
                Environment.GetEnvironmentVariable("ANDROID_HOME"),
                Environment.GetEnvironmentVariable("ANDROID_SDK_ROOT"),
                Path.Combine(home, "Library", "Android", "sdk"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Android", "Sdk"),
                Path.Combine(home, "Android", "Sdk"),
            })
                if (!string.IsNullOrEmpty(sdk)) candidates.Add(Path.Combine(sdk, "platform-tools", ExeName));
            return candidates.FirstOrDefault(File.Exists);
        }

        static string Download()
        {
            string os = OperatingSystem.IsWindows() ? "windows" : OperatingSystem.IsMacOS() ? "darwin" : "linux";
            string url = "https://dl.google.com/android/repository/platform-tools-latest-" + os + ".zip";
            Directory.CreateDirectory(CacheDir);
            string zip = Path.Combine(CacheDir, "platform-tools.zip");
            Ui.Info(url);
            using (var http = new HttpClient { Timeout = TimeSpan.FromMinutes(5) })
            using (var resp = http.GetAsync(url).GetAwaiter().GetResult())
            {
                resp.EnsureSuccessStatusCode();
                using var fs = File.Create(zip);
                resp.Content.CopyToAsync(fs).GetAwaiter().GetResult();
            }
            var target = Path.Combine(CacheDir, "platform-tools");
            if (Directory.Exists(target)) Directory.Delete(target, true);
            ZipFile.ExtractToDirectory(zip, CacheDir);
            File.Delete(zip);
            var exe = Path.Combine(target, ExeName);
            if (!OperatingSystem.IsWindows())
                File.SetUnixFileMode(exe, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute |
                                          UnixFileMode.GroupRead | UnixFileMode.GroupExecute | UnixFileMode.OtherRead | UnixFileMode.OtherExecute);
            Ui.Ok(Ui.T("Platform Tools installiert", "Platform Tools installed"));
            return exe;
        }

        ProcessStartInfo Psi(IEnumerable<string> args, bool redirect)
        {
            var psi = new ProcessStartInfo(Exe) { UseShellExecute = false, RedirectStandardOutput = redirect, RedirectStandardError = redirect };
            if (Serial != null) { psi.ArgumentList.Add("-s"); psi.ArgumentList.Add(Serial); }
            foreach (var a in args) psi.ArgumentList.Add(a);
            return psi;
        }

        public (int code, string output) Run(params string[] args)
        {
            using var p = Process.Start(Psi(args, true));
            var stdout = p.StandardOutput.ReadToEndAsync();
            var stderr = p.StandardError.ReadToEndAsync();
            p.WaitForExit();
            return (p.ExitCode, (stdout.Result + stderr.Result).Trim());
        }

        // Ausgabe direkt in die Konsole (z. B. Fortschritt bei grossen Uploads)
        public int RunVisible(params string[] args)
        {
            using var p = Process.Start(Psi(args, false));
            p.WaitForExit();
            return p.ExitCode;
        }

        public string Shell(string command) => Run("shell", command).output;

        public List<(string serial, string state, string model)> Devices()
        {
            var (_, output) = Run("devices", "-l");
            var list = new List<(string, string, string)>();
            foreach (var line in output.Split('\n').Skip(1))
            {
                var parts = line.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length < 2) continue;
                var model = parts.FirstOrDefault(x => x.StartsWith("model:"))?.Substring(6).Replace('_', ' ') ?? parts[0];
                list.Add((parts[0], parts[1], model));
            }
            return list;
        }
    }
}
