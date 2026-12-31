using System;
using System.Collections.Generic;
using System.IO;
using Blockiverse.Core;
using Blockiverse.Voxel;
using UnityEngine;

namespace Blockiverse.Persistence
{
    public sealed partial class WorldSaveService
    {
        // World Details actions operate on complete sibling slots. A display name is never
        // used as a path, and an invalid or missing source cannot be moved or removed.
        static bool IsSlotPath(string path) => !string.IsNullOrWhiteSpace(path) &&
            string.Equals(Path.GetExtension(path), WorldSaveSlotService.SaveDirectoryExtension,
                StringComparison.OrdinalIgnoreCase);

        static bool IsLink(string path) => (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;

        static WorldSaveInfo SourceForTransfer(string source, string destination, string name)
        {
            if (!IsSlotPath(source) || !IsSlotPath(destination) || string.IsNullOrWhiteSpace(name) ||
                Directory.Exists(destination) || File.Exists(destination) ||
                !string.Equals(Path.GetDirectoryName(Path.GetFullPath(source)),
                    Path.GetDirectoryName(Path.GetFullPath(destination)), StringComparison.Ordinal))
                return null;
            var info = TryReadSaveInfo(source);
            return info?.Compatible == true ? info : null;
        }

        static bool FileOperationFailed(Exception error) =>
            error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException;

        static void WriteSlotManifest(WorldSaveInfo info, string destination, string newName)
        {
            info.Manifest.ProfileScope = ProfileScope(info.Manifest, destination);
            info.Manifest.WorldName = newName;
            info.Manifest.ModifiedAtUtc = DateTime.UtcNow.ToString("o");
            WriteJsonAtomic(Path.Combine(destination, "manifest.json"), info.Manifest, prettyPrint: true);
        }

        public static bool TryRenameSave(string path, string destinationPath, string newWorldName)
        {
            lock (SlotGate)
            {
                try
                {
                    WorldSaveInfo info = SourceForTransfer(path, destinationPath, newWorldName);
                    if (info == null)
                        return false;

                    Directory.Move(path, destinationPath);
                    try
                    {
                        WriteSlotManifest(info, destinationPath, newWorldName);
                    }
                    catch
                    {
                        // The original manifest is still intact if its atomic replacement failed.
                        Directory.Move(destinationPath, path);
                        throw;
                    }
                    return true;
                }
                catch (Exception error) when (FileOperationFailed(error))
                {
                    BlockiverseLog.Error(BlockiverseLogCategory.Persistence,
                        $"Failed to rename save file={SanitizeSavePath(path)} exception={error.GetType().Name}");
                    return false;
                }
            }
        }

        public static bool TryDuplicateSave(string sourcePath, string destinationPath, string newWorldName)
        {
            lock (SlotGate)
            {
                try
                {
                    WorldSaveInfo info = SourceForTransfer(sourcePath, destinationPath, newWorldName);
                    if (info == null)
                        return false;

                    string staging = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(destinationPath)),
                        Guid.NewGuid().ToString("N") + ".tmp");
                    Directory.CreateDirectory(staging);
                    try
                    {
                        CopySlotContents(sourcePath, staging);
                        info.Manifest.ProfileScope = Guid.NewGuid().ToString("N");
                        WriteSlotManifest(info, staging, newWorldName);
                        Directory.Move(staging, destinationPath);
                    }
                    catch
                    {
                        Directory.Delete(staging, recursive: true);
                        throw;
                    }
                    return true;
                }
                catch (Exception error) when (FileOperationFailed(error))
                {
                    BlockiverseLog.Error(BlockiverseLogCategory.Persistence,
                        $"Failed to duplicate save file={SanitizeSavePath(sourcePath)} exception={error.GetType().Name}");
                    return false;
                }
            }
        }

