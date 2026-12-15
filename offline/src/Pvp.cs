using System;
using System.Collections.Generic;
using System.Linq;
using JsonFx.Json;
using UnityEngine;
using Net = MindCandy.Warriors.Pvp.NetworkModel;

namespace WarriorsOffline
{
    // PvP-Arena gegen Computergegner.
    // Im Original kaempfte man gegen die gespeicherte Verteidigungsmannschaft anderer Spieler,
    // gesteuert von der Spiel-KI. Hier erzeugt der Server Bot-Spieler mit Mannschaften,
    // die zur Staerke des eigenen Teams passen. Eine Saison dauert eine Woche (Mo 00:00 UTC).
    internal static class Pvp
    {
        // ------------------------------------------------------------ Einstellungen
        public const int PipSeconds = 360;              // 1 PvP-Energie alle 6 Minuten
        const int FatigueSeconds = 30 * 60;             // Krieger ruhen 30 min nach einem Kampf
        const int RevitalizeCost = 5;                   // Energie, um einen muden Krieger trotzdem einzusetzen
        const int TeamCompositionMultiplier = 150;
        const int BasePoints = 50;
        const int DifficultyPoints = 25;
        const int LossPoints = 20;
        const int RankFromWhichPointsCanBeLost = 11;    // Raenge 1-10 verlieren bei Niederlagen Punkte
        const int CrowdBonusPerSpecial = 5;
        const int CrowdBonusMax = 25;
        const int BotCount = 40;
        const int BotTopScore = 11000;

        // Hoechstpunktzahl je Rang (Index = Rangnummer), Rang 1 ist offen nach oben.
        static readonly int?[] RankMax =
        {
            null, null, 9200, 7600, 6200, 5000, 4000, 3200, 2500, 1900, 1400, 1000, 700, 450, 250, 100
        };
        const int LowestRank = 15;

        // Saisonbelohnung je Rang: Muenzen, rote Edelsteine, blaue Edelsteine
        static readonly int[,] RankPrizes =
        {
            { 0, 0, 0 },
            { 40000, 30, 300 }, { 30000, 20, 200 }, { 24000, 15, 150 }, { 20000, 12, 120 }, { 16000, 10, 100 },
            { 12000, 8, 80 }, { 10000, 6, 60 }, { 8000, 5, 50 }, { 6000, 4, 40 }, { 5000, 3, 30 },
            { 4000, 2, 20 }, { 3000, 1, 15 }, { 2000, 0, 10 }, { 1000, 0, 5 }, { 500, 0, 0 }
        };

        static readonly string[] BotNames =
        {
            "Ragnhild", "Torvald", "Isamu", "Eirik", "Brunhild", "Kenji", "Freya", "Olaf", "Akemi", "Gunnar",
            "Sigurd", "Yuki", "Bjarne", "Astrid", "Takeshi", "Hilda", "Leif", "Sakura", "Ulfric", "Ingrid",
            "Haruto", "Solveig", "Knut", "Aiko", "Thorin", "Valka", "Ryo", "Sven", "Mei", "Halvard",
            "Dagny", "Hiro", "Arne", "Rin", "Erland", "Saga", "Daichi", "Tove", "Ivar", "Hana"
        };

        // ------------------------------------------------------------ Saisons
        static int CurrentWeek
        {
            get { return Time.WeekNumber(DateTime.UtcNow); }
        }

        static DateTime WeekStart(int week)
        {
            return new DateTime(2015, 1, 5, 0, 0, 0, DateTimeKind.Utc).AddDays(7 * week);
        }

        static string WeekKey(int week)
        {
            return week.ToString();
        }

        static int SeasonPoints(int week)
        {
            int p;
            State.Data.PvpSeasonPoints.TryGetValue(WeekKey(week), out p);
            return p;
        }

        static double Clamp01(double v)
        {
            return v < 0.0 ? 0.0 : (v > 1.0 ? 1.0 : v);
        }

        static int RankFromPoints(int points)
        {
            for (int r = LowestRank; r >= 2; r--)
                if (points <= RankMax[r].Value) return r;
            return 1;
        }

        static List<object> Prizes(params object[] kv)
        {
            var list = new List<object>();
            for (int i = 0; i + 1 < kv.Length; i += 2)
            {
                if (kv[i + 1] is int && (int)kv[i + 1] <= 0) continue;
                list.Add(new J().Add2((string)kv[i], kv[i + 1]));
            }
            return list;
        }

