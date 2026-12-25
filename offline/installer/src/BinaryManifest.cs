// Minimaler Editor fuer das binaere AndroidManifest.xml (AXML): kann Zahlenwerte aendern sowie
// Attribute und Elemente ergaenzen. Mehr braucht ManifestPatch nicht.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace WarriorsOfflinePatcher
{
    sealed class AxmlAttribute
    {
        public int Ns = -1, Name, Raw = -1;
        public byte Type;
        public uint Data;
        public AxmlAttribute Clone() => (AxmlAttribute)MemberwiseClone();
    }

    // Start-/End-Element; andere Knoten (Namespaces) bleiben als Rohdaten in Body
    sealed class AxmlNode
    {
        public ushort Kind;
        public uint Line;
        public int Comment = -1, Ns = -1, Name = -1;
        public byte[] Body;
        public ushort IdIndex, ClassIndex, StyleIndex;
        public List<AxmlAttribute> Attributes = new List<AxmlAttribute>();
    }

    sealed class BinaryManifest
    {
        const ushort StringPool = 0x0001, XmlFile = 0x0003, ResourceMap = 0x0180;
        public const ushort StartNamespace = 0x0100, EndNamespace = 0x0101, StartElement = 0x0102, EndElement = 0x0103;
        public const byte TypeReference = 1, TypeString = 3, TypeFloat = 4, TypeInt = 0x10, TypeBool = 0x12;
        const string AndroidNs = "http://schemas.android.com/apk/res/android";

        readonly List<string> _strings = new List<string>();
        readonly List<uint> _resIds = new List<uint>(); // Ressourcen-IDs der ersten Strings (Attributnamen)
        public readonly List<AxmlNode> Nodes = new List<AxmlNode>();

        public BinaryManifest(byte[] d)
        {
            if (U16(d, 0) != XmlFile) throw new InvalidDataException("AndroidManifest.xml: kein AXML");
            for (int p = 8; p < d.Length;)
            {
                ushort kind = U16(d, p), header = U16(d, p + 2);
                int size = I32(d, p + 4);
                if (size < 8 || p + size > d.Length) throw new InvalidDataException("AndroidManifest.xml: defekter Block");
                if (kind == StringPool) ReadStrings(d, p);
                else if (kind == ResourceMap)
                    for (int i = p + header; i < p + size; i += 4) _resIds.Add((uint)I32(d, i));
                else Nodes.Add(ReadNode(d, p, kind, header, size));
                p += size;
            }
        }

        void ReadStrings(byte[] d, int p)
        {
            int count = I32(d, p + 8), start = p + I32(d, p + 20);
            bool utf8 = (I32(d, p + 16) & 0x100) != 0;
            if (I32(d, p + 12) != 0) throw new InvalidDataException("AndroidManifest.xml: Styles werden nicht unterstuetzt");
            for (int i = 0; i < count; i++)
            {
                int o = start + I32(d, p + 28 + i * 4);
                if (utf8)
                {
                    o += (d[o] & 0x80) != 0 ? 2 : 1; // Laenge in Zeichen
                    int len = d[o++];
                    if ((len & 0x80) != 0) len = ((len & 0x7f) << 8) | d[o++];
                    _strings.Add(Encoding.UTF8.GetString(d, o, len));
                }
                else
                {
                    int len = U16(d, o);
                    o += 2;
                    if ((len & 0x8000) != 0) { len = ((len & 0x7fff) << 16) | U16(d, o); o += 2; }
                    _strings.Add(Encoding.Unicode.GetString(d, o, len * 2));
                }
            }
        }

        static AxmlNode ReadNode(byte[] d, int p, ushort kind, int header, int size)
        {
            var n = new AxmlNode { Kind = kind, Line = (uint)I32(d, p + 8), Comment = I32(d, p + 12) };
            int b = p + header;
            if (kind == StartNamespace || kind == EndNamespace)
                n.Body = d.AsSpan(b, size - header).ToArray();
            else if (kind == StartElement || kind == EndElement)
            {
                n.Ns = I32(d, b);
                n.Name = I32(d, b + 4);
                if (kind == EndElement) return n;
                int attrStart = U16(d, b + 8), attrSize = U16(d, b + 10), attrCount = U16(d, b + 12);
                n.IdIndex = U16(d, b + 14);
                n.ClassIndex = U16(d, b + 16);
                n.StyleIndex = U16(d, b + 18);
                for (int i = 0, a = b + attrStart; i < attrCount; i++, a += attrSize)
                    n.Attributes.Add(new AxmlAttribute { Ns = I32(d, a), Name = I32(d, a + 4), Raw = I32(d, a + 8), Type = d[a + 15], Data = (uint)I32(d, a + 16) });
            }
            else throw new InvalidDataException("AndroidManifest.xml: unbekannter Block 0x" + kind.ToString("x"));
            return n;
        }

        // --- Bearbeiten ---

        public string NameOf(AxmlNode n) => _strings[n.Name];

        public AxmlAttribute Find(AxmlNode n, uint resId) =>
            n.Attributes.FirstOrDefault(a => a.Name < _resIds.Count && _resIds[a.Name] == resId);

        public string StringValue(AxmlNode n, uint resId)
        {
            var a = Find(n, resId);
            return a != null && a.Type == TypeString ? _strings[(int)a.Data] : null;
        }

        public int IndexOf(Func<AxmlNode, bool> match, int from = 0)
        {
            int i = Nodes.FindIndex(from, n => match(n));
            if (i < 0) throw new InvalidDataException("AndroidManifest.xml: erwartetes Element fehlt");
            return i;
        }

        public int EndOf(int start)
        {
            int depth = 0;
            for (int i = start; i < Nodes.Count; i++)
            {
                if (Nodes[i].Kind == StartElement) depth++;
                else if (Nodes[i].Kind == EndElement && --depth == 0) return i;
            }
            throw new InvalidDataException("AndroidManifest.xml: Element nicht geschlossen");
        }

        public AxmlNode Element(string name, bool end = false) =>
            new AxmlNode { Kind = end ? EndElement : StartElement, Name = StringIndex(name) };

        public void SetString(AxmlNode n, string attr, uint resId, string value)
        {
            int i = StringIndex(value);
            Set(n, attr, resId, TypeString, (uint)i, i);
        }

        public void Set(AxmlNode n, string attr, uint resId, byte type, uint data, int raw = -1)
        {
            var a = Find(n, resId);
            if (a == null)
            {
                int name = AttributeIndex(attr, resId); // kann Indizes verschieben, daher vor allem anderen
                a = new AxmlAttribute { Ns = StringIndex(AndroidNs), Name = name };
                n.Attributes.Add(a);
                if (type == TypeString) { raw = Shifted(raw); data = (uint)raw; }
                // Android erwartet die Attribute nach Ressourcen-ID sortiert, solche ohne ID am Ende
                n.Attributes = n.Attributes.OrderBy(x => x.Name < _resIds.Count ? _resIds[x.Name] : uint.MaxValue).ToList();
            }
            a.Type = type;
            a.Data = data;
            a.Raw = raw;
        }

        int _insertedAt = -1; // Position des in diesem Set() eingefuegten Attributnamens
        int Shifted(int i) => _insertedAt >= 0 && i >= _insertedAt ? i + 1 : i;

        int StringIndex(string s)
        {
            int i = _strings.FindIndex(_resIds.Count, x => x == s);
            if (i >= 0) return i;
            _strings.Add(s);
            return _strings.Count - 1;
        }

        // Attributnamen muessen im Bereich der Ressourcen-Tabelle liegen: ggf. dort einfuegen
        // und alle Verweise auf spaetere Strings um eins verschieben.
        int AttributeIndex(string name, uint resId)
        {
            _insertedAt = -1;
            int i = _resIds.IndexOf(resId);
            if (i >= 0) return i;
            int at = _resIds.Count;
            _strings.Insert(at, name);
            _resIds.Add(resId);
            _insertedAt = at;
            foreach (var n in Nodes) ShiftNode(n);
            return at;
        }

        void ShiftNode(AxmlNode n)
        {
            n.Comment = Shifted(n.Comment);
            n.Ns = Shifted(n.Ns);
            n.Name = Shifted(n.Name);
            if (n.Body != null)
                for (int o = 0; o < 8; o += 4) // Prefix und URI des Namespace
                    BitConverter.GetBytes(Shifted(I32(n.Body, o))).CopyTo(n.Body, o);
            foreach (var a in n.Attributes)
            {
                a.Ns = Shifted(a.Ns);
                a.Name = Shifted(a.Name);
                a.Raw = Shifted(a.Raw);
                if (a.Type == TypeString) a.Data = (uint)Shifted((int)a.Data);
            }
        }

        // --- Schreiben ---

        public byte[] ToArray()
        {
            var body = new MemoryStream();
            var w = new BinaryWriter(body);
            WriteStrings(w);
            w.Write(ResourceMap);
            w.Write((ushort)8);
            w.Write(8 + _resIds.Count * 4);
            foreach (var id in _resIds) w.Write(id);
            foreach (var n in Nodes) WriteNode(w, n);

            var result = new MemoryStream();
            w = new BinaryWriter(result);
            w.Write(XmlFile);
            w.Write((ushort)8);
            w.Write(8 + (int)body.Length);
            w.Write(body.ToArray());
            return result.ToArray();
        }

        void WriteStrings(BinaryWriter w)
        {
            var data = new MemoryStream();
            var s = new BinaryWriter(data);
            var offsets = new List<int>();
            foreach (var str in _strings)
            {
                if (str.Length > 0x7fff) throw new InvalidDataException("String zu lang");
                offsets.Add((int)data.Position);
                s.Write((ushort)str.Length);
                s.Write(Encoding.Unicode.GetBytes(str));
                s.Write((ushort)0);
            }
            while (data.Position % 4 != 0) s.Write((byte)0);
            int start = 28 + offsets.Count * 4;
            w.Write(StringPool);
            w.Write((ushort)28);
            w.Write(start + (int)data.Length);
            w.Write(offsets.Count);
            w.Write(0); // Styles
            w.Write(0); // Flags: UTF-16, unsortiert
            w.Write(start);
            w.Write(0);
            foreach (var o in offsets) w.Write(o);
            w.Write(data.ToArray());
        }

        static void WriteNode(BinaryWriter w, AxmlNode n)
        {
            int bodySize = n.Body != null ? n.Body.Length : n.Kind == StartElement ? 20 + n.Attributes.Count * 20 : 8;
            w.Write(n.Kind);
            w.Write((ushort)16);
            w.Write(16 + bodySize);
            w.Write(n.Line);
            w.Write(n.Comment);
            if (n.Body != null) { w.Write(n.Body); return; }
            w.Write(n.Ns);
            w.Write(n.Name);
            if (n.Kind == EndElement) return;
            w.Write((ushort)20);
            w.Write((ushort)20);
            w.Write((ushort)n.Attributes.Count);
            w.Write(n.IdIndex);
            w.Write(n.ClassIndex);
            w.Write(n.StyleIndex);
            foreach (var a in n.Attributes)
            {
                w.Write(a.Ns);
                w.Write(a.Name);
                w.Write(a.Raw);
                w.Write((ushort)8);
                w.Write((byte)0);
                w.Write(a.Type);
                w.Write(a.Data);
            }
        }

        static ushort U16(byte[] d, int o) => BitConverter.ToUInt16(d, o);
        static int I32(byte[] d, int o) => BitConverter.ToInt32(d, o);
    }
}
