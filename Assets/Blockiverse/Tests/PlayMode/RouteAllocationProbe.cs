#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor.Profiling;
using UnityEditorInternal;
using UnityEngine;
using UnityEngine.Profiling;

namespace Blockiverse.Tests.PlayMode
{
    // Limit the expensive stack capture to windows around outliers from the device receipts.
    // Capture only main-thread samples. No gameplay object retains the trace or its frames.
    internal sealed class RouteAllocationProbe : IDisposable
    {
        readonly bool wasOn = Profiler.enabled;
        readonly bool hadStacks = Profiler.enableAllocationCallstacks;
        readonly bool binary = Profiler.enableBinaryLog;
        readonly string logFile = Profiler.logFile;
        readonly List<ulong> addresses = new();
        readonly StringBuilder path = new();
        readonly List<(string name, double start, string file)> traces = new();
        readonly DirectoryInfo folder;
        readonly StreamWriter log;
        bool recording;
        string leg;
        double start;
        public int Allocations { get; private set; }

        public RouteAllocationProbe()
        {
            folder = Directory.CreateDirectory("TestResults/Unity/RouteProfile");
            log = File.CreateText(Path.Combine(folder.FullName, "allocations.tsv"));
            log.WriteLine("leg\twindowStart\tframe\tbytes\tstack");
        }

        public void Sample(string name)
        {
            double now = Time.realtimeSinceStartupAsDouble;
            if (leg != name)
            {
                Stop();
                leg = name;
                start = now;
                log.Flush();
            }
            double elapsed = now - start;
            bool window = name switch
            {
                "night-walk" => elapsed >= 40.5 && elapsed < 43,
                "underwater" or "pack-open" => elapsed >= 17 && elapsed < 20.5,
                "storm-new-terrain" => elapsed < 1 || elapsed >= 25.5 && elapsed < 27 ||
                                       elapsed >= 42.5 && elapsed < 44.5,
                "lodge" or "blizzard-camp" => elapsed < 1.8,
                _ => false
            };
            if (!window) { Stop(); return; }
            if (recording) return;
            // Batch mode has no live Profiler window, so persist the short slices
            // and read their call trees after measuring the route.
            string file = Path.Combine(folder.FullName, $"{name}-{traces.Count}");
            traces.Add((name, elapsed, file + ".raw"));
            Profiler.logFile = file;
            Profiler.enableBinaryLog = true;
            Profiler.enableAllocationCallstacks = true;
            Profiler.enabled = true;
            recording = true;
        }

        void Stop()
        {
            if (!recording) return;
            Profiler.enabled = false;
            Profiler.enableBinaryLog = false;
            Profiler.logFile = "";
            recording = false;
        }

        public void Summarize()
        {
            Stop();
            foreach (var trace in traces)
            {
                if (!ProfilerDriver.LoadProfile(trace.file, false))
                    throw new IOException("Could not read allocation trace " + trace.file);
                for (int i = ProfilerDriver.firstFrameIndex; i <= ProfilerDriver.lastFrameIndex; i++)
                    Inspect(trace.name, trace.start, i);
                log.Flush();
            }
        }

        void Inspect(string name, double elapsed, int index)
        {
            if (index < 0) return;
            using var frame = ProfilerDriver.GetRawFrameDataView(index, 0);
            if (!frame.valid) return;
            int alloc = frame.GetMarkerId("GC.Alloc");
            long total = 0;
            for (int i = 0; i < frame.sampleCount; i++)
            {
                if (frame.GetSampleMarkerId(i) != alloc || frame.GetSampleMetadataCount(i) == 0) continue;
                long bytes = frame.GetSampleMetadataAsLong(i, 0);
                total += bytes;
                Allocations++;
                // The late storm hitch followed a collection. Include the many
                // small allocations as well as single large buffers in this leg.
                if (bytes < 4096 && name != "storm-new-terrain") continue;
                addresses.Clear();
                path.Clear();
                frame.GetSampleCallstack(i, addresses);
                foreach (var address in addresses)
                {
                    var method = frame.ResolveMethodInfo(address).methodName;
                    if (!string.IsNullOrEmpty(method)) path.Append(method).Append(" / ");
                }
                if (path.Length == 0)
                    for (int parent = i - 1; parent >= 0; parent--)
                        if (parent + frame.GetSampleChildrenCountRecursive(parent) >= i)
                            path.Append(frame.GetSampleName(parent)).Append(" / ");
                log.WriteLine(FormattableString.Invariant($"{name}\t{elapsed:F3}\t{index}\t{bytes}\t{path}"));
            }
            log.WriteLine(FormattableString.Invariant($"{name}\t{elapsed:F3}\t{index}\t{total}\tTOTAL"));
        }

        public void Dispose()
        {
            Stop();
            Profiler.logFile = logFile;
            Profiler.enableBinaryLog = binary;
            Profiler.enableAllocationCallstacks = hadStacks;
            Profiler.enabled = wasOn;
            log.Dispose();
        }
    }
}
#endif