        static List<object> RankPrizeList(int rank, int week)
        {
            var list = Prizes("Coins", RankPrizes[rank, 0], "RedGems", RankPrizes[rank, 1], "BlueGems", RankPrizes[rank, 2]);
            if (rank == 1)
            {
                string w = PrizeWarrior(week);
                if (w != null) list.Add(new J().Add2("Warrior", w));
            }
            return list;
        }

        static string PrizeWarrior(int week)
        {
            var pool = ArmyReference.Army._AllCollectibleWarriors
                .Where(w => w != null && w._Availability == CollectibleWarriorStats.eAvailability.Normal)
                .OrderByDescending(w => (int)w._GachaRarity).ToList();
            if (pool.Count == 0) return null;
            int best = (int)pool[0]._GachaRarity;
            var top = pool.Where(w => (int)w._GachaRarity == best).ToList();
            return top[new System.Random(week).Next(top.Count)].Id;
        }

        static J SeasonJson(int week, string state)
        {
            var schema = new List<object>();
            for (int r = 1; r <= LowestRank; r++)
                schema.Add(new J().Add2("rankNumber", r).Add2("maximumPoints", RankMax[r]).Add2("prizes", RankPrizeList(r, week)));
            return new J()
                .Add2("id", "offline-pvp-" + week)
                .Add2("startTime", Time.Ms(WeekStart(week)))
                .Add2("endTime", Time.Ms(WeekStart(week + 1)))
                .Add2("baseBannerURL", "file:///offline/")
                .Add2("banner", "none.png")
                .Add2("state", state)
                .Add2("rewardSchema", schema);
        }

        public static Response SeasonMetadata()
        {
            int week = CurrentWeek;
            return Response.Json(new List<object> { SeasonJson(week, "Started"), SeasonJson(week + 1, "Not Started") });
        }

        // Ranglisten-Preise der Wochenrangliste
        static List<object> LeaderboardTiers()
        {
            return new List<object>
            {
                new J().Add2("startRank", 1).Add2("rankCount", 1).Add2("prizes", Prizes("RedGems", 25, "BlueGems", 250)),
                new J().Add2("startRank", 2).Add2("rankCount", 2).Add2("prizes", Prizes("RedGems", 15, "BlueGems", 150)),
                new J().Add2("startRank", 4).Add2("rankCount", 7).Add2("prizes", Prizes("RedGems", 8, "BlueGems", 80)),
                new J().Add2("startRank", 11).Add2("rankCount", 15).Add2("prizes", Prizes("BlueGems", 50))
            };
        }

        static int LeaderboardPrizeTier(int place)
        {
            if (place == 1) return 0;
            if (place <= 3) return 1;
            if (place <= 10) return 2;
            if (place <= 25) return 3;
            return -1;
        }

        public static Response LeaderboardMetadata()
        {
            int week = CurrentWeek;
            var meta = new J()
                .Add2("id", "offline-pvp-lb-" + week)
                .Add2("startTime", Time.Ms(WeekStart(week)))
                .Add2("endTime", Time.Ms(WeekStart(week + 1)))
                .Add2("state", "Started")
                .Add2("rewardSchema", LeaderboardTiers());
            return Response.Json(new List<object> { meta });
        }

        // ------------------------------------------------------------ Bots
        class Bot
        {
            public int Index;
            public string Name;
            public string UserId;
            public int Points;
            public int Final;
            public int AllTime;
            public string AvatarWarrior;
        }

        static List<CollectibleWarriorStats> _pool;
        static List<CollectibleWarriorStats> Pool
        {
            get
            {
                if (_pool == null)
                {
                    _pool = ArmyReference.Army._AllCollectibleWarriors
                        .Where(w => w != null && !string.IsNullOrEmpty(w.Id)
                                    && w._Availability != CollectibleWarriorStats.eAvailability.ComingSoon)
                        .ToList();
                }
                return _pool;
            }
        }

        static List<Bot> Bots(int week)
        {
            var rng = new System.Random(week * 7919 + 13);
            double progress = Clamp01((DateTime.UtcNow - WeekStart(week)).TotalDays / 7.0);
            var bots = new List<Bot>();
            for (int i = 0; i < BotCount; i++)
            {
                double strength = Math.Pow(rng.NextDouble(), 1.6);
                int final = (int)(strength * BotTopScore);
                double pace = 0.8 + rng.NextDouble() * 0.4;   // manche spielen frueh in der Woche mehr
                double done = Clamp01(Math.Pow(progress, pace));
                var allRng = new System.Random(i * 104729 + 1);
                bots.Add(new Bot
                {
                    Index = i,
                    Name = BotNames[i % BotNames.Length],
                    UserId = "pvp-bot-" + i,
                    Final = final,
                    Points = (int)(final * done),
                    AllTime = 2000 + (int)(Math.Pow(allRng.NextDouble(), 1.3) * 60000),
                    AvatarWarrior = Pool.Count > 0 ? Pool[allRng.Next(Pool.Count)].Id : null
                });
            }
            return bots;
        }

