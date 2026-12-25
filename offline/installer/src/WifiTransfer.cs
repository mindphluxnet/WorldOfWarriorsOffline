// Installation ohne Kabel und adb: kleiner Webserver, von dem der Handy-Browser APK und OBB laedt.
// Der Server stammt aus acp-reborn (MIT); er liefert nur die beiden Dateien und eine Anleitungsseite
// unter einem zufaelligen Pfad aus, und nur solange der Patcher laeuft.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace WarriorsOfflinePatcher
{
    sealed class FileOffer
    {
        public readonly string Name, Path, ContentType;
        public readonly long Length;
        readonly List<long[]> _sent = new List<long[]>(); // je Uebertragung [Anfang, bisheriges Ende)

        public FileOffer(string name, string path, string contentType)
        {
            Name = name;
            Path = path;
            ContentType = contentType;
            Length = new FileInfo(path).Length;
        }

        public long[] Begin(long start)
        {
            var part = new[] { start, start };
            lock (_sent) _sent.Add(part);
            return part;
        }

        public void Advance(long[] part, int bytes) { lock (_sent) part[1] += bytes; }

        // Browser laden grosse Dateien in mehreren Teilen parallel oder setzen fort: jedes Byte nur einmal zaehlen.
        public long Sent
        {
            get
            {
                lock (_sent)
                {
                    long total = 0, end = 0;
                    foreach (var p in _sent.OrderBy(p => p[0]))
                    {
                        if (p[1] <= end) continue;
                        total += p[1] - Math.Max(p[0], end);
                        end = p[1];
                    }
                    return total;
                }
            }
        }

        public bool Completed => Sent >= Length;
    }

    sealed class WifiTransfer : IDisposable
    {
        readonly TcpListener _listener;
        readonly string _token;
        readonly byte[] _page;
        readonly IReadOnlyList<FileOffer> _files;

        int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

        public WifiTransfer(IReadOnlyList<FileOffer> files, string page)
        {
            _files = files;
            _page = Encoding.UTF8.GetBytes(page);
            const string chars = "abcdefghkmnpqrstuvwxyz23456789"; // ohne verwechselbare Zeichen, falls abgetippt
            _token = new string(Enumerable.Range(0, 4).Select(_ => chars[RandomNumberGenerator.GetInt32(chars.Length)]).ToArray());

            // fester Port, damit die Adresse aehnlich bleibt; sonst irgendein freier
            try
            {
                _listener = new TcpListener(IPAddress.Any, 47800);
                _listener.Start();
            }
            catch (SocketException)
            {
                _listener = new TcpListener(IPAddress.Any, 0);
                _listener.Start();
            }
            new Thread(AcceptLoop) { IsBackground = true }.Start();
        }

        // Adressen dieses Computers im lokalen Netz, die wahrscheinlichste zuerst.
        public List<string> Urls()
        {
            var list = new List<(int rank, string url)>();
            foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.OperationalStatus != OperationalStatus.Up || ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                var props = ni.GetIPProperties();
                bool hasGateway = props.GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork
                                                                  && !g.Address.Equals(IPAddress.Any));
                string desc = (ni.Description + " " + ni.Name).ToLowerInvariant();
                bool isVirtual = new[] { "virtual", "vmware", "hyper-v", "vpn", "tap", "wsl", "docker" }.Any(desc.Contains);
                foreach (var a in props.UnicastAddresses)
                {
                    if (a.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                    byte[] b = a.Address.GetAddressBytes();
                    if (!(b[0] == 10 || (b[0] == 172 && b[1] >= 16 && b[1] <= 31) || (b[0] == 192 && b[1] == 168))) continue;
                    list.Add(((hasGateway ? 0 : 2) + (isVirtual ? 1 : 0), $"http://{a.Address}:{Port}/{_token}/"));
                }
            }
            return list.OrderBy(x => x.rank).Select(x => x.url).Distinct().ToList();
        }

        void AcceptLoop()
        {
            while (true)
            {
                TcpClient client;
                try { client = _listener.AcceptTcpClient(); }
                catch (Exception e) when (e is SocketException || e is ObjectDisposedException || e is InvalidOperationException) { return; }
                new Thread(() => Serve(client)) { IsBackground = true }.Start();
            }
        }

        void Serve(TcpClient client)
        {
            using (client)
            {
                try
                {
                    client.ReceiveTimeout = 30000;
                    var s = client.GetStream();
                    string head = ReadHead(s);
                    if (head == null) return;
                    string[] lines = head.Split("\r\n");
                    string[] req = lines[0].Split(' ');
                    if (req.Length < 2 || (req[0] != "GET" && req[0] != "HEAD"))
                    {
                        Respond(s, "405 Method Not Allowed", "text/plain", Encoding.ASCII.GetBytes("405"), false);
                        return;
                    }
                    bool headOnly = req[0] == "HEAD";
                    string path = Uri.UnescapeDataString(req[1].Split('?')[0]);
                    string prefix = "/" + _token + "/";
                    var file = _files.FirstOrDefault(f => path == prefix + f.Name);
                    if (file != null)
                        SendFile(s, file, lines.Skip(1).FirstOrDefault(l => l.StartsWith("Range:", StringComparison.OrdinalIgnoreCase)), headOnly);
                    else if (path == prefix || path == "/" + _token)
                        Respond(s, "200 OK", "text/html; charset=utf-8", _page, headOnly);
                    else
                        Respond(s, "404 Not Found", "text/plain", Encoding.ASCII.GetBytes("404"), headOnly);
                }
                catch (Exception e) when (e is IOException || e is SocketException || e is ObjectDisposedException)
                {
                    // Handy ist weg; es kann mit einer Range-Anfrage fortsetzen
                }
            }
        }

        static string ReadHead(Stream s)
        {
            var buf = new List<byte>();
            while (buf.Count < 16384)
            {
                int b = s.ReadByte();
                if (b < 0) return null;
                buf.Add((byte)b);
                int n = buf.Count;
                if (n >= 4 && buf[n - 4] == '\r' && buf[n - 3] == '\n' && buf[n - 2] == '\r' && buf[n - 1] == '\n')
                    return Encoding.ASCII.GetString(buf.ToArray(), 0, n - 4);
            }
            return null;
        }

        static void Respond(Stream s, string status, string type, byte[] body, bool headOnly)
        {
            s.Write(Encoding.ASCII.GetBytes($"HTTP/1.1 {status}\r\nContent-Type: {type}\r\nContent-Length: {body.Length}\r\n"
                                            + "Cache-Control: no-store\r\nConnection: close\r\n\r\n"));
            if (!headOnly) s.Write(body);
        }

        static void SendFile(Stream s, FileOffer file, string rangeHeader, bool headOnly)
        {
            long start = 0, end = file.Length - 1;
            var m = Regex.Match(rangeHeader ?? "", @"bytes=(\d+)-(\d*)\s*$");
            bool partial = m.Success && long.TryParse(m.Groups[1].Value, out start);
            if (partial && long.TryParse(m.Groups[2].Value, out long last)) end = Math.Min(end, last);
            if (start > end)
            {
                s.Write(Encoding.ASCII.GetBytes($"HTTP/1.1 416 Range Not Satisfiable\r\nContent-Range: bytes */{file.Length}\r\n"
                                                + "Content-Length: 0\r\nConnection: close\r\n\r\n"));
                return;
            }
            s.Write(Encoding.ASCII.GetBytes((partial ? "HTTP/1.1 206 Partial Content\r\n" : "HTTP/1.1 200 OK\r\n")
                + $"Content-Type: {file.ContentType}\r\nContent-Length: {end - start + 1}\r\n"
                + (partial ? $"Content-Range: bytes {start}-{end}/{file.Length}\r\n" : "")
                + $"Content-Disposition: attachment; filename=\"{file.Name}\"\r\nAccept-Ranges: bytes\r\nConnection: close\r\n\r\n"));
            if (headOnly) return;

            // Delete erlauben: der Patcher raeumt die entpackte OBB auch weg, wenn noch ein Download laeuft
            using var f = new FileStream(file.Path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            f.Position = start;
            var buf = new byte[256 * 1024];
            var part = file.Begin(start);
            for (long left = end - start + 1; left > 0;)
            {
                int n = f.Read(buf, 0, (int)Math.Min(buf.Length, left));
                if (n <= 0) break;
                s.Write(buf, 0, n);
                left -= n;
                file.Advance(part, n);
            }
        }

        public void Dispose() => _listener.Stop();
    }
}
