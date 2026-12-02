using System;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>
/// A small readout at the top of the screen of how fast the game runs, switched on in Settings (Graphics, Performance
/// overlay): pictures a second, the average and the slowest frame, and how long the processor and the graphics chip took
/// over a frame (FrameTimingManager; the GPU's time shows only where the driver reports it). Refreshed twice a second, so
/// the numbers can be read. It sits just under the plates at the top left, however many of them show, so it never covers
/// one (the unread letters' plate comes and goes). GameHost.Update ticks it once a Unity frame, from the loading screen on.
/// </summary>
public static class PerfOverlay
{
    /// <summary>Shown or not (GameSettings.perfOverlay).</summary>
    public static bool Enabled;

    private const double REFRESH_MS = 500;

    private static UiNode box;
    /// <summary>the plates at the top left (coins, warmth, and unread letters while there are some) that the readout goes under</summary>
    private static VisualElement stats;
    private static readonly FrameTiming[] timing = new FrameTiming[1];
    private static double frameMs, worstMs, cpuMs, gpuMs;
    private static int frames, timed, gpuTimed;

    public static void Tick()
    {
        var page = Page.Body;
        if (!Enabled || page == null || page.ve.panel == null)
        {
            if (box != null)
            {
                box.Remove();
                box = null;
            }
            Reset();
            return;
        }
        // a scene reload makes the page anew, so the readout is put back on the new one
        if (box == null || box.ve.panel == null)
        {
            box = new UiNode("div", "perf");
            box.MountIn(page.ve);
            box.Text = "…";
            Reset();
            place(page.ve);
        }

        FrameTimingManager.CaptureFrameTimings();
        double dt = Time.unscaledDeltaTime * 1000.0;
        frameMs += dt;
        worstMs = Math.Max(worstMs, dt);
        frames++;
        if (FrameTimingManager.GetLatestTimings(1, timing) > 0)
        {
            cpuMs += timing[0].cpuFrameTime;
            timed++;
            if (timing[0].gpuFrameTime > 0)
            {
                gpuMs += timing[0].gpuFrameTime;
                gpuTimed++;
            }
        }
        if (frameMs < REFRESH_MS) return;

        double avg = frameMs / Math.Max(1, frames);
        string text = $"{1000.0 / Math.Max(0.01, avg):0} FPS   {avg:0.0} ms   max {worstMs:0.0} ms";
        if (timed > 0)
        {
            text += $"\nCPU {cpuMs / timed:0.0} ms";
            if (gpuTimed > 0) text += $"   GPU {gpuMs / gpuTimed:0.0} ms";
        }
        box.Text = text;
        place(Page.Body.ve);
        Reset();
    }

    /// <summary>
    /// Just under the plates at the top left, however many show; where none show (the menus, the loading screen), where they
    /// would be.
    /// </summary>
    private static void place(VisualElement page)
    {
        if (stats == null || stats.panel == null) stats = page.Q(className: "stats");
        float top = 156;
        if (stats != null && stats.panel != null && shown(stats))
        {
            var b = stats.worldBound;
            if (b.height > 1 && !float.IsNaN(b.yMax)) top = b.yMax - page.worldBound.yMin;
        }
        if (Math.Abs(box.resolvedStyle.top - top) > 0.5f) box.style.top = top;
    }

    private static bool shown(VisualElement e)
    {
        for (var v = e; v != null; v = v.parent)
            if (v.resolvedStyle.display == DisplayStyle.None || v.resolvedStyle.visibility == Visibility.Hidden) return false;
        return true;
    }

    private static void Reset()
    {
        frameMs = worstMs = cpuMs = gpuMs = 0;
        frames = timed = gpuTimed = 0;
    }
}
