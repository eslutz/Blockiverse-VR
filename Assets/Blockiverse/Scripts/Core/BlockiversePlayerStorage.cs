using System.Collections.Generic;
using UnityEngine;

namespace Blockiverse.Core
{
    /// <summary>Player-owned files and preferences. Editor tests use a private workspace
    /// so joining a fixture server or opening a world cannot change a real profile.</summary>
    public static class BlockiversePlayerStorage
    {
        static string temporaryRoot = null;
        static Dictionary<string, object> temporaryPrefs = null;
        public static string Root => temporaryRoot ?? Application.persistentDataPath;

#if UNITY_EDITOR
        // The test runner scopes this across assemblies. Unity disposes of Temp at editor exit.
        public static void BeginTestRun()
        {
            temporaryRoot = System.IO.Path.GetFullPath(System.IO.Path.Combine(
                Application.dataPath, "..", "Temp", "BlockiverseTests", System.Guid.NewGuid().ToString("N")));
            System.IO.Directory.CreateDirectory(temporaryRoot);
            temporaryPrefs = new Dictionary<string, object>();
        }

        public static void EndTestRun()
        {
            temporaryRoot = null;
            temporaryPrefs = null;
        }
#endif

        public static bool HasKey(string key) =>
            temporaryPrefs != null ? temporaryPrefs.ContainsKey(key) : PlayerPrefs.HasKey(key);

        public static void DeleteKey(string key)
        {
            if (temporaryPrefs != null)
                temporaryPrefs.Remove(key);
            else
                PlayerPrefs.DeleteKey(key);
        }

        public static void Save()
        {
            if (temporaryPrefs == null)
                PlayerPrefs.Save();
        }

        static T ReadTemporary<T>(string key, T fallback) =>
            temporaryPrefs.TryGetValue(key, out object value) && value is T result ? result : fallback;

        public static int GetInt(string key, int fallback = 0) =>
            temporaryPrefs != null ? ReadTemporary(key, fallback) : PlayerPrefs.GetInt(key, fallback);

        public static void SetInt(string key, int value)
        {
            if (temporaryPrefs != null)
                temporaryPrefs[key] = value;
            else
                PlayerPrefs.SetInt(key, value);
        }

        public static float GetFloat(string key, float fallback = 0f)
        {
            // Invalid stored floats can otherwise propagate through clamps into the rig and mixer.
            float value = temporaryPrefs != null ? ReadTemporary(key, fallback) : PlayerPrefs.GetFloat(key, fallback);
            return float.IsFinite(value) ? value : fallback;
        }

        public static void SetFloat(string key, float value)
        {
            if (temporaryPrefs != null)
                temporaryPrefs[key] = value;
            else
                PlayerPrefs.SetFloat(key, value);
        }

        public static string GetString(string key, string fallback = "") =>
            temporaryPrefs != null ? ReadTemporary(key, fallback) : PlayerPrefs.GetString(key, fallback);

        public static void SetString(string key, string value)
        {
            if (temporaryPrefs != null)
                temporaryPrefs[key] = value;
            else
                PlayerPrefs.SetString(key, value);
        }
    }
}
