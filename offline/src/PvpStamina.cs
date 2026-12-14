using UnityEngine;
using Net = MindCandy.Warriors.Pvp.NetworkModel;

namespace WarriorsOffline
{
    // PvP-Energie: das Spiel fuehrt den Stand lokal, der Server spiegelt ihn nur.
    internal static class PvpStamina
    {
        public const int RefillCostRedGems = 10;

        static Net.Cost Cost()
        {
            return new Net.Cost { Currency = "RedGems", Amount = RefillCostRedGems };
        }

        public static Response Config()
        {
            return Response.Json(new Net.PvpStaminaConfigResponseDTO { Cost = Cost() });
        }

        public static Net.StaminaStatus Current(bool full)
        {
            var pvp = PVPSave.Instance;
            int max = (int)pvp.MP_MaxStamina;
            if (max <= 0) max = 50;
            int current = full ? max : Mathf.Clamp((int)pvp.MP_Stamina, 0, max);
            int pip = Pvp.PipSeconds;
            int missing = max - current;
            long untilNext = missing <= 0 ? 0 : Mathf.Clamp((int)pvp.MP_StaminaRefillTimeLeft, 1, pip);
            long untilFull = missing <= 0 ? 0 : untilNext + (long)(missing - 1) * pip;
            return new Net.StaminaStatus
            {
                CurrentStamina = current,
                MaximumStamina = max,
                TimeUntilFull = untilFull,
                TimeUntilNextPip = untilNext,
                PerPipRefillTime = pip
            };
        }

        public static Response Status(bool full)
        {
            return Response.Json(new Net.PvpStaminaResponseDTO { StaminaStatus = Current(full) });
        }

        public static Response Refill()
        {
            return Response.Json(new Net.PvpStaminaRefillResponseDTO { StaminaStatus = Current(true), Cost = Cost() });
        }
    }
}
