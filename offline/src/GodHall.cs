using System;
using System.Collections.Generic;
using System.Linq;
using JsonFx.Json;
using UnityEngine;

namespace WarriorsOffline
{
    // Goetterhalle: jede Woche (Montag 00:00 UTC) startet eine neue Saison,
    // ein Eintritt ist alle IntervalMinutes moeglich.
    internal static class GodHall
    {
        public const int IntervalMinutes = 360;
        public const int WarriorsRequiredForPromotion = 5;

        static readonly string[] BotNames =
        {
            "Ragnar", "Kiyoshi", "Boudicca", "Spartakus", "Tomoe", "Sigrun", "Leonidas", "Mulan", "Brennus", "Hattori"
        };

        static string SeasonId(int week)
        {
            return "offline-season-" + week;
        }

        public static Response Season(int offsetWeeks)
        {
            DateTime start = Time.WeekStartUtc(DateTime.UtcNow).AddDays(7 * offsetWeeks);
            int week = Time.WeekNumber(start);
            GodHallFightData fight = SingletonAsset<GodHallFightAsset>.Instance._FightData;

            // Das Spiel schickt den Saisonkampf als JSON; die eingebaute Standardaufstellung wird
            // ueber JsonFx (mit den JsonName-Attributen des Spiels) serialisiert und wieder gelesen.
            object data = fight == null ? null : JsonReader.Deserialize(JsonWriter.Serialize(fight));

            var season = new J()
                .Add2("id", SeasonId(week))
                .Add2("name", "Offline-Saison " + (week + 1))
                .Add2("start_utc", Time.Ms(start))
                .Add2("end_utc", Time.Ms(start.AddDays(7)))
                .Add2("epoch_number", week + 1)
                .Add2("interval_minutes", IntervalMinutes)
                .Add2("data", data);
            return Response.Json(season);
        }

        public static Response SubmitScore(string body)
        {
            var d = JsonReader.Deserialize<Dictionary<string, object>>(body ?? "{}") ?? new Dictionary<string, object>();
            object inc, sid;
            int score = d.TryGetValue("score_increment", out inc) && inc != null ? Convert.ToInt32(inc) : 0;
            string seasonId = d.TryGetValue("season_id", out sid) && sid != null ? sid.ToString() : SeasonId(Time.WeekNumber(DateTime.UtcNow));
            int current;
            State.Data.GodHallScores.TryGetValue(seasonId, out current);
            State.Data.GodHallScores[seasonId] = current + score;
            State.Save();
            return Response.Text("{}");
        }

        public static Response Leaderboard(Dictionary<string, string> query)
        {
            int week = Time.WeekNumber(DateTime.UtcNow);
            string seasonId = SeasonId(week);
            int myScore;
            State.Data.GodHallScores.TryGetValue(seasonId, out myScore);

            int count = 10;
            string c;
            if (query.TryGetValue("count", out c)) int.TryParse(c, out count);

            // Computergegner mit festen Wochenpunkten, damit die Rangliste nicht leer ist.
            GodHallFightData fight = SingletonAsset<GodHallFightAsset>.Instance._FightData;
            int maxBattle = fight != null && fight._MaxScorePerBattle > 0 ? fight._MaxScorePerBattle : 1000;
            double minutesIn = (DateTime.UtcNow - Time.WeekStartUtc(DateTime.UtcNow)).TotalMinutes;
            int attemptsSoFar = (int)(minutesIn / IntervalMinutes) + 1;
            var rng = new System.Random(week * 31 + 7);

            var entries = new List<KeyValuePair<User, int>>();
            foreach (string name in BotNames)
            {
                // Jeder Gegner nutzt etwa die Haelfte seiner Eintritte und holt 30-90 % der Hoechstpunktzahl.
                float skill = 0.3f + (float)rng.NextDouble() * 0.6f;
                int bot = (int)(maxBattle * skill * attemptsSoFar * 0.5f);
                entries.Add(new KeyValuePair<User, int>(MakeUser(name, "bot-" + name), bot));
            }
            User me = MakeUser(PlayerStats.Instance.Username, Global.Identity.GameUserId);
            entries.Add(new KeyValuePair<User, int>(me, myScore));
            entries = entries.OrderByDescending(e => e.Value).ToList();

            int myRank = entries.FindIndex(e => e.Key == me) + 1;
            var window = entries.Take(Math.Max(1, count))
                .Select(e => (object)new J().Add2("user", e.Key).Add2("score", (double)e.Value)).ToList();

            var board = new J()
                .Add2("window", window)
                .Add2("myScore", new J().Add2("user", me).Add2("score", (double)myScore))
                .Add2("totalSize", entries.Count)
                .Add2("myRank", myRank);
            return Response.Json(board);
        }

        static User MakeUser(string name, string id)
        {
            return new User { username = name, userId = id, avatar_id = null, facebookId = null };
        }

        // Ruhmeshalle: vergangene Saisons, in denen der Spieler Punkte hatte.
        public static Response FameData()
        {
            int week = Time.WeekNumber(DateTime.UtcNow);
            var seasons = new List<object>();
            foreach (var kv in State.Data.GodHallScores.OrderByDescending(k => k.Key))
            {
                int w;
                if (!kv.Key.StartsWith("offline-season-") || !int.TryParse(kv.Key.Substring("offline-season-".Length), out w) || w >= week)
                    continue;
                DateTime start = new DateTime(2015, 1, 5, 0, 0, 0, DateTimeKind.Utc).AddDays(7 * w);
                seasons.Add(new J()
                    .Add2("_Banner", string.Empty)
                    .Add2("_Date", start.ToString("yyyy-MM-dd"))
                    .Add2("_SeasonNumber", w + 1)
                    .Add2("_Users", new List<object> { new J().Add2("_Name", PlayerStats.Instance.Username).Add2("_Score", kv.Value) }));
            }
            return Response.Json(new J().Add2("_Seasons", seasons));
        }
    }

    // Zugriff auf die globale Identity-Klasse des Spiels trotz gleichnamiger Typen.
    internal static class Global
    {
        public static class Identity
        {
            public static string GameUserId
            {
                get { return global::Identity.GameUserId; }
            }
        }
    }
}
