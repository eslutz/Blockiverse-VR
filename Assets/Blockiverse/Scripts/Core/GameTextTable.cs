using System;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine.Localization.Tables;
using UnityEngine.ResourceManagement.AsyncOperations;

namespace Blockiverse.Core
{
    /// <summary>Unity Localization owns the table and its Addressables lifetime.
    /// Dynamic labels subscribe to the loaded table, never to a pending locale.</summary>
    public static class GameTextTable
    {
        const string Name = "UI";
        static StringTable table;
        static bool started;
        static uint revision;
        public static event Action<Locale> Ready;
        public static bool IsReady => table != null;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset()
        {
            revision++;
            if (started && LocalizationSettings.HasSettings)
                LocalizationSettings.SelectedLocaleChanged -= Load;
            started = false;
            table = null;
            Ready = null;
        }

#if !UNITY_SERVER
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
#endif
        public static void Preload()
        {
            if (started || !LocalizationSettings.HasSettings) return;
            started = true;
            uint version = ++revision;
            LocalizationSettings.SelectedLocaleChanged += Load;
            var initialization = LocalizationSettings.InitializationOperation;
            if (initialization.IsDone) Initialized(initialization);
            else initialization.Completed += Initialized;

            void Initialized(AsyncOperationHandle<LocalizationSettings> operation)
            {
                if (version != revision) return;
                if (operation.Status != AsyncOperationStatus.Succeeded)
                {
                    BlockiverseLog.Warning(BlockiverseLogCategory.Bootstrap, "Localization initialization failed.");
                    return;
                }
                var selected = LocalizationSettings.SelectedLocaleAsync;
                if (selected.IsDone) Selected(selected);
                else selected.Completed += Selected;
            }

            void Selected(AsyncOperationHandle<Locale> operation)
            {
                if (version == revision && operation.Status == AsyncOperationStatus.Succeeded)
                    Load(operation.Result);
            }
        }

        static void Load(Locale locale)
        {
            uint version = ++revision;
            table = null;
            if (locale == null) return;
            var pending = LocalizationSettings.StringDatabase.GetTableAsync(Name, locale);
            if (pending.IsDone) Loaded(pending);
            else pending.Completed += Loaded;

            void Loaded(AsyncOperationHandle<StringTable> operation)
            {
                if (version != revision) return;
                if (operation.Status == AsyncOperationStatus.Succeeded)
                    table = operation.Result;
                if (table == null)
                    BlockiverseLog.Warning(BlockiverseLogCategory.Bootstrap, $"Missing UI translations for {locale.Identifier}.");
                Ready?.Invoke(locale);
            }
        }

        public static StringTableEntry Entry(string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
#if UNITY_EDITOR
            // EditMode authoring has no runtime locale-selection pass.
            if (!Application.isPlaying)
            {
                if (editorTable == null)
                    editorTable = UnityEditor.AssetDatabase.LoadAssetAtPath<StringTable>(
                        "Assets/Blockiverse/Localization/Tables/UI_en.asset");
                return editorTable != null ? editorTable.GetEntry(key) : null;
            }
#endif
            if (!started) Preload();
            return table != null ? table.GetEntry(key) : null;
        }

#if UNITY_EDITOR
        static StringTable editorTable;
#endif

        public static string Fallback(string key)
        {
            if (string.IsNullOrEmpty(key)) return string.Empty;
            string word = key.Substring(key.LastIndexOf('.') + 1).Replace('_', ' ');
            return word.Length == 0 ? string.Empty : char.ToUpperInvariant(word[0]) + word.Substring(1);
        }
    }
}
