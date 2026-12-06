using System;

/// <summary>
/// Work native objects do at the moment the frame is drawn (unity/NATIVE_PLAN.md S11), after all of the game's updates. A
/// module that changes a mesh several times in a frame (footprints laid after the tracks' own update) bakes it once here,
/// so what is drawn is what the bridge drew: the state at render time. Called by the renderer before it draws.
/// </summary>
public static class NativeFrame
{
    public static event Action BeforeDraw;

    internal static void Run()
    {
        // a new frame for the material cache (the bridge's scene copy used to start it; the main world no longer goes through it)
        NativeRender.MaterialCache.NextFrame();
        var all = BeforeDraw;
        if (all == null) return;
        // the list of hooks is taken apart again only when one is added or removed (GetInvocationList makes a new array)
        if (!ReferenceEquals(all, listOf))
        {
            listOf = all;
            list = all.GetInvocationList();
        }
        // each hook timed under its own name (FrameStats: the perf runs list the slowest)
        foreach (var d in list)
        {
            if (!names.TryGetValue(d, out var name))
                names[d] = name = "draw:" + (d.Target is Tracked t ? "tree " + t.Name : Owner(d.Method.DeclaringType));
            using (NativeRender.FrameStats.Time(name)) ((Action)d)();
        }
    }

    /// <summary>For the -autoshot-garbage test: every hook, by the name it is timed under.</summary>
    internal static System.Collections.Generic.List<(string name, Action run, Tracked tree)> Hooks()
    {
        var all = new System.Collections.Generic.List<(string, Action, Tracked)>();
        if (BeforeDraw == null) return all;
        foreach (var d in BeforeDraw.GetInvocationList())
            all.Add(("draw:" + (d.Target is Tracked t ? "tree " + t.Name : Owner(d.Method.DeclaringType)), (Action)d, d.Target as Tracked));
        return all;
    }

    private static Action listOf;
    private static Delegate[] list;

    /// <summary>The class a hook was written in: a lambda's own compiler-made class ("&lt;&gt;c__DisplayClass49_0") named by the one around it.</summary>
    private static string Owner(Type type)
    {
        while (type != null && type.Name.StartsWith("<", StringComparison.Ordinal) && type.DeclaringType != null) type = type.DeclaringType;
        return type?.Name ?? "?";
    }

    private static readonly System.Collections.Generic.Dictionary<Delegate, string> names = new System.Collections.Generic.Dictionary<Delegate, string>();

    /// <summary>Forgets every hook (a reload).</summary>
    internal static void Clear()
    {
        BeforeDraw = null;
        listOf = null;
        list = null;
        names.Clear();
    }
}
