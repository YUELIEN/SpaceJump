using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace SpaceJump.Data
{
    [Serializable]
    public sealed class ProfileData
    {
        public string nickname = "小太空員";
        public string astronaut_color = "color_a";
        public string accessory = "";
    }

    [Serializable]
    public sealed class SettingsData
    {
        public float master_volume = 0.8f;
        public string camera_device = "";
        public bool use_keyboard;
        /// <summary>The rope this PC plays with ("ROPE_1A2B"): the first one it connected to. Empty: take the nearest.</summary>
        public string rope_name = "";
    }

    [Serializable]
    public sealed class LevelProgress
    {
        public string id;
        public bool completed;
        public int best_stars;
        public int best_score;
        public int best_combo;
        /// <summary>The endless trip: the most waves cleared in one go.</summary>
        public int best_waves;
    }

    [Serializable]
    public sealed class CollectionData
    {
        public List<string> badges = new List<string>();
        public List<string> aliens = new List<string>();
        /// <summary>The monsters that have been jumped down to stars.</summary>
        public List<string> monsters = new List<string>();
        public int total_stars_earned;
    }

    [Serializable]
    public sealed class SaveData
    {
        public ProfileData profile = new ProfileData();
        public SettingsData settings = new SettingsData();
        public List<LevelProgress> level_progress = new List<LevelProgress>();
        public CollectionData collection = new CollectionData();
        /// <summary>Every run played to its end, in numbers, oldest first. The last MaxSessions are kept.</summary>
        public List<SpaceJump.Game.SessionStats> sessions = new List<SpaceJump.Game.SessionStats>();
        public const int MaxSessions = 200;

        /// <summary>True when the level has been finished. Unlike Level, it adds nothing to the save.</summary>
        public bool IsCompleted(string id)
        {
            return level_progress.Exists(x => x.id == id && x.completed);
        }

        public LevelProgress Level(string id)
        {
            LevelProgress p = level_progress.Find(x => x.id == id);
            if (p == null)
            {
                p = new LevelProgress { id = id };
                level_progress.Add(p);
            }
            return p;
        }
    }

    /// <summary>Who plays on this computer. The children are numbers ("01", "02"): no names are kept.</summary>
    [Serializable]
    public sealed class PlayersData
    {
        /// <summary>A few random letters that tell this computer's data from another's. Not its name.</summary>
        public string station = "";
        public string current = "01";
        public List<string> players = new List<string> { "01" };
    }

    /// <summary>A local JSON file for each child's number. Nothing leaves the computer.</summary>
    public static class SaveService
    {
        public const int MaxPlayers = 60;
        static PlayersData s_players;

        static string PlayersPath => Path.Combine(Application.persistentDataPath, "players.json");
        // The first number keeps the file there was before there were numbers.
        static string FilePath => Path.Combine(Application.persistentDataPath, Players.current == "01" ? "save.json" : "save_" + Players.current + ".json");

        public static PlayersData Players
        {
            get
            {
                if (s_players != null) return s_players;
                try
                {
                    if (File.Exists(PlayersPath)) s_players = JsonUtility.FromJson<PlayersData>(File.ReadAllText(PlayersPath));
                }
                catch (Exception e)
                {
                    Debug.LogWarning("Could not read " + PlayersPath + ": " + e.Message);
                }
                if (s_players == null) s_players = new PlayersData();
                if (s_players.players == null || s_players.players.Count == 0) s_players.players = new List<string> { "01" };
                if (!s_players.players.Contains(s_players.current)) s_players.current = s_players.players[0];
                if (string.IsNullOrEmpty(s_players.station))
                {
                    s_players.station = Guid.NewGuid().ToString("N").Substring(0, 6);
                    SavePlayers();
                }
                return s_players;
            }
        }

        static void SavePlayers()
        {
            try { File.WriteAllText(PlayersPath, JsonUtility.ToJson(s_players, true)); }
            catch (Exception e) { Debug.LogWarning("Could not write " + PlayersPath + ": " + e.Message); }
        }

        /// <summary>The next number not taken yet, added to the list; null when the list is full.</summary>
        public static string AddPlayer()
        {
            PlayersData p = Players;
            if (p.players.Count >= MaxPlayers) return null;
            for (int n = 1; n <= 99; n++)
            {
                string code = n.ToString("00");
                if (p.players.Contains(code)) continue;
                p.players.Add(code);
                SavePlayers();
                return code;
            }
            return null;
        }

        /// <summary>From now on Load and Save are this child's.</summary>
        public static void Select(string code)
        {
            if (!Players.players.Contains(code)) return;
            Players.current = code;
            SavePlayers();
        }

        public static SaveData Load()
        {
            foreach (string path in new[] { FilePath, FilePath + ".bak" })
            {
                try
                {
                    if (!File.Exists(path)) continue;
                    SaveData data = JsonUtility.FromJson<SaveData>(File.ReadAllText(path));
                    if (data != null) return data;
                }
                catch (Exception e)
                {
                    Debug.LogWarning("Could not read " + path + ": " + e.Message);
                }
            }
            return new SaveData();
        }

        public static void Delete()
        {
            foreach (string path in new[] { FilePath, FilePath + ".bak", FilePath + ".tmp" })
            {
                try { if (File.Exists(path)) File.Delete(path); }
                catch (Exception e) { Debug.LogWarning("Could not delete " + path + ": " + e.Message); }
            }
        }

        /// <summary>Writes to a temporary file first, so a crash halfway never leaves a broken save.</summary>
        public static void Save(SaveData data)
        {
            try
            {
                string tmp = FilePath + ".tmp";
                File.WriteAllText(tmp, JsonUtility.ToJson(data, true));
                if (File.Exists(FilePath)) File.Copy(FilePath, FilePath + ".bak", true);
                File.Copy(tmp, FilePath, true);
                File.Delete(tmp);
            }
            catch (Exception e)
            {
                Debug.LogWarning("Could not write the save file: " + e.Message);
            }
        }
    }
}
