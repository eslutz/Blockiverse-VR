#if UNITY_EDITOR || DEBUG
using Blockiverse.Core;
using Blockiverse.Gameplay;
using UnityEngine;
using UnityEngine.UIElements;
using UnityEngine.XR.Interaction.Toolkit.UI;

namespace Blockiverse.VR
{
    public sealed partial class BlockiverseCreativeInputBridge
    {
        sealed partial class Hand
        {
            public bool Used, Took;
            bool wasHeld, changed;
            float nextSample;
            VisualElement hovered;
            UIDocument document;

            // XRI supplies the actual Toolkit hover. Its tracked pointer index is
            // assigned dynamically and is unrelated to the controller's side.
            public void ObserveHover(bool attach)
            {
                hovered = null;
                document = null;
                wasHeld = Used = Took = false;
                changed = true;
                if (Ray == null) return;
                if (attach)
                {
                    Ray.uiHoverEntered.AddListener(Enter);
                    Ray.uiHoverExited.AddListener(Exit);
                }
                else
                {
                    Ray.uiHoverEntered.RemoveListener(Enter);
                    Ray.uiHoverExited.RemoveListener(Exit);
                }
            }

            void Enter(UIHoverEventArgs args)
            {
                hovered = args.visualElement;
                document = args.uiDocument;
                changed = true;
            }

            void Exit(UIHoverEventArgs args)
            {
                if (hovered != args.visualElement) return;
                hovered = null;
                document = null;
                changed = true;
            }

            public void TracePointer(BlockiverseInputRig rig)
            {
                bool used = Used, took = Took;
                Used = Took = false;
                if (!BlockiverseTrace.Enabled || rig == null || Ray == null) return;
                rig.TryReadUiPress(Role, out var held);
                if (!changed && !used && !took && held == wasHeld && Time.unscaledTime < nextSample) return;
                nextSample = Time.unscaledTime + .25f;
                changed = false;
                string edge = held == wasHeld ? (held ? "held" : "idle") : (held ? "press" : "release");
                wasHeld = held;
                PointerDiagnostics.Record(Role, Aim, Reticle.Endpoint, document, hovered, edge, used, took);
            }
        }
    }
}
#endif
