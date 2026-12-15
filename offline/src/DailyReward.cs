using System;
using System.Collections.Generic;
using System.Linq;

namespace WarriorsOffline
{
    // Taegliche Belohnung ("Bingo-Karte"): 24 Felder, pro Tag ein zufaelliges Feld.
    // Drei Felder tragen ein goldenes Ticket; beim dritten gibt es zusaetzlich einen Krieger.
    internal static class DailyReward
    {
        const int Cells = 24;
        const int GoldenTickets = 3;

        static void EnsureCard()
        {
            var s = State.Data;
            long now = Time.NowMs;
            bool finished = s.ClaimedPrizes.Count >= Cells && now >= s.NextClaimTimeMs;
            bool expired = s.CardEndTimeMs > 0 && now > s.CardEndTimeMs && now >= s.NextClaimTimeMs;
            if (string.IsNullOrEmpty(s.CardId) || finished || expired)
            {
                s.CardSeed = new System.Random().Next(1, int.MaxValue);
                s.CardId = "offline-" + s.CardSeed;
                s.ClaimedPrizes = new List<int>();
                s.NextClaimTimeMs = 0;
                s.CardEndTimeMs = Time.Ms(DateTime.UtcNow.Date.AddDays(Cells + 7));
                State.Save();
            }
        }

        static string Checksum
        {
            get { return State.Data.CardSeed.ToString(); }
        }

        // Karte aus dem Seed erzeugen (immer gleich fuer dieselbe Karte)
        static void BuildCard(int seed, out List<object> rewards, out List<int> golden)
        {
            var rng = new System.Random(seed);
            rewards = new List<object>();
            var gemCells = new List<int>();
            for (int i = 0; i < Cells; i++)
            {
                J r;
                int roll = rng.Next(100);
                if (roll < 30) r = new J().Add2("Coins", 500 * rng.Next(2, 13));   // 1.000 - 6.000
                else if (roll < 50) { r = new J().Add2("BlueGems", 5 * rng.Next(1, 5)); gemCells.Add(i); }
                else if (roll < 62) { r = new J().Add2("RedGems", rng.Next(2, 6)); gemCells.Add(i); }
                else if (roll < 77) { r = new J().Add2("WarriorStones", 5 * rng.Next(2, 7)); gemCells.Add(i); }
                else if (roll < 89) r = new J().Add2("PerfectStrike", rng.Next(1, 4));
                else r = new J().Add2("ManaChunk", rng.Next(1, 4));
                rewards.Add(new List<object> { r });
            }
            golden = gemCells.OrderBy(x => rng.Next(int.MaxValue)).Take(GoldenTickets).OrderBy(x => x).ToList();
        }

        public static Response Status()
        {
            EnsureCard();
            var s = State.Data;
            long now = Time.NowMs;
            var status = new J()
                .Add2("claimed_prizes", s.ClaimedPrizes)
                .Add2("bingo_card", s.CardId)
                .Add2("bingo_card_checksum", Checksum)
                .Add2("days_remaining", Cells - s.ClaimedPrizes.Count)
                .Add2("ready_to_claim", s.ClaimedPrizes.Count < Cells && now >= s.NextClaimTimeMs)
                .Add2("next_claim_time", s.NextClaimTimeMs);
            return Response.Json(status);
        }

        public static Response Card(string id)
        {
            EnsureCard();
            var s = State.Data;
            if (id != s.CardId) return Response.Fail(404, OfflineServer.ErrOther);
            List<object> rewards;
            List<int> golden;
            BuildCard(s.CardSeed, out rewards, out golden);
            var card = new J()
                .Add2("id", s.CardId)
                .Add2("checksum", Checksum)
                .Add2("rewards", rewards)
                .Add2("golden_ticket_positions", golden);
            return Response.Json(card);
        }

        public static Response ClaimNext()
        {
            EnsureCard();
            var s = State.Data;
            if (s.ClaimedPrizes.Count >= Cells || Time.NowMs < s.NextClaimTimeMs)
                return Response.Fail(400, OfflineServer.ErrOther);

            List<object> rewards;
            List<int> golden;
            BuildCard(s.CardSeed, out rewards, out golden);

            var free = Enumerable.Range(0, Cells).Where(i => !s.ClaimedPrizes.Contains(i)).ToList();
            int pick = free[new System.Random().Next(free.Count)];
            var claimedBefore = new List<int>(s.ClaimedPrizes);

            // Kriegersteine verwaltet der Server selbst
            foreach (object o in (List<object>)rewards[pick])
            {
                var r = (J)o;
                object stones;
                if (r.TryGetValue("WarriorStones", out stones)) Gacha.AddStones(Convert.ToInt32(stones));
            }

            object warrior = null;
            if (golden.Contains(pick))
            {
                int ticketsAfter = claimedBefore.Count(golden.Contains) + 1;
                if (ticketsAfter == GoldenTickets)
                {
                    string id = Gacha.RandomWarrior(GachaData.Instance._PremiumTable);
                    warrior = new J().Add2("receipt", State.NewId()).Add2("reward", new J().Add2("Warrior", id));
                }
            }

            s.ClaimedPrizes.Add(pick);
            s.NextClaimTimeMs = Time.Ms(DateTime.Now.Date.AddDays(1).ToUniversalTime());
            State.Save();

            var claim = new J()
                .Add2("claimed_prizes", claimedBefore)
                .Add2("bingo_card", s.CardId)
                .Add2("bingo_card_checksum", Checksum)
                .Add2("new_reward", pick)
                .Add2("warrior", warrior)
                .Add2("days_total", Cells)
                .Add2("days_remaining", Cells - s.ClaimedPrizes.Count)
                .Add2("end_time", s.CardEndTimeMs);
            return Response.Json(claim);
        }
    }
}