        static string MyId
        {
            get { return Global.Identity.GameUserId; }
        }

        static string MyName
        {
            get { return global::PlayerStats.Instance.Username; }
        }

        // Rangliste der Woche: (UserId, Name, Punkte), absteigend sortiert
        static List<KeyValuePair<User, int>> Board(int week, bool final)
        {
            var list = new List<KeyValuePair<User, int>>();
            foreach (var b in Bots(week))
                list.Add(new KeyValuePair<User, int>(BotUser(b), final ? b.Final : b.Points));
            list.Add(new KeyValuePair<User, int>(MeUser(), SeasonPoints(week)));
            return list.OrderByDescending(e => e.Value).ToList();
        }

        static User BotUser(Bot b)
        {
            return new User
            {
                username = b.Name,
                userId = b.UserId,
                avatar_id = b.AvatarWarrior != null ? "warrior," + b.AvatarWarrior + ",0" : null
            };
        }

        static User MeUser()
        {
            return new User { username = MyName, userId = MyId, avatar_id = State.Data.AvatarId };
        }

        static int MyPlace(List<KeyValuePair<User, int>> board)
        {
            return board.FindIndex(e => e.Key.userId == MyId) + 1;
        }

        static object Entry(KeyValuePair<User, int> e)
        {
            return new J().Add2("user", e.Key).Add2("score", (double)e.Value);
        }

        // ------------------------------------------------------------ Profile
        static int Level
        {
            get { return Math.Max(1, (int)global::PlayerStats.Instance.PlayerLevel); }
        }

        static List<int> Thresholds(int count, int step)
        {
            var t = new List<int>();
            for (int i = 0; i < count; i++) t.Add(i == 0 ? 0 : step * i * (i + 1) / 2);
            return t;
        }

        // Freischalt-Schwellen: aus den Spieldaten, wenn dort sinnvolle Werte stehen, sonst eigene Formel.
        static List<int> FromItems(IEnumerable<PVPCustomisationItem> items, int fallbackCount, int step)
        {
            var values = new List<int>();
            try
            {
                if (items != null) values = items.Where(i => i != null).Select(i => i.ProgressionPointsRequiredToUnlock).ToList();
            }
            catch (Exception) { values = new List<int>(); }
            bool usable = false;
            for (int i = 1; i < values.Count; i++) if (values[i] > 0) usable = true;
            for (int i = 1; usable && i < values.Count; i++)
                if (values[i] < values[i - 1]) usable = false;
            if (usable)
            {
                values[0] = 0;
                return values;
            }
            return Thresholds(values.Count > 0 ? values.Count : fallbackCount, step);
        }

        static List<int> _arenaThresholds, _insigniaThresholds;

        static List<int> ArenaThresholds()
        {
            if (_arenaThresholds == null)
            {
                PVPCustomisationItem[] arenas = null;
                try { arenas = PVPCustomisationItems.Instance.Arenas; } catch (Exception) { }
                _arenaThresholds = FromItems(arenas, 19, 250);
                DumpConfig();
            }
            return _arenaThresholds;
        }

        static List<int> InsigniaThresholds()
        {
            if (_insigniaThresholds == null)
            {
                PVPCustomisationItem[] emblems = null;
                try { emblems = PVPCustomisationItems.Instance.Emblems; } catch (Exception) { }
                _insigniaThresholds = FromItems(emblems, 20, 150);
            }
            return _insigniaThresholds;
        }

        // Zur Kontrolle per adb: welche Schwellen tatsaechlich benutzt werden.
        static void DumpConfig()
        {
            try
            {
                var colors = new List<int>();
                try { colors = PVPCustomisationItems.Instance.ColorGroups.Select(g => g.ProgressionPointsRequiredToUnlock).ToList(); } catch (Exception) { }
                var info = new J()
                    .Add2("arenas", _arenaThresholds)
                    .Add2("insignia", InsigniaThresholds())
                    .Add2("colorGroups", colors)
                    .Add2("maxLevel", MaxLevel)
                    .Add2("globalLevelCap", ArmyReference.Army.GlobalLevelCap)
                    .Add2("warriorPool", Pool.Count);
                System.IO.File.WriteAllText(System.IO.Path.Combine(Application.persistentDataPath, "OfflinePvpConfig.json"), JsonWriter.Serialize(info));
            }
            catch (Exception) { }
        }

