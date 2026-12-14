using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace WarriorsOffline
{
    internal static class Gacha
    {
        public const int WesternCost = 100;

        // Kriegersteine fuer einen doppelten Krieger, nach Seltenheit (COMMON..VERY_RARE)
        static readonly int[] DuplicateStones = { 5, 10, 25, 50 };

        public static int Stones
        {
            get
            {
                var s = State.Data;
                if (!s.WarriorStonesInitialised)
                {
                    s.WarriorStones = Math.Max(0, WarriorStonesService.CachedBalance);
                    s.WarriorStonesInitialised = true;
                    State.Save();
                }
                return s.WarriorStones;
            }
        }

        public static void AddStones(int amount)
        {
            int current = Stones;
            State.Data.WarriorStones = Math.Max(0, current + amount);
            State.Save();
        }

        // ---------------------------------------------------------------- Konfiguration

        public static Response Config()
        {
            var data = GachaData.Instance;
            DateTime weekStart = Time.WeekStartUtc(DateTime.UtcNow);

            var western = new J()
                .Add2("cost", new J().Add2("currency", "WarriorStones").Add2("amount", WesternCost))
                .Add2("start", Time.Ms(weekStart))
                .Add2("end", Time.Ms(weekStart.AddDays(7)))
                .Add2("contents", WesternContents().Select(id => new List<object> { new J().Add2("Warrior", id) }).ToList());

            var config = new J()
                .Add2("premium", TableConfig("RedGems", data._PremiumTable))
                .Add2("social", TableConfig("BlueGems", data._SocialTable))
                .Add2("western", western);
            return Response.Json(config);
        }

        static J TableConfig(string currency, GachaTable table)
        {
            int cost = table != null ? table._GachaCost : 10;
            return new J()
                .Add2("cost", new J().Add2("currency", currency).Add2("amount", cost))
                .Add2("start", null)
                .Add2("end", null)
                .Add2("contents", new List<object>());
        }

        // Die Westtor-Krieger der Woche: bis zu 8, woechentlich rotierend.
        static List<string> WesternContents()
        {
            var all = ArmyReference.Army._AllCollectibleWarriors;
            var pool = all.Where(w => w != null && w._Availability == CollectibleWarriorStats.eAvailability.WesternDoorOnly).ToList();
            if (pool.Count == 0)
                pool = all.Where(w => w != null && w._Availability == CollectibleWarriorStats.eAvailability.Normal
                                      && w._GachaRarity >= GachaData.eRarity.RARE).ToList();
            var rng = new System.Random(Time.WeekNumber(DateTime.UtcNow) * 7919 + 17);
            return pool.OrderBy(w => rng.Next(int.MaxValue)).Take(8).Select(w => w.Id).ToList();
        }

        // ---------------------------------------------------------------- Ziehung

        public static Response Reward(string type)
        {
            var data = GachaData.Instance;
            int stonesBefore = Stones;
            J reward;

            switch (type)
            {
                case "premium":
                    reward = FromTable(data._PremiumTable);
                    break;
                case "social":
                    reward = FromTable(data._SocialTable);
                    break;
                case "daily_reward":
                    reward = new J().Add2("Warrior", RandomWarrior(data._PremiumTable));
                    break;
                case "western":
                    if (stonesBefore < WesternCost)
                        return Response.Fail(400, OfflineServer.ErrOther);
                    AddStones(-WesternCost);
                    var contents = WesternContents();
                    reward = new J().Add2("Warrior", contents[UnityEngine.Random.Range(0, contents.Count)]);
                    break;
                default:
                    return Response.Fail(404, OfflineServer.ErrOther);
            }

            if (reward == null) return Response.Fail(500, OfflineServer.ErrServerError);

            var result = new J().Add2("receiptID", State.NewId());

            object warriorId;
            int? stonesForDuplicate = null;
            bool? bonusXp = null;
            if (reward.TryGetValue("Warrior", out warriorId))
            {
                var stats = WarriorCollection.GetWarriorStats(warriorId.ToString());
                if (stats != null && WarriorCollectionSaveGame.Instance.IsCollected(stats))
                {
                    int r = Mathf.Clamp((int)stats._GachaRarity, 0, DuplicateStones.Length - 1);
                    stonesForDuplicate = DuplicateStones[r];
                    bonusXp = true;
                    AddStones(stonesForDuplicate.Value);
                }
            }

            object stoneReward;
            if (reward.TryGetValue("WarriorStones", out stoneReward))
                AddStones(Convert.ToInt32(stoneReward));

            int amount = 1;
            object a;
            if (reward.TryGetValue("__amount", out a))
            {
                amount = Math.Max(1, Convert.ToInt32(a));
                reward.Remove("__amount");
            }
            var rewards = new List<object>();
            for (int i = 0; i < amount; i++) rewards.Add(reward);

            result.Add2("reward", reward).Add2("rewards", rewards).Add2("warrior_stones", Stones);
            if (stonesForDuplicate.HasValue) result.Add2("warrior_stones_for_duplicate", stonesForDuplicate.Value);
            if (bonusXp.HasValue) result.Add2("bonusXpAwardedForSpiritTwin", bonusXp.Value);
            return Response.Json(result);
        }

        // Zieht mit den Original-Gewichtungen aus der Gacha-Tabelle des Spiels.
        public static J FromTable(GachaTable table)
        {
            if (table == null) return null;
            for (int attempt = 0; attempt < 10; attempt++)
            {
                table.GeneratePrize();
                if (!table.PrizeAwarded) continue;
                J r = ToReward(table.PrizeCategory, table.PrizeName, table.PrizeAmount);
                if (r != null) return r;
            }
            return new J().Add2("Warrior", RandomWarrior(table));
        }

        static J ToReward(GachaData.eType category, string name, int amount)
        {
            switch (category)
            {
                case GachaData.eType.WARRIOR:
                    return string.IsNullOrEmpty(name) || WarriorCollection.GetWarriorStats(name) == null ? null : new J().Add2("Warrior", name);
                case GachaData.eType.SOFT_CURRENCY:
                    return new J().Add2("Coins", Math.Max(1, amount));
                case GachaData.eType.HARD_CURRENCY:
                    return new J().Add2("RedGems", Math.Max(1, amount));
                case GachaData.eType.SOCIAL_CURRENCY:
                    return new J().Add2("BlueGems", Math.Max(1, amount));
                case GachaData.eType.WARRIOR_STONES:
                    return new J().Add2("WarriorStones", Math.Max(1, amount));
                case GachaData.eType.TALISMAN:
                    return Named("Talisman", name, amount);
                case GachaData.eType.TALISMAN_RECIPE:
                    return Named("TalismanRecipe", name, amount);
                case GachaData.eType.XP_POTION:
                    return Named("XPPotion", name, amount);
                case GachaData.eType.XP_POTION_RECIPE:
                    return Named("XPPotionRecipe", name, amount);
                case GachaData.eType.INGREDIENT:
                    return Named("Ingredient", name, amount);
                case GachaData.eType.CONSUMABLE:
                    return string.IsNullOrEmpty(name) ? null : new J().Add2(name, Math.Max(1, amount));
                default:
                    return null;
            }
        }

        static J Named(string key, string name, int amount)
        {
            if (string.IsNullOrEmpty(name)) return null;
            return new J().Add2(key, name).Add2("__amount", Math.Max(1, amount));
        }

        // Ein Krieger aus der Tabelle (fuer goldene Tickets und als Rueckfallebene).
        public static string RandomWarrior(GachaTable table)
        {
            if (table != null)
            {
                for (int attempt = 0; attempt < 50; attempt++)
                {
                    table.GeneratePrize();
                    if (table.PrizeAwarded && table.PrizeCategory == GachaData.eType.WARRIOR
                        && WarriorCollection.GetWarriorStats(table.PrizeName) != null)
                        return table.PrizeName;
                }
            }
            var pool = ArmyReference.Army._AllCollectibleWarriors
                .Where(w => w != null && w._Availability == CollectibleWarriorStats.eAvailability.Normal).ToList();
            return pool[UnityEngine.Random.Range(0, pool.Count)].Id;
        }
    }
}
