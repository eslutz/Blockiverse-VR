#if UNITY_EDITOR || (UNITY_ANDROID && DEBUG && BLOCKIVERSE_REVIEW_ROUTE)
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Blockiverse.Networking;
using Unity.Profiling;
using Unity.Profiling.LowLevel;
using Unity.Profiling.LowLevel.Unsafe;
using UnityEngine;
using UnityEngine.Rendering;

namespace Blockiverse.UI
{
    public sealed partial class BlockiverseReviewRoute
    {
        // Opt-in attribution only. Normal route recorders deliberately prefer
        // the main thread, which can be waiting on work submitted elsewhere.
        // Collect other threads too, without summing overlapping markers.
        sealed class GraphicsTrace : IDisposable
        {
            static readonly string[] Markers =
            {
                "RenderLoop", "Gfx.PresentFrame", "Gfx.WaitForPresentOnGfxThread",
                "Gfx.WaitForGfxCommandsFromMainThread", "Gfx.WaitForRenderThread",
                "Gfx.CreateGraphicsPipelineImpl", "Shader.CreateGPUProgram",
                "Shader.Parse", "XR.WaitForGPU", "XR.WaitForFrame", "XR.BeginFrame", "XR.EndFrame"
            };
            static readonly string[] Keywords =
            {
                "_MAIN_LIGHT_SHADOWS", "_ADDITIONAL_LIGHTS", "_ADDITIONAL_LIGHT_SHADOWS",
                "_SHADOWS_SOFT", "_CASTING_PUNCTUAL_LIGHT_SHADOW", "FOG_EXP2"
            };
            const string Header = "run,leg,sample,elapsed,variants,states,metaAppCpu,metaAppGpu,metaCompositorDrops," +
                "xrGpuMs,xrDrops,fallbackHands,shadowBody,metaAvatarAvailable";
            const int Values = 11;
            static readonly int Width = Values + Keywords.Length + Markers.Length;
            readonly float[] rows = new float[8192 * Width];
            readonly ProfilerRecorder[] counters = new ProfilerRecorder[Markers.Length];
            readonly Dictionary<string, int> initial = new(StringComparer.Ordinal);
            readonly bool logging = GraphicsSettings.logWhenShaderIsCompiled;
            GraphicsStateCollection collection;
            BlockiverseNetworkAvatarRig avatar;
            int samples;
            bool disposed;

            public void Start(string leg)
            {
                avatar = FindAnyObjectByType<BlockiverseNetworkAvatarRig>();
                var handles = new List<ProfilerRecorderHandle>();
                ProfilerRecorderHandle.GetAvailable(handles);
                foreach (var handle in handles)
                {
                    var d = ProfilerRecorderHandle.GetDescription(handle);
                    if (d.UnitType != ProfilerMarkerDataUnit.TimeNanoseconds) continue;
                    int index = Array.IndexOf(Markers, d.Name);
                    if (index < 0 || counters[index].Valid) continue;
                    counters[index] = new ProfilerRecorder(handle, 1,
                        ProfilerRecorderOptions.Default | ProfilerRecorderOptions.StartImmediately);
                }
                GraphicsSettings.logWhenShaderIsCompiled = true;
                collection = new GraphicsStateCollection();
                bool started = collection.BeginTrace();
                Debug.Log($"[ReviewGraphics] {leg} {SystemInfo.graphicsDeviceType} tracing={started}");
            }

            // Enumerate variants only before and after measurement. Even reading
            // keyword names during the crossing could introduce a GC allocation.
            public void Snapshot(string leg, bool before)
            {
                if (collection == null || !collection.isTracing) return;
                var variants = new List<GraphicsStateCollection.ShaderVariant>();
                collection.GetVariants(variants);
                foreach (var variant in variants)
                {
                    if (variant.shader == null) continue;
                    string key = $"{variant.shader.name} pass={variant.passId.SubshaderIndex}/{variant.passId.PassIndex} " +
                        string.Join(" ", Array.ConvertAll(variant.keywords, keyword => keyword.name));
                    int states = collection.GetGraphicsStateCountForVariant(variant);
                    if (before) initial[key] = states;
                    else if (!initial.TryGetValue(key, out int previous))
                        Debug.Log($"[ReviewGraphics] {leg} new states={states} {key}");
                    else if (previous != states)
                        Debug.Log($"[ReviewGraphics] {leg} {previous}->{states} {key}");
                }
            }

            public void Row(int sample, float elapsed, float xrGpuMs, int xrDrops)
            {
                if (sample != samples || samples >= rows.Length / Width)
                    throw new InvalidOperationException("Unexpected graphics sample.");
                int at = samples++ * Width;
                rows[at++] = elapsed;
                rows[at++] = collection.isTracing ? collection.variantCount : -1;
                rows[at++] = collection.isTracing ? collection.totalGraphicsStateCount : -1;
                MetaPlatform.ReviewFrameMetrics.Read(out rows[at], out rows[at + 1], out rows[at + 2]);
                at += 3;
                rows[at++] = xrGpuMs;
                rows[at++] = xrDrops;
                rows[at++] = avatar == null ? -1 : avatar.FallbackRenderersVisible ? 1 : 0;
                rows[at++] = avatar == null ? -1 : avatar.ShadowBodyRoot != null && avatar.ShadowBodyRoot.gameObject.activeInHierarchy ? 1 : 0;
                rows[at++] = avatar == null ? -1 : avatar.MetaAvatarAvailable ? 1 : 0;
                foreach (string keyword in Keywords) rows[at++] = Shader.IsKeywordEnabled(keyword) ? 1 : 0;
                foreach (var recorder in counters)
                    rows[at++] = recorder.Valid && recorder.Count > 0 ? recorder.LastValue * 1e-6f : -1;
            }

            public void Write(string receiptPath, string run, string leg)
            {
                foreach (var variant in initial)
                    Debug.Log($"[ReviewGraphics] {leg} initial states={variant.Value} {variant.Key}");
                Snapshot(leg, false);
                using var file = new StreamWriter(Path.ChangeExtension(receiptPath, ".graphics.csv"), append: leg != "digging");
                if (file.BaseStream.Position == 0)
                    file.WriteLine(Header + "," + string.Join(",", Keywords) + "," + string.Join(",", Markers));
                var number = new char[48];
                for (int sample = 0; sample < samples; ++sample)
                {
                    file.Write($"{run},{leg},{sample}");
                    for (int column = 0; column < Width; ++column)
                    {
                        file.Write(',');
                        if (!rows[sample * Width + column].TryFormat(number, out int length, "0.######", CultureInfo.InvariantCulture))
                            throw new InvalidOperationException("Graphics sample exceeds output buffer.");
                        file.Write(number, 0, length);
                    }
                    file.WriteLine();
                }
            }

            public void Dispose()
            {
                if (disposed) return;
                disposed = true;
                GraphicsSettings.logWhenShaderIsCompiled = logging;
                foreach (var recorder in counters) if (recorder.Valid) recorder.Dispose();
                if (collection == null) return;
                if (collection.isTracing) collection.EndTrace();
                UnityEngine.Object.Destroy(collection);
                collection = null;
            }
        }
    }
}
#endif
