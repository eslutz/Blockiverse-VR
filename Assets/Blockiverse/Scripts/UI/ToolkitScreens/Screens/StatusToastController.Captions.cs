using Blockiverse.Core;
using Blockiverse.Gameplay;
using Blockiverse.Npc;
using UnityEngine;
using UnityEngine.UIElements;

namespace Blockiverse.UI
{
    public sealed partial class StatusToastController
    {
        Label words;
        VisualElement speechBox;
        JournalSymbol microphone;
        WorldSpaceUiPlacementController placement;
        BlockiverseFeedbackSettings mix;
        CreativeWorldManager captionWorld;
        NpcWorldPresenter presenter;
        bool capturing;
        int captionSize = -1;
        string lastUtterance;
        NpcKind lastSpeaker;
        CaptionRoll roll, transcript;
        float transcriptElapsed, transcriptDuration;

        public string CurrentCaption => words?.text ?? string.Empty;

        void BindCaptions()
        {
            placement = GetComponent<WorldSpaceUiPlacementController>();
            mix = FindRigComponent<BlockiverseFeedbackSettings>();
            captionWorld = FindWorldComponent<CreativeWorldManager>();
            UpdateCaptions();
        }

        void ClearCaptions()
        {
            ClearVoice();
            presenter = null;
            captionWorld = null;
            lastUtterance = null;
            roll = null;
            ShowWords("", 0);
        }

        public void ClearVoice()
        {
            transcript = null;
            SetRecording(false);
        }

        // The recording indicator remains visible when speech captions are off.
        public void SetRecording(bool value)
        {
            capturing = value;
            if (microphone != null)
                microphone.style.display = value ? DisplayStyle.Flex : DisplayStyle.None;
            if (speechBox != null)
                speechBox.style.display = value || !string.IsNullOrEmpty(CurrentCaption)
                    ? DisplayStyle.Flex : DisplayStyle.None;
        }

        public void ShowTranscript(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return;
            transcript = new CaptionRoll("You", text);
            transcriptElapsed = 0;
            transcriptDuration = Mathf.Clamp(1f + text.Length / 15f, 2.2f, 14f);
        }

        void UpdateCaptions()
        {
            if (words == null) return;
            if (placement != null) placement.PlaceCaptions(Host != null && Host.PanelInFront);
            if (presenter == null && captionWorld != null &&
                captionWorld.Presentation is BlockiverseWorldPresentation visual && visual != null)
                presenter = visual.GetComponent<NpcWorldPresenter>();
            int size = mix != null ? mix.CaptionPercent : 100;
            var speech = presenter != null ? presenter.Caption : default;
            if (lastUtterance != speech.Text || lastSpeaker != speech.Kind)
            {
                lastUtterance = speech.Text;
                lastSpeaker = speech.Kind;
                roll = string.IsNullOrEmpty(speech.Text) ? null :
                    new CaptionRoll(NpcCatalog.Get(speech.Kind).Name, speech.Text);
            }
            // A buffered reply can arrive with the recognition. Keep the player’s words
            // available on the card and do not spend their caption time under the resident.
            if (transcript != null && roll == null && (transcriptElapsed += Time.unscaledDeltaTime) >= transcriptDuration)
                transcript = null;
            var text = roll != null ? roll.At(speech.Progress) :
                transcript?.At(transcriptElapsed / transcriptDuration);
            ShowWords(text, size);
        }

        public void ShowWords(string text, int size)
        {
            if (words == null) return;
            if (size == 0) text = "";
            text ??= "";
            if (words.text == text && captionSize == size) return;
            if (size != captionSize)
            {
                captionSize = size;
                if (size > 0) words.style.fontSize = 26f * (size / 100f);
            }
            words.text = text;
            words.style.display = text.Length == 0 ? DisplayStyle.None : DisplayStyle.Flex;
            speechBox.style.display = capturing || text.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
        }
    }
}
