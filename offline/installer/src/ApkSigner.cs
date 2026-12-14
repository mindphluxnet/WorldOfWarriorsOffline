// APK-Signatur in reinem C#: JAR-Signatur (v1) und APK Signature Scheme v2.
// Damit brauchen Spieler weder Java noch das Android SDK.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using System.Text;

namespace WarriorsOfflinePatcher
{
    static class ApkSigner
    {
        const uint AlgRsaPkcs1Sha256 = 0x0103;
        const uint V2BlockId = 0x7109871a;
        const string CreatedBy = "1.0 (WarriorsOfflinePatcher)";

        // entries darf keine Signaturdateien (META-INF/) mehr enthalten.
        public static byte[] Sign(List<ZipEntryRaw> entries, X509Certificate2 cert, RSA key)
        {
            ushort time = entries[0].Time, date = entries[0].Date;
            AddV1(entries, cert, key, time, date);
            return AddV2(ApkZip.Write(entries), cert, key);
        }

        // ---------- v1 (JAR) ----------

        static void AddV1(List<ZipEntryRaw> entries, X509Certificate2 cert, RSA key, ushort time, ushort date)
        {
            var manifest = new MemoryStream();
            Line(manifest, "Manifest-Version: 1.0");
            Line(manifest, "Created-By: " + CreatedBy);
            Crlf(manifest);

            var sf = new MemoryStream();
            var sfBody = new MemoryStream();
            // v1 mit SHA-1: läuft auf allen Android-Versionen (minSdk 9); neuere nutzen ohnehin v2.
            using (var sha = SHA1.Create())
            {
                foreach (var e in entries.Where(x => !x.IsDirectory))
                {
                    var section = new MemoryStream();
                    Line(section, "Name: " + e.Name);
                    Line(section, "SHA1-Digest: " + Convert.ToBase64String(sha.ComputeHash(e.GetUncompressed())));
                    Crlf(section);
                    var bytes = section.ToArray();
                    manifest.Write(bytes);

                    Line(sfBody, "Name: " + e.Name);
                    Line(sfBody, "SHA1-Digest: " + Convert.ToBase64String(sha.ComputeHash(bytes)));
                    Crlf(sfBody);
                }

                var manifestBytes = manifest.ToArray();
                Line(sf, "Signature-Version: 1.0");
                Line(sf, "Created-By: " + CreatedBy);
                Line(sf, "SHA1-Digest-Manifest: " + Convert.ToBase64String(sha.ComputeHash(manifestBytes)));
                Line(sf, "X-Android-APK-Signed: 2"); // Schutz gegen Entfernen der v2-Signatur
                Crlf(sf);
                sf.Write(sfBody.ToArray());

                var sfBytes = sf.ToArray();
                var cms = new SignedCms(new ContentInfo(sfBytes), detached: true);
                var signer = new CmsSigner(SubjectIdentifierType.IssuerAndSerialNumber, cert, key)
                {
                    DigestAlgorithm = new Oid("1.3.14.3.2.26"), // SHA-1
                    IncludeOption = X509IncludeOption.EndCertOnly,
                };
                cms.ComputeSignature(signer, silent: true);

                entries.Insert(0, ZipEntryRaw.Stored("META-INF/CERT.RSA", cms.Encode(), time, date));
                entries.Insert(0, ZipEntryRaw.Stored("META-INF/CERT.SF", sfBytes, time, date));
                entries.Insert(0, ZipEntryRaw.Stored("META-INF/MANIFEST.MF", manifestBytes, time, date));
            }
        }

        // Manifest-Zeilen: max. 72 Bytes, Fortsetzung mit führendem Leerzeichen
        static void Line(MemoryStream ms, string text)
        {
            var b = Encoding.UTF8.GetBytes(text);
            int pos = 0;
            bool first = true;
            do
            {
                int n = Math.Min(first ? 72 : 71, b.Length - pos);
                if (!first) ms.WriteByte((byte)' ');
                ms.Write(b, pos, n);
                Crlf(ms);
                pos += n;
                first = false;
            } while (pos < b.Length);
        }

        static void Crlf(MemoryStream ms) { ms.WriteByte(13); ms.WriteByte(10); }

        // ---------- v2 ----------

