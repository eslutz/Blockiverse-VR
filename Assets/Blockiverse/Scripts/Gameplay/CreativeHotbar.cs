using System;
using System.Collections.Generic;
using System.Linq;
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
        readonly List<BlockId> recent = new(10);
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

            recent.Clear();
            for (int i = 0; i < blockIds.Count && recent.Count < 10; i++)
                if (!recent.Contains(blockIds[i])) recent.Add(blockIds[i]);
            selectedIndex = 0;
            RefreshLabel();
        }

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

        public void SelectNext()
        {
            if (blockIds.Count == 0)
                return;

            SelectIndex((selectedIndex + 1) % blockIds.Count);
        }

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
                    if (recent.Count > 10) recent.RemoveAt(10);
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
                ConfigureDefault(selectedBlockLabel);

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