        static int LevelFor(List<int> thresholds, int points)
        {
            int level = 0;
            for (int i = 0; i < thresholds.Count; i++)
                if (points >= thresholds[i]) level = i;
            return level;
        }

        static Net.Progression Progression(int points)
        {
            return new Net.Progression
            {
                ProgressionPoints = points,
                ArenaLevel = LevelFor(ArenaThresholds(), points),
                InsigniaLevel = LevelFor(InsigniaThresholds(), points)
            };
        }

        static Net.Score Score(int points, int? position)
        {
            return new Net.Score { Points = points, Rank = RankFromPoints(points), Position = position };
        }

        static Net.PlayerProfile MyProfile()
        {
            int week = CurrentWeek;
            int points = SeasonPoints(week);
            int? emblem = null, color = null;
            try
            {
                var c = PVPSave.Instance.GetCustomisationData();
                if (c != null) { emblem = c._emblemId; color = c._colorId; }
            }
            catch (Exception) { }
            return new Net.PlayerProfile
            {
                UserId = MyId,
                DisplayName = MyName,
                AvatarId = State.Data.AvatarId,
                Level = Level,
                Score = Score(points, MyPlace(Board(week, false))),
                Progression = Progression(State.Data.PvpProgressionPoints),
                SelectedInsigniaId = emblem,
                SelectedArenaMaterialId = color
            };
        }

        static Net.PlayerProfile BotProfile(Bot b, int place)
        {
            var rng = new System.Random(b.Index * 31 + 5);
            int botProgress = b.AllTime;
            int? emblem = null, color = null;
            try
            {
                var emblems = PVPCustomisationItems.Instance.Emblems;
                if (emblems != null && emblems.Length > 0) emblem = rng.Next(emblems.Length);
                var groups = PVPCustomisationItems.Instance.ColorGroups;
                int colorCount = 0;
                if (groups != null) foreach (var g in groups) if (g != null && g.Colors != null) colorCount += g.Colors.Length;
                if (colorCount > 0) color = rng.Next(colorCount);
            }
            catch (Exception) { }
            return new Net.PlayerProfile
            {
                UserId = b.UserId,
                DisplayName = b.Name,
                AvatarId = b.AvatarWarrior != null ? "warrior," + b.AvatarWarrior + ",0" : null,
                Level = Math.Max(1, Level + rng.Next(-3, 4)),
                Score = Score(b.Points, place),
                Progression = Progression(botProgress),
                SelectedInsigniaId = emblem,
                SelectedArenaMaterialId = color
            };
        }

        // ------------------------------------------------------------ Endpunkte
        static T Read<T>(string body) where T : class
        {
            if (string.IsNullOrEmpty(body)) return null;
            try { return JsonReader.Deserialize<T>(body); }
            catch (Exception e)
            {
                Debug.LogWarning("[Offline] PvP-Anfrage nicht lesbar: " + e.Message);
                return null;
            }
        }

        public static Response Connect()
        {
            if (string.IsNullOrEmpty(State.Data.PvpToken))
            {
                State.Data.PvpToken = State.NewId();
                State.Save();
            }
            var config = new Net.DynamicConfig
            {
                SessionTTL = 3600,
                WarriorFatigueTime = FatigueSeconds,
                StaminaCostToRevitalize = RevitalizeCost,
                StaminaCycleCostThresholds = new List<Net.CycleCostThreshold>
                {
                    new Net.CycleCostThreshold { NumberOfCyclesSoFar = 0, StaminaCost = 0 },
                    new Net.CycleCostThreshold { NumberOfCyclesSoFar = 3, StaminaCost = 1 },
                    new Net.CycleCostThreshold { NumberOfCyclesSoFar = 6, StaminaCost = 2 }
                },
                StaminaPipRechargeTime = PipSeconds,
                ArenaThresholds = ArenaThresholds(),
                InsigniaThresholds = InsigniaThresholds(),
                TeamCompositionMultiplierForAttackerWin = TeamCompositionMultiplier,
                HighestRankAtWhichYouCantLosePoints = RankFromWhichPointsCanBeLost
            };
            return Response.Json(new Net.PvpConnectResponseDTO
            {
                PvpToken = State.Data.PvpToken,
                UsersOnline = 20 + new System.Random(DateTime.UtcNow.Hour).Next(30),
                DynamicConfig = config
            });
        }

