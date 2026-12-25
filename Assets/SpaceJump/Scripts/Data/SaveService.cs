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
        /// <summary>The coach sets each event as easy or as hard as suits the child. Off: everything as the rules say.</summary>
        public bool adapt = true;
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
        /// <summary>What the coach has learnt about the child who plays here.</summary>
        public SpaceJump.Game.CoachModel coach = new SpaceJump.Game.CoachModel();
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

    /// <summary>One local JSON file. Nothing leaves the computer.</summary>
    public static class SaveService
    {
        static string FilePath => Path.Combine(Application.persistentDataPath, "save.json");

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
