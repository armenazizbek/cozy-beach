using System;
using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

// Entry point (port of src/main.ts): sets up the UI document, lets the loading screen draw first, builds Game,
// and drives input, UI timers and the Three.js renderer each frame.

public class GameHost : MonoBehaviour
{
    public static GameHost Instance { get; private set; }
    public Game game { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        // leave a trace of who asked the game to close, so an unexpected quit can be found in the player log
        Application.wantsToQuit += () =>
        {
            Debug.Log("Quit requested:\n" + System.Environment.StackTrace);
            return true;
        };
        // nothing in the game uses Unity's physics (the world is moved by the game's own code), so it is not stepped
        Physics.simulationMode = SimulationMode.Script;
        EnsureHost();
        // Main.unity holds no objects, so every scene load needs its host made again: Load Game, New Game and Main Menu all
        // reload the scene, and without this they left an empty scene (the last picture frozen on screen)
        SceneManager.sceneLoaded += (scene, mode) => EnsureHost();
    }

    private static void EnsureHost()
    {
        if (FindAnyObjectByType<GameHost>() == null)
        {
            var go = new GameObject("GameHost");
            go.AddComponent<GameHost>();
        }
    }

    private IEnumerator Start()
    {
        Instance = this;
        AutoShot.Trace("host start");
        // the old scene is gone now: what the last reload forgot can be destroyed (GameRenderer.Teardown)
        NativeRender.MaterialCache.DestroyRetired();
        NativeRender.TextureCache.DestroyRetired();
        THREE.Scene.ResetLayers();
        // Steam first: Deck detection and achievements already earned need it before the game is built
        SteamService.Init();
        var saved = Settings.loadSettings();
        Loc.Init(saved.language);
        // the performance overlay shows over the loading screen too, before the game applies the rest of the settings
        PerfOverlay.Enabled = saved.perfOverlay;
        SteamBridge.unlockHandler = SteamService.UnlockAchievement;
        SteamService.overlayChanged = open => { if (open) game?.onFocusLost(); };
        Page.Ensure();
        AutoShot.Trace("page ready");

        // let the loading screen reach the screen before the heavy work of building the world begins
        yield return null;
        yield return null;

        var canvas = Page.Scene;
        var ui = Page.Ui;
        // the world is built a piece at a time, so the loading screen keeps moving; the game is handed over once it is whole
        var pieces = Prebuilt.MakeAll();
        while (pieces.MoveNext())
        {
            LoadingScreen.Progress(Prebuilt.Progress * 0.4);
            yield return pieces.Current;
        }
        AutoShot.Trace("big pieces made");
        // -autoshot-seed: the rest of the world starts from a known point of the sequence, however many frames loading took
        if (JS.TestSeed is int seed) JS.Seed(seed + 1);
        var built = new Game(canvas, ui);
        // making the game's fields is a long frame of its own: the building starts on the next
        yield return null;
        yield return StartCoroutine(Stepped(built.build(), 0.4, 0.7, BUILD_STEPS));
        game = built;
        AutoShot.Trace("world built");
        yield return StartCoroutine(game.startCoroutine());
        AutoShot.Trace("ready to play");
    }

    /// <summary>About how many times Game.build pauses (yield return), for the loading bar.</summary>
    private const int BUILD_STEPS = 104;

    /// <summary>
    /// Runs one stage of the loading and moves the loading bar from one point to the next as its steps go by. At a
    /// LoadSlice.MayPause the stage goes straight on while this frame still has time for it, so the loading screen keeps
    /// moving without the loading taking frames it does not need.
    /// </summary>
    private static IEnumerator Stepped(IEnumerator stage, double from, double to, int steps)
    {
        int n = 0;
        while (true)
        {
            float t0 = Time.realtimeSinceStartup;
            LoadSlice.Begin();
            bool more;
            while ((more = stage.MoveNext()) && LoadSlice.GoOn(stage.Current)) n++;
            if (!more) break;
            n++;
            AutoShot.Trace($"loading step {from:0.00}+{n}: {(Time.realtimeSinceStartup - t0) * 1000:0} ms");
            LoadingScreen.Progress(from + (to - from) * Math.Min(1.0, (double)n / steps));
            yield return LoadSlice.ForUnity(stage.Current);
        }
    }