        public static Response Player(string body)
        {
            var req = Read<Net.PvpPlayerRequestDTO>(body);
            string userId = req != null ? req.UserId : null;
            int week = CurrentWeek;

            if (!string.IsNullOrEmpty(userId) && userId.StartsWith("pvp-bot-"))
            {
                var board = Board(week, false);
                var bot = Bots(week).FirstOrDefault(b => b.UserId == userId);
                if (bot != null)
                {
                    int place = board.FindIndex(e => e.Key.userId == userId) + 1;
                    var rng = new System.Random(bot.Index * 17 + week);
                    return Response.Json(new Net.PvpPlayerResponseDTO
                    {
                        PlayerProfile = BotProfile(bot, place),
                        PlayerStats = new Net.PlayerStats
                        {
                            MapProgress = Math.Max(0, MapSaveGame.Instance.HighestMapUnlocked + rng.Next(-1, 2)),
                            CurrentDefenseTeam = MakeTeam(rng, TeamLevels(), 0f),
                            AttackingWins = 20 + rng.Next(300),
                            AttackingLosses = 10 + rng.Next(150),
                            DefendingWins = 10 + rng.Next(150),
                            DefendingLosses = 10 + rng.Next(150)
                        }
                    });
                }
            }

            List<Net.Warrior> defence = null;
            try { defence = PVPSave.Instance.GetDefenceTeam().Where(w => w != null).Select(w => PVPUtils.NetWarriorFromCollectibleWarrior(w)).ToList(); }
            catch (Exception) { }
            return Response.Json(new Net.PvpPlayerResponseDTO
            {
                PlayerProfile = MyProfile(),
                PlayerStats = new Net.PlayerStats
                {
                    MapProgress = MapSaveGame.Instance.HighestMapUnlocked,
                    CurrentDefenseTeam = defence ?? new List<Net.Warrior>(),
                    AttackingWins = State.Data.PvpAttackWins,
                    AttackingLosses = State.Data.PvpAttackLosses,
                    DefendingWins = 0,
                    DefendingLosses = 0
                }
            });
        }

        static List<int> TeamLevels()
        {
            var levels = State.Data.PvpTeamLevels;
            if (levels != null && levels.Count > 0) return levels;
            try
            {
                var best = WarriorCollectionSaveGame.Instance.GetWarriors()
                    .OrderByDescending(w => w._XpLevel).Take(3).Select(w => (int)w._XpLevel).ToList();
                if (best.Count > 0) return best;
            }
            catch (Exception) { }
            return new List<int> { 1, 1, 1 };
        }

        static int MaxLevel
        {
            get
            {
                int cap = WarriorRank.GetHighestPossibleLevel();
                return cap > 0 ? cap : 60;
            }
        }

        // Mannschaft eines Bots; levelShift > 0 macht sie staerker.
        static List<Net.Warrior> MakeTeam(System.Random rng, List<int> levels, float levelShift)
        {
            var team = new List<Net.Warrior>();
            var used = new HashSet<string>();
            int strengthLevels = Math.Max(1, global::PlayerStats.Instance.PlayerStatsSettings._WarriorSkillStrengthLevels);
            foreach (int baseLevel in levels)
            {
                CollectibleWarriorStats stats = null;
                for (int tries = 0; tries < 20 && Pool.Count > 0; tries++)
                {
                    var s = Pool[rng.Next(Pool.Count)];
                    if (used.Add(s.Id)) { stats = s; break; }
                }
                if (stats == null) continue;

                int level = Mathf.Clamp(baseLevel + Mathf.RoundToInt(levelShift) + rng.Next(-1, 2), 1, MaxLevel);
                int strength = Mathf.Clamp(1 + (int)((strengthLevels - 1) * (float)level / MaxLevel + rng.NextDouble()), 1, strengthLevels);

                var skills = new List<Net.Skill>();
                var ranks = ArmyReference.Army._WarriorRanks;
                int rankIndex = Math.Max(stats._WarriorRank, WarriorRank.GetRankForLevel(level));
                var choices = WarriorSkillTree.Instance._InitialChoices;
                for (int i = 1; i <= rankIndex && i < ranks.Length && skills.Count < 3; i++)
                {
                    if (ranks[i]._Reward != WarriorRank.EvolutionReward.WarriorSkill) continue;
                    if (choices == null || choices.Length == 0) break;
                    int idx = rng.Next(choices.Length);
                    skills.Add(new Net.Skill { ChoiceIndex = idx, Level = strength });
                    choices = choices[idx]._Branches;
                }

                team.Add(new Net.Warrior
                {
                    Id = stats.Id,
                    XpLevel = level,
                    Xp = 0,
                    Skills = new Net.Masteries
                    {
                        Primary = skills.Count > 0 ? skills[0] : null,
                        Secondary = skills.Count > 1 ? skills[1] : null,
                        Tertiary = skills.Count > 2 ? skills[2] : null
                    },
                    Trinkets = new List<Net.Trinket>()
                });
            }
            return team;
        }