        static byte[] AddV2(byte[] zip, X509Certificate2 cert, RSA key)
        {
            int eocd = ApkZip.FindEocd(zip);
            int cdSize = (int)BitConverter.ToUInt32(zip, eocd + 12);
            int cdOffset = (int)BitConverter.ToUInt32(zip, eocd + 16);
            if (cdOffset + cdSize != eocd) throw new InvalidDataException("Unerwartetes ZIP-Layout.");

            byte[] digest = ChunkedSha256(zip, (0, cdOffset), (cdOffset, cdSize), (eocd, zip.Length - eocd));

            byte[] signedData = Concat(
                Lp(Lp(Concat(U32(AlgRsaPkcs1Sha256), Lp(digest)))), // digests
                Lp(Lp(cert.RawData)),                                // certificates
                Lp(Array.Empty<byte>()));                            // additional attributes

            byte[] signature = key.SignData(signedData, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            byte[] signer = Concat(
                Lp(signedData),
                Lp(Lp(Concat(U32(AlgRsaPkcs1Sha256), Lp(signature)))),
                Lp(key.ExportSubjectPublicKeyInfo()));
            byte[] value = Lp(Lp(signer));

            byte[] pair = Concat(U64((ulong)(4 + value.Length)), U32(V2BlockId), value);
            ulong blockSize = (ulong)(pair.Length + 8 + 16);
            byte[] block = Concat(U64(blockSize), pair, U64(blockSize), Encoding.ASCII.GetBytes("APK Sig Block 42"));

            var outp = new byte[zip.Length + block.Length];
            Buffer.BlockCopy(zip, 0, outp, 0, cdOffset);
            Buffer.BlockCopy(block, 0, outp, cdOffset, block.Length);
            Buffer.BlockCopy(zip, cdOffset, outp, cdOffset + block.Length, zip.Length - cdOffset);
            BitConverter.GetBytes((uint)(cdOffset + block.Length)).CopyTo(outp, eocd + block.Length + 16);
            return outp;
        }

        static byte[] ChunkedSha256(byte[] data, params (int off, int len)[] sections)
        {
            const int Chunk = 1024 * 1024;
            var chunkDigests = new MemoryStream();
            int count = 0;
            using (var sha = SHA256.Create())
            {
                foreach (var (off, len) in sections)
                {
                    for (int p = 0; p < len; p += Chunk)
                    {
                        int n = Math.Min(Chunk, len - p);
                        var buf = new byte[5 + n];
                        buf[0] = 0xa5;
                        BitConverter.GetBytes((uint)n).CopyTo(buf, 1);
                        Buffer.BlockCopy(data, off + p, buf, 5, n);
                        chunkDigests.Write(sha.ComputeHash(buf));
                        count++;
                    }
                }
                return sha.ComputeHash(Concat(new byte[] { 0x5a }, U32((uint)count), chunkDigests.ToArray()));
            }
        }

        static byte[] U32(uint v) => BitConverter.GetBytes(v);
        static byte[] U64(ulong v) => BitConverter.GetBytes(v);
        static byte[] Lp(byte[] b) => Concat(U32((uint)b.Length), b);
        static byte[] Concat(params byte[][] parts)
        {
            var r = new byte[parts.Sum(x => x.Length)];
            int p = 0;
            foreach (var x in parts) { Buffer.BlockCopy(x, 0, r, p, x.Length); p += x.Length; }
            return r;
        }

        // ---------- Schlüssel ----------

        public static (X509Certificate2 cert, RSA key) LoadKey(byte[] p12, string password)
        {
            X509Certificate2 cert = null;
            RSA key = null;
            var info = Pkcs12Info.Decode(p12, out _, skipCopy: true);
            foreach (var safe in info.AuthenticatedSafe)
            {
                if (safe.ConfidentialityMode == Pkcs12ConfidentialityMode.Password) safe.Decrypt(password);
                foreach (var bag in safe.GetBags())
                {
                    if (bag is Pkcs12CertBag cb && cert == null) cert = cb.GetCertificate();
                    else if (bag is Pkcs12ShroudedKeyBag kb && key == null)
                    {
                        key = RSA.Create();
                        key.ImportEncryptedPkcs8PrivateKey(password, kb.EncryptedPkcs8PrivateKey.Span, out _);
                    }
                }
            }
            if (cert == null || key == null) throw new InvalidDataException("Signaturschlüssel unvollständig.");
            return (cert, key);
        }
    }
}
