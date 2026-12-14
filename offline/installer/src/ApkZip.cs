// Minimaler ZIP-Leser/-Schreiber für APKs: kopiert Einträge roh (ohne Neu-Komprimieren)
// und richtet unkomprimierte Einträge wie zipalign aus (4 Byte, .so auf 4096).
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace WarriorsOfflinePatcher
{
    sealed class ZipEntryRaw
    {
        public string Name;
        public byte[] NameBytes;
        public ushort VersionMadeBy, VersionNeeded, Flags, Method, Time, Date, InternalAttr;
        public uint Crc, CompressedSize, UncompressedSize, ExternalAttr;
        public ReadOnlyMemory<byte> Data; // so wie im Archiv gespeichert (ggf. komprimiert)

        public bool IsDirectory => Name.EndsWith("/");

        public byte[] GetUncompressed()
        {
            if (Method == 0) return Data.ToArray();
            if (Method != 8) throw new InvalidDataException("Unbekannte Kompression in " + Name);
            using var input = new MemoryStream(Data.ToArray());
            using var deflate = new DeflateStream(input, CompressionMode.Decompress);
            var output = new MemoryStream((int)UncompressedSize);
            deflate.CopyTo(output);
            return output.ToArray();
        }

        public static ZipEntryRaw Stored(string name, byte[] data, ushort time, ushort date)
        {
            return new ZipEntryRaw
            {
                Name = name,
                NameBytes = Encoding.UTF8.GetBytes(name),
                VersionMadeBy = 20,
                VersionNeeded = 10,
                Method = 0,
                Time = time,
                Date = date,
                Crc = Crc32.Compute(data),
                CompressedSize = (uint)data.Length,
                UncompressedSize = (uint)data.Length,
                Data = data,
            };
        }
    }

    static class ApkZip
    {
        const uint LocalSig = 0x04034b50, CentralSig = 0x02014b50, EocdSig = 0x06054b50;

        public static int FindEocd(byte[] zip)
        {
            for (int i = zip.Length - 22; i >= Math.Max(0, zip.Length - 22 - 65535); i--)
                if (BitConverter.ToUInt32(zip, i) == EocdSig) return i;
            throw new InvalidDataException("Keine gültige ZIP/APK-Datei (EOCD fehlt).");
        }

        public static List<ZipEntryRaw> Read(byte[] zip)
        {
            int eocd = FindEocd(zip);
            int count = BitConverter.ToUInt16(zip, eocd + 10);
            uint cdOffset = BitConverter.ToUInt32(zip, eocd + 16);
            if (cdOffset == 0xFFFFFFFF || count == 0xFFFF) throw new InvalidDataException("ZIP64 wird nicht unterstützt.");

            var list = new List<ZipEntryRaw>(count);
            int p = (int)cdOffset;
            for (int n = 0; n < count; n++)
            {
                if (BitConverter.ToUInt32(zip, p) != CentralSig) throw new InvalidDataException("Defektes Central Directory.");
                var e = new ZipEntryRaw
                {
                    VersionMadeBy = BitConverter.ToUInt16(zip, p + 4),
                    VersionNeeded = BitConverter.ToUInt16(zip, p + 6),
                    Flags = BitConverter.ToUInt16(zip, p + 8),
                    Method = BitConverter.ToUInt16(zip, p + 10),
                    Time = BitConverter.ToUInt16(zip, p + 12),
                    Date = BitConverter.ToUInt16(zip, p + 14),
                    Crc = BitConverter.ToUInt32(zip, p + 16),
                    CompressedSize = BitConverter.ToUInt32(zip, p + 20),
                    UncompressedSize = BitConverter.ToUInt32(zip, p + 24),
                    InternalAttr = BitConverter.ToUInt16(zip, p + 36),
                    ExternalAttr = BitConverter.ToUInt32(zip, p + 38),
                };
                int nameLen = BitConverter.ToUInt16(zip, p + 28);
                int extraLen = BitConverter.ToUInt16(zip, p + 30);
                int commentLen = BitConverter.ToUInt16(zip, p + 32);
                uint localOffset = BitConverter.ToUInt32(zip, p + 42);
                e.NameBytes = new byte[nameLen];
                Array.Copy(zip, p + 46, e.NameBytes, 0, nameLen);
                e.Name = Encoding.UTF8.GetString(e.NameBytes);

                int lp = (int)localOffset;
                if (BitConverter.ToUInt32(zip, lp) != LocalSig) throw new InvalidDataException("Defekter Local Header: " + e.Name);
                int dataStart = lp + 30 + BitConverter.ToUInt16(zip, lp + 26) + BitConverter.ToUInt16(zip, lp + 28);
                e.Data = new ReadOnlyMemory<byte>(zip, dataStart, (int)e.CompressedSize);

                list.Add(e);
                p += 46 + nameLen + extraLen + commentLen;
            }
            return list;
        }

        public static byte[] Write(IList<ZipEntryRaw> entries)
        {
            var ms = new MemoryStream();
            var w = new BinaryWriter(ms);
            var offsets = new long[entries.Count];

            for (int i = 0; i < entries.Count; i++)
            {
                var e = entries[i];
                offsets[i] = ms.Position;
                ushort flags = (ushort)(e.Flags & ~0x0008); // keine Data Descriptors

                // Ausrichtung über ein Extra-Feld (ID 0xd935, wie apksigner/zipalign)
                byte[] extra = Array.Empty<byte>();
                if (e.Method == 0)
                {
                    int align = e.Name.EndsWith(".so", StringComparison.Ordinal) ? 4096 : 4;
                    long dataPos = ms.Position + 30 + e.NameBytes.Length;
                    int pad = (int)((align - dataPos % align) % align);
                    if (pad > 0)
                    {
                        while (pad < 6) pad += align;
                        extra = new byte[pad];
                        BitConverter.GetBytes((ushort)0xd935).CopyTo(extra, 0);
                        BitConverter.GetBytes((ushort)(pad - 4)).CopyTo(extra, 2);
                        BitConverter.GetBytes((ushort)align).CopyTo(extra, 4);
                    }
                }

                w.Write(LocalSig);
                w.Write(e.VersionNeeded);
                w.Write(flags);
                w.Write(e.Method);
                w.Write(e.Time);
                w.Write(e.Date);
                w.Write(e.Crc);
                w.Write(e.CompressedSize);
                w.Write(e.UncompressedSize);
                w.Write((ushort)e.NameBytes.Length);
                w.Write((ushort)extra.Length);
                w.Write(e.NameBytes);
                w.Write(extra);
                w.Write(e.Data.Span);
            }

            long cdStart = ms.Position;
            for (int i = 0; i < entries.Count; i++)
            {
                var e = entries[i];
                w.Write(CentralSig);
                w.Write(e.VersionMadeBy);
                w.Write(e.VersionNeeded);
                w.Write((ushort)(e.Flags & ~0x0008));
                w.Write(e.Method);
                w.Write(e.Time);
                w.Write(e.Date);
                w.Write(e.Crc);
                w.Write(e.CompressedSize);
                w.Write(e.UncompressedSize);
                w.Write((ushort)e.NameBytes.Length);
                w.Write((ushort)0); // extra
                w.Write((ushort)0); // comment
                w.Write((ushort)0); // disk
                w.Write(e.InternalAttr);
                w.Write(e.ExternalAttr);
                w.Write((uint)offsets[i]);
                w.Write(e.NameBytes);
            }
            long cdEnd = ms.Position;

            w.Write(EocdSig);
            w.Write((ushort)0);
            w.Write((ushort)0);
            w.Write((ushort)entries.Count);
            w.Write((ushort)entries.Count);
            w.Write((uint)(cdEnd - cdStart));
            w.Write((uint)cdStart);
            w.Write((ushort)0);
            w.Flush();
            return ms.ToArray();
        }
    }

    static class Crc32
    {
        static readonly uint[] Table = Build();

        static uint[] Build()
        {
            var t = new uint[256];
            for (uint i = 0; i < 256; i++)
            {
                uint c = i;
                for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
                t[i] = c;
            }
            return t;
        }

        public static uint Compute(byte[] data)
        {
            uint c = 0xFFFFFFFFu;
            foreach (var b in data) c = Table[(c ^ b) & 0xFF] ^ (c >> 8);
            return c ^ 0xFFFFFFFFu;
        }
    }
}
