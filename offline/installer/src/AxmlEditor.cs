// Minimaler Editor fuer binaere AndroidManifest.xml (AXML).
// Fuegt <meta-data android:name="..." android:value="<float>"/> direkt unter <application> ein.
// Dafuer wird ein vorhandenes <meta-data>-Element kopiert (gleiche Attribut-Strings/Resource-IDs)
// und nur ein neuer String ans Ende des String-Pools gehaengt – bestehende Indizes bleiben gueltig.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace WarriorsOfflinePatcher
{
    static class AxmlEditor
    {
        const ushort XmlType = 0x0003, StringPoolType = 0x0001, StartElement = 0x0102, EndElement = 0x0103;
        const uint AttrName = 0x01010003, AttrValue = 0x01010024;
        const byte TypeString = 0x03, TypeFloat = 0x04;

        public static byte[] AddApplicationMetaData(byte[] axml, string name, float value)
        {
            if (U16(axml, 0) != XmlType) throw new InvalidDataException("Kein binaeres AndroidManifest.");
            int poolOff = U16(axml, 2);
            if (U16(axml, poolOff) != StringPoolType) throw new InvalidDataException("String-Pool fehlt.");
            var strings = ReadStrings(axml, poolOff);
            if (strings.Contains(name)) return axml; // schon vorhanden

            // Chunks nach dem String-Pool durchgehen
            int appStartEnd = -1, metaStart = -1;
            for (int p = poolOff + (int)U32(axml, poolOff + 4); p < axml.Length; p += (int)U32(axml, p + 4))
            {
                if (U16(axml, p) != StartElement) continue;
                string tag = Str(strings, U32(axml, p + 20));
                if (tag == "application" && appStartEnd < 0) appStartEnd = p + (int)U32(axml, p + 4);
                if (tag == "meta-data" && metaStart < 0) metaStart = p;
            }
            if (appStartEnd < 0 || metaStart < 0) throw new InvalidDataException("<application>/<meta-data> nicht gefunden.");

            // neues Start-Element aus der Vorlage
            int metaSize = (int)U32(axml, metaStart + 4);
            var start = axml.Skip(metaStart).Take(metaSize).ToArray();
            int attrStart = 16 + U16(start, 24);
            int attrSize = U16(start, 26), attrCount = U16(start, 28);
            uint newIndex = (uint)strings.Count;
            bool hasName = false, hasValue = false;
            for (int i = 0; i < attrCount; i++)
            {
                int a = attrStart + i * attrSize;
                uint resId = ResIdOf(axml, poolOff, U32(start, a + 4));
                if (resId == AttrName)
                {
                    W32(start, a + 8, newIndex);       // raw value
                    start[a + 15] = TypeString;
                    W32(start, a + 16, newIndex);
                    hasName = true;
                }
                else if (resId == AttrValue)
                {
                    W32(start, a + 8, 0xFFFFFFFF);
                    start[a + 15] = TypeFloat;
                    W32(start, a + 16, (uint)BitConverter.SingleToInt32Bits(value));
                    hasValue = true;
                }
            }
            if (!hasName || !hasValue || attrCount != 2) throw new InvalidDataException("Unerwartetes <meta-data>-Format.");

            // passendes End-Element (ns + name wie im Start-Element)
            var end = new byte[24];
            W16(end, 0, EndElement); W16(end, 2, 16); W32(end, 4, 24);
            W32(end, 8, U32(start, 8));             // Zeilennummer
            W32(end, 12, 0xFFFFFFFF);               // Kommentar
            W32(end, 16, U32(start, 16));           // ns
            W32(end, 20, U32(start, 20));           // name

            // String-Pool mit neuem String neu bauen
            byte[] pool = AppendString(axml, poolOff, name);
            int oldPoolSize = (int)U32(axml, poolOff + 4);

            var outp = new MemoryStream();
            outp.Write(axml, 0, poolOff);
            outp.Write(pool);
            outp.Write(axml, poolOff + oldPoolSize, appStartEnd - (poolOff + oldPoolSize));
            outp.Write(start);
            outp.Write(end);
            outp.Write(axml, appStartEnd, axml.Length - appStartEnd);
            var result = outp.ToArray();
            W32(result, 4, (uint)result.Length);
            return result;
        }

        static uint ResIdOf(byte[] axml, int poolOff, uint stringIndex)
        {
            // Resource-Map-Chunk (0x0180) folgt direkt auf den String-Pool
            int p = poolOff + (int)U32(axml, poolOff + 4);
            if (U16(axml, p) != 0x0180) return 0;
            int count = ((int)U32(axml, p + 4) - 8) / 4;
            return stringIndex < count ? U32(axml, p + 8 + (int)stringIndex * 4) : 0;
        }

        static List<string> ReadStrings(byte[] b, int pool)
        {
            int count = (int)U32(b, pool + 8);
            bool utf8 = (U32(b, pool + 16) & 0x100) != 0;
            int stringsStart = pool + (int)U32(b, pool + 20);
            var list = new List<string>(count);
            for (int i = 0; i < count; i++)
            {
                int p = stringsStart + (int)U32(b, pool + 28 + i * 4);
                if (utf8)
                {
                    p += (b[p] & 0x80) != 0 ? 2 : 1;               // Zeichenanzahl
                    int len = b[p] & 0x7F;
                    if ((b[p] & 0x80) != 0) { len = (len << 8) | b[p + 1]; p += 2; } else p += 1;
                    list.Add(Encoding.UTF8.GetString(b, p, len));
                }
                else
                {
                    int len = U16(b, p);
                    if ((len & 0x8000) != 0) { len = ((len & 0x7FFF) << 16) | U16(b, p + 2); p += 4; } else p += 2;
                    list.Add(Encoding.Unicode.GetString(b, p, len * 2));
                }
            }
            return list;
        }

        static byte[] AppendString(byte[] b, int pool, string s)
        {
            int headerSize = U16(b, pool + 2);
            int count = (int)U32(b, pool + 8);
            int styleCount = (int)U32(b, pool + 12);
            uint flags = U32(b, pool + 16);
            int stringsStart = (int)U32(b, pool + 20);
            int stylesStart = (int)U32(b, pool + 24);
            int size = (int)U32(b, pool + 4);
            if (styleCount != 0 || stylesStart != 0) throw new InvalidDataException("String-Pool mit Styles wird nicht unterstuetzt.");
            bool utf8 = (flags & 0x100) != 0;

            // Stringdaten ohne Padding am Ende
            byte[] data = b.Skip(pool + stringsStart).Take(size - stringsStart).ToArray();
            int dataLen = data.Length;
            while (dataLen > 0 && data[dataLen - 1] == 0 && IsPadding(b, pool, count, stringsStart, dataLen, utf8)) dataLen--;

            byte[] encoded;
            if (utf8)
            {
                var bytes = Encoding.UTF8.GetBytes(s);
                if (s.Length > 0x7F || bytes.Length > 0x7F) throw new InvalidDataException("String zu lang.");
                encoded = new[] { (byte)s.Length, (byte)bytes.Length }.Concat(bytes).Concat(new byte[] { 0 }).ToArray();
            }
            else
            {
                encoded = BitConverter.GetBytes((ushort)s.Length).Concat(Encoding.Unicode.GetBytes(s)).Concat(new byte[] { 0, 0 }).ToArray();
            }

            var ms = new MemoryStream();
            ms.Write(b, pool, headerSize);
            ms.Write(b, pool + 28, count * 4);
            ms.Write(BitConverter.GetBytes((uint)dataLen));
            int newStringsStart = (int)ms.Length;
            ms.Write(data, 0, dataLen);
            ms.Write(encoded);
            while (ms.Length % 4 != 0) ms.WriteByte(0);
            var r = ms.ToArray();
            W32(r, 4, (uint)r.Length);
            W32(r, 8, (uint)(count + 1));
            W32(r, 20, (uint)newStringsStart);
            return r;
        }

        // Nullbytes am Ende gehoeren nur dann zum Padding, wenn sie hinter dem letzten String liegen.
        static bool IsPadding(byte[] b, int pool, int count, int stringsStart, int dataLen, bool utf8)
        {
            int lastEnd = 0;
            for (int i = 0; i < count; i++)
            {
                int off = (int)U32(b, pool + 28 + i * 4);
                int p = pool + stringsStart + off, end;
                if (utf8)
                {
                    int q = p + ((b[p] & 0x80) != 0 ? 2 : 1);
                    int len = b[q] & 0x7F;
                    if ((b[q] & 0x80) != 0) { len = (len << 8) | b[q + 1]; q += 2; } else q += 1;
                    end = q + len + 1;
                }
                else
                {
                    int len = U16(b, p), q = p + 2;
                    if ((len & 0x8000) != 0) { len = ((len & 0x7FFF) << 16) | U16(b, p + 2); q += 2; }
                    end = q + len * 2 + 2;
                }
                lastEnd = Math.Max(lastEnd, end - (pool + stringsStart));
            }
            return dataLen > lastEnd;
        }

        static string Str(List<string> s, uint i) => i < s.Count ? s[(int)i] : null;
        static ushort U16(byte[] b, int o) => BitConverter.ToUInt16(b, o);
        static uint U32(byte[] b, int o) => BitConverter.ToUInt32(b, o);
        static void W16(byte[] b, int o, ushort v) => BitConverter.GetBytes(v).CopyTo(b, o);
        static void W32(byte[] b, int o, uint v) => BitConverter.GetBytes(v).CopyTo(b, o);
    }
}