        static int TeamBonus(List<int> levels)
        {
            int bonus = 0;
            int cap = Math.Max(2, ArmyReference.Army.GlobalLevelCap);
            foreach (int l in levels)
                bonus += (int)((float)l / (cap - 1) * TeamCompositionMultiplier / 3f);
            return bonus;
        }

        class Opponent
        {
            public string Guid;
            public Net.PlayerProfile Profile;
            public List<Net.Warrior> Team;
            public Net.PreFightReward Points;
            public float Difficulty;
        }

        static Opponent NewOpponent()
        {
            var s = State.Data;
            int week = CurrentWeek;
            var board = Board(week, false);
            var bots = Bots(week);
            int mine = SeasonPoints(week);
            var rng = new System.Random(Environment.TickCount ^ (s.PvpCycleCount * 7919));

            // Gegner mit aehnlicher Punktzahl, nicht zweimal hintereinander derselbe
            var near = bots.Where(b => b.Index != s.PvpMatchBot)
                .OrderBy(b => Math.Abs(b.Points - mine)).Take(8).ToList();
            var bot = near[rng.Next(near.Count)];
            int place = board.FindIndex(e => e.Key.userId == bot.UserId) + 1;

            List<int> levels = TeamLevels();
            float shift = (float)(rng.NextDouble() * 6.0 - 3.0);   // -3 .. +3 Stufen
            var team = MakeTeam(rng, levels, shift);

            float avgMine = 0f;
            foreach (int l in levels) avgMine += l;
            avgMine /= Math.Max(1, levels.Count);
            float avgTheirs = avgMine;
            if (team.Count > 0) { float sum = 0f; foreach (var w in team) sum += w.XpLevel; avgTheirs = sum / team.Count; }
            float difficulty = Mathf.Clamp((avgTheirs - avgMine) / 3f, -1f, 1f);

            var points = new Net.PreFightReward
            {
                Base = BasePoints,
                DifficultyModifier = Mathf.RoundToInt(difficulty * DifficultyPoints),
                TeamCompositionBonus = TeamBonus(levels),
                EventMultiplier = 1f
            };

            var opp = new Opponent
            {
                Guid = State.NewId(),
                Profile = BotProfile(bot, place),
                Team = team,
                Points = points,
                Difficulty = difficulty
            };
            s.PvpMatchGuid = opp.Guid;
            s.PvpMatchBot = bot.Index;
            s.PvpMatchPointsForWin = points.CalculatePotentialTotal();
            s.PvpMatchDifficultyModifier = points.DifficultyModifier;
            s.PvpMatchTeamBonus = points.TeamCompositionBonus;
            State.Save();
            return opp;
        }

        public static Response Match(string body)
        {
            var req = Read<Net.PvpMatchRequestDTO>(body);
            var s = State.Data;
            s.PvpCycleCount = 0;
            if (req != null && req.SupportingTeam != null && req.SupportingTeam.Count > 0)
            {
                s.PvpTeamLevels = req.SupportingTeam.Select(w => Math.Max(1, w.XpLevel)).ToList();
                // Wer mit Energie wiederbelebt wurde, ist nicht mehr muede.
                foreach (var w in req.SupportingTeam)
                    if (w != null && w.Id != null) s.PvpFatigue[w.Id] = Time.NowMs;
            }
            var o = NewOpponent();
            return Response.Json(new Net.PvpMatchResponseDTO
            {
                MatchGuid = o.Guid,
                Opponent = o.Profile,
                OpposingTeam = o.Team,
                PointsForWin = o.Points,
                RelativeDifficulty = o.Difficulty,
                MatchSessionId = req != null ? req.MatchSessionId : null
            });
        }

        public static Response Cycle(string body)
        {
            var req = Read<Net.PvpCycleRequestDTO>(body);
            State.Data.PvpCycleCount++;
            var o = NewOpponent();
            return Response.Json(new Net.PvpCycleResponseDTO
            {
                MatchGuid = o.Guid,
                Opponent = o.Profile,
                OpposingTeam = o.Team,
                CycleCount = State.Data.PvpCycleCount,
                PointsForWin = o.Points,
                RelativeDifficulty = o.Difficulty,
                MatchSessionId = req != null ? req.MatchSessionId : null
            });
        }

