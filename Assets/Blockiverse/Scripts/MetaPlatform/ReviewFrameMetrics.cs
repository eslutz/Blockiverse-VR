#if UNITY_EDITOR || (UNITY_ANDROID && DEBUG && BLOCKIVERSE_REVIEW_ROUTE)
namespace Blockiverse.MetaPlatform
{
    // These optional runtime counters are distinct from VrApi stale frames.
    // Preserve the raw samples. A missing metric is not a zero-duration frame.
    public static class ReviewFrameMetrics
    {
        public static void Read(out float cpu, out float gpu, out float drops)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            cpu = OVRPlugin.GetPerfMetricsFloat(OVRPlugin.PerfMetrics.App_CpuTime_Float) ?? -1;
            gpu = OVRPlugin.GetPerfMetricsFloat(OVRPlugin.PerfMetrics.App_GpuTime_Float) ?? -1;
            drops = OVRPlugin.GetPerfMetricsInt(OVRPlugin.PerfMetrics.Compositor_DroppedFrameCount_Int) ?? -1;
#else
            cpu = gpu = drops = -1;
#endif
        }
    }
}
#endif
