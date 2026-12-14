using System;
using System.Collections.Generic;
using System.IO;
using JsonFx.Json;
using UnityEngine;

namespace WarriorsOffline
{
    internal static class Router
    {
        public static Response Route(string method, string host, string path, Dictionary<string, string> query, string body)
        {
            string p = path.TrimEnd('/');
            if (p.Length == 0) p = "/";

            // --- Fremde Hosts: Analytics, A/B-Konfiguration, Ruhmeshalle -------------------
            if (p.StartsWith("/games/") || p == "/analytics") return Response.Text(string.Empty);
            if (p.StartsWith("/abquery/")) return Response.Fail(404, OfflineServer.ErrOther);
            if (!IsGameHost(host) && p.EndsWith(".json")) return GodHall.FameData();

            // --- Verbindungstest ---------------------------------------------------------
            if (p == "/battle-braves/check") return Response.Text("OK " + Time.NowMs);

            // --- Identitaet --------------------------------------------------------------
            if (p == "/warriors/register" && method == "POST") return Accounts.Register();
            if (p == "/battle-braves/login" && method == "POST") return Accounts.Login(body);
            if (p == "/warriors/users/upgrade") return Response.Fail(503, OfflineServer.ErrOther); // Facebook gibt es nicht mehr
            if (p == "/warriors/devices") return Response.Text("{}");
            if (p == "/warriors/users/avatar") return Accounts.Avatar(method, body);
            if (p == "/warriors/users/vip") return Response.Json(new J().Add2("vipLevel", 0).Add2("vipPoints", 0));
            if (p == "/warriors/user-activity") return Response.Text("[]");

            // --- Spielstand --------------------------------------------------------------
            if (p == "/warriors/save-game" || p == "/battle-braves/save-game")
                return method == "GET" ? SaveSync.Get() : SaveSync.Post(body);

            // --- Gacha / Kriegersteine ---------------------------------------------------
            if (p == "/warriors/gacha/config") return Gacha.Config();
            if (p.StartsWith("/warriors/gacha/")) return Gacha.Reward(p.Substring("/warriors/gacha/".Length));
            if (p == "/warriors/stones") return Response.Json(new J().Add2("warrior_stones", Gacha.Stones));

            // --- Goetterhalle ------------------------------------------------------------
            if (p == "/warriors/godbattles/current") return GodHall.Season(0);
            if (p == "/warriors/godbattles/next") return GodHall.Season(1);
            if (p == "/warriors/godbattles/leaderboard")
                return method == "POST" ? GodHall.SubmitScore(body) : GodHall.Leaderboard(query);
            if (p == "/warriors/godpromotion/config") return Response.Json(new J().Add2("warriors_required_for_promotion", GodHall.WarriorsRequiredForPromotion));
            if (p == "/warriors/godpromotion" && method == "POST") return Response.Json(new J().Add2("god_promotion_receipt_id", State.NewId()));

            // --- Taegliche Belohnung -----------------------------------------------------
            if (p == "/warriors/dailyreward/status") return DailyReward.Status();
            if (p.StartsWith("/warriors/dailyreward/card/")) return DailyReward.Card(p.Substring("/warriors/dailyreward/card/".Length));
            if (p == "/warriors/dailyreward/claimnext") return DailyReward.ClaimNext();
            if (p == "/warriors/dailyreward/replay") return Response.Text("{}");

            // --- Shop & Verbrauchsgueter -------------------------------------------------
            if (p.StartsWith("/warriors/shop/purchase/")) return Response.Text("OK");
            if (p.StartsWith("/warriors/metagame/xppotion")) return Response.Text("OK");

            // --- Nachrichten / Freunde ---------------------------------------------------
            if (p == "/warriors/messages") return method == "GET" ? Pvp.Messages() : Response.Text("{}");
            if (p.StartsWith("/warriors/messages/")) return Pvp.MarkRead(p.Substring("/warriors/messages/".Length));
            if (p.StartsWith("/warriors/friends")) return Response.Text("[]");

            // --- PvP-Arena ---------------------------------------------------------------
            if (p == "/warriors/pvp/stamina/config") return PvpStamina.Config();
            if (p == "/warriors/pvp/stamina/refill") return PvpStamina.Refill();
            if (p == "/warriors/pvp/stamina") return PvpStamina.Status(false);
            if (p == "/warriors/pvp/season/metadata") return Pvp.SeasonMetadata();
            if (p == "/battle-braves/leaderboard/pvp/metadata") return Pvp.LeaderboardMetadata();
            if (p == "/battle-braves/leaderboard/PVPAllTime") return Pvp.AllTime(query);
            if (p == "/warriors/pvp/connect") return Pvp.Connect();
            if (p == "/warriors/pvp/player") return Pvp.Player(body);
            if (p == "/warriors/pvp/match") return Pvp.Match(body);
            if (p == "/warriors/pvp/cycle") return Pvp.Cycle(body);
            if (p == "/warriors/pvp/resolve") return Pvp.Resolve(body);
            if (p == "/warriors/pvp/vitality") return Pvp.VitalityResponse();
            if (p == "/warriors/pvp/revitalize") return Pvp.Revitalize(body);
            if (p == "/warriors/pvp/leaderboard/summary") return Pvp.LeaderboardSummary(body);

            // --- Noch nicht nachgebaut ---------------------------------------------------
            Debug.LogWarning("[Offline] Kein Handler fuer " + method + " " + host + path);
            return Response.Fail(503, OfflineServer.ErrPvpServiceUnavailable);
        }