        public static Response Resolve(string body)
        {
            var req = Read<Net.PvpResolveRequestDTO>(body);
            var s = State.Data;
            int week = CurrentWeek;
            bool won = req != null && req.Result != null && req.Result.AttackerWon;

            var boardBefore = Board(week, false);
            int before = SeasonPoints(week);
            int placeBefore = MyPlace(boardBefore);
            int progressBefore = s.PvpProgressionPoints;

            int win = Math.Max(0, s.PvpMatchPointsForWin);
            int crowd = 0;
            if (won && req.Result != null)
                crowd = Math.Min(CrowdBonusMax, Math.Max(0, req.Result.AttackerCrowdSpecialCount) * CrowdBonusPerSpecial);

            int delta;
            if (won) delta = win + crowd;
            else delta = RankFromPoints(before) < RankFromWhichPointsCanBeLost ? -Math.Min(LossPoints, before) : 0;

            int after = Math.Max(0, before + delta);
            s.PvpSeasonPoints[WeekKey(week)] = after;
            if (delta > 0) s.PvpProgressionPoints += delta;
            if (won) s.PvpAttackWins++; else s.PvpAttackLosses++;

            // Eingesetzte Krieger ruhen sich aus.
            long rested = Time.NowMs + FatigueSeconds * 1000L;
            if (req != null && req.Result != null && req.Result.AttackingTeamEndState != null)
                foreach (var id in req.Result.AttackingTeamEndState.Keys)
                    s.PvpFatigue[id] = rested;

            s.PvpMatchGuid = null;
            State.Save();

            int placeAfter = MyPlace(Board(week, false));

            // Gegner (nur zur Anzeige)
            var bot = Bots(week).FirstOrDefault(b => b.Index == s.PvpMatchBot);
            int theirBefore = bot != null ? bot.Points : 0;
            int theirAfter = won ? Math.Max(0, theirBefore - LossPoints / 2) : theirBefore + win / 2;
            int theirPlace = bot != null ? boardBefore.FindIndex(e => e.Key.userId == bot.UserId) + 1 : 0;
            int theirProgress = bot != null ? bot.AllTime : 0;

            var myCalc = new Net.FinalFightReward
            {
                PreFightReward = won
                    ? new Net.PreFightReward { Base = win - s.PvpMatchDifficultyModifier - s.PvpMatchTeamBonus, DifficultyModifier = s.PvpMatchDifficultyModifier, TeamCompositionBonus = s.PvpMatchTeamBonus, EventMultiplier = 1f }
                    : new Net.PreFightReward { Base = 0, DifficultyModifier = 0, TeamCompositionBonus = 0, EventMultiplier = 1f },
                PostFightReward = new Net.PostFightReward { CrowdSpecialBonus = crowd }
            };
            var theirCalc = new Net.FinalFightReward
            {
                PreFightReward = new Net.PreFightReward { EventMultiplier = 1f },
                PostFightReward = new Net.PostFightReward()
            };

            return Response.Json(new Net.PvpResolveResponseDTO
            {
                YourPointCalc = myCalc,
                YourScore = new Net.ScoreChangeDiff { Before = Score(before, placeBefore), After = Score(after, placeAfter) },
                YourProgression = new Net.ProgressionChangeDiff { Before = Progression(progressBefore), After = Progression(s.PvpProgressionPoints) },
                TheirPointCalc = theirCalc,
                TheirScore = new Net.ScoreChangeDiff { Before = Score(theirBefore, theirPlace), After = Score(theirAfter, theirPlace) },
                TheirProgression = new Net.ProgressionChangeDiff { Before = Progression(theirProgress), After = Progression(theirProgress) },
                IsDefenderShielded = false
            });
        }

        static Net.VitalityStatus Vitality()
        {
            var s = State.Data;
            long now = Time.NowMs;
            var result = new Dictionary<string, int>();
            foreach (var kv in s.PvpFatigue.ToList())
            {
                long left = (kv.Value - now) / 1000;
                if (left < -86400) { s.PvpFatigue.Remove(kv.Key); continue; }
                result[kv.Key] = (int)Math.Max(0, left);
            }
            return new Net.VitalityStatus { FatiguedWarriors = result };
        }

        public static Response VitalityResponse()
        {
            return Response.Json(new Net.PvpVitalityResponseDTO { VitalityStatus = Vitality() });
        }

