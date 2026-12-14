// WarriorsOffline: ersetzt die abgeschalteten Server von World of Warriors 1.13.1.
//
// Der gepatchte BaseHttpWebServiceRequest.InternalRequest() ruft OfflineServer.TryHandle(this)
// auf, bevor er eine echte HTTP-Verbindung aufbaut. Liefert TryHandle true, ist die Anfrage
// lokal beantwortet (per OfflineComplete) und es geht nichts ins Netz.
//
// Kompiliert gegen eine Stub-Version von Assembly-CSharp.dll (mit OfflineComplete) und gegen
// die Unity-4.6-Bibliotheken des Spiels (.NET 2.0/3.5-Profil).
using System;
using System.Collections.Generic;
using System.IO;
using JsonFx.Json;
using UnityEngine;

namespace WarriorsOffline
{
    public static class OfflineServer
    {
        // Fehlercodes aus ServiceReturnError
        internal const int ErrServerError = 1;
        internal const int ErrOther = 3;
        internal const int ErrIdentityOffline = 8;
        internal const int ErrPvpServiceUnavailable = 17;

        public static bool TryHandle(BaseHttpWebServiceRequest req)
        {
            string method = req.HttpMethod.ToString();
            string uri = req.Uri ?? string.Empty;
            string path = uri;
            string query = string.Empty;
            int q = uri.IndexOf('?');
            if (q >= 0)
            {
                path = uri.Substring(0, q);
                query = uri.Substring(q + 1);
            }

            Response resp;
            try
            {
                string body = req.DataString;
                if (string.IsNullOrEmpty(body) && req.DataObject != null)
                    body = JsonWriter.Serialize(req.DataObject);
                resp = Router.Route(method, req.ServiceHostUri ?? string.Empty, path, ParseQuery(query), body);
            }
            catch (Exception e)
            {
                Debug.LogError("[Offline] Fehler bei " + method + " " + uri + ": " + e);
                resp = Response.Fail(500, ErrServerError);
            }

            if (resp.Status >= 200 && resp.Status < 300)
                Debug.Log("[Offline] " + method + " " + uri + " -> " + resp.Status + " " + Truncate(resp.Body));
            else
                Debug.LogWarning("[Offline] " + method + " " + uri + " -> " + resp.Status);

            req.OfflineComplete(resp.Body ?? string.Empty, resp.Status, resp.Error);
            return true;
        }

        static Dictionary<string, string> ParseQuery(string query)
        {
            var d = new Dictionary<string, string>();
            foreach (string part in query.Split('&'))
            {
                if (part.Length == 0) continue;
                int eq = part.IndexOf('=');
                if (eq < 0) d[Uri.UnescapeDataString(part)] = string.Empty;
                else d[Uri.UnescapeDataString(part.Substring(0, eq))] = Uri.UnescapeDataString(part.Substring(eq + 1));
            }
            return d;
        }

        static string Truncate(string s)
        {
            if (s == null) return string.Empty;
            return s.Length <= 300 ? s : s.Substring(0, 300) + "...";
        }
    }

    public struct Response
    {
        public int Status;
        public string Body;
        public int Error;

        public static Response Json(object o)
        {
            return new Response { Status = 200, Body = JsonWriter.Serialize(o), Error = 0 };
        }

        public static Response Text(string s)
        {
            return new Response { Status = 200, Body = s, Error = 0 };
        }

        public static Response Fail(int status, int error)
        {
            return new Response { Status = status, Body = string.Empty, Error = error };
        }
    }

    // Kleiner Helfer, um JSON-Objekte als Dictionary zu bauen.
    public class J : Dictionary<string, object>
    {
        public J Add2(string k, object v)
        {
            this[k] = v;
            return this;
        }
    }

    internal static class Time
    {
        static readonly DateTime Epoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        public static long Ms(DateTime utc)
        {
            return (long)(utc - Epoch).TotalMilliseconds;
        }

        public static long NowMs
        {
            get { return Ms(DateTime.UtcNow); }
        }

        // Montag 00:00 UTC der aktuellen Woche
        public static DateTime WeekStartUtc(DateTime utc)
        {
            DateTime d = utc.Date;
            int diff = ((int)d.DayOfWeek + 6) % 7;
            return DateTime.SpecifyKind(d.AddDays(-diff), DateTimeKind.Utc);
        }

        public static int WeekNumber(DateTime utc)
        {
            return (int)((WeekStartUtc(utc) - new DateTime(2015, 1, 5, 0, 0, 0, DateTimeKind.Utc)).TotalDays / 7);
        }
    }
}
