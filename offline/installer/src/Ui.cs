using System;
using System.Globalization;

namespace WarriorsOfflinePatcher
{
    static class Ui
    {
        public static bool German = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "de"
                                    || (Environment.GetEnvironmentVariable("LANG") ?? "").StartsWith("de");
        public static bool AssumeYes;

        public static string T(string de, string en) => German ? de : en;

        public static void Step(string text) => Write(ConsoleColor.Cyan, "\n== " + text);
        public static void Info(string text) => Console.WriteLine("   " + text);
        public static void Ok(string text) => Write(ConsoleColor.Green, "   ✓ " + text);
        public static void Warn(string text) => Write(ConsoleColor.Yellow, "   ! " + text);
        public static void Error(string text) => Write(ConsoleColor.Red, "\n" + text);

        static void Write(ConsoleColor c, string text)
        {
            var old = Console.ForegroundColor;
            Console.ForegroundColor = c;
            Console.WriteLine(text);
            Console.ForegroundColor = old;
        }

        // Zwei Module pro Zeichen (obere/untere Haelfte), damit der Code in ein normales Fenster passt.
        // Farben ausdruecklich setzen: Kameras erwarten dunkel auf hell, auch im dunklen Terminal.
        public static void PrintQr(QrCode qr)
        {
            const int quiet = 3;
            ConsoleColor Color(int x, int y) =>
                x >= 0 && y >= 0 && x < qr.Size && y < qr.Size && qr[x, y] ? ConsoleColor.Black : ConsoleColor.White;
            for (int y = -quiet; y < qr.Size + quiet; y += 2)
            {
                Console.Write("   ");
                for (int x = -quiet; x < qr.Size + quiet; x++)
                {
                    Console.ForegroundColor = Color(x, y);
                    Console.BackgroundColor = Color(x, y + 1);
                    Console.Write('▀');
                }
                Console.ResetColor();
                Console.WriteLine();
            }
        }

        public static bool Ask(string question, bool defaultYes)
        {
            if (AssumeYes) return true;
            Console.Write("\n" + question + (defaultYes ? T(" [J/n] ", " [Y/n] ") : T(" [j/N] ", " [y/N] ")));
            var a = (Console.ReadLine() ?? "").Trim().ToLowerInvariant();
            if (a == "") return defaultYes;
            return a.StartsWith("j") || a.StartsWith("y");
        }

        public static string Prompt(string question)
        {
            Console.Write("\n" + question + "\n> ");
            return Console.ReadLine() ?? "";
        }

        public static void WaitEnter(string text)
        {
            Console.Write("\n" + text);
            Console.ReadLine();
        }

        // Per Drag & Drop eingefügte Pfade bereinigen ("...", '...', macOS-Escapes)
        public static string CleanPath(string raw)
        {
            var s = raw.Trim();
            if (s.Length >= 2 && (s[0] == '"' || s[0] == '\'') && s[s.Length - 1] == s[0]) s = s.Substring(1, s.Length - 2);
            else if (!OperatingSystem.IsWindows()) s = s.Replace("\\ ", " ").Replace("\\(", "(").Replace("\\)", ")").Replace("\\&", "&").Replace("\\'", "'");
            if (s.StartsWith("~/")) s = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) + s.Substring(1);
            return s;
        }
    }
}
