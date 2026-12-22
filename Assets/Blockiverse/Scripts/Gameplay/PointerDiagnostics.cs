#if UNITY_EDITOR || DEBUG
using System;
using Blockiverse.Core;
using Blockiverse.Networking;
using UnityEngine;
using UnityEngine.UIElements;

namespace Blockiverse.Gameplay
{
    // Observe both sides of the XR-to-Toolkit handoff. Never read text, form
    // values, speech, or guesses about hand order from Toolkit pointer IDs.
    public static class PointerDiagnostics
    {
        static string Control(VisualElement element)
        {
            for (var node = element; node != null; node = node.parent)
                if (node.name != null && node.name.StartsWith("bv-", StringComparison.Ordinal))
                    return BlockiverseTraceRecord.EscapeJson(node.name);
            return element?.GetType().Name ?? "";
        }

        static string Point(Vector3? value) => value is { } p
            ? FormattableString.Invariant($"[{p.x:R},{p.y:R},{p.z:R}]") : "null";

        public static void Record(BlockiverseControllerRole hand, in InteractionAim aim,
            Vector3? endpoint, UIDocument document, VisualElement hover, string edge, bool used, bool took)
        {
            if (!BlockiverseTrace.Enabled) return;
            var c = aim.Context;
            string target = c.OverUi ? "panel" : c.PanelOpen ? "blocked" :
                c.Drop != 0 ? $"drop-{c.Drop}" : c.Actor is { } actor ? $"actor-{actor.Id}" :
                c.Block.HasValue || c.Site != UseVerb.None ? c.Target.ToString() : aim.Outline?.ToString() ?? "";
            string panel = document != null ? BlockiverseTraceRecord.EscapeJson(document.name) : "";
            BlockiverseTrace.Write("pointer", "sample",
                $"{{\"hand\":\"{hand}\",\"hit\":{Point(aim.HitPoint)},\"endpoint\":{Point(endpoint)}," +
                $"\"target\":\"{target}\",\"panel\":\"{panel}\",\"hover\":\"{Control(hover)}\"," +
                $"\"trigger\":\"{edge}\",\"use\":\"{(used ? aim.Decision.Trigger.ToString() : "")}\"," +
                $"\"take\":\"{(took ? aim.Decision.Grip.ToString() : "")}\"}}");
        }

        public static void Surface(string phase, string screen, int pointer, VisualElement element)
        {
            if (!BlockiverseTrace.Enabled) return;
            BlockiverseTrace.Write("pointer", phase,
                $"{{\"screen\":\"{BlockiverseTraceRecord.EscapeJson(screen)}\",\"pointer\":{pointer},\"control\":\"{Control(element)}\"}}");
        }
    }
}
#endif