    private Game frameOf;
    private System.Action frameCall;

    private void Update()
    {
        // each part is named for the smoke test's garbage and time report (-autoshot-garbage); the game's own frame is inside "host:tick"
        using (NativeRender.FrameStats.Time("host:pump")) MainThread.Pump();
        using (NativeRender.FrameStats.Time("host:steam")) SteamService.Tick();
        using (NativeRender.FrameStats.Time("host:input")) game?.input?.poll();
        using (NativeRender.FrameStats.Time("host:page")) Page.Tick();
        using (NativeRender.FrameStats.Time("host:perf")) PerfOverlay.Tick();
        // the game's frame runs once it has started, and only with its own renderer (a reloading game's old one must not
        // run inside the new scene)
        var main = NativeRender.GameRenderer.Main;
        // (the game's frame as one delegate made per game, not a new one each frame)
        if (game != null && !ReferenceEquals(frameOf, game))
        {
            frameOf = game;
            frameCall = game.frame;
        }
        using (NativeRender.FrameStats.Time("host:tick")) main?.Tick(game != null && game.running && ReferenceEquals(game.renderer, main) ? frameCall : null);
        // native renderers follow a change of quality preset (Native/Draw.cs)
        using (NativeRender.FrameStats.Time("host:shadow")) ShadowPolicy.Tick();
    }

    private void OnApplicationPause(bool pauseStatus)
    {
        if (pauseStatus) GamepadInput.StopAllRumble();
    }

    private void OnApplicationFocus(bool focus)
    {
        // a repeatable smoke run (-autoshot-fixedstep) must not pause because the window lost focus
        if (!focus && !TestClock.Fixed) game?.onFocusLost();
    }

    private void OnApplicationQuit()
    {
        GamepadInput.StopAllRumble();
        game?.onQuit();
        SteamService.Shutdown();
    }

    private void OnDestroy()
    {
        GamepadInput.StopAllRumble();
        if (Instance == this) Instance = null;
    }

    /// <summary>Rebuilds the world from scratch (like location.reload() in the browser for Load Game / New Game / Main Menu).</summary>
    public static void Reload()
    {
        GamepadInput.StopAllRumble();
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        // a page reload wipes everything; here the old game has to be stopped and forgotten by hand, or it keeps running
        // its frame and timers inside the new scene (Load Game froze or closed the game)
        if (Instance != null) Instance.game = null;
        Page.Clear();
        NativeRender.GameRenderer.Teardown();
        SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
    }
}

/// <summary>
/// The loading screen's share of each frame: the loading marks the points where it may stop for a frame (MayPause), and
/// goes on past them until it has used this frame's time, so the screen keeps moving (and the steps are not one per frame,
/// which on a 60 Hz screen would make the loading itself much longer).
/// </summary>
public static class LoadSlice
{
    /// <summary>Work done in one frame before the loading lets the frame be drawn: with the frame's own drawing it stays
    /// within one refresh of a 60 Hz screen.</summary>
    private const double BUDGET_MS = 12;

    /// <summary>Yielded by a loading stage where it may stop for a frame; a plain null always stops.</summary>
    public static readonly object MayPause = new object();

    private static readonly System.Diagnostics.Stopwatch clock = new System.Diagnostics.Stopwatch();

    /// <summary>A frame's loading work starts now.</summary>
    public static void Begin() => clock.Restart();

    /// <summary>True when a stage that yielded this may go straight on in this frame.</summary>
    public static bool GoOn(object yielded) => ReferenceEquals(yielded, MayPause) && clock.Elapsed.TotalMilliseconds < BUDGET_MS;

    /// <summary>What to hand Unity for a yield: a MayPause waits one frame, like null.</summary>
    public static object ForUnity(object yielded) => ReferenceEquals(yielded, MayPause) ? null : yielded;
}
