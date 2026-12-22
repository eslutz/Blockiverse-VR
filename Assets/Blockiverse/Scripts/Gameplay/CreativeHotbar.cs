using System;
using System.Collections.Generic;
using System.Linq;
using Blockiverse.Core;
using Blockiverse.Voxel;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace Blockiverse.Gameplay
{
    public sealed class CreativeHotbar : MonoBehaviour
    {
        readonly List<BlockId> blockIds = new();

        BlockRegistry registry;
        [SerializeField] TMP_Text selectedBlockLabel;
        [SerializeField] Canvas targetCanvas;
        [SerializeField] GameObject visibilityRoot;
        [SerializeField] BlockiverseAudioCuePlayer audioCuePlayer;
        int selectedIndex;
        bool useDeviceBelt;
        const string RecentKey = "Blockiverse.Creative.Recent.v1";
        const int BeltSize = 10;
        readonly List<BlockId> recent = new(BeltSize);
        static readonly BlockId[] Starter =
        {
            BlockRegistry.MeadowTurf, BlockRegistry.LooseLoam, BlockRegistry.Graystone, BlockRegistry.BranchwoodLog,
            BlockRegistry.WorkPlank, BlockRegistry.FiredBrickBlock, BlockRegistry.ClearpaneGlass,
            BlockRegistry.Leafmoss, BlockRegistry.Glowwick, BlockRegistry.BuildTable
        };
        public IReadOnlyList<BlockId> Recent => recent;
        public int RecentIndex => recent.IndexOf(SelectedBlockId);

        public void SelectRecent(int index)
        {
            if (index >= 0 && index < recent.Count) SelectIndex(blockIds.IndexOf(recent[index]));
        }

        public void StepRecent(int step)
        {
            if (recent.Count > 0) SelectRecent((RecentIndex + recent.Count + step) % recent.Count);
        }

        public BlockId SelectedBlockId => blockIds.Count == 0 ? BlockRegistry.Air : blockIds[selectedIndex];
        public IReadOnlyList<BlockId> BlockIds => blockIds;
        public bool IsVisible => targetCanvas != null ? targetCanvas.enabled : visibilityRoot != null && visibilityRoot.activeSelf;
        public UnityEvent SelectionChanged { get; } = new();

        public void Configure(BlockRegistry blockRegistry, IEnumerable<BlockId> selectableBlocks, TMP_Text selectedLabel)
        {
            registry = blockRegistry ?? throw new ArgumentNullException(nameof(blockRegistry));
            selectedBlockLabel = selectedLabel;
            blockIds.Clear();

            foreach (BlockId blockId in selectableBlocks ?? Enumerable.Empty<BlockId>())
            {
                BlockDefinition definition = registry.Get(blockId);

                if (definition.Id != BlockRegistry.Air && definition.IsRenderable)
                    blockIds.Add(definition.Id);
            }

            useDeviceBelt = false;
            LoadRecent(string.Empty, useStarter: false);
        }

        // A changed catalogue can invalidate an entry. Keep the usable choices, in order,
        // then fill any gaps from the starter palette or the supplied catalogue.
        public void LoadRecent(string canonicalIds, bool useStarter = true)
        {
            recent.Clear();
            if (!string.IsNullOrEmpty(canonicalIds))
                foreach (var id in canonicalIds.Split(','))
                    if (registry.TryGetByCanonicalId(id, out var block)) Add(block.Id);
            if (useStarter) foreach (var id in Starter) Add(id);
            foreach (var id in blockIds)
            {
                if (recent.Count == BeltSize) break;
                Add(id);
            }
            selectedIndex = recent.Count == 0 ? 0 : blockIds.IndexOf(recent[0]);
            RefreshLabel();

            void Add(BlockId id)
            {
                if (recent.Count < BeltSize && !recent.Contains(id) && blockIds.Contains(id)) recent.Add(id);
            }
        }

        public string SaveRecent() => string.Join(",", recent.Select(id => registry.Get(id).CanonicalId));

        public void ConfigureCanvas(Canvas canvas)
        {
            targetCanvas = canvas;
            visibilityRoot = canvas != null ? canvas.gameObject : null;
            Hide(playFeedback: false);
        }

        public void ConfigureVisibilityRoot(GameObject root)
        {
            targetCanvas = null;
            visibilityRoot = root;
            Hide(playFeedback: false);
        }

        public void ConfigureFeedback(BlockiverseAudioCuePlayer targetAudioCuePlayer)
        {
            audioCuePlayer = targetAudioCuePlayer;
        }

        public void ConfigureDefault(TMP_Text selectedLabel)
        {
            BlockRegistry defaultRegistry = BlockRegistry.Default;
            Configure(
                defaultRegistry,
                defaultRegistry.All.Where(block => block.Id != BlockRegistry.Air).Select(block => block.Id),
                selectedLabel);
        }

        public void ConfigureFromCatalog(CreativeCatalog catalog, BlockRegistry blockRegistry, TMP_Text selectedLabel)
        {
            if (catalog == null)
                throw new ArgumentNullException(nameof(catalog));

            Configure(
                blockRegistry ?? BlockRegistry.Default,
                catalog.All.Select(entry => entry.BlockId),
                selectedLabel);
        }

        // Configures the hotbar from the default creative catalog. Kept registry-free so callers
        // in assemblies that don't reference Voxel (the editor bootstrapper) can use it.
        public void ConfigureFromDefaultCatalog(TMP_Text selectedLabel)
        {
            ConfigureFromCatalog(CreativeCatalog.CreateDefault(), null, selectedLabel);
            LoadRecent(string.Empty);
        }

        public void SelectIndex(int index)
        {
            if (blockIds.Count == 0)
                return;

            selectedIndex = Mathf.Clamp(index, 0, blockIds.Count - 1);
            RefreshLabel();
            SelectionChanged.Invoke();
            PlayFeedback(BlockiverseAudioCue.UiSlot);
        }

        public void SelectNext() => StepRecent(1);

        // Selects a specific block (catalog browser / pick-block). False when the block is not
        // in the selectable list.
        public bool SelectBlock(BlockId blockId)
        {
            if (blockId == BlockRegistry.WoodenBedFoot) blockId = BlockRegistry.WoodenBed;
            if (Furniture.IsDoor(blockId)) blockId = Furniture.IsHatch(blockId) ? BlockRegistry.TrapHatch : BlockRegistry.Doorleaf;
            for (int i = 0; i < blockIds.Count; i++)
            {
                if (blockIds[i] == blockId)
                {
                    // Catalogue and Pick move a block to the front. Belt selection never reorders.
                    recent.Remove(blockId);
                    recent.Insert(0, blockId);
                    if (recent.Count > BeltSize) recent.RemoveAt(BeltSize);
                    if (useDeviceBelt) BlockiversePlayerStorage.SetString(RecentKey, SaveRecent());
                    SelectIndex(i);
                    return true;
                }
            }

            return false;
        }

        public void ToggleVisible()
        {
            if (IsVisible)
                Hide();
            else
                Show();
        }

        public void Show()
        {
            if (targetCanvas != null)
            {
                targetCanvas.enabled = true;
                PlayFeedback(BlockiverseAudioCue.InventoryOpen);
            }
            else if (visibilityRoot != null)
            {
                visibilityRoot.SetActive(true);
                PlayFeedback(BlockiverseAudioCue.InventoryOpen);
            }
        }

        public void Hide()
        {
            Hide(playFeedback: true);
        }

        void Hide(bool playFeedback)
        {
            if (targetCanvas != null)
            {
                targetCanvas.enabled = false;
                if (playFeedback)
                    PlayFeedback(BlockiverseAudioCue.InventoryClose);
            }
            else if (visibilityRoot != null)
            {
                visibilityRoot.SetActive(false);
                if (playFeedback)
                    PlayFeedback(BlockiverseAudioCue.InventoryClose);
            }
        }

        void RefreshLabel()
        {
            if (selectedBlockLabel == null)
                return;

            selectedBlockLabel.text = blockIds.Count == 0
                ? "No block"
                : registry.Get(SelectedBlockId).Name;
        }

        void Awake()
        {
            if (targetCanvas == null && visibilityRoot == null)
                targetCanvas = GetComponent<Canvas>();

            if (visibilityRoot == null && targetCanvas != null)
                visibilityRoot = targetCanvas.gameObject;

            if (registry == null)
            {
                ConfigureFromDefaultCatalog(selectedBlockLabel);
                useDeviceBelt = Application.isPlaying;
                if (useDeviceBelt) LoadRecent(BlockiversePlayerStorage.GetString(RecentKey, string.Empty));
            }

            Hide(playFeedback: false);
        }

        void PlayFeedback(BlockiverseAudioCue cue)
        {
            DiscoverFeedback();
            audioCuePlayer?.PlayCue(cue);
        }

        void DiscoverFeedback()
        {
            if (!Application.isPlaying)
                return;

            if (audioCuePlayer == null)
                audioCuePlayer = FindAnyObjectByType<BlockiverseAudioCuePlayer>();
        }
    }
}
