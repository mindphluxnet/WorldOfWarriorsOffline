using System;
using System.Collections.Generic;
using System.IO;
using JsonFx.Json;
using UnityEngine;

namespace WarriorsOffline
{
    // Alles, was frueher der Server ueber den Spieler wusste. Liegt in
    // <persistentDataPath>/OfflineServer.json, also neben WarriorsSaveGame.json.
    public class ServerState
    {
        public int FormatVersion = 1;
        public string GameUserId;
        public string AnonymousUserId;
        public string SessionToken;
        public string AvatarId;

        public int WarriorStones;
        public bool WarriorStonesInitialised;

        // Goetterhalle: Punkte pro Saison-ID
        public Dictionary<string, int> GodHallScores = new Dictionary<string, int>();

        // Taegliche Belohnung
        public string CardId;
        public int CardSeed;
        public List<int> ClaimedPrizes = new List<int>();
        public long NextClaimTimeMs;
        public long CardEndTimeMs;

        // Letzter hochgeladener Spielstand (nur als zusaetzliche Sicherung)
        public string LastSaveVersion;

        // PvP-Arena
        public Dictionary<string, int> PvpSeasonPoints = new Dictionary<string, int>();   // Woche -> Saisonpunkte
        public int PvpProgressionPoints;                                                   // alle Zeiten (Stadien, Embleme)
        public int PvpAttackWins;
        public int PvpAttackLosses;
        public string PvpToken;
        public string PvpMatchGuid;
        public int PvpMatchBot = -1;
        public int PvpMatchSeed;
        public int PvpMatchPointsForWin;
        public int PvpMatchDifficultyModifier;
        public int PvpMatchTeamBonus;
        public int PvpCycleCount;
        public List<int> PvpTeamLevels = new List<int>();
        public Dictionary<string, long> PvpFatigue = new Dictionary<string, long>();      // Krieger-ID -> erholt ab (ms)
        public List<int> PvpRewardedWeeks = new List<int>();

        // Mit Muenzen bezahlte Echtgeld-Pakete: Produkt-ID -> Anzahl Kaeufe
        public Dictionary<string, int> IapPurchases = new Dictionary<string, int>();

        // Posteingang (Saisonbelohnungen)
        public List<StoredMessage> Messages = new List<StoredMessage>();
    }

    public class StoredMessage
    {
        public string Id;
        public long Timestamp;
        public string ContentJson;
    }

    public static class State
    {
        static ServerState _state;
        static string _path;

        static string FilePath
        {
            get
            {
                if (_path == null) _path = Path.Combine(Application.persistentDataPath, "OfflineServer.json");
                return _path;
            }
        }

        public static ServerState Data
        {
            get
            {
                if (_state == null) Load();
                return _state;
            }
        }

        static void Load()
        {
            try
            {
                if (File.Exists(FilePath))
                {
                    _state = JsonReader.Deserialize<ServerState>(File.ReadAllText(FilePath));
                }
            }
            catch (Exception e)
            {
                Debug.LogError("[Offline] Konnte Server-Zustand nicht laden, starte neu: " + e);
                try { File.Copy(FilePath, FilePath + ".broken", true); } catch { }
            }
            if (_state == null) _state = new ServerState();
            if (_state.GodHallScores == null) _state.GodHallScores = new Dictionary<string, int>();
            if (_state.ClaimedPrizes == null) _state.ClaimedPrizes = new List<int>();
            if (_state.PvpSeasonPoints == null) _state.PvpSeasonPoints = new Dictionary<string, int>();
            if (_state.PvpTeamLevels == null) _state.PvpTeamLevels = new List<int>();
            if (_state.PvpFatigue == null) _state.PvpFatigue = new Dictionary<string, long>();
            if (_state.PvpRewardedWeeks == null) _state.PvpRewardedWeeks = new List<int>();
            if (_state.IapPurchases == null) _state.IapPurchases = new Dictionary<string, int>();
            if (_state.Messages == null) _state.Messages = new List<StoredMessage>();
        }

        public static void Save()
        {
            try
            {
                string tmp = FilePath + ".tmp";
                File.WriteAllText(tmp, JsonWriter.Serialize(Data));
                if (File.Exists(FilePath)) File.Delete(FilePath);
                File.Move(tmp, FilePath);
            }
            catch (Exception e)
            {
                Debug.LogError("[Offline] Konnte Server-Zustand nicht speichern: " + e);
            }
        }

        public static string NewId()
        {
            return Guid.NewGuid().ToString();
        }
    }
}