        public static Response Revitalize(string body)
        {
            var req = Read<Net.PvpRevitalizeRequestDTO>(body);
            if (req != null && !string.IsNullOrEmpty(req.WarriorId))
            {
                State.Data.PvpFatigue[req.WarriorId] = Time.NowMs;
                State.Save();
            }
            return Response.Json(new Net.PvpRevitalizeResponseDTO
            {
                StaminaStatus = PvpStamina.Current(false),
                VitalityStatus = Vitality()
            });
        }

        public static Response LeaderboardSummary(string body)
        {
            var req = Read<Net.PvpLeaderboardSummaryRequestDTO>(body);
            int windowSize = req != null && req.WindowSize > 0 ? req.WindowSize : 20;
            int bottom = req != null ? Math.Max(0, req.BottomRankOfPrizeBracket) : 0;

            var board = Board(CurrentWeek, false);
            int me = MyPlace(board) - 1;
            int start = Mathf.Clamp(me - windowSize / 2, 0, Math.Max(0, board.Count - windowSize));
            var window = new List<object>();
            for (int i = start; i < board.Count && i < start + windowSize; i++) window.Add(Entry(board[i]));

            return Response.Json(new J()
                .Add2("top", Entry(board[0]))
                .Add2("around_me_window_or_bottom_n", new J().Add2("window", window).Add2("rank", me))
                .Add2("score_at_bottom_of_prize_bracket", board[Math.Min(bottom, board.Count - 1)].Value)
                .Add2("leaderboard_size", board.Count));
        }

        // Rangliste "aller Zeiten" (Fortschrittspunkte)
        public static Response AllTime(Dictionary<string, string> query)
        {
            int count = 10;
            string c;
            if (query.TryGetValue("count", out c)) int.TryParse(c, out count);
            var list = Bots(CurrentWeek).Select(b => new KeyValuePair<User, int>(BotUser(b), b.AllTime)).ToList();
            var me = new KeyValuePair<User, int>(MeUser(), State.Data.PvpProgressionPoints);
            list.Add(me);
            list = list.OrderByDescending(e => e.Value).ToList();
            return Response.Json(new J()
                .Add2("window", list.Take(Math.Max(1, count)).Select(Entry).ToList())
                .Add2("myScore", Entry(me))
                .Add2("totalSize", list.Count)
                .Add2("myRank", MyPlace(list)));
        }

        // ------------------------------------------------------------ Saisonende -> Posteingang
        static void AddMessage(long timestamp, J content)
        {
            State.Data.Messages.Add(new StoredMessage
            {
                Id = State.NewId(),
                Timestamp = timestamp,
                ContentJson = JsonWriter.Serialize(content)
            });
        }

        public static void GrantSeasonRewards()
        {
            var s = State.Data;
            int current = CurrentWeek;
            bool changed = false;
            foreach (var kv in s.PvpSeasonPoints.ToList())
            {
                int week;
                if (!int.TryParse(kv.Key, out week) || week >= current || s.PvpRewardedWeeks.Contains(week)) continue;
                s.PvpRewardedWeeks.Add(week);
                changed = true;
                if (kv.Value <= 0) continue;

                long ts = Time.Ms(WeekStart(week + 1));
                int rank = RankFromPoints(kv.Value);
                AddMessage(ts, new J()
                    .Add2("type", "PvpReward")
                    .Add2("formatVersion", 1)
                    .Add2("rank", rank)
                    .Add2("rewards", RankPrizeList(rank, week)));

                int place = MyPlace(Board(week, true));
                int tier = LeaderboardPrizeTier(place);
                if (tier >= 0)
                {
                    var tierJson = (J)LeaderboardTiers()[tier];
                    AddMessage(ts + 1, new J()
                        .Add2("type", "LeaderboardReward")
                        .Add2("formatVersion", 1)
                        .Add2("rank", place)
                        .Add2("leaderboardType", "pvp")
                        .Add2("rewards", tierJson["prizes"]));
                }
            }
            if (changed) State.Save();
        }

        public static Response Messages()
        {
            GrantSeasonRewards();
            var list = new List<object>();
            foreach (var m in State.Data.Messages)
            {
                object content;
                try { content = JsonReader.Deserialize(m.ContentJson); }
                catch (Exception) { continue; }
                list.Add(new J()
                    .Add2("read", false)
                    .Add2("message", new J().Add2("messageID", m.Id).Add2("timestamp", m.Timestamp).Add2("content", content)));
            }
            return Response.Json(list);
        }

        public static Response MarkRead(string id)
        {
            int removed = State.Data.Messages.RemoveAll(m => m.Id == id);
            if (removed > 0) State.Save();
            return Response.Text("{}");
        }
    }
}