        public static bool TryDeleteSave(string path)
        {
            lock (SlotGate)
            {
                if (!IsSlotPath(path) || TryReadSaveInfo(path)?.Compatible != true)
                    return false;

                try
                {
                    Directory.Delete(path, recursive: true);
                    return true;
                }
                catch (Exception error) when (FileOperationFailed(error))
                {
                    BlockiverseLog.Error(BlockiverseLogCategory.Persistence,
                        $"Failed to delete save file={SanitizeSavePath(path)} exception={error.GetType().Name}");
                    return false;
                }
            }
        }

        static void CopySlotContents(string source, string destination, bool skipRegions = false)
        {
            var folders = new Stack<(string from, string to)>();
            folders.Push((source, destination));
            while (folders.Count > 0)
            {
                var (from, to) = folders.Pop();
                foreach (string entry in Directory.EnumerateFileSystemEntries(from))
                {
                    FileAttributes attributes = File.GetAttributes(entry);
                    if ((attributes & FileAttributes.ReparsePoint) != 0)
                        throw new IOException("Save directories must not contain links.");

                    if (skipRegions && from == Path.Combine(source, "main") &&
                        Path.GetFileName(entry) is "regions" or "regions.tmp" or "regions.bak")
                        continue;
                    string target = Path.Combine(to, Path.GetFileName(entry));
                    if ((attributes & FileAttributes.Directory) == 0)
                        File.Copy(entry, target);
                    else
                    {
                        Directory.CreateDirectory(target);
                        folders.Push((entry, target));
                    }
                }
            }
        }

        // ── Save enumeration (menu listings) ──────────────────────────────────

        // Lightweight save-slot summary: manifest fields plus the saved world time, read without
        // touching region files. Recognizable legacy worlds remain visible with a reason.
        public sealed class WorldSaveInfo
        {
            public string Path;
            public VxlwManifest Manifest;
            public long WorldTimeTicks;
            public CalendarState Calendar;
            public bool Compatible => Manifest != null && Calendar.IsValid && !RequiresFreshWorld(Manifest);
        }

        public static IReadOnlyList<WorldSaveInfo> EnumerateSaves(string savesRootPath)
        {
            var saves = new List<WorldSaveInfo>();

            if (string.IsNullOrWhiteSpace(savesRootPath) || !Directory.Exists(savesRootPath))
                return saves;

            foreach (string saveDir in Directory.GetDirectories(savesRootPath))
            {
                if (!IsSlotPath(saveDir))
                    continue;
                WorldSaveInfo info = TryReadSaveInfo(saveDir);
                if (info != null)
                    saves.Add(info);
            }

            return saves;
        }

        public static WorldSaveInfo TryReadSaveInfo(string path)
        {
            lock (SlotGate)
            {
                try
                {
                    RecoverGeneration(path);
                    string manifestPath = Path.Combine(path, "manifest.json");
                    if (!File.Exists(manifestPath) || IsLink(path) || IsLink(manifestPath))
                        return null;

                    string manifestJson = ReadSmallJson(manifestPath);
                    if (!HasCompleteTopLevelJsonObject(manifestJson))
                        return null;

                    VxlwManifest manifest = JsonUtility.FromJson<VxlwManifest>(manifestJson);
                    if (manifest == null ||
                        string.IsNullOrWhiteSpace(manifest.WorldName) ||
                        manifest.SchemaVersion != CurrentSchemaVersion ||
                        !SupportedTerrain(manifest) ||
                        !WorldBounds.FitsRuntimeBudget(manifest.Width, manifest.Height, manifest.Depth) ||
                        manifest.ChunkSize <= 0 || manifest.ChunkSize > SectionSize)
                    {
                        return null;
                    }

                    VxlwEnvironment environment = LoadEnvironmentState(path);
                    return new WorldSaveInfo
                    {
                        Path = path, Manifest = manifest, WorldTimeTicks = environment?.WorldTimeTicks ?? 0L,
                        Calendar = environment?.Calendar ?? default
                    };
                }
                catch (Exception exception) when (FileOperationFailed(exception))
                {
                    return null;
                }
            }
        }
    }
}