        static bool IsGameHost(string host)
        {
            return host.Contains("warriors") || host.Contains("battle") || host.Contains("localhost") || host.Length == 0;
        }
    }

    internal static class Accounts
    {
        static void Ensure()
        {
            var s = State.Data;
            bool changed = false;
            if (string.IsNullOrEmpty(s.GameUserId)) { s.GameUserId = "offline-" + State.NewId().Substring(0, 8); changed = true; }
            if (string.IsNullOrEmpty(s.AnonymousUserId)) { s.AnonymousUserId = State.NewId(); changed = true; }
            if (string.IsNullOrEmpty(s.SessionToken)) { s.SessionToken = State.NewId(); changed = true; }
            if (changed) State.Save();
        }

        public static Response Register()
        {
            Ensure();
            var s = State.Data;
            return Response.Json(new J().Add2("gameUserID", s.GameUserId).Add2("sessionToken", s.SessionToken).Add2("AUID", s.AnonymousUserId));
        }

        public static Response Login(string body)
        {
            Ensure();
            var s = State.Data;
            return Response.Json(new J().Add2("gameUserID", s.GameUserId).Add2("sessionToken", s.SessionToken).Add2("deviceTokenHash", string.Empty));
        }

        public static Response Avatar(string method, string body)
        {
            if (method == "POST")
            {
                var d = JsonReader.Deserialize<Dictionary<string, object>>(body ?? "{}");
                object v;
                if (d != null && d.TryGetValue("avatar_id", out v) && v != null)
                {
                    State.Data.AvatarId = v.ToString();
                    State.Save();
                }
                return Response.Text("{}");
            }
            return Response.Json(new J().Add2("avatar_id", State.Data.AvatarId));
        }
    }

    internal static class SaveSync
    {
        // Der Server meldet nie einen eigenen Spielstand. Damit gilt laut Identity.HandleServerData
        // immer der Stand auf dem Geraet ("Writing local to server") und nichts wird ueberschrieben.
        public static Response Get()
        {
            return Response.Text("{}");
        }

        public static Response Post(string body)
        {
            string version = State.NewId();
            try
            {
                if (!string.IsNullOrEmpty(body))
                    File.WriteAllText(Path.Combine(Application.persistentDataPath, "OfflineServerSaveCopy.json"), body);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Offline] Konnte Spielstand-Kopie nicht schreiben: " + e.Message);
            }
            State.Data.LastSaveVersion = version;
            State.Save();
            return Response.Json(new J().Add2("_Version", version).Add2("_SyncFrequency", 300));
        }
    }
}
