using System.Linq;
using System;
using System.Collections;
using System.IO;
using UnityEngine;

/// <summary>
/// Smoke test for builds, off unless asked for:
///   Tidefinder.exe -autoshot "C:\some\folder" -screen-width 1280 -screen-height 720 -screen-fullscreen 0
/// It waits for the loading screen, saves 1-title.png and 1b-achievements.png, starts a game as Begin would, saves 2-camp.png and 3-sea.png,
/// writes the frame rate to the player log and quits. Saves go to a "saves" folder inside the shot folder, so real saves are
/// never read or written.
/// </summary>
public class AutoShot : MonoBehaviour
{
    private string dir;

    /// <summary>-autoshot-scenedump: every screenshot also gets a `.scene.json` of what was drawn (Core/SceneDump.cs).</summary>
    private static bool dumpScenes;

    /// <summary>The clock the test's waits and timings follow: real time, or frames x 1/60 s with -autoshot-fixedstep.</summary>
    private static float Now => (float)TestClock.Seconds;

    /// <summary>True while the smoke test runs; start-up checkpoints are only logged then.</summary>
    internal static bool Active { get; private set; }

    /// <summary>The -autoshot-tutorial run: the one run that reads and writes the first-run tips record (Core/Tips.cs).</summary>
    internal static bool TutorialRun { get; private set; }

    internal static void Trace(string what)
    {
        if (Active) Debug.Log($"[AutoShot] {Time.realtimeSinceStartup:0.00}s {what}");
    }

    /// <summary>The same from a worker thread (Unity's clock may only be read on the main thread).</summary>
    internal static void TraceOff(string what)
    {
        if (Active) Debug.Log($"[AutoShot] (worker) {what}");
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Init()
    {
        var args = Environment.GetCommandLineArgs();
        int i = Array.IndexOf(args, "-autoshot");
        if (i < 0) return;
        Active = true;
        NativeRender.FrameStats.Collect = true;
        TutorialRun = Array.IndexOf(args, "-autoshot-tutorial") >= 0;
        string dir = i + 1 < args.Length && !args[i + 1].StartsWith("-")
            ? args[i + 1]
            : Path.Combine(Application.persistentDataPath, "autoshot");
        Directory.CreateDirectory(dir);
        Storage.UseFolder(Path.Combine(dir, "saves"));
        Photos.exportRoot = Path.Combine(dir, "pictures");

        // the parity harness (unity/NATIVE_PLAN.md section 4): runs that can be compared picture by picture and object by object
        int si = Array.IndexOf(args, "-autoshot-seed");
        if (si >= 0 && si + 1 < args.Length && int.TryParse(args[si + 1], out int seed)) JS.UseTestSeed(seed);
        if (Array.IndexOf(args, "-autoshot-fixedstep") >= 0) TestClock.UseFixedStep();
        dumpScenes = Array.IndexOf(args, "-autoshot-scenedump") >= 0;
        Debug.Log($"[AutoShot] harness: seed {(JS.TestSeed?.ToString() ?? "none")}, clock {(TestClock.Fixed ? "fixed 1/60 s per frame" : "real time")}, scene dumps {(dumpScenes ? "on" : "off")}");
        // -autoshot-film: the game plays itself for the recorder (Core/Film.cs); a film is always made on the stepped clock
        if (Film.Requested)
        {
            TestClock.UseFixedStep();
            Film.Setup(dir);
        }

        var go = new GameObject("AutoShot");
        DontDestroyOnLoad(go);
        go.AddComponent<AutoShot>().dir = dir;
    }

    private IEnumerator Start()
    {
        Debug.Log($"[AutoShot] writing to {dir}");
        if (Film.Requested) StartCoroutine(Film.Frames());
        float t0 = Time.realtimeSinceStartup;
        // the loading screen is photographed part way through, and its frames are counted: the sea should keep moving
        bool loadingShot = false;
        int loadingFrames = 0, loadingSlow = 0;
        float longestFrame = 0;
        // real frame times, measured here: with -autoshot-fixedstep Unity's own delta time is the fixed step
        float lastFrame = Time.realtimeSinceStartup;
        while ((GameHost.Instance == null || GameHost.Instance.game == null || !GameHost.Instance.game.loaded)
               && Time.realtimeSinceStartup - t0 < 180)
        {
            float frameNow = Time.realtimeSinceStartup, frameDt = frameNow - lastFrame;
            lastFrame = frameNow;
            if (GameHost.Instance != null)
            {
                loadingFrames++;
                longestFrame = Math.Max(longestFrame, frameDt);
                if (frameDt > 1f / 30) loadingSlow++;
                if (frameDt > 0.1f) Debug.Log($"[AutoShot] {Time.realtimeSinceStartup:0.00}s slow loading frame: {frameDt * 1000:0} ms");
            }
            if (!loadingShot && GameHost.Instance != null && GameHost.Instance.game == null && Time.realtimeSinceStartup - t0 > 1.2f)
            {
                loadingShot = true;
                yield return Shot("0-loading.png");
                continue;
            }
            yield return null;
        }
        Debug.Log($"[AutoShot] loading screen: {loadingFrames} frames, longest {longestFrame * 1000:0} ms");
        Debug.Log($"[AutoShot] loading pacing: worst frame {longestFrame * 1000:0} ms, {loadingSlow} of {loadingFrames} frames over 33 ms, ready after {Time.realtimeSinceStartup:0.00} s");
        var game = GameHost.Instance != null ? GameHost.Instance.game : null;
        if (game == null || !game.loaded)
        {
            Debug.LogError("[AutoShot] the game did not finish loading within 180 s");
            yield return Shot("0-stuck.png");
            Quit(1);
            yield break;
        }
        Debug.Log($"[AutoShot] loaded after {Time.realtimeSinceStartup - t0:0.0} s");
        Debug.Log("[AutoShot] context: " + Context());
        // -autoshot-selfcheck: the native building blocks checked against the Three code they replace (Native/SelfCheck.cs)
        if (SelfCheck.Requested)
        {
            yield return Wait(1);
            Quit(SelfCheck.Run() == 0 ? 0 : 2);
            yield break;
        }
        // -autoshot-novsync: measure with VSync off and no frame limit, whatever the player's settings say
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-autoshot-novsync") >= 0) FramePacing.Apply(false, 0);
        // -autoshot-film <scenes>: films the scenes named (Core/Film.cs), then quits. Nothing waits for the screen here: a
        // frame is filmed as soon as it is drawn
        if (Film.Requested)
        {
            FramePacing.Apply(false, 0);
            yield return new Film(this, dir).Run();
            Quit(0);
            yield break;
        }

        // let the boot screen fade and the title camera settle
        yield return Wait(6);
        yield return Shot("1-title.png");

        // -autoshot-load <id>: load that save (from this test's own saves folder) the way Load Game does, and photograph it
        var args = Environment.GetCommandLineArgs();
        int li = Array.IndexOf(args, "-autoshot-load");
        if (li >= 0 && li + 1 < args.Length)
        {
            string id = args[li + 1];
            var snap = SaveGame.readSave(id);
            Debug.Log(snap != null
                ? $"[AutoShot] save {id} reads: coins {snap.data.coins}, day {snap.data.day}"
                : $"[AutoShot] save {id} does NOT read");
            SaveGame.requestLoad(id);
            var old = game;
            GameHost.Reload();
            t0 = Time.realtimeSinceStartup;
            while ((GameHost.Instance == null || GameHost.Instance.game == null || GameHost.Instance.game == old || !GameHost.Instance.game.loaded)
                   && Time.realtimeSinceStartup - t0 < 180)
                yield return null;
            game = GameHost.Instance != null ? GameHost.Instance.game : null;
            if (game == null || game == old) { Debug.LogError("[AutoShot] the game did not come back after loading"); Quit(1); yield break; }
            Debug.Log($"[AutoShot] reloaded with the save after {Time.realtimeSinceStartup - t0:0.0} s; load failed flag: {SaveGame.lastLoadFailed}; mouse {(Cursor.lockState == CursorLockMode.Locked ? "captured" : "free, cursor showing")}");
            yield return Wait(5);
            yield return Shot("1c-loaded.png");
            // the same measurements in a played save, which has more on the beach than a new game
            yield return Measure("save standing");
            game.input.held.Add("KeyW");
            yield return Wait(1);
            yield return Measure("save walking");
            game.input.held.Clear();
            Quit(0);
            yield break;
        }

        // -autoshot-pad: drive the title menu with a virtual controller (D-pad down from New Game, then A) and check Settings opens
        if (Array.IndexOf(args, "-autoshot-pad") >= 0)
        {
            var pad = UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Gamepad>();
            IEnumerator Press(UnityEngine.InputSystem.LowLevel.GamepadButton b)
            {
                UnityEngine.InputSystem.InputSystem.QueueStateEvent(pad, new UnityEngine.InputSystem.LowLevel.GamepadState().WithButton(b));
                yield return Wait(0.15f);
                UnityEngine.InputSystem.InputSystem.QueueStateEvent(pad, new UnityEngine.InputSystem.LowLevel.GamepadState());
                yield return Wait(0.35f);
                Debug.Log("[AutoShot] pad " + b + " -> focused: " + (MenuNav.Current.IsNull ? "(nothing)" : MenuNav.Current.Text));
                Debug.Log("[AutoShot] pad sees " + game.smokeTestPadInfo());
            }
            Debug.Log("[AutoShot] pad sees " + game.smokeTestPadInfo());
            yield return Press(UnityEngine.InputSystem.LowLevel.GamepadButton.DpadDown);
            yield return Press(UnityEngine.InputSystem.LowLevel.GamepadButton.South);
            yield return Wait(0.8f);
            Debug.Log("[AutoShot] pad: settings open = " + (MenuNav.Find(UiRoot.Root, v => v.ClassListContains("settings-card")).Count > 0));
            yield return Shot("1p-pad.png");
            yield return Press(UnityEngine.InputSystem.LowLevel.GamepadButton.East);
            yield return Wait(0.5f);
            Debug.Log("[AutoShot] pad: settings closed by B = " + (MenuNav.Find(UiRoot.Root, v => v.ClassListContains("settings-card")).Count == 0));
            UnityEngine.InputSystem.InputSystem.RemoveDevice(pad);
        }

        // -autoshot-mouse: the title menu and settings driven by a virtual mouse through the real input path (Input System, then
        // the panel, picking, hover and click), which the other runs never use; each check logs ok or FAIL (unity/UI_PLAN.md 3)
        if (Array.IndexOf(args, "-autoshot-mouse") >= 0)
        {
            // by default the Input System turns keyboards and mice off while the window is not in front, which would switch
            // this virtual one off too whenever someone uses the PC during a test run; the run's devices ignore focus
            UnityEngine.InputSystem.InputSystem.settings.backgroundBehavior = UnityEngine.InputSystem.InputSettings.BackgroundBehavior.IgnoreFocus;
            var mouse = UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Mouse>("AutoShotMouse");
            mouse.MakeCurrent();
            int failures = 0;
            var at = new Vector2(Screen.width / 2f, Screen.height / 2f);
            void Check(string what, bool ok)
            {
                Debug.Log($"[AutoShot] mouse: {what}: {(ok ? "ok" : "FAIL")}");
                if (!ok) failures++;
            }
            // a point on the panel, as the Input System's screen position (origin at the bottom left)
            Vector2 ToScreen(Vector2 panel)
            {
                float s = Screen.width / Mathf.Max(1f, UiRoot.Root.layout.width);
                return new Vector2(panel.x * s, Screen.height - panel.y * s);
            }
            IEnumerator MoveTo(Vector2 screen, bool held = false)
            {
                var from = at;
                for (int i = 1; i <= 6; i++)
                {
                    var p = Vector2.Lerp(from, screen, i / 6f);
                    var st = new UnityEngine.InputSystem.LowLevel.MouseState { position = p, delta = p - at };
                    if (held) st = st.WithButton(UnityEngine.InputSystem.LowLevel.MouseButton.Left);
                    UnityEngine.InputSystem.InputSystem.QueueStateEvent(mouse, st);
                    at = p;
                    yield return null;
                }
            }
            IEnumerator Button(bool down)
            {
                var st = new UnityEngine.InputSystem.LowLevel.MouseState { position = at };
                if (down) st = st.WithButton(UnityEngine.InputSystem.LowLevel.MouseButton.Left);
                UnityEngine.InputSystem.InputSystem.QueueStateEvent(mouse, st);
                yield return null;
                yield return null;
            }
            IEnumerator Click(Vector2 panel)
            {
                yield return MoveTo(ToScreen(panel));
                yield return Button(true);
                yield return Button(false);
            }
            NavEl Find(string cls, string text = null) =>
                MenuNav.Find(UiRoot.Root, v => v.ClassListContains(cls)).FirstOrDefault(e => text == null || (e.Text ?? "").Contains(text));
            bool SettingsOpen() => MenuNav.Find(UiRoot.Root, v => v.ClassListContains("settings-card")).Count > 0;

            yield return Wait(0.5f);
            var settings = Find("mm-btn", "Settings");
            Check("the main menu has a Settings button", !settings.IsNull);
            if (!settings.IsNull)
            {
                yield return MoveTo(ToScreen(settings.Box.center));
                yield return Wait(0.3f);
                Check("hovering Settings chooses it", MenuNav.Current == settings);
                yield return Click(settings.Box.center);
                yield return Wait(0.8f);
                Check("clicking Settings opens it", SettingsOpen());
            }
            var range = Find("set-range");
            if (SettingsOpen() && !range.IsNull)
            {
                var row = range.ve.parent;
                string Shown() => UnityEngine.UIElements.UQueryExtensions.Q(row, className: "set-val")?.userData is UiNode n ? n.Text : "";
                string before = Shown();
                var box = range.Box;
                yield return MoveTo(ToScreen(new Vector2(box.xMin + box.width * 0.9f, box.center.y)));
                yield return Button(true);
                yield return MoveTo(ToScreen(new Vector2(box.xMin + box.width * 0.3f, box.center.y)), held: true);
                yield return Button(false);
                yield return Wait(0.3f);
                Check($"dragging the first slider changes it ({before} -> {Shown()})", Shown() != before);
                yield return Shot("1m-mouse-settings.png");
                var rows = MenuNav.Find(UiRoot.Root, v => v.ClassListContains("set-rows")).FirstOrDefault();
                if (!rows.IsNull)
                {
                    double top = rows.ScrollTop;
                    yield return MoveTo(ToScreen(rows.Box.center));
                    UnityEngine.InputSystem.InputSystem.QueueStateEvent(mouse, new UnityEngine.InputSystem.LowLevel.MouseState { position = at, scroll = new Vector2(0, -360) });
                    yield return null;
                    UnityEngine.InputSystem.InputSystem.QueueStateEvent(mouse, new UnityEngine.InputSystem.LowLevel.MouseState { position = at });
                    yield return Wait(0.4f);
                    Check($"the wheel scrolls the settings ({top:0} -> {rows.ScrollTop:0})", rows.ScrollTop > top);
                }
                var done = MenuNav.Find(UiRoot.Root, v => v.ClassListContains("t-button") && v.ClassListContains("btn")).FirstOrDefault(e => (e.Text ?? "").Trim() == "Done");
                Check("settings has a Done button", !done.IsNull);
                if (!done.IsNull)
                {
                    yield return Click(done.Box.center);
                    yield return Wait(0.6f);
                    Check("clicking Done closes settings", !SettingsOpen());
                }
            }
            Debug.Log($"[AutoShot] mouse: {failures} check(s) failed");
            UnityEngine.InputSystem.InputSystem.RemoveDevice(mouse);
            Quit(failures == 0 ? 0 : 2);
            yield break;
        }

        // -autoshot-keys: the title menu, settings and play driven by a virtual keyboard through the real input path (Input
        // System, then InputManager.poll and the game's key handling). The other runs press keys through InputManager.held,
        // below that path, so only this run sees a broken keyboard; each check logs ok or FAIL (unity/UI_PLAN.md B3)
        if (Array.IndexOf(args, "-autoshot-keys") >= 0)
        {
            // by default the Input System turns keyboards and mice off while the window is not in front, which would switch
            // this virtual one off too whenever someone uses the PC during a test run; the run's devices ignore focus
            UnityEngine.InputSystem.InputSystem.settings.backgroundBehavior = UnityEngine.InputSystem.InputSettings.BackgroundBehavior.IgnoreFocus;
            var kb = UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Keyboard>("AutoShotKeyboard");
            kb.MakeCurrent();
            int failures = 0;
            void Check(string what, bool ok)
            {
                Debug.Log($"[AutoShot] keys: {what}: {(ok ? "ok" : "FAIL")}");
                if (!ok) failures++;
            }
            void Hold(params UnityEngine.InputSystem.Key[] down) =>
                UnityEngine.InputSystem.InputSystem.QueueStateEvent(kb, new UnityEngine.InputSystem.LowLevel.KeyboardState(down));
            IEnumerator Tap(UnityEngine.InputSystem.Key k)
            {
                Hold(k);
                yield return null;
                yield return null;
                Hold();
                yield return null;
                yield return null;
            }
            bool Open(string cls) => MenuNav.Find(UiRoot.Root, v => v.ClassListContains(cls)).Count > 0;
            string Chosen() => MenuNav.Current.IsNull ? "nothing" : (MenuNav.Current.Text ?? "").Trim();

            // the title menu: arrows move the highlight, Enter presses it, Esc backs out of settings
            yield return Wait(0.5f);
            string first = Chosen();
            yield return Tap(UnityEngine.InputSystem.Key.DownArrow);
            yield return Wait(0.2f);
            string second = Chosen();
            Check($"Down moves the highlight ({first} -> {second})", second != first);
            yield return Tap(UnityEngine.InputSystem.Key.UpArrow);
            yield return Wait(0.2f);
            Check($"Up moves it back ({second} -> {Chosen()})", Chosen() == first);
            for (int i = 0; i < 8 && !Chosen().Contains("Settings"); i++)
            {
                yield return Tap(UnityEngine.InputSystem.Key.DownArrow);
                yield return Wait(0.15f);
            }
            Check("Down reaches Settings", Chosen().Contains("Settings"));
            yield return Tap(UnityEngine.InputSystem.Key.Enter);
            yield return Wait(0.8f);
            Check("Enter opens settings", Open("settings-card"));
            yield return Shot("1k-keys-settings.png");
            // the keys, in their own window, as a player uses it: down to a row, Enter, then the new key (Esc keeps the old one)
            IEnumerator DownTo(string label)
            {
                for (int i = 0; i < 60 && !Chosen().StartsWith(label); i++)
                {
                    yield return Tap(UnityEngine.InputSystem.Key.DownArrow);
                    yield return Wait(0.05f);
                }
            }
            Check("Settings lists no keys of its own", MenuNav.Find(UiRoot.Root, v => v.ClassListContains("key-row")).Count == 0);
            yield return DownTo("Keyboard keys");
            Check($"Down reaches Keyboard keys ({Chosen()})", Chosen().StartsWith("Keyboard keys"));
            yield return Tap(UnityEngine.InputSystem.Key.Enter);
            yield return Wait(0.6f);
            Check("Enter opens the keys window", Open("keys-card"));
            yield return Shot("1k-keys-window.png");
            yield return DownTo("Walk forward");
            Check($"Down reaches the Walk forward key ({Chosen()})", Chosen().StartsWith("Walk forward"));
            yield return Tap(UnityEngine.InputSystem.Key.Enter);
            yield return Wait(0.3f);
            Check($"Enter waits for the new key ({Chosen()})", Chosen().Contains("Press a key"));
            yield return Shot("1k-keys-listening.png");
            yield return Tap(UnityEngine.InputSystem.Key.I);
            yield return Wait(0.3f);
            Check($"pressing I binds Walk forward to it ({Controls.KeyName(Act.Forward)}; row: {Chosen()})",
                Controls.KeyName(Act.Forward) == "I" && Chosen().EndsWith("I"));
            Check("that I did not move the highlight", Chosen().StartsWith("Walk forward"));
            yield return DownTo("Use");
            yield return Tap(UnityEngine.InputSystem.Key.Enter);
            yield return Wait(0.3f);
            yield return Tap(UnityEngine.InputSystem.Key.Escape);
            yield return Wait(0.4f);
            Check($"Esc keeps the old Use key ({Controls.KeyName(Act.Use)}) and the keys window stays open",
                Controls.KeyName(Act.Use) == "F" && Open("keys-card"));
            yield return DownTo("Put every key back");
            yield return Tap(UnityEngine.InputSystem.Key.Enter);
            yield return Wait(0.3f);
            Check($"Put every key back gives Walk forward W again ({Controls.KeyName(Act.Forward)})", Controls.KeyName(Act.Forward) == "W");
            yield return Shot("1k-keys-reset.png");
            yield return Tap(UnityEngine.InputSystem.Key.Escape);
            yield return Wait(0.6f);
            Check($"Esc goes back to Settings, on Keyboard keys ({Chosen()})", !Open("keys-card") && Open("settings-card") && Chosen().StartsWith("Keyboard keys"));
            yield return Tap(UnityEngine.InputSystem.Key.Escape);
            yield return Wait(0.6f);
            Check("Esc closes settings", !Open("settings-card"));

            // play: walking, the tools, mute, pause and the map
            game.smokeTestBegin();
            yield return Wait(2f);
            var s0 = game.smokeTestKeyState();
            Hold(UnityEngine.InputSystem.Key.W);
            yield return Wait(1f);
            Hold();
            yield return Wait(0.3f);
            var s1 = game.smokeTestKeyState();
            double walked = JS.Hypot(s1.x - s0.x, s1.z - s0.z);
            Check($"holding W walks ({walked:0.00} m)", walked > 0.5);
            yield return Tap(UnityEngine.InputSystem.Key.Digit2);
            yield return Wait(0.4f);
            Check($"2 takes the trowel (tool {game.smokeTestKeyState().tool})", game.smokeTestKeyState().tool == 2);
            yield return Tap(UnityEngine.InputSystem.Key.Space);
            yield return Wait(0.4f);
            Check($"Space swaps back to the detector (tool {game.smokeTestKeyState().tool})", game.smokeTestKeyState().tool == 1);
            bool wasMuted = game.smokeTestKeyState().muted;
            yield return Tap(UnityEngine.InputSystem.Key.N);
            yield return Wait(0.2f);
            Check("N mutes", game.smokeTestKeyState().muted != wasMuted);
            yield return Tap(UnityEngine.InputSystem.Key.N);
            yield return Wait(0.2f);
            Check("N again unmutes", game.smokeTestKeyState().muted == wasMuted);
            yield return Tap(UnityEngine.InputSystem.Key.Escape);
            yield return Wait(0.6f);
            Check("Esc pauses", game.smokeTestKeyState().paused);
            yield return Tap(UnityEngine.InputSystem.Key.Escape);
            yield return Wait(0.6f);
            Check("Esc again resumes", !game.smokeTestKeyState().paused);
            yield return Tap(UnityEngine.InputSystem.Key.M);
            yield return Wait(0.6f);
            Check("M opens the map", game.smokeTestKeyState().map);
            yield return Shot("1k-keys-map.png");
            yield return Tap(UnityEngine.InputSystem.Key.M);
            yield return Wait(0.6f);
            Check("M again closes it", !game.smokeTestKeyState().map);
            // rebinding (Core/Controls.cs): Forward moved to I walks on I and no longer on W; then the defaults come back
            UnityEngine.InputSystem.InputActionRebindingExtensions.ApplyBindingOverride(Controls.Map["Forward"], 0, "<Keyboard>/i");
            Controls.Rebound();
            var r0 = game.smokeTestKeyState();
            Hold(UnityEngine.InputSystem.Key.W);
            yield return Wait(0.6f);
            Hold();
            yield return Wait(0.3f);
            var r1 = game.smokeTestKeyState();
            Hold(UnityEngine.InputSystem.Key.I);
            yield return Wait(0.6f);
            Hold();
            yield return Wait(0.3f);
            var r2 = game.smokeTestKeyState();
            double onW = JS.Hypot(r1.x - r0.x, r1.z - r0.z), onI = JS.Hypot(r2.x - r1.x, r2.z - r1.z);
            Check($"Forward rebound to I: W no longer walks ({onW:0.00} m)", onW < 0.05);
            Check($"Forward rebound to I: I walks ({onI:0.00} m)", onI > 0.3);
            // the words that name keys follow the bindings, only for the actions they are about (Controls.Say)
            UnityEngine.InputSystem.InputActionRebindingExtensions.ApplyBindingOverride(Controls.Map["Use"], 0, "<Keyboard>/g");
            Controls.Rebound();
            string said = Controls.Say("W / S drive and reverse · A / D steer · Space brakes · F gets out", Act.Use, Act.Forward);
            Check($"hints name the rebound keys ({said})", said == "I / S drive and reverse · A / D steer · Space brakes · G gets out");
            string other = Controls.Say("Q swims back up · F picks up a find", Act.Surface);
            Check($"a hint keeps keys it is not about ({other})", other == "Q swims back up · F picks up a find");
            string walk = Controls.Say("WASD swim · Space up", Act.Forward, Act.Left, Act.Backward, Act.Right, Act.Ascend);
            Check($"WASD names the four keys as bound ({walk})", walk == "I / A / S / D swim · Space up");
            string guideWalk = game.smokeTestGuideWalkLine();
            Check($"the guide's walk line names the keys as bound ({guideWalk})", guideWalk == "Finds lie in the sand below camp · I / A / S / D Walk");
            game.ui.setPadMode(false);
            Check($"the prompt's key picture follows the binding ({game.ui.smokeKeyF})", game.ui.smokeKeyF == "G");
            UnityEngine.InputSystem.InputActionRebindingExtensions.ApplyBindingOverride(Controls.Map["Map"], 0, "<Keyboard>/g");
            Controls.Rebound();
            Check($"a key two actions now share is named ({string.Join(", ", Controls.SharedWith(Act.Use))})", Controls.SharedWith(Act.Use).Contains("Map"));
            Check($"keys shared from the start are not ({string.Join(", ", Controls.SharedWith(Act.ToolSwap))})", Controls.SharedWith(Act.ToolSwap).Count == 0);
            Controls.Load(defaultsOnly: true);
            Check($"with the game's own keys the words are as written ({Controls.Say("F gets out", Act.Use)})", Controls.Say("F gets out", Act.Use) == "F gets out");
            Debug.Log($"[AutoShot] keys: {failures} check(s) failed");
            UnityEngine.InputSystem.InputSystem.RemoveDevice(kb);
            Quit(failures == 0 ? 0 : 2);
            yield break;
        }

        // -autoshot-opening-skip: New Game, the opening skipped in its storm, and the dog watched through the fade and after
        // it: the storm is staged, so the dog must stay by the fire, not trot off to the old house and back
        if (Array.IndexOf(args, "-autoshot-opening-skip") >= 0)
        {
            Debug.Log("[AutoShot] " + game.smokeTestOpening(true));
            float began = Now;
            while (Now - began < 6f) yield return null;
            Debug.Log("[AutoShot] " + game.smokeTestOpening(false));
            game.smokeTestSkipOpening();
            int bad = 0;
            float skipped = Now;
            while (Now - skipped < 6f)
            {
                string dog = game.smokeTestDogRain("status");
                if (!dog.Contains("dog rest "))
                {
                    if (bad++ < 3) Debug.Log("[AutoShot] opening skipped, dog: " + dog + " FAILED");
                }
                yield return Wait(0.1f);
            }
            Debug.Log($"[AutoShot] opening skipped: the dog left the fire {bad} time(s) in 6 s " + (bad == 0 ? "ok" : "FAILED"));
            yield return Shot("24-opening-skipped.png");
            Quit(bad == 0 ? 0 : 2);
            yield break;
        }

        // -autoshot-opening: New Game, then the opening at a moment in each of its four shots, and the card that follows it
        if (Array.IndexOf(args, "-autoshot-opening") >= 0)
        {
            Debug.Log("[AutoShot] " + game.smokeTestOpening(true));
            float began = Now;
            // the deck from above, and her waterline from the side, before the shot goes on as made
            while (Now - began < 1.5f) yield return null;
            game.smokeTestOpeningView(1);
            yield return Wait(0.6f);
            yield return Shot("24-opening-deck.png");
            game.smokeTestOpeningView(2);
            yield return Wait(0.6f);
            yield return Shot("24-opening-waterline.png");
            game.smokeTestOpeningView(0);
            foreach (var (at, name) in new[] { (4.0f, "storm"), (11.0f, "storm-2"), (16.5f, "reef"), (20.5f, "reef-2"), (26.0f, "dawn"), (37.0f, "camp"), (47.5f, "card") })
            {
                while (Now - began < at) yield return null;
                Debug.Log("[AutoShot] " + game.smokeTestOpening(false));
                // in the storm the line above calls lightning, so the picture is taken in the first flash of it
                if (name.StartsWith("storm") || name.StartsWith("reef")) yield return Wait(0.04f);
                yield return Shot($"24-opening-{name}.png");
                // the opening's storm is staged: the dog must not go off to the old house in it (and walk back after)
                if (name == "storm-2" || name == "card")
                {
                    string dog = game.smokeTestDogRain("status");
                    Debug.Log($"[AutoShot] opening {name} dog: {dog} " + (dog.Contains("dog rest ") ? "ok" : "FAILED"));
                }
            }
            game.smokeTestClose("intro");
            game.ui.skipIntro();
        }

        // -autoshot-tutorial: the first-run question (unity/TUTORIAL_PLAN.md, section 8). The run starts from its own empty
        // folder (run_suites.ps1 makes it), so it is a true first run, and it is the only run that reads and writes the tips
        // record. Each check logs ok or FAIL; the run quits with 2 if any failed
        if (TutorialRun)
        {
            int failures = 0;
            void Check(string what, bool ok)
            {
                Debug.Log($"[AutoShot] tutorial: {what}: {(ok ? "ok" : "FAIL")}");
                if (!ok) failures++;
            }
            string State() { var s = game.smokeTestTips(); return $"card {s.card}, started {s.started}, tips {s.tips}, record {s.record}"; }
            bool Reloaded(Game was) => GameHost.Instance != null && GameHost.Instance.game != null && GameHost.Instance.game != was && GameHost.Instance.game.loaded;
            float tw;

            // the game believes it has the mouse, as for a player (no "Take control of the mouse" hint over the guide), and the
            // real pointer stays free, as in a film run
            Page.PretendLock = true;
            // the folder must hold no save, achievement or record: the game itself never deletes files to make it so
            Check("the run starts with no save, achievement or record", game.smokeTestTipsFresh());
            if (failures > 0) { Quit(2); yield break; }

            // 1. New Game asks; presses in the card's first 0.8 s do nothing; Enter then answers Yes
            Debug.Log("[AutoShot] " + game.smokeTestOpening(true));
            yield return Wait(1.2f);
            game.smokeTestSkipOpening();
            tw = Now;
            while (!game.ui.introOpen && Now - tw < 10) yield return null;
            Check("New Game asks about tips (" + State() + ")", game.smokeTestTips().card == "welcome");
            yield return Wait(0.2f);
            game.smokeTestPress("Enter");
            yield return Wait(0.1f);
            game.smokeTestPress("b");
            yield return Wait(0.1f);
            Check("Enter and B in the first 0.8 s do nothing", game.smokeTestTips().card == "welcome" && !game.smokeTestStarted);
            yield return Wait(0.8f);
            yield return Shot("23-tips-card-pad.png");
            game.smokeTestPad(false);
            yield return Wait(0.3f);
            yield return Shot("23-tips-card.png");
            game.smokeTestPress("Enter");
            yield return Wait(2);
            Check("Enter answers Yes (" + State() + ")", game.smokeTestStarted && game.smokeTestTips().tips && game.smokeTestTips().record == "tips/pending");

            // 1b. the guide (phase 2): the walk line at the start, beside the campfire's own hint, in keyboard and controller
            // words; on the sand the sweep line and one dime buried ahead; the fallback dime; the dig line; three scoops with
            // nothing near go back to sweep; the dime up on the second scoop with no toast; leaving the cleaning view early
            // goes back to "look at it"; and (until phase 3) cleaning the find ends the guide
            string G() => game.smokeTestGuide();
            Check("no 'Sweep the sand' toast in a guided game (" + G() + ")", !game.ui.ToastsNow.Contains("Sweep the sand with"));
            Check("at the start the walk line shows beside the campfire's hint (" + G() + ")", game.smokeTestGuideStep() == "walk"
                && game.ui.GuideNow == "Finds lie in the sand below camp · WASD Walk" && game.ui.HintNow.EndsWith("Rest at the campfire"));
            yield return Shot("23-tips-walk.png");
            game.smokeTestPad(true);
            yield return Wait(0.3f);
            Check("with a controller the walk line names the stick (" + G() + ")", game.ui.GuideNow == "Finds lie in the sand below camp · Left stick Walk");
            yield return Shot("23-tips-walk-pad.png");
            game.smokeTestPad(false);
            // back on the keyboard the mouse is taken again, as a player's click does
            Page.RequestPointerLock();
            Debug.Log("[AutoShot] tutorial: " + game.smokeTestGuideStand());
            yield return Wait(0.5f);
            Debug.Log("[AutoShot] tutorial: " + game.smokeTestGuideAim());
            var dime = game.smokeTestGuideDime();
            Check("on the sand, the sweep line and one dime buried (" + G() + ")", game.smokeTestGuideStep() == "sweep"
                && (game.ui.GuideNow.StartsWith("Aim at the sand ahead and move") || game.ui.GuideNow.StartsWith("It's beeping!")) && game.smokeTestGuideCoins() == 1 && dime.there);
            Check($"the dime lies 0.22 m deep, 1.5 m (or 1.2 m) from the aim ({dime.depth:0.000} m deep, {dime.fromAim:0.000} m)",
                Math.Abs(dime.depth - 0.22) < 1e-9 && (Math.Abs(dime.fromAim - 1.5) < 0.01 || Math.Abs(dime.fromAim - 1.2) < 0.01));
            yield return Shot("23-tips-sweep.png");
            game.smokeTestGuideUse("sweep-long");
            yield return Wait(0.5f);
            dime = game.smokeTestGuideDime();
            Check($"after 20 s a second dime goes in 0.9 m from the aim, and it is strong enough to dig ({dime.fromAim:0.000} m; " + G() + ")",
                game.smokeTestGuideCoins() == 2 && Math.Abs(dime.fromAim - 0.9) < 0.01 && game.smokeTestGuideStep() == "dig");
            game.smokeTestGuideFace();
            yield return Wait(0.5f);
            Check("over the dime, the dig line names the trowel (" + G() + ")", game.smokeTestGuideStep() == "dig"
                && game.ui.GuideNow == "Dig where it beeps fastest · 2 Trowel");
            yield return Shot("23-tips-dig.png");
            game.smokeTestGuideUse("trowel");
            yield return Wait(0.5f);
            Check("with the trowel in hand the row is empty and the hint says Dig (" + G() + ")", game.ui.GuideNow == "" && game.ui.HintNow == "Click Dig");
            foreach (var at in new[] { "digat:3:0", "digat:-3:0", "digat:4.5:0" })
            {
                game.smokeTestGuideUse(at);
                yield return Wait(1.0f);
            }
            Check("three scoops with nothing near go back to sweep, and ask for the detector (" + G() + ")", game.smokeTestGuideStep() == "sweep"
                && game.ui.GuideNow == "1 Take the detector");
            game.smokeTestGuideUse("detector");
            yield return Wait(0.5f);
            Check("the detector over the dime goes straight back to dig (" + G() + ")", game.smokeTestGuideStep() == "dig");
            game.smokeTestGuideUse("trowel");
            yield return Wait(0.5f);
            game.smokeTestGuideDig();
            yield return Wait(1.2f);
            Check("the first scoop does not reach the dime (" + G() + ")", !game.smokeTestGuideDime().revealed && game.smokeTestGuideStep() == "dig");
            game.smokeTestGuideDig();
            yield return Wait(1.2f);
            Check("the second scoop reveals it, with no 'Something is in the hole' toast (" + G() + ")", game.smokeTestGuideDime().revealed
                && game.smokeTestGuideStep() == "pick" && !game.ui.ToastsNow.Contains("Something is in the hole"));
            Check("looking at the find, its own hint says what to do (" + G() + ")", game.ui.GuideNow == "Something is in the hole. Look at it."
                || (game.ui.GuideNow == "" && game.ui.HintNow == "Click Pick up and clean this find"));
            yield return Shot("23-tips-pick.png");
            game.smokeTestGuideUse("pick");
            yield return Wait(1.5f);
            Check("picking it up opens the cleaning view at the clean step (" + G() + ")", game.smokeTestGuideStep() == "clean");
            game.smokeTestGuideUse("continue");
            yield return Wait(1.5f);
            Check("leaving the cleaning view early goes back to 'look at it' (" + G() + ")", game.smokeTestGuideStep() == "pick" && !game.smokeTestGuideDime().collected);
            game.smokeTestGuideUse("pick");
            yield return Wait(1.5f);
            game.smokeTestInstantClean();
            // the find is bathed before the result card comes up
            tw = Now;
            while (game.smokeTestGuideStep() == "clean" && Now - tw < 12) yield return null;
            yield return Wait(0.5f);
            Check("a cleaned dime leads to Rosa's shop to sell it (" + G() + ")", game.smokeTestGuideStep() == "sell" && game.smokeTestGuideDime().collected);
            game.smokeTestGuideUse("continue");
            yield return Wait(1.5f);
            // the scoops also uncovered the first dime, lying a little ahead: looking at it, its own hint would rightly win
            game.smokeTestLook(0, -0.75);
            yield return Wait(0.3f);
            Check("back on the beach only the sell line shows: no hint, no prompt (" + G() + "; " + game.smokeTestPrompt() + ")",
                game.ui.GuideNow == "Sell it at Rosa's shop" && game.ui.HintNow == "" && game.smokeTestPrompt() == "F: nothing, E: nothing");
            yield return Shot("23-tips-sell.png");

            // the sell step's clean path: nothing but Rosa's shop opens; at her hatch only the Sell page, with only the dime
            game.smokeTestGuideUse("sell");
            yield return Wait(0.5f);
            game.smokeTestGuideUse("map");
            yield return Wait(0.5f);
            Check("in the sell step the workbench's page and the map stay shut (" + game.smokeTestCampView() + ")",
                game.smokeTestCampView() == "page none, clean view False, tabs 0, sell buttons 0, map False");
            game.smokeTestGuideUse("hatch");
            yield return Wait(1.5f);
            Check("Rosa's hatch opens on the clean view: one tab, one find to sell (" + game.smokeTestCampView() + ")",
                game.smokeTestCampView() == "page sell, clean view True, tabs 1, sell buttons 1, map False");
            yield return Shot("23-tips-rosa-sell.png");
            game.smokeTestGuideUse("sellbtn");
            yield return Wait(1);
            Check("sold, the shop closes by itself and the end card comes up (" + game.smokeTestCampView() + ", card " + game.ui.guideDoneOpen + ")",
                game.smokeTestCampView().StartsWith("page none, clean view False") && game.ui.guideDoneOpen);
            Check("the sale ends the guide, in the save and in the record (" + G() + "; " + State() + ")",
                game.smokeTestGuideStep() == "done" && game.smokeTestTips().record == "tips/done");
            yield return Shot("23-tips-done.png");
            game.smokeTestPress("b");
            yield return Wait(1);
            Check("Start exploring closes the card (" + G() + ")", !game.ui.guideDoneOpen && game.ui.GuideNow == "");
            string after;
            after = game.smokeTestGuideAfterClean("pulltab");
            Check($"cleaned trash leads to the bin ({after})", after == "recycle");
            after = game.smokeTestGuideAfterClean("penny");
            Check($"a first penny (a Lost & Found note takes it) leads to the shop ({after})", after == "shop");
            after = game.smokeTestGuideAfterClean("message_bottle");
            Check($"the bottle leads to the shop ({after})", after == "shop");
            after = game.smokeTestGuideAfterClean("dime");
            Check($"another coin leads to the workbench ({after})", after == "sell");
            string usual = game.smokeTestRosaGuideLine(false);
            Check($"tips turned on in an older game: Rosa keeps her usual greeting ({usual})", !usual.Contains("first find"));

            // phase 4: the pause menu's tips button. After the end it offers to turn tips on; that restarts the guide at the
            // walk (no third dime: the save has had its two); turning them off hides the line at once
            game.smokeTestSetPaused(true);
            yield return Wait(0.6f);
            string tipsBtn = game.smokeTestPauseTips(false);
            Check($"after the end the pause button reads Turn on tips ({tipsBtn})", tipsBtn == "Turn on tips");
            yield return Shot("23-tips-pause.png");
            game.smokeTestPauseTips(true);
            yield return Wait(0.3f);
            tipsBtn = game.smokeTestPauseTips(false);
            Check($"pressed, it turns tips on and changes its words ({tipsBtn}; " + State() + "; " + G() + ")", tipsBtn == "Turn off tips"
                && game.smokeTestTips().record == "tips/pending" && game.smokeTestGuideStep() == "walk");
            game.smokeTestSetPaused(false);
            yield return Wait(0.5f);
            Debug.Log("[AutoShot] tutorial: " + game.smokeTestGuideStand());
            yield return Wait(0.8f);
            Check("turned on again, the guide sweeps with no new dime (" + G() + ")", game.smokeTestGuideStep() == "sweep"
                && (game.ui.GuideNow.StartsWith("Aim at the sand ahead and move") || game.ui.GuideNow.StartsWith("It's beeping!")) && game.smokeTestGuideCoins() == 2);
            game.smokeTestSetPaused(true);
            yield return Wait(0.6f);
            tipsBtn = game.smokeTestPauseTips(true);
            yield return Wait(0.3f);
            tipsBtn = game.smokeTestPauseTips(false);
            Check($"Turn off tips: the record says off and the words turn back ({tipsBtn}; " + State() + ")", tipsBtn == "Turn on tips" && game.smokeTestTips().record == "tips/off");
            game.smokeTestSetPaused(false);
            yield return Wait(0.5f);
            Check("with tips off the line is gone at once, and the save keeps its step (" + G() + ")", game.ui.GuideNow == "" && game.smokeTestGuideStep() == "sweep");

            // 2. every New Game asks about tips, a second one too
            var was = game;
            game.smokeTestPauseNewGame();
            tw = Time.realtimeSinceStartup;
            while (!Reloaded(was) && Time.realtimeSinceStartup - tw < 180) yield return null;
            game = GameHost.Instance != null ? GameHost.Instance.game : null;
            if (game == null || game == was) { Debug.LogError("[AutoShot] the new game did not come up"); Quit(1); yield break; }
            yield return Wait(1.2f);
            game.smokeTestSkipOpening();
            tw = Now;
            while (!game.ui.introOpen && Now - tw < 10) yield return null;
            Check("a second New Game asks again (" + State() + ")", game.smokeTestTips().card == "welcome");
            yield return Shot("23-tips-second.png");

            // 3. asked again the way -first-run does (the answer kept in memory): Esc on the card answers No
            Tips.forceAsk = true;
            Tips.ForgetMemory();
            was = game;
            game.smokeTestPauseNewGame();
            tw = Time.realtimeSinceStartup;
            while (!Reloaded(was) && Time.realtimeSinceStartup - tw < 180) yield return null;
            game = GameHost.Instance != null ? GameHost.Instance.game : null;
            if (game == null || game == was) { Debug.LogError("[AutoShot] the new game did not come up"); Quit(1); yield break; }
            yield return Wait(1.2f);
            game.smokeTestSkipOpening();
            tw = Now;
            while (!game.ui.introOpen && Now - tw < 10) yield return null;
            Check("-first-run asks again (" + State() + ")", game.smokeTestTips().card == "welcome");
            yield return Wait(1);
            game.smokeTestPress("Escape");
            yield return Wait(2);
            Check("Esc answers No (" + State() + ")", game.smokeTestStarted && !game.smokeTestTips().tips && game.smokeTestTips().record == "play/off");
            Check("an unguided game has the 'Sweep the sand' toast and no guide (" + game.smokeTestGuide() + ")",
                game.ui.ToastsNow.Contains("Sweep the sand with") && game.smokeTestGuideStep() == "none" && game.ui.GuideNow == "");
            Check("-first-run leaves the record on disk alone (" + game.smokeTestTipsOnDisk() + ")", game.smokeTestTipsOnDisk().Contains("\"off\""));

            // 4. a player with saves and no record is asked too, and nothing is written until they answer
            Tips.forceAsk = false;
            Storage.removeItem(Tips.KEY);
            Tips.ClearCache();
            game.smokeTestAutosave();
            yield return Wait(0.5f);
            was = game;
            game.smokeTestPauseNewGame();
            tw = Time.realtimeSinceStartup;
            while (!Reloaded(was) && Time.realtimeSinceStartup - tw < 180) yield return null;
            game = GameHost.Instance != null ? GameHost.Instance.game : null;
            if (game == null || game == was) { Debug.LogError("[AutoShot] the new game did not come up"); Quit(1); yield break; }
            yield return Wait(1.2f);
            game.smokeTestSkipOpening();
            tw = Now;
            while (!game.ui.introOpen && Now - tw < 10) yield return null;
            Check("a player with saves is asked too (" + State() + ")", game.smokeTestTips().card == "welcome" && game.smokeTestTips().record == "none");

            Debug.Log($"[AutoShot] tutorial: {failures} check(s) failed");
            Quit(failures == 0 ? 0 : 2);
            yield break;
        }

        game.smokeTestAchievements();
        yield return Wait(1);
        yield return Shot("1b-achievements.png");
        UIManager.removeFirst("achievements");

        game.smokeTestBegin();
        yield return Wait(4);
        yield return Measure("camp");
        yield return Shot("2-camp.png");

        // -autoshot-hours: the same three views at eight hours of the day, with the HUD hidden and no rain, for judging the
        // light and colour of each hour (and for store pictures): the camp from where a new game begins, the sea from the
        // shore, and the dunes and the mountains from the middle of the beach. Then quit
        if (Array.IndexOf(args, "-autoshot-hours") >= 0)
        {
            var ui = UiRoot.Root;
            if (ui != null) ui.style.display = UnityEngine.UIElements.DisplayStyle.None;
            var views = new (string name, double x, double z, double yaw, double pitch)[]
            {
                ("camp", 0, Beach.CAMP_Z + 9, 0, -0.12),
                ("sea", 0, 28, Math.PI, -0.03),
                ("dunes", 0, -5, 0, 0.08),
            };
            foreach (double hour in new[] { 0.0, 0.08, 0.28, 0.45, 0.56, 0.62, 0.78, 0.95 })
            {
                foreach (var v in views)
                {
                    game.smokeTestHour(hour, v.x, v.z, v.yaw, v.pitch);
                    yield return Wait(v.name == "camp" ? 1.5f : 0.8f);
                    // asked again once the hour has been drawn, so the light it reports is that hour's
                    if (v.name == "camp") Debug.Log("[AutoShot] " + game.smokeTestHour(hour, v.x, v.z, v.yaw, v.pitch));
                    yield return Shot($"50-h{hour:0.00}-{v.name}.png");
                }
            }
            if (ui != null) ui.style.display = UnityEngine.UIElements.DisplayStyle.Flex;
            game.smokeHour = null;
            Quit(0);
            yield break;
        }

        // -autoshot-prints: the marks left in the sand, with the HUD and the hands hidden and no rain, round the clock (first
        // light, morning, noon, late afternoon, sundown, moonrise, night and the last of it: the sun and the moon stand on the
        // horizon at four of them): a trail of boot prints and the dog's paw prints beside it, seen from above and along the
        // sand (`52-prints-h<hour>.png`, `52-prints-low-h<hour>.png`). Then quit
        if (Array.IndexOf(args, "-autoshot-prints") >= 0)
        {
            var ui = UiRoot.Root;
            if (ui != null) ui.style.display = UnityEngine.UIElements.DisplayStyle.None;
            foreach (double hour in new[] { 0.01, 0.1, 0.3, 0.5, 0.6, 0.66, 0.8, 0.98 })
            {
                foreach (string view in new[] { "prints", "prints-low" })
                {
                    Debug.Log("[AutoShot] " + game.smokeTestPrints(view, hour));
                    yield return Wait(1.2f);
                    // the game brings the hands back when it changes the tool in them
                    game.view.group.visible = false;
                    yield return null;
                    yield return Shot($"52-{view}-h{hour:0.00}.png");
                }
            }
            if (ui != null) ui.style.display = UnityEngine.UIElements.DisplayStyle.Flex;
            game.smokeTestPrints("done", 0);
            Quit(0);
            yield break;
        }

        // -autoshot-umbrella: the umbrella behind the hammock furled on a dry day, half open as the rain starts and open in
        // it, from in front of the hammock; then the view from lying in the hammock under it, and standing under it looking
        // out (`54-umbrella-<view>.png`), with the HUD and the hands hidden. Then quit
        if (Array.IndexOf(args, "-autoshot-umbrella") >= 0)
        {
            var ui = UiRoot.Root;
            if (ui != null) ui.style.display = UnityEngine.UIElements.DisplayStyle.None;
            foreach (var (step, wait, shot) in new[]
            {
                ("dry", 0.1f, null), ("far", 2f, "furled"),
                ("rain", 1.3f, "opening"), ("far", 6f, "open"),
                ("lie", 3f, "hammock"), ("up", 1f, null),
                ("under", 2f, "under"),
                ("dry", 1.5f, "closing"), ("far", 8f, "furled-again"),
            })
            {
                Debug.Log("[AutoShot] umbrella " + game.smokeTestUmbrella(step));
                yield return Wait(wait);
                if (shot == null) continue;
                game.view.group.visible = false;
                yield return null;
                Debug.Log("[AutoShot] umbrella shot " + shot + ": " + game.smokeTestUmbrella("status"));
                yield return Shot($"54-umbrella-{shot}.png");
            }
            if (ui != null) ui.style.display = UnityEngine.UIElements.DisplayStyle.Flex;
            Quit(0);
            yield break;
        }

        // -autoshot-camp-props: the workbench from a step back and close up, the journal and the radio on it close up and
        // from the side, the photo board (four photos pinned to it first) and the Lost & Found board from a step back and close
        // up, in the morning and in the late afternoon (when the radio plays), with the HUD and the hands hidden
        // (`53-<prop>-<view>-h<hour>.png`). Then quit
        if (Array.IndexOf(args, "-autoshot-camp-props") >= 0)
        {
            var ui = UiRoot.Root;
            if (ui != null) ui.style.display = UnityEngine.UIElements.DisplayStyle.None;
            game.smokeTestRaiseCamera();
            yield return Wait(1.5f);
            foreach (var yaw in new[] { 0.0, Math.PI, Math.PI / 2, -Math.PI / 2 })
            {
                game.smokeTestLook(yaw, -0.05);
                yield return Wait(0.8f);
                game.smokeTestTakePhoto();
                yield return Wait(0.8f);
            }
            game.smokeTestLowerCamera();
            // where Camp builds each of them (in the camp's own space) and the way its front faces
            var props = new (string name, double x, double z, double rot, double y, (string, double)[] views)[]
            {
                ("bench", 3.7, 0.8, -0.5, 1.1, new[] { ("far", 3.2), ("close", 1.6) }),
                // the journal lies at the middle of the bench, a little to the front
                ("journal", 3.7 + Math.Sin(-0.5) * 0.12, 0.8 + Math.Cos(-0.5) * 0.12, -0.5, 1.06, new[] { ("close", 0.75), ("side", 0.6) }),
                // the radio stands at the right-hand end of the bench, turned a little toward the front
                ("radio", 4.39, 1.04, -0.35, 1.2, new[] { ("close", 0.8), ("side", 0.7) }),
                ("photos", -3.4, -2.8, 0.53, 1.7, new[] { ("far", 3.2), ("close", 1.6) }),
                ("board", -4.7, 1.2, 0.9, 1.7, new[] { ("far", 3.2), ("close", 1.6) }),
            };
            foreach (double hour in new[] { 0.3, 0.62 })
            {
                // the radio plays in the late afternoon, so its light and its lit scale show
                game.camp.setRadio(hour > 0.5);
                foreach (var p in props)
                {
                    foreach (var (view, dist) in p.views)
                    {
                        // "side" looks from 45 degrees round to the right
                        double look = p.rot + (view == "side" ? 0.8 : 0);
                        double px = p.x + Math.Sin(look) * dist, pz = Beach.CAMP_Z + p.z + Math.Cos(look) * dist;
                        // the eye is about 1.6 m up
                        double pitch = Math.Atan2(p.y - 1.6, dist);
                        Debug.Log("[AutoShot] " + game.smokeTestHour(hour, px, pz, look, pitch));
                        yield return Wait(1.2f);
                        game.view.group.visible = false;
                        yield return null;
                        yield return Shot($"53-{p.name}-{view}-h{hour:0.00}.png");
                    }
                }
            }
            if (ui != null) ui.style.display = UnityEngine.UIElements.DisplayStyle.Flex;
            game.smokeHour = null;
            Quit(0);
            yield break;
        }

        // -autoshot-hands: the hands, the main tools in them and the player's own shadow, with the HUD hidden and the clock
        // held in mid-afternoon: each tool in the hands on open sand (`60-hands-<tool>.png`); the detector's coil lying along
        // the ground whichever way the player looks, and on a slope (`60-coil-<view>.png`); the shadow with each of them,
        // with the sun straight behind, with it a little to one side, and with the shadow body turned side-on to show its
        // arms (`61-shadow-<tool>-<view>.png`); and the camera and the net in a diver's gloves (`62-dive-<tool>.png`). Then quit
        if (Array.IndexOf(args, "-autoshot-hands") >= 0)
        {
            var ui = UiRoot.Root;
            if (ui != null) ui.style.display = UnityEngine.UIElements.DisplayStyle.None;
            foreach (string what in new[] { "detector", "trowel", "scoop", "shovel", "camera", "binoculars", "flag", "bucket" })
            {
                Debug.Log("[AutoShot] hands: " + game.smokeTestHandsView(what));
                yield return Wait(1.2f);
                yield return Shot($"60-hands-{what}.png");
            }
            // the detector's coil turns on its bolt to lie along the ground: looking up (where it folds back against the
            // rod), ahead, down and at the feet, then on the steepest sand of the dunes, facing up it, down it and along it
            foreach (string what in new[] { "up", "ahead", "down", "feet", "uphill", "downhill", "across" })
            {
                Debug.Log("[AutoShot] " + game.smokeTestCoilView(what));
                yield return Wait(1.2f);
                Debug.Log($"[AutoShot] coil {what}: " + game.smokeTestCoil());
                yield return Shot($"60-coil-{what}.png");
            }
            foreach (string what in new[] { "empty", "detector", "trowel", "shovel", "camera", "binoculars", "binoculars-raised", "flag", "bucket" })
            {
                bool raise = what.EndsWith("-raised");
                string held = raise ? what.Substring(0, what.Length - "-raised".Length) : what;
                foreach (var (name, sunTurn, side) in new[] { ("behind", 0.0, 0.0), ("aside", 0.55, 0.0), ("profile", 0.0, 1.35) })
                {
                    Debug.Log("[AutoShot] shadow: " + game.smokeTestHandsView(held, sunTurn, side, raise));
                    yield return Wait(1);
                    yield return Shot($"61-shadow-{what}-{name}.png");
                }
            }
            game.smokeTestHandsView("detector");
            // under the sea: the camera lowered between the two gloves, and the net
            game.smokeTestGo("dive");
            yield return Wait(3);
            game.smokeTestAltCamera(true);
            yield return Wait(0.3f);
            game.smokeTestLowerCamera();
            yield return Wait(1.2f);
            yield return Shot("62-dive-camera.png");
            Debug.Log("[AutoShot] " + game.smokeTestHandsView("net"));
            yield return Wait(1.2f);
            yield return Shot("62-dive-net.png");
            if (ui != null) ui.style.display = UnityEngine.UIElements.DisplayStyle.Flex;
            game.smokeHour = null;
            Quit(0);
            yield break;
        }

        // -autoshot-surfer: the rider's figure up close on flat water in the light of mid-morning, with the HUD hidden: lying,
        // paddling, hands planted, standing, leant into a turn each way, tucked and thrown off, each from behind, from both
        // sides, from in front and from above (`34-surfer-<pose>-<view>.png`), for judging its look. Then quit
        if (Array.IndexOf(args, "-autoshot-surfer") >= 0)
        {
            var ui = UiRoot.Root;
            if (ui != null) ui.style.display = UnityEngine.UIElements.DisplayStyle.None;
            game.smokeHour = 0.3;
            game.smokeTestSurfStart("fish");
            yield return Wait(2.5f);
            game.smokeTestSurf("calm:600");
            game.smokeTestSurf("place:36:100:3.14159");
            // each pose, and where its middle and its head are: over the sea, ahead of the rider's place and to the right
            var poses = new (string name, string pose, string body, string head)[]
            {
                ("lying", "0:0:0:0:0:0:0:0", "0.25:0.3:0", "0.36:0.8:0"), ("paddle", "0:0:0:0:1:0:0:0.15", "0.25:0.3:0", "0.36:0.8:0"),
                ("plant", "0:0:0:0:0:1:0:0", "0.3:0.3:0", "0.5:0.75:0"),
                ("stand", "1:0:0:0:0:0:0:0", "0.72:-0.12:0.1", "1.3:-0.02:0.23"), ("toeside", "1:0.3:0.8:0.6:0:0:0:0", "0.72:-0.12:0.2", "1.2:0.0:0.4"),
                ("heelside", "1:0.3:-0.8:-0.6:0:0:0:0", "0.72:-0.12:0", "1.2:-0.05:0.05"),
                ("tuck", "1:1:0:0:0:0:0:0", "0.6:-0.1:0.1", "1.02:0.08:0.3"), ("fall", "1:0:0:0:0:0:1:0", "0.8:-0.12:0.1", "1.3:-0.02:0.23"),
            };
            var looks = new (string name, double round, double up, double zoom)[]
            {
                ("back", 0, -0.12, 0.42), ("left", 1.5708, -0.06, 0.42), ("front", 3.1416, -0.06, 0.42), ("right", -1.5708, -0.06, 0.42),
                ("above", 2.5, -0.6, 0.42), ("face", 2.9, -0.04, 0.13), ("hand", 1.9, -0.25, 0.16),
            };
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            foreach (var p in poses)
            {
                game.smokeTestSurf("pose:" + p.pose);
                foreach (var l in looks)
                {
                    game.smokeTestSurf("aim:" + (l.name == "face" || l.name == "hand" ? p.head : p.body));
                    game.smokeTestSurf("zoom:" + l.zoom.ToString(inv));
                    game.smokeTestSurf(string.Format(inv, "look:{0}:{1}", l.round, l.up));
                    yield return Wait(0.35f);
                    yield return Shot($"34-surfer-{p.name}-{l.name}.png");
                }
            }
            Debug.Log("[AutoShot] surfer: " + game.smokeTestSurf("pose:null"));
            game.smokeTestSurf("zoom:1");
            game.smokeTestSurf("look:0:0");
            if (ui != null) ui.style.display = UnityEngine.UIElements.DisplayStyle.Flex;
            game.smokeHour = null;
            game.smokeTestSurfLeave();
            Quit(0);
            yield break;
        }

        // -autoshot-waves: the surf's waves by themselves in the light of mid-morning (with -waves-evening, of sunset; with
        // -waves-night, of the night), with the HUD hidden: a wall of whitewater coming, a broken wave from behind with the
        // foam it leaves on the sea, a wave breaking along its length, a green wave coming, a ride from behind, from in front
        // and from close by (with what a frame costs there), a hard turn with the spray off the board's rail, and the tube
        // (`35-waves-<view>.png`), for judging their look. Then quit
        if (Array.IndexOf(args, "-autoshot-waves") >= 0)
        {
            var ui = UiRoot.Root;
            if (ui != null) ui.style.display = UnityEngine.UIElements.DisplayStyle.None;
            game.smokeHour = Array.IndexOf(args, "-waves-evening") >= 0 ? 0.54 : Array.IndexOf(args, "-waves-night") >= 0 ? 0.78 : 0.3;
            string Surf(string what = "") => game.smokeTestSurf(what);
            double Num(string what) => game.smokeTestSurfNum(what);
            float st0;
            game.smokeTestSurfStart("fish");
            yield return Wait(2.5f);
            Surf("calm:600");
            // whitewater rolling in at the rider, who faces out to sea
            Surf("place:36:84:3.14159");
            Surf("wave:24:1");
            yield return Wait(1.5f);
            yield return Shot("35-waves-whitewater-far.png");
            yield return Wait(1.3f);
            yield return Shot("35-waves-whitewater-near.png");
            // a broken wave that has just gone by, rolling on toward the beach: its back, and the foam it leaves on the sea
            // (the view swings back behind the rider when left alone, so it is turned again for each picture)
            Surf("place:36:98:0");
            Surf("wave:-13:1");
            yield return Wait(2.0f);
            Surf("look:2.8:-0.12");
            yield return Wait(0.2f);
            yield return Shot("35-waves-behind-1.png");
            yield return Wait(1.6f);
            Surf("look:2.8:-0.12");
            yield return Wait(0.2f);
            yield return Shot("35-waves-behind-2.png");
            Surf("look:0:0");
            // a big wave breaking along its length toward the rider
            Surf("place:30:100:-1.5708");
            Surf("wave:14:1:18:3.9");
            yield return Wait(1.3f);
            yield return Shot("35-waves-peel-1.png");
            yield return Wait(0.5f);
            yield return Shot("35-waves-peel-2.png");
            // a clean wave coming up behind; caught and ridden, the view from behind, from in front and from close by
            for (int ride = 0; ride < 2; ride++)
            {
                Surf("place:16:119:0");
                Surf("wave:14:0:-8");
                Surf("fwd:0");
                Surf("turn:0");
                Surf("auto:null");
                Surf("zoom:1");
                Surf("look:0:0");
                yield return Wait(0.5f);
                if (ride == 0) yield return Shot("35-waves-green.png");
                Surf("fwd:1");
                st0 = Now;
                while (Now - st0 < 10 && !Surf().StartsWith("catch")) yield return Wait(0.05f);
                Surf("stand");
                Surf("fwd:null");
                Surf("turn:null");
                if (ride == 0)
                {
                    Surf("auto:4");
                    yield return Wait(1.5f);
                    yield return Shot("35-waves-ride.png");
                    yield return Measure("surf ride");
                    Surf("look:-2.2:0");
                    yield return Wait(0.2f);
                    yield return Shot("35-waves-ride-front.png");
                    Surf("zoom:0.45");
                    Surf("look:0.5:0");
                    yield return Wait(0.2f);
                    yield return Shot("35-waves-ride-close.png");
                    Surf("zoom:1");
                    Surf("look:1.3:-0.1");
                    yield return Wait(0.3f);
                    yield return Shot("35-waves-ride-side.png");
                    // down the face and hard back up it, then off the top: the fan of spray off the board's rail in each turn
                    Surf("look:0:0");
                    Surf("zoom:0.7");
                    double away = Num("away");
                    string toBeach = "turn:" + (-away).ToString(System.Globalization.CultureInfo.InvariantCulture);
                    string toWave = "turn:" + away.ToString(System.Globalization.CultureInfo.InvariantCulture);
                    // the heading on the wave, the way of the ride taken as positive: 1.57 runs along it, less points down the face
                    double Heading() => away * Num("alpha");
                    bool Riding() => Surf().StartsWith("ride");
                    // further out ahead of the curl first, where the wave runs faster
                    Surf("auto:6");
                    yield return Wait(1.3f);
                    Surf("auto:null");
                    Surf(toBeach);
                    st0 = Now;
                    while (Now - st0 < 0.8f && Heading() > 0.8 && Riding()) yield return null;
                    Surf("turn:0");
                    st0 = Now;
                    while (Now - st0 < 0.9f && Num("up") > 0.2 && Riding()) yield return null;
                    Surf(toWave);
                    st0 = Now;
                    while (Now - st0 < 1 && Heading() < 1.35 && Riding()) yield return null;
                    Debug.Log("[AutoShot] waves, bottom turn: " + Surf());
                    yield return Shot("35-waves-turn-1.png");
                    st0 = Now;
                    while (Now - st0 < 1 && Heading() < 2.05 && Riding()) yield return null;
                    Surf("turn:0");
                    st0 = Now;
                    while (Now - st0 < 1 && Num("up") < 0.62 && Riding()) yield return null;
                    Surf(toBeach);
                    st0 = Now;
                    while (Now - st0 < 1 && Heading() > 1.6 && Riding()) yield return null;
                    Debug.Log("[AutoShot] waves, top turn: " + Surf());
                    yield return Shot("35-waves-turn-2.png");
                    Surf("turn:null");
                    continue;
                }
                // deep, behind the curl: the tube
                Surf("auto:-2.5");
                st0 = Now;
                while (Now - st0 < 12 && Num("tube") <= 0.3 && Surf().StartsWith("ride")) yield return null;
                yield return Shot("35-waves-tube-1.png");
                yield return Wait(0.3f);
                yield return Shot("35-waves-tube-2.png");
            }
            Debug.Log("[AutoShot] waves: " + Surf("auto:null"));
            if (ui != null) ui.style.display = UnityEngine.UIElements.DisplayStyle.Flex;
            game.smokeHour = null;
            game.smokeTestSurfLeave();
            Quit(0);
            yield break;
        }

        // -autoshot-sky: the sun, the moon and the clouds close up at the hours they look different: the sun low in the
        // morning, high at noon and setting; the moon rising and high; the clouds by day, at sunset and at night. HUD hidden
        if (Array.IndexOf(args, "-autoshot-sky") >= 0)
        {
            var ui = UiRoot.Root;
            if (ui != null) ui.style.display = UnityEngine.UIElements.DisplayStyle.None;
            var looks = new (string name, double hour, string at, double yaw, double pitch)[]
            {
                ("sun-morning", 0.08, "sun", 0, 0),
                ("sun-noon", 0.28, "sun", 0, 0),
                ("sun-afternoon", 0.45, "sun", 0, 0),
                ("sun-setting", 0.56, "sun", 0, 0),
                ("moon-rising", 0.7, "moon", 0, 0),
                ("moon-high", 0.8, "moon", 0, 0),
                ("clouds-day", 0.3, "view", Math.PI * 0.75, 0.45),
                ("clouds-horizon", 0.3, "view", Math.PI * 0.5, 0.12),
                ("clouds-horizon-2", 0.3, "view", -Math.PI * 0.4, 0.12),
                ("clouds-up", 0.3, "view", 0.3, 0.9),
                ("clouds-sunset", 0.56, "view", Math.PI, 0.3),
                ("clouds-night", 0.8, "view", Math.PI * 0.75, 0.45),
            };
            foreach (var l in looks)
            {
                Debug.Log("[AutoShot] sky: " + game.smokeTestSky(l.hour, l.at, l.yaw, l.pitch));
                yield return Wait(1f);
                yield return Shot($"51-sky-{l.name}.png");
            }
            if (ui != null) ui.style.display = UnityEngine.UIElements.DisplayStyle.Flex;
            game.smokeHour = null;
        }

        // -autoshot-glow: the colour grade and the glow off and on, at noon and at night, on the Deck's preset and on high: a
        // picture of each and three seconds timed, so the log says what they cost. HUD hidden. Then quit
        if (Array.IndexOf(args, "-autoshot-glow") >= 0)
        {
            var ui = UiRoot.Root;
            if (ui != null) ui.style.display = UnityEngine.UIElements.DisplayStyle.None;
            foreach (var q in new[] { "handheld", "high" })
            {
                NativeRender.UrpSettings.SetQuality(q);
                foreach (double hour in new[] { 0.28, 0.78 })
                {
                    foreach (bool on in new[] { false, true })
                    {
                        NativeRender.UrpSettings.SetGrade(on);
                        game.smokeTestHour(hour, 0, Beach.CAMP_Z + 9, 0, -0.12);
                        yield return Wait(1.5f);
                        string name = $"glow {q} h{hour:0.00} {(on ? "on" : "off")}";
                        yield return Measure(name);
                        yield return Shot($"52-glow-{q}-h{hour:0.00}-{(on ? "on" : "off")}.png");
                    }
                }
            }
            if (ui != null) ui.style.display = UnityEngine.UIElements.DisplayStyle.Flex;
            game.smokeHour = null;
            Quit(0);
            yield break;
        }

        // -autoshot-dog: the dog at camp from four places, in the morning and at noon, with the HUD hidden: from about where
        // a new game begins and from its open side while it lies by the fire, then close and face to face once it has sat up
        // for the player. Then quit
        if (Array.IndexOf(args, "-autoshot-dog") >= 0)
        {
            var ui = UiRoot.Root;
            if (ui != null) ui.style.display = UnityEngine.UIElements.DisplayStyle.None;
            // nearer than 5.5 m it sits up and turns to the player, so the views from afar come first
            var views = new (string name, double dist, double around, double pitch, float wait)[]
            {
                ("camp", 6, -2.5, -0.2, 1.5f),
                ("side", 6.5, -Math.PI / 2, -0.2, 1.5f),
                ("close", 2.6, 0, -0.36, 3f),
                ("face", 1.6, 0, -0.5, 1.5f),
                // from a little to one side: the whole dog sitting, and its head as near as one comes to it
                ("three", 2.3, 0.75, -0.34, 1.5f),
                ("portrait", 1.2, 0.5, -0.62, 1.5f),
            };
            foreach (double hour in new[] { 0.06, 0.28, 0.78 })
            {
                // first well away, so it lies down by the fire again (it only does once the player is 8 m off)
                game.smokeTestDogView(hour, 12, 0, 0);
                yield return Wait(3f);
                foreach (var v in views)
                {
                    game.smokeTestDogView(hour, v.dist, v.around, v.pitch);
                    yield return Wait(v.wait);
                    // placed again once the dog has settled, in case it turned
                    Debug.Log("[AutoShot] " + game.smokeTestDogView(hour, v.dist, v.around, v.pitch));
                    yield return Shot($"51-dog-h{hour:0.00}-{v.name}.png");
                }
            }
            if (ui != null) ui.style.display = UnityEngine.UIElements.DisplayStyle.Flex;
            game.smokeHour = null;
            Quit(0);
            yield break;
        }

        // -autoshot-shopkeeper: Rosa in the camper's hatch from afar, from near, at the counter and from the side, in the
        // morning, at noon and at night, with the HUD hidden (`53-shop-h<hour>-<view>.png`); a wave as the player walks up;
        // then the shop opened at the camper (her word at the top of the page), a pack of flags bought and handed over
        // (`53-shop-give-a.png` she reaches under the counter, `-b` brings them up, `-c` holds them out, `-d` they fly to the
        // player) and the shop shut again (she waves); then everything small she hands over, each caught held out
        // (`53-shop-gift-<what>.png`), and a detector, which she does not; last, the shop's sign in German, Armenian,
        // Japanese and Russian (`53-shop-sign-<language>.png`). Then quit
        if (Array.IndexOf(args, "-autoshot-shopkeeper") >= 0)
        {
            var ui = UiRoot.Root;
            if (ui != null) ui.style.display = UnityEngine.UIElements.DisplayStyle.None;
            var views = new (string name, double dist, double around, double pitch, float wait)[]
            {
                ("far", 9, -0.45, -0.03, 2.5f),
                ("near", 4.2, 0.2, 0.02, 2f),
                ("counter", 1.75, 0, 0.08, 2f),
                ("side", 3.4, -0.85, 0.02, 1.5f),
            };
            foreach (double hour in new[] { 0.06, 0.28, 0.78 })
            {
                // well away first, so she settles
                game.smokeTestShopView(hour, 18, 0, 0);
                yield return Wait(3f);
                foreach (var v in views)
                {
                    Debug.Log("[AutoShot] " + game.smokeTestShopView(hour, v.dist, v.around, v.pitch));
                    yield return Wait(v.wait);
                    yield return Shot($"53-shop-h{hour:0.00}-{v.name}.png");
                }
            }
            // walking up after a while away earns a wave: caught on its way up and in full swing
            game.smokeTestShopView(0.28, 18, 0, 0);
            yield return Wait(10f);
            Debug.Log("[AutoShot] " + game.smokeTestShopView(0.28, 4.2, 0.2, 0.02));
            yield return Wait(0.25f);
            yield return Shot("53-shop-wave-a.png");
            yield return Wait(0.45f);
            yield return Shot("53-shop-wave-b.png");
            yield return Wait(3f);
            if (ui != null) ui.style.display = UnityEngine.UIElements.DisplayStyle.Flex;
            Debug.Log("[AutoShot] " + game.smokeTestShopView(0.28, 1.75, 0, 0.08));
            yield return Wait(1.5f);
            yield return Shot("53-shop-prompt.png");
            Debug.Log("[AutoShot] " + game.smokeTestShop("open"));
            yield return Wait(0.5f);
            yield return Shot("53-shop-open.png");
            yield return Wait(1.5f);
            Debug.Log("[AutoShot] " + game.smokeTestShop("buy"));
            yield return Wait(0.35f);
            yield return Shot("53-shop-bought.png");
            yield return Wait(0.45f);
            yield return Shot("53-shop-give-a.png");
            yield return Wait(0.85f);
            yield return Shot("53-shop-give-b.png");
            yield return Wait(0.4f);
            yield return Shot("53-shop-give-c.png");
            yield return Wait(0.4f);
            yield return Shot("53-shop-give-d.png");
            yield return Wait(1f);
            Debug.Log("[AutoShot] " + game.smokeTestShop("close"));
            yield return Wait(0.6f);
            yield return Shot("53-shop-bye.png");
            // everything she hands over, each as she holds it out (nothing is bought), with the HUD hidden; then a
            // decoration, which she does not hand over
            if (ui != null) ui.style.display = UnityEngine.UIElements.DisplayStyle.None;
            Debug.Log("[AutoShot] " + game.smokeTestShopView(0.28, 1.5, 0.12, 0.04));
            yield return Wait(1.5f);
            foreach (var what in new[] { "cart_key", "boat_key", "flags", "bone", "gold_bone", "gull_scraps", "bait_shrimp", "bait_glow",
                "disc", "volleyball", "bucket", "gear_2", "gear_3", "detector_2", "detector_3", "gold_detector", "digging_2", "digging_3",
                "gold_trowel", "cleaning_2", "cleaning_3", "rod", "long_rod", "reel", "net", "dive", "bow", "kite",
                "mould_square", "mould_turret", "mould_pennant", "mould_gate", "mould_classic" })
            {
                Debug.Log("[AutoShot] " + game.smokeTestGive(what));
                yield return Wait(2.15f);
                yield return Shot($"53-shop-gift-{what}.png");
                yield return Wait(1.2f);
            }
            Debug.Log("[AutoShot] " + game.smokeTestGive("decor_rug"));
            // the sign over the hatch in other languages, painted again as the language changes (for this run only: the
            // player's saved language stays as it was)
            if (ui != null) ui.style.display = UnityEngine.UIElements.DisplayStyle.None;
            Debug.Log("[AutoShot] " + game.smokeTestShopView(0.28, 4.2, 0.2, 0.02));
            foreach (var code in new[] { "de", "hy", "ja", "ru" })
            {
                Debug.Log("[AutoShot] sign in " + code + ": " + game.smokeTestLanguage(code));
                yield return Wait(0.5f);
                yield return Shot($"53-shop-sign-{code}.png");
            }
            game.smokeTestLanguage("en");
            game.smokeHour = null;
            Quit(0);
            yield break;
        }

        // -autoshot-rosa: Rosa close up, through a narrow lens from a few steps away with the HUD hidden, at noon: her face
        // from in front and from either side, her hands on the counter, her shirt and apron, her hand holding something out,
        // a wave, and her face at night (`54-rosa-<view>.png`). Then quit
        if (Array.IndexOf(args, "-autoshot-rosa") >= 0)
        {
            var ui = UiRoot.Root;
            if (ui != null) ui.style.display = UnityEngine.UIElements.DisplayStyle.None;
            var looks = new (string name, double hour, double dist, double around, double x, double y, double z, double fov)[]
            {
                ("face", 0.28, 2.4, 0, 0, 0.7, 0.1, 11),
                ("face-left", 0.28, 2.4, 0.6, 0, 0.7, 0.1, 11),
                ("face-right", 0.28, 2.4, -0.6, 0, 0.7, 0.1, 11),
                ("hands", 0.28, 2.2, 0.15, 0, 0.29, 0.44, 15),
                ("body", 0.28, 2.6, 0.25, 0, 0.42, 0.12, 24),
                ("face-night", 0.78, 2.4, 0.2, 0, 0.7, 0.1, 11),
            };
            // up to her first, and long enough for the wave she gives anyone who walks up to be over
            game.smokeTestRosaLook(0.28, 2.4, 0, 0, 0.7, 0.1);
            yield return Wait(4f);
            foreach (var v in looks)
            {
                game.smokeTestRosaLook(v.hour, v.dist, v.around, v.x, v.y, v.z);
                game.smokeFov = v.fov;
                yield return Wait(0.3f);
                // once more, now the camera stands where the player was put
                Debug.Log("[AutoShot] " + game.smokeTestRosaLook(v.hour, v.dist, v.around, v.x, v.y, v.z));
                yield return Wait(1.6f);
                yield return Shot($"54-rosa-{v.name}.png");
            }
            // something handed over, caught as she holds it out, and a wave
            game.smokeTestRosaLook(0.28, 2.2, 0.15, -0.04, 0.46, 0.5);
            game.smokeFov = 17;
            yield return Wait(0.3f);
            Debug.Log("[AutoShot] " + game.smokeTestRosaLook(0.28, 2.2, 0.15, -0.04, 0.46, 0.5));
            yield return Wait(1f);
            Debug.Log("[AutoShot] " + game.smokeTestGive("bone"));
            yield return Wait(2.15f);
            yield return Shot("54-rosa-give.png");
            yield return Wait(1.5f);
            Debug.Log("[AutoShot] " + game.smokeTestRosaLook(0.28, 2.6, 0.1, -0.12, 0.68, 0.12));
            game.smokeFov = 24;
            yield return Wait(0.3f);
            Debug.Log("[AutoShot] " + game.smokeTestRosaWave());
            yield return Wait(0.75f);
            yield return Shot("54-rosa-wave.png");
            // the camera raised at her: she makes a heart with her hands and tilts her head
            Debug.Log("[AutoShot] " + game.smokeTestRosaLook(0.28, 2.6, 0.1, 0, 0.58, 0.15));
            game.smokeFov = 22;
            yield return Wait(2f);
            Debug.Log("[AutoShot] " + game.smokeTestRosaPose(true));
            yield return Wait(1.5f);
            yield return Shot("54-rosa-pose.png");
            game.smokeTestRosaPose(false);
            game.smokeFov = 0;
            game.smokeHour = null;
            Quit(0);
            yield break;
        }

        // -autoshot-trees: palms come up on the open beach as the days go by (four in three days), each from a sapling to a
        // grown palm in five days, with coconuts only once grown. The trees' clock is run on by the test and the palms
        // counted, and the new palms shown on the map. Then, with no more coming up, the youngest is watched from one spot
        // as it grows: a picture a day, from the day it came up to the day it bears coconuts. Then quit
        if (Array.IndexOf(args, "-autoshot-trees") >= 0)
        {
            Debug.Log("[AutoShot] trees at the start: " + game.smokeTestTrees());
            game.smokeTestTrees("advance:0.8");
            yield return Wait(1.0f);
            Debug.Log("[AutoShot] trees after 0.8 days: " + game.smokeTestTrees());
            game.smokeTestTrees("advance:2.0");
            yield return Wait(1.0f);
            Debug.Log("[AutoShot] trees after 2.8 days: " + game.smokeTestTrees());
            game.smokeTestTrees("advance:3.2");
            yield return Wait(3.0f);
            Debug.Log("[AutoShot] trees after 6 days: " + game.smokeTestTrees());
            game.smokeTestOpen("map");
            yield return Wait(0.8f);
            yield return Shot("41-tree-map.png");
            game.smokeTestClose("map");
            game.smokeTestTrees("hold:1");
            Debug.Log("[AutoShot] " + game.smokeTestTrees("frame:last"));
            for (int day = 0; day <= 5; day++)
            {
                if (day > 0) game.smokeTestTrees("advance:1");
                yield return Wait(day == 5 ? 3.0f : 1.5f);
                yield return Shot($"41-tree-day{day}.png");
            }
            Debug.Log("[AutoShot] trees after the series: " + game.smokeTestTrees());
            Quit(0);
            yield break;
        }

        // -autoshot-disc: the flying disc in the camper's shop; bought, lying on the workbench; picked up (the dog comes to the
        // player's side); out on the open sand, a short throw the dog should take out of the air, and a long one it picks up
        // off the sand, each brought back to the hand; one into the sea from the water's edge, which washes in for the dog;
        // then put back on the workbench. Then quit
        // -autoshot-deepdig: a deep find dug up in the rain with the first shovel, a little off its middle as a player would, a
        // scoop every 0.7 s, then looked at from where the player stands and from its rim (with -autoshot-dry: in clear weather).
        // Then quit
        if (Array.IndexOf(args, "-autoshot-deepdig") >= 0)
        {
            bool wet = Array.IndexOf(args, "-autoshot-dry") < 0;
            // where the scoops go, from the find: "dig:x" or "dig:x:z" (-autoshot-dig-at x:z)
            int ai = Array.IndexOf(args, "-autoshot-dig-at");
            string digAt = ai >= 0 && ai + 1 < args.Length ? "dig:" + args[ai + 1] : "dig:0.25";
            if (wet) game.smokeTestDisc("rain:on");
            yield return Wait(wet ? 25f : 2f);
            Debug.Log("[AutoShot] deep find: " + game.smokeTestDeepDig("find"));
            yield return Wait(1f);
            yield return Shot("51-deep-before.png");
            for (int i = 0; i < 60; i++)
            {
                string s = game.smokeTestDeepDig(digAt);
                Debug.Log($"[AutoShot] deep scoop {i + 1}: " + s);
                yield return Wait(0.7f);
                // a find comes up as the tool bites into the sand, a moment after the click
                if (s.Contains("revealed True") || game.smokeTestDeepDig("status").Contains("revealed True")) break;
            }
            yield return Wait(1.5f);
            Debug.Log("[AutoShot] deep after: " + game.smokeTestDeepDig("status"));
            yield return Shot("51-deep-found.png");
            yield return Wait(6f);
            Debug.Log("[AutoShot] deep 6 s later: " + game.smokeTestDeepDig("status"));
            yield return Shot("51-deep-later.png");
            Debug.Log("[AutoShot] deep from the rim: " + game.smokeTestDeepDig("over"));
            yield return Wait(0.5f);
            yield return Shot("51-deep-rim.png");
            Quit(0);
            yield break;
        }

        // -autoshot-blink: the dog, Rosa and the crab race's bookmaker close up with the HUD hidden, each with eyes open and
        // then held shut as in a blink. Then quit
        if (Array.IndexOf(args, "-autoshot-blink") >= 0)
        {
            var ui = UiRoot.Root;
            if (ui != null) ui.style.display = UnityEngine.UIElements.DisplayStyle.None;
            for (int who = 0; who < 3; who++)
            {
                string name = who == 0 ? "dog" : who == 1 ? "rosa" : "finn";
                for (int i = 0; i < 2; i++)
                {
                    if (who == 0) game.smokeTestDogView(0.28, 1.2, 0.5, -0.62);
                    else if (who == 1) { game.smokeTestRosaLook(0.28, 2.4, 0.3, 0, 0.7, 0.1); game.smokeFov = 11; }
                    else { game.smokeFov = 0; game.smokeTestCrab("near"); }
                    yield return Wait(i == 0 ? 4f : 0.3f);
                }
                yield return Shot($"53-blink-{name}-open.png");
                Dog.smokeEyesShut = Shopkeeper.smokeEyesShut = true;
                yield return Wait(0.3f);
                yield return Shot($"53-blink-{name}-shut.png");
                Dog.smokeEyesShut = Shopkeeper.smokeEyesShut = false;
            }
            game.smokeFov = 0;
            game.smokeHour = null;
            if (ui != null) ui.style.display = UnityEngine.UIElements.DisplayStyle.Flex;
            Quit(0);
            yield break;
        }

        // -autoshot-dogmouth: the dog's head from close by with the HUD hidden, panting as it runs after a long disc throw and
        // then carrying the disc back, each from the front, three-quarters and the side. Then quit
        if (Array.IndexOf(args, "-autoshot-dogmouth") >= 0)
        {
            var ci = System.Globalization.CultureInfo.InvariantCulture;
            var dogAt = new System.Text.RegularExpressions.Regex(@"dog (\w+) at (-?[0-9.]+), (-?[0-9.]+) \(camp z\)");
            var ui = UiRoot.Root;
            if (ui != null) ui.style.display = UnityEngine.UIElements.DisplayStyle.None;
            string home = "stand:-8:12:" + Math.PI.ToString(ci);
            game.smokeTestDisc("own");
            game.smokeTestDisc("take");
            game.smokeTestDisc(home);
            yield return Wait(4f);
            Debug.Log("[AutoShot] dogmouth throw: " + game.smokeTestDisc("throw:1:0.12"));
            var arounds = new[] { 0.0, 0.7, 1.4 };
            int pants = 0, carries = 0, since = 0;
            for (int i = 0; i < 6000 && carries < 3; i++)
            {
                yield return null;
                since++;
                var m = dogAt.Match(game.smokeTestDisc());
                if (!m.Success) continue;
                string st = m.Groups[1].Value;
                bool pant = st == "chase" && pants < 3 && since > 25, carry = st == "bring" && since > 50;
                if (!pant && !carry) continue;
                // beside its head for one frame, then back to where the throw was made, so the dog keeps running
                double around = arounds[pant ? pants : carries];
                // the camera follows the player a frame later, so it is placed twice
                game.smokeTestDogView(0.28, 1.5, around, -0.6);
                yield return null;
                Debug.Log("[AutoShot] dogmouth " + (pant ? "pant" : "carry") + ": " + game.smokeTestDogView(0.28, 1.5, around, -0.6));
                yield return null;
                yield return Shot(pant ? $"52-dogmouth-pant-{pants}.png" : $"52-dogmouth-carry-{carries}.png");
                game.smokeTestDisc(home);
                if (pant) pants++; else carries++;
                since = 0;
            }
            if (ui != null) ui.style.display = UnityEngine.UIElements.DisplayStyle.Flex;
            game.smokeHour = null;
            Quit(0);
            yield break;
        }

        // -autoshot-gallop: the dog's gallop seen from the side, out and back after a long disc throw (a burst of frames as it
        // passes in front of the player, standing 5 m off its line), then its trot and walk to compare. Then quit
        if (Array.IndexOf(args, "-autoshot-gallop") >= 0)
        {
            var ci = System.Globalization.CultureInfo.InvariantCulture;
            var dogAt = new System.Text.RegularExpressions.Regex(@"dog (\w+) at (-?[0-9.]+), (-?[0-9.]+) \(camp z\)");
            game.smokeTestDisc("own");
            game.smokeTestDisc("take");
            game.smokeTestDisc("stand:-8:12:" + Math.PI.ToString(ci));
            yield return Wait(4f);
            Debug.Log("[AutoShot] gallop throw: " + game.smokeTestDisc("throw:1:0.12"));
            yield return Wait(0.05f);
            // off to the side of the line it runs along, looking across it
            game.smokeTestDisc("stand:-3:39:" + (Math.PI / 2).ToString(ci));
            int shots = 0;
            for (int i = 0; i < 6000 && shots < 18; i++)
            {
                yield return null;
                string s = game.smokeTestDisc();
                var m = dogAt.Match(s);
                if (!m.Success) continue;
                double dz = double.Parse(m.Groups[3].Value, ci);
                if (dz > 35.5 && dz < 43 && (shots < 14 ? m.Groups[1].Value == "chase" : m.Groups[1].Value == "bring"))
                {
                    Debug.Log($"[AutoShot] gallop frame {shots}: " + s);
                    yield return Shot($"50-gallop-{shots:00}.png");
                    shots++;
                }
            }
            Quit(0);
            yield break;
        }

        if (Array.IndexOf(args, "-autoshot-disc") >= 0)
        {
            var ci = System.Globalization.CultureInfo.InvariantCulture;
            Debug.Log("[AutoShot] disc bought: " + game.smokeTestDisc("own"));
            game.smokeTestOpen("camp:upgrades");
            yield return Wait(1.5f);
            for (int i = 0; i < 2; i++)
            {
                game.smokeTestCampScroll(1300 + i * 400);
                yield return Wait(0.8f);
                yield return Shot($"46-disc-shop-{i}.png");
            }
            game.smokeTestClose("camp:upgrades");
            yield return Wait(0.5f);
            game.smokeTestDisc("bench");
            yield return Wait(1.2f);
            Debug.Log("[AutoShot] disc on the bench: " + game.smokeTestDisc());
            yield return Shot("46-disc-bench.png");
            Debug.Log("[AutoShot] disc taken: " + game.smokeTestDisc("take"));
            yield return Wait(1.0f);
            yield return Shot("46-disc-hand.png");
            // out on the open sand west of the camp, facing down the beach toward the sea (+z)
            game.smokeTestDisc("stand:-8:12:" + Math.PI.ToString(ci));
            yield return Wait(4f);
            Debug.Log("[AutoShot] at the player's side: " + game.smokeTestDisc());
            yield return Shot("46-disc-heel.png");
            // a short, floaty throw for a catch in the air, then a long low one that lands on the sand
            var throws = new (double power, double pitch, string name)[] { (0.35, 0.22, "short"), (1.0, 0.12, "long"), (0.3, 0.3, "lob") };
            foreach (var (power, pitch, name) in throws)
            {
                game.smokeTestDisc("stand:-8:12:" + Math.PI.ToString(ci));
                yield return Wait(2.5f);
                Debug.Log($"[AutoShot] disc {name} throw: " + game.smokeTestDisc($"throw:{power.ToString(ci)}:{pitch.ToString(ci)}"));
                bool shotBring = false;
                for (int i = 0; i < 48; i++)
                {
                    yield return Wait(0.25f);
                    string s = game.smokeTestDisc();
                    Debug.Log($"[AutoShot] disc {name} +{(i + 1) * 0.25f:0.00}s: " + s);
                    if (i == 3 || i == 7) yield return Shot($"46-disc-{name}-{i}.png");
                    // the dog coming in with the disc in its mouth, a few steps off
                    var m = System.Text.RegularExpressions.Regex.Match(s, @"carrying True, leaps \d+, ([0-9.]+) m from the player");
                    if (!shotBring && m.Success && double.Parse(m.Groups[1].Value, ci) < 4)
                    {
                        shotBring = true;
                        yield return Shot($"46-disc-{name}-bring.png");
                    }
                    if (s.StartsWith("disc hand") && i > 2)
                    {
                        yield return Shot($"46-disc-{name}-back.png");
                        break;
                    }
                }
            }
            // from the water's edge, out over the sea
            game.smokeTestDisc("stand:-20:96:" + Math.PI.ToString(ci));
            yield return Wait(4f);
            Debug.Log("[AutoShot] disc at the water's edge: " + game.smokeTestDisc("throw:0.5:0.1"));
            for (int i = 0; i < 80; i++)
            {
                yield return Wait(0.25f);
                string s = game.smokeTestDisc();
                Debug.Log($"[AutoShot] disc sea +{(i + 1) * 0.25f:0.00}s: " + s);
                if (i == 7) yield return Shot("46-disc-sea.png");
                if (s.StartsWith("disc hand")) break;
            }
            Debug.Log("[AutoShot] disc put back: " + game.smokeTestDisc("back"));
            yield return Wait(3f);
            Debug.Log("[AutoShot] disc after: " + game.smokeTestDisc());

            // while the disc is out (in the air, then in the dog's mouth) a tool key and the wheel are refused; E stops playing: the disc is
            // back on the workbench either way, and the dog goes back to its spot
            foreach (var (name, power, pitch, waitFor) in new[] { ("in the air", 0.95, 0.35, ""), ("in the dog's mouth", 0.25, 0.15, "carrying True") })
            {
                game.smokeTestDisc("take");
                game.smokeTestDisc("stand:-8:12:" + Math.PI.ToString(ci));
                yield return Wait(2.5f);
                game.smokeTestDisc($"throw:{power.ToString(ci)}:{pitch.ToString(ci)}");
                for (int i = 0; i < 40; i++)
                {
                    yield return Wait(0.25f);
                    string s = game.smokeTestDisc();
                    if (waitFor == "" ? i >= 3 : s.Contains(waitFor)) break;
                }
                Debug.Log($"[AutoShot] disc {name}, before: " + game.smokeTestDisc());
                // a tool key and the wheel do nothing while playing (a toast says to press E first)
                Debug.Log($"[AutoShot] disc {name}, key 1 pressed: " + game.smokeTestDisc("slot:1"));
                yield return Wait(0.2f);
                Debug.Log($"[AutoShot] disc {name}, wheel turned: " + game.smokeTestDisc("wheel"));
                if (waitFor == "")
                {
                    yield return Wait(0.3f);
                    yield return Shot("47-disc-tools-locked.png");
                }
                Debug.Log($"[AutoShot] disc {name}, E pressed: " + game.smokeTestDisc("stop"));
                yield return Wait(2f);
                Debug.Log($"[AutoShot] disc {name}, 2 s later: " + game.smokeTestDisc());
            }

            // the rain sends the dog to the old house mid-game: the disc goes back on the workbench, with a word why; and while it
            // rains, it cannot be taken
            game.smokeTestDisc("take");
            Debug.Log("[AutoShot] disc taken before the rain: " + game.smokeTestDisc("rain:on"));
            for (int i = 0; i < 120; i++)
            {
                yield return Wait(0.5f);
                if (!game.smokeTestDisc().Contains("held True")) break;
            }
            Debug.Log("[AutoShot] disc when the rain came: " + game.smokeTestDisc());
            yield return Wait(0.3f);
            yield return Shot("48-disc-rain-stop.png");
            yield return Wait(4f);
            game.smokeTestDisc("bench");
            yield return Wait(0.5f);
            Debug.Log("[AutoShot] disc taken in the rain: " + game.smokeTestDisc("take"));
            yield return Wait(0.3f);
            yield return Shot("49-disc-rain-refused.png");
            game.smokeTestDisc("rain:off");
            Quit(0);
            yield break;
        }

        // -autoshot-darts: the dartboard in the shop; bought, standing on its post at the camp's east edge with its three lines; its page
        // to pick a line from; a look from the far line; from the pub's line a round of five thrown at the treble twenty, the bull
        // (one of them let go too soon, which drops low) and the treble nineteen, the darts in the board and the round's total;
        // then the next round, and stepping away. Also the performance overlay with letters waiting at the post: it sits under
        // their plate, not over it. Then quit
        if (Array.IndexOf(args, "-autoshot-darts") >= 0)
        {
            var ci = System.Globalization.CultureInfo.InvariantCulture;
            PerfOverlay.Enabled = true;
            game.smokeTestLettersArrive(2);
            yield return Wait(1.2f);
            yield return Shot("45-perf-letters.png");
            PerfOverlay.Enabled = false;
            // the decorations are at the foot of the camper's shop
            game.smokeTestOpen("camp:upgrades");
            yield return Wait(1.5f);
            for (int i = 0; i < 3; i++)
            {
                game.smokeTestCampScroll(1900 + i * 500);
                yield return Wait(0.8f);
                yield return Shot($"45-darts-shop-{i}.png");
            }
            game.smokeTestClose("camp:upgrades");
            yield return Wait(0.5f);
            Debug.Log("[AutoShot] darts bought: " + game.smokeTestDarts("own"));
            Debug.Log("[AutoShot] darts: " + game.smokeTestDarts("look"));
            yield return Wait(1.5f);
            Debug.Log("[AutoShot] darts by the board: " + game.smokeTestDarts());
            yield return Shot("45-darts-board.png");
            // F at the board: its page, to pick a line from
            game.smokeTestOpen("camp:darts");
            yield return Wait(1.2f);
            yield return Shot("45-darts-pick.png");
            game.smokeTestClose("camp:darts");
            yield return Wait(0.4f);
            // the far line, for a look, then the pub's for a round
            game.smokeTestDarts("start:2");
            yield return Wait(1.6f);
            Debug.Log("[AutoShot] darts, the far line: " + game.smokeTestDarts());
            yield return Shot("45-darts-far.png");
            game.smokeTestDarts("leave");
            yield return Wait(0.6f);
            game.smokeTestDarts("start:1");
            yield return Wait(1.6f);
            Debug.Log("[AutoShot] darts, from the pub line: " + game.smokeTestDarts());
            // the treble twenty is 0.103 m above the bull on a pub board, a quarter more on this one; the treble nineteen's middle
            // is at the same distance, down and to the left
            var plan = new (double u, double v, double power, string shot)[]
            {
                (0, 0.129, 0.9, "45-darts-aim.png"),
                (0, 0.129, 0.9, null),
                (0, 0, 0.9, null),
                (0, 0, 0.55, null),
                (-0.04, -0.122, 0.9, null),
            };
            foreach (var (u, v, power, shot) in plan)
            {
                game.smokeTestDarts($"aim:{u.ToString(ci)}:{v.ToString(ci)}");
                yield return Wait(0.5f);
                if (shot != null) yield return Shot(shot);
                game.smokeTestDarts("throw:" + power.ToString(ci));
                yield return Wait(0.8f);
                Debug.Log($"[AutoShot] dart at {u.ToString(ci)},{v.ToString(ci)} let go at {power.ToString(ci)}: " + game.smokeTestDarts());
            }
            yield return Wait(0.3f);
            Debug.Log("[AutoShot] round over: " + game.smokeTestDarts());
            game.smokeTestDarts("aim:0:0.04");
            yield return Wait(0.4f);
            yield return Shot("45-darts-round.png");
            yield return Wait(3.4f);
            Debug.Log("[AutoShot] next round: " + game.smokeTestDarts());
            yield return Shot("45-darts-next.png");
            game.smokeTestDarts("leave");
            yield return Wait(1);
            Debug.Log("[AutoShot] stepped away: " + game.smokeTestDarts());
            Quit(0);
            yield break;
        }

        // -autoshot-bow: the bow and its arrows up close, with the HUD hidden in the light of mid-morning: at the line with the
        // bow at rest, half drawn and fully drawn (`47-bow-<draw>.png`); then a few arrows in the near target (not enough to
        // clear the level, which would take them out again) and, stepped away, the target from one side (`47-bow-target.png`)
        // and the barrel of arrows at the end of the line (`47-bow-barrel.png`). Then quit
        if (Array.IndexOf(args, "-autoshot-bow") >= 0)
        {
            var ui = UiRoot.Root;
            if (ui != null) ui.style.display = UnityEngine.UIElements.DisplayStyle.None;
            game.smokeHour = 0.3;
            game.smokeTestArchery("start");
            yield return Wait(1.8f);
            game.smokeTestArchery("aim:0:0:1");
            foreach (var (name, d) in new[] { ("rest", "0"), ("half", "0.5"), ("full", "1") })
            {
                game.smokeTestArchery("draw:" + d);
                yield return Wait(0.4f);
                yield return Shot($"47-bow-{name}.png");
            }
            game.smokeTestArchery("draw:0");
            // a gold, a black and two whites: 9 points, one short of clearing the first level
            foreach (var spot in new[] { "0:0", "-0.4:0.15", "0.5:-0.2", "-0.15:0.52" })
            {
                game.smokeTestArchery($"aim:{spot}:1");
                yield return Wait(0.3f);
                game.smokeTestArchery("shoot");
                yield return Wait(1);
            }
            Debug.Log("[AutoShot] bow, arrows in: " + game.smokeTestArchery());
            game.smokeTestArchery("leave");
            yield return Wait(1);
            // (with the hands out of the way: the game brings them back when it changes the tool in them)
            foreach (var (where, shot) in new[] { ("beside", "47-bow-target.png"), ("barrel", "47-bow-barrel.png") })
            {
                game.smokeTestArchery(where);
                yield return Wait(1.2f);
                game.view.group.visible = false;
                yield return null;
                yield return Shot(shot);
            }
            game.view.group.visible = true;
            if (ui != null) ui.style.display = UnityEngine.UIElements.DisplayStyle.Flex;
            game.smokeHour = null;
            Quit(0);
            yield break;
        }

        // -autoshot-freecam: the free camera from the pause menu. The menu with its new button, the camera behind the player
        // and round the front of their figure, a flight forward, held within reach and above the sand, a screenshot saved
        // as a PNG, the figure hidden, then Esc back to the pause menu (the view as it was) and Esc back to play. Then quit
        if (Array.IndexOf(args, "-autoshot-freecam") >= 0)
        {
            yield return Wait(1.0f);
            Debug.Log("[AutoShot] freecam, before: " + game.smokeTestFreeCam("pause"));
            yield return Wait(0.6f);
            yield return Shot("60-freecam-pause.png");
            Debug.Log("[AutoShot] freecam, entered: " + game.smokeTestFreeCam("enter"));
            yield return Wait(0.8f);
            yield return Shot("60-freecam-start.png");
            Debug.Log("[AutoShot] freecam, in front: " + game.smokeTestFreeCam("orbit:3.2:1.5:20"));
            yield return Wait(0.5f);
            yield return Shot("60-freecam-front.png");
            Debug.Log("[AutoShot] freecam, side, close: " + game.smokeTestFreeCam("orbit:2.2:1.2:95"));
            yield return Wait(0.5f);
            yield return Shot("60-freecam-side.png");
            game.smokeTestFreeCam("orbit:4:2.5:180");
            string before = game.smokeTestFreeCam("hold:KeyW");
            yield return Wait(1.2f);
            Debug.Log("[AutoShot] freecam, flown forward 1.2 s: " + before + " -> " + game.smokeTestFreeCam("release"));
            Debug.Log("[AutoShot] freecam, sent 100 m away: " + game.smokeTestFreeCam("far"));
            yield return Wait(0.4f);
            yield return Shot("60-freecam-far.png");
            Debug.Log("[AutoShot] freecam, sent under the sand: " + game.smokeTestFreeCam("low"));
            game.smokeTestFreeCam("orbit:3.5:1.6:30");
            yield return Wait(0.3f);
            // Space flies the camera up: it must not take a picture (it confirms in the menus)
            string folder = Path.Combine(Photos.exportRoot ?? "", "Tidefinder");
            game.smokeTestPress("Space");
            yield return Wait(1.2f);
            Debug.Log($"[AutoShot] freecam, after Space: {(Directory.Exists(folder) ? Directory.GetFiles(folder, "*.png").Length : 0)} screenshots (want 0)");
            game.smokeTestFreeCam("orbit:3.5:1.6:30");
            game.smokeTestFreeCam("shot");
            yield return Wait(1.5f);
            var pngs = Directory.Exists(folder) ? Directory.GetFiles(folder, "*.png") : new string[0];
            Debug.Log($"[AutoShot] freecam, screenshots in {folder}: {pngs.Length} " + string.Join(", ", pngs.Select(Path.GetFileName)));
            yield return Shot("60-freecam-saved.png");
            Debug.Log("[AutoShot] freecam, figure hidden: " + game.smokeTestFreeCam("hide"));
            yield return Wait(0.4f);
            yield return Shot("60-freecam-hidden.png");
            game.smokeTestFreeCam("hide");
            // the camper is solid: put back outside, and the steepest look into the hatch it allows
            Debug.Log("[AutoShot] freecam, camper: " + game.smokeTestFreeCam("camper"));
            yield return Wait(0.4f);
            yield return Shot("60-freecam-hatch.png");
            game.smokeTestPress("Escape");
            yield return Wait(0.5f);
            Debug.Log("[AutoShot] freecam, Esc: " + game.smokeTestFreeCam());
            yield return Shot("60-freecam-back.png");
            game.smokeTestPress("Escape");
            yield return Wait(0.6f);
            Debug.Log("[AutoShot] freecam, Esc again: " + game.smokeTestFreeCam());
            yield return Shot("60-freecam-play.png");
            // each tool in the figure's hands: the view's own tool, without the first-person arms, the hands closed on it
            foreach (var t in new[] { 1, 2, 3, 5, 6, 7, 8, 10, 12, 17 })
            {
                game.smokeTestFreeCam("tool:" + t);
                yield return Wait(0.5f);
                game.smokeTestFreeCam("pause");
                yield return Wait(0.2f);
                Debug.Log($"[AutoShot] freecam, tool {t}: " + game.smokeTestFreeCam("enter"));
                game.smokeTestFreeCam("orbit:2.4:1.5:40");
                yield return Wait(0.4f);
                yield return Shot($"61-freecam-tool-{t}.png");
                game.smokeTestFreeCam("orbit:2.4:1.4:-100");
                yield return Wait(0.3f);
                yield return Shot($"61-freecam-tool-{t}-side.png");
                game.smokeTestPress("Escape");
                yield return Wait(0.2f);
                game.smokeTestPress("Escape");
                yield return Wait(0.3f);
            }
            game.smokeTestFreeCam("tool:1");
            // where it is not offered: at the wheel of the cart, aboard the boat, on the volleyball court, under water
            Debug.Log("[AutoShot] freecam, on foot: " + game.smokeTestFreeCam("button"));
            game.smokeTestDrive("cart");
            yield return Wait(0.6f);
            Debug.Log("[AutoShot] freecam, driving the cart: " + game.smokeTestFreeCam("button"));
            game.smokeTestFreeCam("leave");
            yield return Wait(0.6f);
            Debug.Log("[AutoShot] freecam, out of the cart: " + game.smokeTestFreeCam("button"));
            Debug.Log("[AutoShot] freecam, boat: " + game.smokeTestBoatAt(40, 10, 0));
            yield return Wait(0.6f);
            Debug.Log("[AutoShot] freecam, aboard the boat: " + game.smokeTestFreeCam("button"));
            Debug.Log("[AutoShot] freecam, ashore: " + game.smokeTestLeaveBoat());
            yield return Wait(0.6f);
            game.smokeTestVolley("own:1");
            game.smokeTestVolley("start");
            yield return Wait(1.5f);
            Debug.Log("[AutoShot] freecam, at volleyball: " + game.smokeTestFreeCam("button"));
            game.smokeTestVolley("leave");
            yield return Wait(1.5f);
            Debug.Log("[AutoShot] freecam, after volleyball: " + game.smokeTestFreeCam("button"));
            Quit(0);
            yield break;
        }

        // -autoshot-crabrace: the crab track inland of the court. The prompt at the sign, a look over the track, the betting
        // card (100 gold on Green), Enter starts the race: the countdown, the field at a few points of the race, the result
        // card, Esc (Done) back to the sign, and the map. Then quit: it is a short test (about a minute)
        if (Array.IndexOf(args, "-autoshot-crabrace") >= 0)
        {
            Debug.Log("[AutoShot] crabs, at the sign: " + game.smokeTestCrab("approach"));
            yield return Wait(1.2f);
            Debug.Log("[AutoShot] crabs prompt: " + game.smokeTestCrab());
            yield return Shot("50-crab-sign.png");
            // the bookmaker close to, and posing for a camera raised at him
            game.smokeTestCrab("near");
            yield return Wait(1.6f);
            yield return Shot("50-crab-keeper.png");
            game.smokeTestCrab("pose:1");
            yield return Wait(1.8f);
            yield return Shot("50-crab-keeper-pose.png");
            game.smokeTestCrab("pose:0");
            game.smokeTestCrab("booth");
            yield return Wait(1.4f);
            yield return Shot("50-crab-booth.png");
            game.smokeTestCrab("look");
            yield return Wait(1.4f);
            yield return Shot("50-crab-track.png");
            // with only 55 gold the card must not let more than 50 be staked
            game.smokeTestCrab("approach");
            game.smokeTestCrab("gold=:55");
            game.smokeTestCrab("stake:100");
            Debug.Log("[AutoShot] crabs, 55 gold, asked to stake 100: " + game.smokeTestCrab("bet"));
            yield return Wait(0.6f);
            game.smokeTestPress("Escape");
            yield return Wait(0.6f);
            game.smokeTestCrab("approach");
            game.smokeTestCrab("gold:300");
            game.smokeTestCrab("pick:2");
            game.smokeTestCrab("stake:100");
            // (Green is made to win, so the bet comes home and earns Backed a Winner)
            game.smokeTestCrab("rig:2");
            yield return Wait(0.5f);
            Debug.Log("[AutoShot] crabs, betting card: " + game.smokeTestCrab("bet"));
            yield return Wait(0.8f);
            yield return Shot("50-crab-bet.png");
            game.smokeTestPress("Enter");
            yield return Wait(0.6f);
            Debug.Log("[AutoShot] crabs, bet laid: " + game.smokeTestCrab());
            yield return Wait(1.2f);
            Debug.Log("[AutoShot] crabs, countdown: " + game.smokeTestCrab());
            yield return Shot("50-crab-countdown.png");
            // the bookmaker close to: out of his door, walking with the field, taking the winner's flag and waving it
            game.smokeTestCrab("finncam:1");
            yield return Wait(0.4f);
            yield return Shot("50-crab-finn-door.png");
            game.smokeTestCrab("finncam:0");
            while (game.smokeCrabPhase == "ready") yield return null;
            float crabT0 = Now;
            foreach (var at in new[] { 1.5f, 8f, 11f, 16f, 24f, 29.5f, 31.6f, 32.6f, 33.6f })
            {
                while (Now - crabT0 < at && game.smokeCrabPhase == "run") yield return null;
                Debug.Log($"[AutoShot] crabs at {at}s: " + game.smokeTestCrab());
                bool close = at == 11f || (at > 31 && at < 33);
                if (close)
                {
                    game.smokeTestCrab("finncam:1");
                    yield return null;
                    yield return null;
                }
                yield return Shot(close ? $"50-crab-finn-{(int)at:00}.png" : $"50-crab-run-{(int)at:00}.png");
                game.smokeTestCrab("finncam:0");
            }
            while (game.smokeCrabPhase == "run" && Now - crabT0 < 50) yield return null;
            yield return Wait(1.2f);
            Debug.Log("[AutoShot] crabs, result: " + game.smokeTestCrab());
            yield return Shot("50-crab-result.png");
            game.smokeTestPress("Escape");
            yield return Wait(1.6f);
            Debug.Log("[AutoShot] crabs, back at the sign: " + game.smokeTestCrab());
            yield return Shot("50-crab-after.png");
            game.smokeTestOpen("map");
            yield return Wait(1.2f);
            yield return Shot("50-crab-map.png");
            game.smokeTestClose("map");
            Quit(0);
            yield break;
        }

        // -autoshot-archery: the range past the volleyball court. The prompt short of the line, a look over the range, the line
        // refused without a bow; then at the line: the near target (golds and a blue), the far one, the sliding one (all eight
        // arrows over the top first: the level starts again), and all three cleared: Straight and True. Then the map. Quit
        if (Array.IndexOf(args, "-autoshot-archery") >= 0)
        {
            var ci = System.Globalization.CultureInfo.InvariantCulture;
            Debug.Log("[AutoShot] archery, short of the line: " + game.smokeTestArchery("approach"));
            yield return Wait(1.2f);
            Debug.Log("[AutoShot] archery prompt: " + game.smokeTestArchery());
            yield return Shot("46-archery-approach.png");
            Debug.Log("[AutoShot] archery range room: " + game.smokeTestArchery("look"));
            yield return Wait(1.4f);
            yield return Shot("46-archery-range.png");
            Debug.Log("[AutoShot] archery without a bow: " + game.smokeTestArchery("nobow"));
            yield return Wait(0.6f);
            yield return Shot("46-archery-nobow.png");
            yield return Wait(2.5f);
            game.smokeTestArchery("start");
            yield return Wait(1.8f);
            Debug.Log("[AutoShot] archery at the line: " + game.smokeTestArchery());
            yield return Shot("46-archery-line.png");
            IEnumerator Loose(double u, double v, string shot = null, double power = 1)
            {
                game.smokeTestArchery($"aim:{u.ToString(ci)}:{v.ToString(ci)}:{power.ToString(ci)}");
                yield return Wait(0.35f);
                if (shot != null) yield return Shot(shot);
                Debug.Log($"[AutoShot] archery loose at {u.ToString(ci)},{v.ToString(ci)}: " + game.smokeTestArchery("shoot"));
                yield return Wait(0.9f);
                Debug.Log("[AutoShot] archery landed: " + game.smokeTestArchery());
            }
            // every level in turn: arrows at the middle until it is cleared (a blue on the first, to see more than one ring), and
            // on the first sliding target every arrow over the top first, so the level starts again
            int seen = -1, guard = 0;
            bool overTop = false;
            while (game.smokeArcheryCleared == 0 && guard++ < 300)
            {
                if (game.smokeArcheryPhase != "shoot")
                {
                    yield return Wait(0.3f);
                    continue;
                }
                int lv = game.smokeArcheryLevel;
                if (lv != seen)
                {
                    seen = lv;
                    yield return Wait(0.6f);
                    Debug.Log($"[AutoShot] archery, level {lv + 1}: " + game.smokeTestArchery());
                    yield return Shot($"46-archery-level-{lv + 1}.png");
                    if (lv == 0)
                    {
                        yield return Loose(0, 0, "46-archery-aim-near.png");
                        yield return Loose(0.3, 0);
                        yield return Shot("46-archery-near-hits.png");
                        continue;
                    }
                }
                if (!overTop && game.smokeArcherySliding)
                {
                    overTop = true;
                    while (game.smokeArcheryPhase == "shoot") yield return Loose(0, 3);
                    yield return Wait(0.4f);
                    Debug.Log("[AutoShot] archery, out of arrows: " + game.smokeTestArchery());
                    yield return Shot("46-archery-again.png");
                    continue;
                }
                yield return Loose(0, 0);
            }
            yield return Wait(0.4f);
            Debug.Log("[AutoShot] archery, all the levels: " + game.smokeTestArchery());
            yield return Shot("46-archery-all.png");
            yield return Wait(3);
            Debug.Log("[AutoShot] archery, round again: " + game.smokeTestArchery());
            game.smokeTestArchery("leave");
            yield return Wait(0.8f);
            Debug.Log("[AutoShot] archery, stepped away: " + game.smokeTestArchery());
            yield return Shot("46-archery-left.png");
            game.smokeTestOpen("map");
            yield return Wait(1.2f);
            yield return Shot("46-archery-map.png");
            game.smokeTestClose("map");
            Quit(0);
            yield break;
        }

        // -autoshot-campfire: walk up to a stump by the camp fire (F sits; the fire itself still offers the rest tab), F on the
        // keyboard sits down, the view settles on the flames, the dog comes over (round the fire) and lies beside the stump,
        // and the player's hand reaches over and rubs its head (the view turns to it); a look away drifts back; the same at
        // night; X on a controller gets up and the dog goes home; the other stump (the other hand); and in hard rain F is
        // refused. Then quit: it is a short test
        // -autoshot-sign: the camp sign bought, looked at, and its words changed twice (each change paints the board again,
        // and the new picture has to reach its faces). Then quit: it is a short test
        if (Array.IndexOf(args, "-autoshot-sign") >= 0)
        {
            game.smokeTestSign("own");
            yield return Wait(0.5f);
            Debug.Log("[AutoShot] sign bought: " + game.smokeTestSign("look"));
            yield return Wait(1.0f);
            yield return Shot("41-sign.png");
            for (int i = 1; i <= 2; i++)
            {
                game.smokeTestSign("cycle");
                yield return Wait(0.6f);
                Debug.Log($"[AutoShot] sign changed {i}: " + game.smokeTestSign());
                yield return Shot($"41-sign-{i}.png");
            }
            Quit(0);
            yield break;
        }
        // -autoshot-seachest: a chest adrift seen from the deck; the boat stopped beside it, F, and the lift frame by frame
        // (leaning over the rail, both hands on its ends, up out of the water over the rail, stepped back and set down), the lid
        // opening on the gold and shutting again; the hull running at another one pushes it aside instead of taking it; the
        // other two lifted aboard (the far side, then the bench); the three of them in the cockpit, from the deck and from
        // behind the boat. Best with -autoshot-fixedstep. Then quit: it is a short test
        // -autoshot-shore: the boat run at the beach on full throttle and held there, then steered along it still pressed on, then
        // let drift in slowly; every frame logged: how often it changes its way to and from the beach (a boat that shakes on
        // the sand turns round many times a second), its biggest step in one frame (jumps), and the knocks off the shore.
        // Pictures at each knock and after. Best with -autoshot-fixedstep. Then quit: it is a short test
        if (Array.IndexOf(args, "-autoshot-shore") >= 0)
        {
            game.smokeTestFire("light:day");
            IEnumerator track(string name, float secs, float[] shotsAt)
            {
                // its way to (-) or from (+) the beach in each frame, in mm, for the log
                var trace = new System.Text.StringBuilder();
                var (x0, z0, b0) = game.smokeTestBoatTrack();
                double px = x0, pz = z0, maxStep = 0, way = 0;
                int turns = 0, bumps = b0, shot = 0;
                float t0 = Now;
                while (Now - t0 < secs)
                {
                    yield return null;
                    var (x, z, b) = game.smokeTestBoatTrack();
                    double dz = z - pz, step = Math.Sqrt((x - px) * (x - px) + dz * dz);
                    trace.Append(Math.Round(dz * 1000)).Append(' ');
                    maxStep = Math.Max(maxStep, step);
                    // a turn round: its way to or from the beach flips (ignoring creeping under a millimetre a frame)
                    if (Math.Abs(dz) > 0.001)
                    {
                        double w = Math.Sign(dz);
                        if (way != 0 && w != way) turns++;
                        way = w;
                    }
                    if (b != bumps)
                    {
                        bumps = b;
                        Debug.Log($"[AutoShot] {name}: knock at {Now - t0:0.00} s: " + game.smokeTestShore());
                        yield return Shot($"61-shore-{name}-knock{b}.png");
                    }
                    while (shot < shotsAt.Length && Now - t0 >= shotsAt[shot])
                    {
                        yield return Shot($"61-shore-{name}-{Mathf.RoundToInt(shotsAt[shot] * 10):00}.png");
                        shot++;
                    }
                    px = x;
                    pz = z;
                }
                Debug.Log($"[AutoShot] {name}: {turns} turn(s) round in {secs:0} s, biggest step {maxStep:0.000} m in a frame; " + game.smokeTestShore());
                Debug.Log($"[AutoShot] {name}: mm to(-)/from(+) the beach each frame: {trace}");
            }
            Debug.Log("[AutoShot] " + game.smokeTestShore("run"));
            yield return track("run", 9f, new[] { 4.6f, 5.2f, 6.0f, 8.5f });
            Debug.Log("[AutoShot] " + game.smokeTestShore("steer"));
            yield return track("steer", 4f, new[] { 3.5f });
            Debug.Log("[AutoShot] " + game.smokeTestShore("coast"));
            yield return track("coast", 5f, new[] { 4.5f });
            game.smokeTestShore("let go");
            Quit(0);
            yield break;
        }
        // -autoshot-digchest: a chest from the treasure map come up in its hole, seen from a couple of steps off; F, and the lift
        // frame by frame (kneeling at the rim leaning over, both hands on its ends, up out of the hole with the sand running off
        // it, stepped back with it and set down on the sand), then its lid coming up on the gold (away from the player, from
        // whichever side), the coins it paid, and it going in its glints. Then the same from its back and from one end, fewer
        // frames. Best with -autoshot-fixedstep. Then quit: it is a short test
        if (Array.IndexOf(args, "-autoshot-digchest") >= 0)
        {
            game.smokeTestFire("light:day");
            foreach (var side in new[] { "", "back", "end" })
            {
                string tag = side == "" ? "front" : side;
                Debug.Log("[AutoShot] " + game.smokeTestDigChest(side == "" ? "set" : "set:" + side));
                yield return Wait(1.2f);
                Debug.Log($"[AutoShot] {tag} before: " + game.smokeTestDigChest());
                yield return Shot($"62-digchest-{tag}-before.png");
                game.smokeTestFire("key:KeyF");
                // (timed by the lift's own clock: from behind or an end it starts with a walk round to the lock side, before 0)
                var times = side == ""
                    ? new[] { 0.4f, 0.75f, 1.0f, 1.3f, 1.6f, 1.95f, 2.4f, 2.85f, 3.1f, 3.35f, 3.55f, 3.75f, 3.95f, 4.2f, 4.6f, 5.3f, 5.9f }
                    : new[] { -1.2f, -0.6f, -0.1f, 1.0f, 1.6f, 2.4f, 3.35f, 4.2f, 4.6f, 5.9f };
                float pressed = Now;
                while (double.IsPositiveInfinity(game.smokeTestLiftClock()) && Now - pressed < 2) yield return null;
                foreach (var at in times)
                {
                    while (game.smokeTestLiftClock() < at) yield return null;
                    Debug.Log($"[AutoShot] {tag} {at:0.00}: " + game.smokeTestDigChest());
                    yield return Shot($"62-digchest-{tag}-{(at < 0 ? "walk" : "")}{Mathf.RoundToInt(Mathf.Abs(at) * 100):000}.png");
                }
                yield return Wait(0.8f);
                Debug.Log($"[AutoShot] {tag} after: " + game.smokeTestDigChest());
                yield return Shot($"62-digchest-{tag}-after.png");
                if (side == "")
                {
                    Debug.Log("[AutoShot] " + game.smokeTestDigChest("far"));
                    yield return Wait(0.5f);
                    yield return Shot("62-digchest-front-hole.png");
                }
            }
            Quit(0);
            yield break;
        }
        // -autoshot-islandchest: the castaway's chest under the lean-to in Lagoon Cay's camp, from a couple of steps off its front;
        // F, and the lift (as -autoshot-digchest, but crouched under the roof and off the ground rather than out of a hole), the
        // lid coming up on the gold where it is set down, it going in its glints and the coins it paid; then put back, and
        // looked at from behind the lean-to, where it is not offered. Best with -autoshot-fixedstep. Then quit: a short test
        if (Array.IndexOf(args, "-autoshot-islandchest") >= 0)
        {
            game.smokeTestFire("light:day");
            Debug.Log("[AutoShot] " + game.smokeTestIslandChest("set"));
            yield return Wait(1.5f);
            Debug.Log("[AutoShot] front before: " + game.smokeTestIslandChest());
            yield return Shot("63-islandchest-front-before.png");
            Debug.Log("[AutoShot] " + game.smokeTestIslandChest("far"));
            yield return Wait(0.5f);
            yield return Shot("63-islandchest-camp.png");
            game.smokeTestIslandChest("set");
            yield return Wait(0.5f);
            game.smokeTestFire("key:KeyF");
            float lift0 = Now;
            foreach (var at in new[] { 0.75f, 1.0f, 1.6f, 1.95f, 2.4f, 2.7f, 3.1f, 3.35f, 3.75f, 4.2f, 4.6f, 5.3f, 5.9f })
            {
                while (Now - lift0 < at) yield return null;
                Debug.Log($"[AutoShot] front {at:0.00}: " + game.smokeTestIslandChest());
                yield return Shot($"63-islandchest-front-{Mathf.RoundToInt(at * 100):000}.png");
            }
            yield return Wait(0.8f);
            Debug.Log("[AutoShot] front after: " + game.smokeTestIslandChest());
            yield return Shot("63-islandchest-front-after.png");
            Debug.Log("[AutoShot] " + game.smokeTestIslandChest("set:back"));
            yield return Wait(1.0f);
            Debug.Log("[AutoShot] back: " + game.smokeTestIslandChest());
            yield return Shot("63-islandchest-back.png");
            Quit(0);
            yield break;
        }
        if (Array.IndexOf(args, "-autoshot-seachest") >= 0)
        {
            // every frame of a lift, until `until` seconds into it: where the arms go into the boat, if anywhere. At the end
            // of the lift the log gives how many frames they did, and each spell of it: from when to when, which arm went into
            // what, and the first place it did
            var clips = new System.Text.StringBuilder();
            int clipFrames = 0;
            string spell = null, spellFirst = null;
            float spellFrom = 0, spellTo = 0;
            void endSpell()
            {
                if (spell != null) clips.Append($"\n    {spellFrom:0.00}-{spellTo:0.00} s: {spellFirst}");
                spell = null;
            }
            IEnumerator watchLift(float from, float until)
            {
                while (Now - from < until)
                {
                    string clip = game.smokeTestHaulClip();
                    float t = Now - from;
                    if (clip == "") endSpell();
                    else
                    {
                        clipFrames++;
                        // the same arm into the same kind of thing as the frame before continues the spell
                        string what = clip.Substring(0, clip.IndexOf(' ')) + (clip.Contains("into the chest") ? " chest" : " boat");
                        if (what != spell)
                        {
                            endSpell();
                            spell = what;
                            spellFirst = clip;
                            spellFrom = t;
                        }
                        spellTo = t;
                    }
                    yield return null;
                }
            }
            void logLift(string who)
            {
                endSpell();
                Debug.Log($"[AutoShot] {who}: the arms went into the boat in {clipFrames} frame(s){(clipFrames > 0 ? ":" + clips : "")}");
                clips.Clear();
                clipFrames = 0;
            }
            game.smokeTestFire("light:day");
            Debug.Log("[AutoShot] " + game.smokeTestChest("near:0"));
            Debug.Log("[AutoShot] " + game.smokeTestChest("tool:4"));
            yield return Wait(2f);
            Debug.Log("[AutoShot] near chest 0: " + game.smokeTestChest());
            yield return Shot("60-chest-afloat.png");
            Debug.Log("[AutoShot] " + game.smokeTestChest("beside:0"));
            Debug.Log("[AutoShot] " + game.smokeTestChest("tool:5"));
            yield return Wait(1f);
            Debug.Log("[AutoShot] beside chest 0: " + game.smokeTestChest());
            yield return Shot("60-chest-beside.png");
            game.smokeTestFire("key:KeyF");
            float lift0 = Now;
            foreach (var at in new[] { 0.4f, 0.5f, 0.6f, 0.7f, 0.8f, 1.05f, 1.35f, 1.65f, 1.95f, 2.4f, 2.9f, 3.1f, 3.3f, 3.45f, 3.55f, 3.65f, 3.75f })
            {
                yield return watchLift(lift0, at);
                Debug.Log($"[AutoShot] lifting {at:0.00}: " + game.smokeTestChest());
                Debug.Log($"[AutoShot] arms at {at:0.00}: " + game.smokeTestHaulClip(true));
                yield return Shot($"60-chest-lift-{Mathf.RoundToInt(at * 100):000}.png");
            }
            yield return watchLift(lift0, 4f);
            logLift("chest 0");
            yield return Wait(0.75f);
            Debug.Log("[AutoShot] opened: " + game.smokeTestChest());
            yield return Shot("60-chest-open.png");
            yield return Wait(3.4f);
            Debug.Log("[AutoShot] shut again: " + game.smokeTestChest());
            yield return Shot("60-chest-shut.png");
            Debug.Log("[AutoShot] " + game.smokeTestChest("ram:1"));
            yield return Wait(2.5f);
            Debug.Log("[AutoShot] after running at chest 1: " + game.smokeTestChest());
            yield return Shot("60-chest-rammed.png");
            for (int i = 1; i <= 2; i++)
            {
                Debug.Log("[AutoShot] " + game.smokeTestChest($"beside:{i}"));
                yield return Wait(1f);
                Debug.Log($"[AutoShot] beside chest {i}: " + game.smokeTestChest());
                game.smokeTestFire("key:KeyF");
                float from = Now;
                yield return watchLift(from, 0.6f);
                yield return Shot($"60-chest-{i}-reach.png");
                yield return watchLift(from, 2.6f);
                yield return Shot($"60-chest-{i}-carry.png");
                yield return watchLift(from, 3.5f);
                yield return Shot($"60-chest-{i}-letgo.png");
                yield return watchLift(from, 4f);
                logLift($"chest {i}");
                yield return Wait(0.2f);
                yield return Shot($"60-chest-{i}-down.png");
                yield return Wait(4.6f);
                Debug.Log($"[AutoShot] chest {i} aboard: " + game.smokeTestChest());
            }
            game.smokeTestChest("aft");
            yield return Wait(0.6f);
            yield return Shot("60-chest-aboard.png");
            game.smokeTestChest("helm3");
            yield return Wait(1.5f);
            yield return Shot("60-chest-aboard-behind.png");
            Quit(0);
            yield break;
        }
        if (Array.IndexOf(args, "-autoshot-boatkeys") >= 0)
        {
            // out at sea at the wheel: F stands up on the deck, E must refuse; nothing may put the player ashore
            Debug.Log("[AutoShot] " + game.smokeTestBoatAt(0, 220, 0));
            yield return Wait(1.5f);
            Debug.Log("[AutoShot] at the wheel: " + game.smokeTestBoatState());
            game.smokeTestFire("key:KeyF");
            yield return Wait(1.5f);
            Debug.Log("[AutoShot] after F: " + game.smokeTestBoatState());
            yield return Shot("50-boat-after-f.png");
            game.smokeTestFire("key:KeyE");
            yield return Wait(1.5f);
            Debug.Log("[AutoShot] after E: " + game.smokeTestBoatState());
            game.smokeTestFire("key:KeyF");
            yield return Wait(1.5f);
            Debug.Log("[AutoShot] after F again: " + game.smokeTestBoatState());
            yield return Shot("50-boat-after-f2.png");
        }
        if (Array.IndexOf(args, "-autoshot-campfire") >= 0)
        {
            int pets() => int.Parse(System.Text.RegularExpressions.Regex.Match(game.smokeTestFire(), @"pets (\d+)").Groups[1].Value);
            game.smokeTestFire("near:0");
            yield return Wait(1.2f);
            Debug.Log("[AutoShot] at the stump: " + game.smokeTestFire());
            yield return Shot("40-fire-prompt.png");
            game.smokeTestFire("key:KeyF");
            yield return Wait(1.0f);
            Debug.Log("[AutoShot] sitting down: " + game.smokeTestFire());
            yield return Wait(2.0f);
            Debug.Log("[AutoShot] seated: " + game.smokeTestFire());
            yield return Shot("40-fire-seated.png");
            // the dog lies down beside the stump; a few seconds later the hand goes over on its own
            float dt0 = Now;
            while (Now - dt0 < 10 && pets() < 1) yield return Wait(0.2f);
            Debug.Log("[AutoShot] rub starts: " + game.smokeTestFire());
            yield return Wait(1.5f);
            Debug.Log("[AutoShot] rubbing: " + game.smokeTestFire());
            yield return Shot("40-fire-rub.png");
            yield return Wait(0.25f);
            yield return Shot("40-fire-rub-2.png");
            yield return Wait(3.0f);
            Debug.Log("[AutoShot] after the rub: " + game.smokeTestFire());
            yield return Shot("40-fire-after-rub.png");
            // the tool keys, the wheel and the map do nothing here
            game.smokeTestFire("key:Digit2");
            game.smokeTestFire("key:KeyM");
            yield return Wait(0.3f);
            Debug.Log("[AutoShot] after 2 and M: " + game.smokeTestFire() + "; " + game.smokeTestKeyState());
            game.smokeTestFire("turn:1.1:0.15");
            yield return Wait(0.3f);
            Debug.Log("[AutoShot] looking away: " + game.smokeTestFire());
            yield return Wait(6f);
            Debug.Log("[AutoShot] drifted back: " + game.smokeTestFire());
            yield return Shot("40-fire-drift-back.png");
            game.smokeTestFire("light:night");
            game.smokeTestFire("pet");
            yield return Wait(2.2f);
            yield return Shot("40-fire-night.png");
            yield return Wait(2.5f);
            game.smokeTestFire("pad:x");
            yield return Wait(1f);
            Debug.Log("[AutoShot] got up with X: " + game.smokeTestFire());
            yield return Shot("40-fire-stood-up.png");
            float dh0 = Now;
            while (Now - dh0 < 8 && !game.smokeTestFire().Contains("dog rest")) yield return Wait(0.3f);
            Debug.Log($"[AutoShot] dog home after {Now - dh0:0.0} s: " + game.smokeTestFire());
            game.smokeTestPad(false);
            game.smokeTestFire("light:day");
            // petting while standing (E at the dog): a step closer, the same hand on its head, then the tool back
            game.smokeTestFire("dog:2.0");
            yield return Wait(1.2f);
            Debug.Log("[AutoShot] standing by the dog: " + game.smokeTestFire());
            yield return Shot("40-dog-stand-prompt.png");
            game.smokeTestFire("key:KeyE");
            yield return Wait(1.7f);
            Debug.Log("[AutoShot] standing rub: " + game.smokeTestFire());
            yield return Shot("40-dog-stand-rub.png");
            yield return Wait(2.6f);
            Debug.Log("[AutoShot] standing rub over: " + game.smokeTestFire());
            yield return Shot("40-dog-stand-after.png");
            // the other stump: the dog has to go round the fire to get there
            game.smokeTestFire("near:1");
            yield return Wait(1f);
            Debug.Log("[AutoShot] at the other stump: " + game.smokeTestFire());
            yield return Shot("40-fire-prompt-2.png");
            int had = pets();
            game.smokeTestFire("key:KeyF");
            float dw0 = Now;
            while (Now - dw0 < 12 && pets() <= had) yield return Wait(0.3f);
            Debug.Log($"[AutoShot] on the other stump, rub after {Now - dw0:0.0} s: " + game.smokeTestFire());
            yield return Wait(1.5f);
            yield return Shot("40-fire-rub-other.png");
            game.smokeTestFire("key:KeyE");
            yield return Wait(0.5f);
            game.smokeTestFire("light:rain");
            game.smokeTestFire("near:0");
            yield return Wait(3f);
            game.smokeTestFire("key:KeyF");
            yield return Wait(0.4f);
            Debug.Log("[AutoShot] F in the rain: " + game.smokeTestFire());
            yield return Shot("40-fire-rain.png");
            Quit(0);
            yield break;
        }

        if (Array.IndexOf(args, "-autoshot-walk") >= 0)
        {
            // stand still facing along the beach, then walk the same way, to compare the two
            game.smokeTestLook(Math.PI / 2, -0.05);
            yield return Wait(2);
            yield return Measure("standing");
            Debug.Log("[AutoShot] before walking: " + game.smokeTestWhere());
            game.input.held.Add("KeyW");
            yield return Wait(1);
            yield return Measure("walking");
            yield return Shot("2b-walking.png");
            game.input.held.Add("ShiftLeft");
            yield return Measure("running");
            game.input.held.Clear();
            Debug.Log("[AutoShot] after walking: " + game.smokeTestWhere());
        }

        // -autoshot-perf: the performance tour for the Steam Deck (STEAM_DECK_PLAN.md): the frame rate, the main, render and
        // graphics chip times and the slowest parts in each of the heavy places, then quit. Use it with -autoshot-novsync for headroom.
        // -autoshot-garbage: where the per-frame garbage comes from. The heap is read in steps of a few KB, so each part's share
        // is only fair over many frames: each scene is measured for 20 s and every part that allocated is listed
        if (Array.IndexOf(args, "-autoshot-garbage") >= 0)
        {
            game.smokeTestLook(Math.PI / 2, -0.05);
            yield return Wait(2);
            yield return Measure("garbage: camp by day, standing", 20, 60);
            Debug.Log("[AutoShot] garbage per call at camp (bytes): " + game.smokeTestAllocProbe());
            game.input.held.Add("KeyW");
            yield return Wait(1);
            yield return Measure("garbage: beach, walking", 20, 60);
            Debug.Log("[AutoShot] garbage per call on the beach (bytes): " + game.smokeTestAllocProbe());
            game.input.held.Clear();
            game.smokeTestBoatAt(0, 150, 0);
            yield return Wait(2);
            game.input.held.Add("KeyW");
            yield return Wait(3);
            yield return Measure("garbage: boat at full speed", 20, 60);
            Debug.Log("[AutoShot] garbage per call on the boat (bytes): " + game.smokeTestAllocProbe());
            game.input.held.Clear();
            Quit(0);
            yield break;
        }

        if (Array.IndexOf(args, "-autoshot-perf") >= 0)
        {
            // by day: standing, walking, running along the beach
            game.smokeTestLook(Math.PI / 2, -0.05);
            yield return Wait(2);
            yield return Measure("perf: camp by day, standing");
            MemoryReport("perf: memory at the camp");
            game.input.held.Add("KeyW");
            yield return Wait(1);
            yield return Measure("perf: beach, walking");
            game.input.held.Add("ShiftLeft");
            yield return Measure("perf: beach, running");
            game.input.held.Clear();
            // the detector's own screen with a find under the coil, out on the beach (nothing is buried in the camp): the wave on it, as on the HUD
            Debug.Log("[AutoShot] " + game.smokeTestSignalUnderCoil(false));
            yield return Wait(0.5f);
            Debug.Log("[AutoShot] " + game.smokeTestSignalUnderCoil(true));
            yield return Wait(1.5f);
            Debug.Log($"[AutoShot] detector signal: {game.detector.signal.kind ?? "none"} {game.detector.signal.strength:0.00}");
            yield return Shot("perf-detector-signal.png");
            // looking along the beach through the binoculars: just raised (the range finder's first look), then held
            game.smokeTestLook(Math.PI / 2, -0.05);
            game.smokeTestBinoculars(true);
            yield return Measure("perf: binoculars, just raised");
            yield return Wait(2);
            yield return Measure("perf: binoculars, held");
            yield return Shot("perf-binoculars.png");
            game.smokeTestBinoculars(false);
            // raised a second time: what the first raise costs only once (what the GPU meets for the first time) shows
            // as the difference
            yield return Wait(1);
            game.smokeTestBinoculars(true);
            yield return Measure("perf: binoculars, raised again");
            game.smokeTestBinoculars(false);
            // the camera: raised to the eye, then a photo taken (the viewfinder's count changes with it), and a second
            game.smokeTestRaiseCamera();
            yield return Measure("perf: camera, just raised");
            game.smokeTestTakePhoto();
            yield return Measure("perf: camera, photo taken");
            game.smokeTestTakePhoto();
            yield return Measure("perf: camera, second photo");
            // the frame drawn once under the loading screen, the count on its own small canvas: both must still line up
            yield return Shot("perf-viewfinder.png");
            game.smokeTestLowerCamera();
            game.smokeTestBinoculars(false);
            // rain at the camp
            game.smokeTestDogRain("rain");
            yield return Wait(12);
            yield return Measure("perf: rain at the camp");
            game.smokeTestDogRain("dry");
            // night at the camp, with the fire and the lanterns
            game.smokeTestTower("night");
            yield return Wait(3);
            yield return Measure("perf: camp at night");
            game.smokeTestTower("day");
            // out on the open sea at full speed
            game.smokeTestBoatAt(0, 150, 0);
            yield return Wait(2);
            game.input.held.Add("KeyW");
            yield return Wait(3);
            yield return Measure("perf: boat at full speed");
            game.input.held.Clear();
            // the lighthouse at night with its beams, once cleaned, and the ships on the horizon
            game.smokeTestTower("clean");
            yield return Wait((float)Lighthouse.INTRO_LENGTH + 2);
            game.smokeTestTower("night");
            yield return Wait(3);
            game.smokeTestBoatAt(Beach.EMBER.x + 40, Beach.EMBER.z - 70, Math.Atan2(40, -70));
            yield return Wait(3);
            yield return Measure("perf: lighthouse and ships at night");
            // what was measured, after it: the boat's view with nothing in the hands (the detector once came back here)
            yield return Shot("perf-lighthouse-night.png");
            // on into the next morning at the wheel: the detector once came back over the view when the day turned
            game.smokeTestTower("midnight");
            yield return Wait(5);
            Debug.Log("[AutoShot] boat, the next morning: " + game.smokeTestDrive("status"));
            yield return Shot("perf-boat-morning.png");
            game.smokeTestTower("day");
            // under the sea, and in the room under the dunes
            game.smokeTestGo("dive");
            yield return Wait(3);
            yield return Measure("perf: diving");
            game.smokeTestGo("surface");
            yield return Wait(2);
            game.smokeTestGo("underground");
            yield return Wait(3);
            yield return Measure("perf: underground");
            Debug.Log("[AutoShot] underground, the hint row: " + game.smokeTestHint());
            MemoryReport("perf: memory at the end of the tour");
            game.smokeTestGo("surface");
            Quit(0);
            yield break;
        }

        // -autoshot-gear: the drink on the stump by the fire, for each Thermos & Gear tier (it must match the shop's picture)
        if (Array.IndexOf(args, "-autoshot-gear") >= 0)
        {
            for (int tier = 1; tier <= 3; tier++)
            {
                Debug.Log("[AutoShot] " + game.smokeTestGear(tier));
                yield return Wait(1.2f);
                yield return Shot($"28-gear-{tier}.png");
            }
        }

        // -autoshot-sip: taking the drink off the stump, drinking and putting it back, for each Thermos & Gear tier
        if (Array.IndexOf(args, "-autoshot-sip") >= 0)
        {
            for (int tier = 1; tier <= 3; tier++)
            {
                Debug.Log("[AutoShot] " + game.smokeTestSip(tier));
                yield return Wait(0.6f);
                yield return Shot($"29-sip-{tier}-0.png");
                double[] ks = { 0.14, 0.27, 0.36, 0.5, 0.6, 0.78, 0.93 };
                for (int i = 0; i < ks.Length; i++)
                {
                    game.sipHold = ks[i];
                    yield return Wait(0.8f);
                    yield return Shot($"29-sip-{tier}-{i + 1}-{(int)(ks[i] * 100)}.png");
                }
                game.sipHold = -1;
                yield return Wait(1.5f);
                Debug.Log("[AutoShot] after the sip: " + game.smokeTestSipWarmth());
                yield return Shot($"29-sip-{tier}-done.png");
            }
        }

        // -autoshot-digtools: the three digging tools in hand, one picture each
        if (Array.IndexOf(args, "-autoshot-digtools") >= 0)
        {
            for (int tier = 1; tier <= 3; tier++)
            {
                Debug.Log("[AutoShot] " + game.smokeTestDigTool(tier));
                yield return Wait(1.2f);
                yield return Shot($"28-digtool-{tier}.png");
            }
        }

        // -autoshot-diganim: each digging tool's swing, frame by frame (with -autoshot-fixedstep a picture every third frame,
        // 1/20 s apart), from the click until the thrown sand has settled, then two more digs in the same hole and a look at
        // it. Pictures 30-dig-<tier>-<frame>.png and 30-dig-<tier>-hole.png
        if (Array.IndexOf(args, "-autoshot-diganim") >= 0)
        {
            for (int tier = 1; tier <= 3; tier++)
            {
                Debug.Log("[AutoShot] " + game.smokeTestDigAnim(tier, "stand"));
                yield return Wait(1.5f);
                yield return Shot($"30-dig-{tier}-00.png");
                Debug.Log($"[AutoShot] dig {tier}: " + game.smokeTestDigAnim(tier, "dig"));
                for (int f = 1; f <= 28; f++) yield return Shot($"30-dig-{tier}-{f:00}.png");
                for (int k = 0; k < 2; k++)
                {
                    Debug.Log($"[AutoShot] dig {tier} again: " + game.smokeTestDigAnim(tier, "dig"));
                    yield return Wait(1.6f);
                }
                yield return Shot($"30-dig-{tier}-hole.png");
            }
            Quit(0);
            yield break;
        }

        // -autoshot-shop: the pictures beside everything the camp sells
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-autoshot-shop") >= 0)
        {
            game.smokeTestOpen("camp:upgrades");
            yield return Wait(1.5f);
            yield return Shot("28-shop-upgrades.png");
            for (int i = 1; i <= 4; i++)
            {
                game.smokeTestCampScroll(i * 520);
                yield return Wait(0.8f);
                yield return Shot($"28-shop-upgrades-{i}.png");
            }
            // the bottom of the list: the dog's bones and the gulls' fish scraps
            game.smokeTestCampScroll(100000);
            yield return Wait(0.8f);
            yield return Shot("28-shop-upgrades-end.png");
            game.smokeTestClose("camp:upgrades");
            yield return Wait(0.5f);
            game.smokeTestRich();
            game.smokeTestOpen("camp:luxury");
            yield return Wait(1.5f);
            yield return Shot("28-shop-luxury.png");
            game.smokeTestCampScroll(600);
            yield return Wait(0.8f);
            yield return Shot("28-shop-luxury-2.png");
            game.smokeTestClose("camp:luxury");
        }

        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-autoshot-tour") >= 0)
        {
            // the screens with the most text, for checking wrapping and scrolling
            foreach (var what in new[] { "camp:board", "camp:sell", "camp:upgrades", "camp:rest", "book", "mail", "help", "credits" })
            {
                game.smokeTestOpen(what);
                yield return Wait(1.5f);
                yield return Shot("tour-" + what.Replace(':', '-') + ".png");
                game.smokeTestClose(what);
                yield return Wait(0.8f);
            }
        }

        // -autoshot-birds: the long line of keys shown while swimming, which must stay clear of the tool in the corner
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-autoshot-birds") >= 0)
        {
            game.smokeTestGo("dive");
            yield return Wait(3.5f);
            yield return Shot("10-dive-hint.png");
            game.smokeTestPad(true);
            yield return Wait(1.5f);
            yield return Shot("10-dive-hint-pad.png");
            game.smokeTestPad(false);
            game.smokeTestGo("out");
            yield return Wait(3);
        }

        // -autoshot-shadow: the player's own shadow, on the island's grass and over its stones
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-autoshot-shadow") >= 0)
        {
            int k = 0;
            foreach (var (dist, angle) in new[] { (12.0, 0.4), (15.0, 2.2), (10.0, -2.4), (17.0, -1.6), (8.0, 1.2) })
            {
                game.smokeTestOwnShadow(dist, angle);
                yield return Wait(2);
                yield return Shot($"16-shadow-{k++}.png");
            }
            for (int n = 0; n < 3; n++)
            {
                Debug.Log("[AutoShot] " + game.smokeTestShadowOnRock(n, 1.6));
                yield return Wait(2);
                yield return Shot($"16-shadow-rock-{n}.png");
            }
        }

        // -autoshot-island: the island from its beach, from the slope and from across the water on the near side
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-autoshot-island") >= 0)
        {
            foreach (var (name, dist, angle, pitch) in new[] { ("shore", 17.0, -1.6, -0.12), ("slope", 9.0, 0.6, -0.2), ("west", 14.0, 3.0, -0.1), ("near", 30.0, -1.57, -0.05) })
            {
                game.smokeTestIsland(dist, angle, pitch);
                yield return Wait(2.5f);
                yield return Shot($"15-island-{name}.png");
            }
            // the wreck on its beach, from two sides: the rag of sail on its mast, and the planks washed up round it
            for (int i = 0; i < 2; i++)
            {
                Debug.Log("[AutoShot] " + game.smokeTestWreck(5.5, i == 0 ? 0.4 : -0.9));
                yield return Wait(2);
                yield return Shot($"15-island-wreck-{i}.png");
            }
            // the big map from there: the camp's badge across the water, and the player on the island
            game.smokeTestOpen("map");
            yield return Wait(1.3f);
            yield return Shot("15-island-map.png");
            game.smokeTestClose("map");
        }

        // -autoshot-dive: the sea floor from a handful of places: the way in, the reef, the kelp, the wreck and the deep
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-autoshot-dive") >= 0)
        {
            game.smokeTestGo("dive");
            yield return Wait(3);
            var views = new (string name, double x, double z, double up, double yaw, double pitch)[]
            {
                ("entry", 0, 46, 1.6, 0, -0.15), ("shallows", 8, 30, 1.6, 0.6, -0.2), ("reef", -10, 10, 1.7, -0.4, -0.25),
                ("mid", 0, 0, 3.5, 0, -0.1), ("wreck", 14, -6, 2.2, 0, -0.2), ("wreck-near", 20, -14, 1.6, 1.0, -0.15),
                ("deep", -15, -32, 2.0, 0.5, -0.1), ("up", 0, 5, 2.0, 0, 0.9), ("edge", 50, -40, 2.5, -1.57, -0.1),
            };
            foreach (var v in views)
            {
                Debug.Log("[AutoShot] " + game.smokeTestDiveAt(v.x, v.z, v.up, v.yaw, v.pitch));
                yield return Wait(1.6f);
                yield return Shot($"22-dive-{v.name}.png");
            }
            yield return Measure("diving");
            game.smokeTestGo("out");
            yield return Wait(3);
        }

        // -autoshot-leap: a shark's whole leap, frame by frame: no frame may jump in height or pose. Then a shark sent straight at
        // the island, which must turn away before it reaches the shore
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-autoshot-leap") >= 0)
        {
            game.smokeTestStandAt(-12, 58, Math.PI, -0.02);
            game.sea.smokeShark(-12, 92, Math.PI / 2, true);
            float began = Now;
            double lastY = double.NaN, lastP = 0, worstY = 0, worstP = 0, top = double.NegativeInfinity, bottom = double.PositiveInfinity;
            int shot = 0;
            var shots = new[] { 0.6f, 1.7f, 2.6f, 3.3f, 4.0f, 5.0f };
            while (Now - began < 5.6f)
            {
                var pose = game.sea.smokeSharkPose();
                if (!double.IsNaN(lastY))
                {
                    worstY = Math.Max(worstY, Math.Abs(pose.y - lastY));
                    worstP = Math.Max(worstP, Math.Abs(pose.pitch - lastP));
                }
                lastY = pose.y;
                lastP = pose.pitch;
                top = Math.Max(top, pose.y);
                bottom = Math.Min(bottom, pose.y);
                if (shot < shots.Length && Now - began >= shots[shot])
                {
                    yield return Shot($"28-leap-{shot}.png");
                    shot++;
                }
                yield return null;
            }
            Debug.Log($"[AutoShot] leap: highest {top:0.00}, lowest {bottom:0.00}, biggest step in a frame {worstY:0.000} m and {worstP:0.000} rad");
            // at the island, from forty metres out, heading straight for its middle
            var isl = Beach.ISLAND;
            game.sea.smokeShark(isl.x, isl.z - isl.R * 1.25 - 40, Math.PI, false);
            double closest = double.PositiveInfinity;
            began = Now;
            while (Now - began < 25)
            {
                var pose = game.sea.smokeSharkPose();
                closest = Math.Min(closest, JS.Hypot(pose.x - isl.x, pose.z - isl.z));
                yield return null;
            }
            Debug.Log($"[AutoShot] shark sent at the island: came no closer than {closest:0.0} m to its middle (its shore is about {isl.R:0} m out, the limit {isl.R * 1.25:0.0} m)");
        }

        // -autoshot-cove: the nets and their banners, from inside and from outside, and the hint out past them
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-autoshot-cove") >= 0)
        {
            var views = new (string name, double x, double z, double yaw, double pitch)[]
            {
                ("top-from-camp", 0, -66, 0, 0.0), ("top-gap", 0, -74, 0, 0.12), ("camp-in", 0, -30, Math.PI, 0.0), ("side-in", 50, -10, -Math.PI / 2, 0.0),
                ("side-out", 80, -29, Math.PI / 2, 0.08), ("along", 66, 30, 0.0, -0.05), ("corner", -40, -30, 2.4, 0.0),
            };
            foreach (var v in views)
            {
                game.smokeTestStandAt(v.x, v.z, v.yaw, v.pitch);
                yield return Wait(1.6f);
                Debug.Log($"[AutoShot] cove {v.name}: " + game.smokeTestWhereLand());
                yield return Shot($"27-cove-{v.name}.png");
            }
            game.smokeTestOpen("map");
            yield return Wait(1.3f);
            yield return Shot("27-cove-map.png");
            game.smokeTestClose("map");
            // walk out through a side gap: the player gets through, and is told
            game.smokeTestStandAt(60, -29, -Math.PI / 2, 0);
            game.input.held.Add("KeyW");
            yield return Wait(4);
            game.input.held.Clear();
            Debug.Log("[AutoShot] cove walked out of the east gap: " + game.smokeTestWhereLand());
            yield return Shot("27-cove-walked-out.png");
            // and into the net where there is no gap: the player stops at it
            game.smokeTestStandAt(60, -15, -Math.PI / 2, 0);
            game.input.held.Add("KeyW");
            yield return Wait(4);
            game.input.held.Clear();
            Debug.Log("[AutoShot] cove walked into the net: " + game.smokeTestWhereLand());
        }

        // -autoshot-land: out to the east, the west and inland, walking until the mountains stop the player, then looking back
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-autoshot-land") >= 0)
        {
            var walks = new (string name, double x, double z, double yaw)[]
            {
                ("east", 90, -10, -Math.PI / 2), ("west", -90, 0, Math.PI / 2), ("inland", 10, -90, 0), ("north-east", 80, -80, -Math.PI * 0.75),
            };
            foreach (var w in walks)
            {
                game.smokeTestStandAt(w.x, w.z, w.yaw, 0.02);
                yield return Wait(1.5f);
                yield return Shot($"26-land-{w.name}-start.png");
                game.input.held.Add("KeyW");
                game.input.held.Add("ShiftLeft");
                yield return Wait(30);
                game.input.held.Clear();
                Debug.Log($"[AutoShot] walked {w.name}: " + game.smokeTestWhereLand());
                yield return Wait(1);
                yield return Shot($"26-land-{w.name}-end.png");
                game.smokeTestLook(w.yaw + Math.PI, 0.0);
                yield return Wait(1.5f);
                yield return Shot($"26-land-{w.name}-back.png");
            }
            yield return Measure("far out");
            game.smokeTestOpen("map");
            yield return Wait(1.3f);
            yield return Shot("26-land-map.png");
            game.smokeTestClose("map");
        }

        // -autoshot-lighthouse: to the lighthouse door, open it, walk in and up the stair to the deck and round it, then the
        // lamp at night from the deck and from the sea
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-autoshot-lighthouse") >= 0)
        {
            Debug.Log("[AutoShot] " + game.smokeTestTower("door"));
            yield return Wait(2.5f);
            Debug.Log("[AutoShot] " + game.smokeTestPrompt());
            yield return Shot("25-lighthouse-door.png");
            game.smokeTestTower("far");
            game.smokeTestTower("night");
            yield return Wait(2.5f);
            Debug.Log("[AutoShot] dirty at night: " + game.smokeTestTower("status"));
            yield return Shot("25-lighthouse-dirty-night.png");
            game.smokeTestTower("day");
            Debug.Log("[AutoShot] " + game.smokeTestTower("door"));
            yield return Wait(1.5f);
            Debug.Log("[AutoShot] " + game.smokeTestTower("open"));
            yield return Wait(1.5f);
            yield return Shot("25-lighthouse-door-open.png");
            game.input.held.Add("KeyW");
            float began = Now;
            string last = "", stage = "outside";
            float topSince = -1, logT = 0;
            while (Now - began < 60)
            {
                string s = game.smokeTestTower("steer");
                if (Now - logT > 2) { logT = Now; Debug.Log("[AutoShot] tower: " + s); }
                if (stage == "outside" && s.StartsWith("inside")) { stage = "in"; yield return Shot("25-lighthouse-inside.png"); }
                if (stage == "in" && s.Contains("feet 4.")) { stage = "low"; game.smokeTestTower("out"); yield return null; yield return null; yield return Shot("25-lighthouse-window-low.png"); }
                if (stage == "low" && s.Contains("feet 6")) { stage = "mid"; yield return Shot("25-lighthouse-stair.png"); }
                if (stage == "mid" && s.Contains("feet 10")) { stage = "high"; game.smokeTestTower("out"); yield return null; yield return null; yield return Shot("25-lighthouse-window-high.png"); }
                if ((stage == "mid" || stage == "high") && s.StartsWith("on the deck")) { stage = "top"; topSince = Now; yield return Shot("25-lighthouse-top.png"); }
                if (stage == "top" && Now - topSince > 5) { stage = "round"; yield return Shot("25-lighthouse-deck.png"); }
                if (stage == "round" && Now - topSince > 12) break;
                last = s;
                yield return null;
            }
            game.input.held.Clear();
            Debug.Log("[AutoShot] tower at the end: " + game.smokeTestTower("lamp") + " (" + stage + ")");
            yield return Wait(1);
            yield return Shot("25-lighthouse-lamp.png");
            Debug.Log("[AutoShot] entering inspect: " + game.smokeTestTower("inspect"));
            yield return Wait(1.2f);
            Debug.Log("[AutoShot] scrubbing: " + game.smokeTestTower("scrub"));
            yield return Wait(0.5f);
            yield return Shot("25-lighthouse-cleaning.png");
            Debug.Log("[AutoShot] finishing clean: " + game.smokeTestTower("clean"));
            yield return Wait(3.8f);
            Debug.Log("[AutoShot] intro shot 1: " + game.smokeTestTower("status"));
            yield return Shot("25-lighthouse-intro-1.png");
            yield return Wait(3.2f);
            Debug.Log("[AutoShot] intro shot 2 (horizon): " + game.smokeTestTower("status"));
            yield return Shot("25-lighthouse-intro-2.png");
            yield return Wait(2.6f);
            Debug.Log("[AutoShot] after intro: " + game.smokeTestTower("lamp"));
            yield return Shot("25-lighthouse-lamp-night.png");
            Debug.Log("[AutoShot] " + game.smokeTestBoatAt(Beach.EMBER.x + 40, Beach.EMBER.z - 70, Math.Atan2(40, -70)));
            yield return Wait(3);
            yield return Shot("25-lighthouse-night-sea.png");
            // switched off: no light and no ships at night, until it is switched back on
            game.smokeTestTower("lampoff");
            yield return Wait(3);
            Debug.Log("[AutoShot] lamp switched off: " + game.smokeTestTower("status"));
            yield return Shot("25-lighthouse-night-sea-off.png");
            game.smokeTestTower("lampon");
            yield return Wait(1);
            Debug.Log("[AutoShot] lamp switched on: " + game.smokeTestTower("status"));
            game.smokeTestTower("day");
            yield return Wait(3);
        }

        // -autoshot-gullshadow: a gull held high over the beach: its shadow on the sand, then the bird itself
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-autoshot-gullshadow") >= 0)
        {
            Debug.Log("[AutoShot] " + game.smokeTestGull("hold"));
            yield return Wait(2.5f);
            Debug.Log("[AutoShot] " + game.smokeTestGull("look"));
            yield return Wait(0.5f);
            yield return Shot("32-gull-shadow.png");
            game.smokeTestGull("up");
            yield return Wait(0.4f);
            yield return Shot("32-gull-up.png");
        }

        // -autoshot-gullfeed: fish scraps for the gulls. Three stand 17 m off; a handful lands 7 m ahead and they come to eat; a
        // step or two closer sends them off; two feedings a day count; and once they trust the player fully they stay put close by
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-autoshot-gullfeed") >= 0)
        {
            Debug.Log("[AutoShot] gullfeed setup: " + game.smokeTestGullFeed("setup"));
            yield return Wait(1.5f);
            yield return Shot("34-gullfeed-before.png");
            Debug.Log("[AutoShot] gullfeed: " + game.smokeTestGullFeed("feed"));
            // the detector dips, the hand comes up with the scraps, and they fly out in an arc
            yield return Wait(0.3f);
            yield return Shot("34-gullfeed-toss-hand.png");
            yield return Wait(0.15f);
            yield return Shot("34-gullfeed-toss-fly.png");
            yield return Wait(0.2f);
            yield return Shot("34-gullfeed-toss-fly-2.png");
            yield return Wait(1.35f);
            Debug.Log("[AutoShot] gullfeed coming: " + game.smokeTestGullFeed("status"));
            yield return Shot("34-gullfeed-coming.png");
            yield return Wait(6f);
            Debug.Log("[AutoShot] gullfeed eating: " + game.smokeTestGullFeed("status"));
            yield return Shot("34-gullfeed-eating.png");
            for (int i = 0; i < 4; i++)
            {
                Debug.Log("[AutoShot] gullfeed closer: " + game.smokeTestGullFeed("step"));
                yield return Wait(0.6f);
            }
            Debug.Log("[AutoShot] gullfeed after walking up: " + game.smokeTestGullFeed("status"));
            Debug.Log("[AutoShot] gullfeed cap: " + game.smokeTestGullFeed("cap"));
            Debug.Log("[AutoShot] gullfeed trusted: " + game.smokeTestGullFeed("trusted"));
            // this time with empty hands (key 4): nothing in view, then only the hand that tosses
            Debug.Log("[AutoShot] gullfeed: " + game.smokeTestGullFeed("hands"));
            yield return Wait(1f);
            yield return Shot("34-gullfeed-hands.png");
            Debug.Log("[AutoShot] gullfeed: " + game.smokeTestGullFeed("feed"));
            yield return Wait(0.3f);
            yield return Shot("34-gullfeed-hands-toss.png");
            yield return Wait(7.7f);
            Debug.Log("[AutoShot] gullfeed last feeding: " + game.smokeTestGullFeed("status"));
            Debug.Log("[AutoShot] gullfeed close: " + game.smokeTestGullFeed("close"));
            yield return Wait(2f);
            Debug.Log("[AutoShot] gullfeed close up: " + game.smokeTestGullFeed("status"));
            yield return Shot("34-gullfeed-friends.png");
            Debug.Log("[AutoShot] gullfeed save: " + game.smokeTestGullFeed("save"));
            game.smokeHour = null;
        }

        // -autoshot-gulls: gulls close up, standing (looking about), walking (legs stepping, head bobbing), eating, and flying
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-autoshot-gulls") >= 0)
        {
            Debug.Log("[AutoShot] gulls: " + game.smokeTestGulls("stand"));
            yield return Wait(1.5f);
            Debug.Log("[AutoShot] gulls standing: " + game.smokeTestGulls("status"));
            yield return Shot("36-gulls-stand.png");
            Debug.Log("[AutoShot] gulls: " + game.smokeTestGulls("walk"));
            yield return Wait(0.6f);
            Debug.Log("[AutoShot] gulls walking: " + game.smokeTestGulls("status"));
            yield return Shot("36-gulls-walk-1.png");
            yield return Wait(0.12f);
            yield return Shot("36-gulls-walk-2.png");
            Debug.Log("[AutoShot] gulls: " + game.smokeTestGulls("stand"));
            Debug.Log("[AutoShot] gulls: " + game.smokeTestGulls("eat"));
            yield return Wait(4f);
            Debug.Log("[AutoShot] gulls eating: " + game.smokeTestGulls("status"));
            yield return Shot("36-gulls-eat-1.png");
            yield return Wait(0.2f);
            yield return Shot("36-gulls-eat-2.png");
            Debug.Log("[AutoShot] gulls: " + game.smokeTestGulls("fly"));
            yield return Wait(1f);
            yield return Shot("36-gulls-fly-1.png");
            yield return Wait(0.15f);
            yield return Shot("36-gulls-fly-2.png");
            Debug.Log("[AutoShot] gulls: " + game.smokeTestGulls("done"));
        }

        // -autoshot-crabs: a crab close up, standing and walking; chased until it digs itself in, its eyes out of the sand; dug
        // out with the trowel (claws up at the player), and twice more for the achievement
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-autoshot-crabs") >= 0)
        {
            Debug.Log("[AutoShot] crabs: " + game.smokeTestCrabs("close"));
            yield return Wait(1f);
            yield return Shot("35-crab-close.png");
            game.smokeTestCrabs("walk");
            yield return Wait(0.5f);
            yield return Shot("35-crab-walk-1.png");
            yield return Wait(0.13f);
            yield return Shot("35-crab-walk-2.png");
            Debug.Log("[AutoShot] crabs chase: " + game.smokeTestCrabs("chase"));
            yield return Wait(0.5f);
            for (int i = 0; i < 40; i++)
            {
                game.smokeTestCrabs("chasestep");
                yield return Wait(0.05f);
                if (i % 8 == 0) Debug.Log("[AutoShot] crabs chasing: " + game.smokeTestCrabs("status"));
                if (i == 30) yield return Shot("35-crab-burrow.png");
            }
            yield return Wait(1f);
            Debug.Log("[AutoShot] crabs hid: " + game.smokeTestCrabs("status"));
            yield return Shot("35-crab-hidden.png");
            Debug.Log("[AutoShot] crabs: " + game.smokeTestCrabs("dig"));
            yield return Wait(0.25f);
            yield return Shot("35-crab-popped.png");
            yield return Wait(0.6f);
            yield return Shot("35-crab-claws.png");
            yield return Wait(1.5f);
            Debug.Log("[AutoShot] crabs ran: " + game.smokeTestCrabs("status"));
            for (int k = 0; k < 2; k++)
            {
                game.smokeTestCrabs("hide");
                yield return Wait(0.3f);
                Debug.Log("[AutoShot] crabs: " + game.smokeTestCrabs("dig"));
                yield return Wait(1.5f);
            }
            // a crab left alone comes up again once the player has walked off
            game.smokeTestCrabs("hide");
            yield return Wait(1f);
            Debug.Log("[AutoShot] crabs still hiding: " + game.smokeTestCrabs("status"));
            game.smokeTestCrabs("walkoff");
            yield return Wait(4.5f);
            Debug.Log("[AutoShot] crabs walked off: " + game.smokeTestCrabs("status"));
        }

        // -autoshot-ships: each of the four horizon ships held still at night, near and far, broadside and from the bow, with the
        // lighthouse beam on her and without
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-autoshot-ships") >= 0)
        {
            string[] names = { "cruise", "container", "tanker", "bulk" };
            for (int i = 0; i < names.Length; i++)
            {
                Debug.Log("[AutoShot] " + game.smokeTestShips(i, 85, Math.PI / 2, 0));
                yield return Wait(2.5f);
                yield return Shot($"31-ship-{names[i]}-side.png");
                game.smokeTestShips(i, 75, 0.8, 1);
                yield return Wait(0.6f);
                yield return Shot($"31-ship-{names[i]}-quarter-lit.png");
                game.smokeTestShips(i, 300, 1.2, 0);
                yield return Wait(0.6f);
                yield return Shot($"31-ship-{names[i]}-far.png");
            }
        }

        // -autoshot-telescope: the telescope on Lagoon Cay, then the view through it at night: the sky as it opens, a few stars of
        // the Great Bear lit, the Great Bear found, Orion brought into focus by framing it, a hint, the view by day, and every
        // constellation found at last (the log says the coins, the save and the achievement)
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-autoshot-telescope") >= 0)
        {
            // first it is caked in sand: it goes to the workbench once, and is clean for good after that
            Debug.Log("[AutoShot] " + game.smokeTestScope("walk"));
            yield return Wait(3);
            yield return Shot("27-telescope-dirty.png");
            Debug.Log("[AutoShot] to the bench: " + game.smokeTestScope("brush"));
            yield return Wait(1.2f);
            game.smokeTestScope("scrub");
            yield return Wait(0.5f);
            yield return Shot("27-telescope-cleaning.png");
            // its front turned toward the eye, to see into the dew cap with the lens at the bottom of it
            game.smokeTestScope("turn:1.0:0.3");
            yield return Wait(0.8f);
            yield return Shot("27-telescope-cleaning-lens.png");
            game.smokeTestScope("cleaned");
            // the tube's bath in the basin takes four seconds before the card says it is clean
            yield return Wait(4.6f);
            Debug.Log("[AutoShot] brushed: " + game.smokeTestScope("status"));
            yield return Shot("27-telescope-cleaned.png");
            game.smokeTestScope("turn:0.5:0");
            yield return Wait(0.8f);
            yield return Shot("27-telescope-cleaned-lens.png");
            game.smokeTestScope("done");
            yield return Wait(1.5f);
            Debug.Log("[AutoShot] back: " + game.smokeTestScope("walk"));
            yield return Wait(1);
            yield return Shot("27-telescope-prop.png");
            game.smokeTestScope("night");
            yield return Wait(1);
            Debug.Log("[AutoShot] opening: " + game.smokeTestScope("open"));
            yield return Wait(1.5f);
            Debug.Log("[AutoShot] eyepiece: " + game.smokeTestScope("status"));
            yield return Shot("27-telescope-eyepiece.png");
            game.smokeTestScope("pan");
            yield return Wait(0.6f);
            yield return Shot("27-telescope-wide.png");
            game.smokeTestScope("look:great_bear");
            Debug.Log("[AutoShot] three stars: " + game.smokeTestScope("part:great_bear"));
            yield return Wait(0.8f);
            yield return Shot("27-telescope-lit.png");
            // the ring on the next star: a dotted line reaches to it from its lit neighbour
            game.smokeTestScope("ring:great_bear:3");
            yield return Wait(0.4f);
            yield return Shot("27-telescope-guide.png");
            // the rest of its stars, each turned into the aiming ring and lit with A, as a player does now
            for (int k = 3; k < 12; k++)
            {
                if (game.smokeTestScope($"aim:great_bear:{k}") == "no such star") break;
                yield return Wait(0.3f);
                if (k == 3) yield return Shot("27-telescope-aim.png");
            }
            Debug.Log("[AutoShot] all its stars, aimed and lit: " + game.smokeTestScope("status"));
            yield return Wait(0.35f);
            yield return Shot("27-telescope-sparks.png");
            yield return Wait(2.65f);
            yield return Shot("27-telescope-found.png");
            // a shooting star through the middle of the view, caught in the ring as it passes: a wish
            game.smokeTestScope("shoot");
            yield return Wait(0.55f);
            yield return Shot("27-telescope-shooting.png");
            game.smokeTestScope("catch");
            yield return Wait(0.6f);
            Debug.Log("[AutoShot] wish: " + game.smokeTestScope("status"));
            yield return Shot("27-telescope-wish.png");
            game.smokeTestScope("look:orion");
            yield return Wait(1.5f);
            Debug.Log("[AutoShot] framing Orion: " + game.smokeTestScope("status"));
            yield return Shot("27-telescope-focusing.png");
            yield return Wait(3);
            Debug.Log("[AutoShot] after framing: " + game.smokeTestScope("status"));
            yield return Shot("27-telescope-focused.png");
            Debug.Log("[AutoShot] hint: " + game.smokeTestScope("hint"));
            yield return Wait(1.5f);
            yield return Shot("27-telescope-hint.png");
            game.smokeTestScope("close");
            yield return Wait(1.2f);
            // by day there is nothing to see: the telescope stays shut and says to come back after dusk
            game.smokeTestScope("day");
            yield return Wait(1.5f);
            game.smokeTestScope("open");
            yield return Wait(0.8f);
            Debug.Log("[AutoShot] by day (must stay shut): " + game.smokeTestScope("status"));
            yield return Shot("27-telescope-day-refused.png");
            game.smokeTestScope("night");
            yield return Wait(1.5f);
            game.smokeTestScope("open");
            yield return Wait(1.5f);
            foreach (var c in Constellations.ALL)
            {
                game.smokeTestScope("look:" + c.id);
                game.smokeTestScope("click:" + c.id);
                yield return Wait(0.3f);
            }
            game.smokeTestScope("look:marigold");
            yield return Wait(2.5f);
            Debug.Log("[AutoShot] all found: " + game.smokeTestScope("status"));
            yield return Shot("27-telescope-all.png");
            // what looking through it costs a frame (its sky is drawn anew each one): framed close, then wide, with every
            // picture found and named
            yield return Measure("telescope, framed, all found");
            game.smokeTestScope("pan");
            yield return Measure("telescope, wide, all found");
            game.smokeTestScope("close");
            yield return Wait(1.5f);
            Debug.Log("[AutoShot] closed: " + game.smokeTestScope("status"));
            yield return Shot("27-telescope-after.png");
        }

        // -autoshot-creatures: every creature of the sea close up, with the HUD hidden (`70-*.png`): under the sea, each
        // animal of the sea floor side on and three-quarters on (the octopus also as it jets away), one of every kind of
        // fish in rows, a jellyfish and a shoal; then, from the pier, a shark at the top of its leap, a cruising one and
        // the fish at the surface; then the aquarium with one of everything, from the front and through a narrow lens
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-autoshot-creatures") >= 0)
        {
            var ui = UiRoot.Root;
            if (ui != null) ui.style.display = UnityEngine.UIElements.DisplayStyle.None;
            game.smokeTestTower("day");
            game.smokeTestGo("dive");
            yield return Wait(3);
            // (kind, how far off, how far below the eye, the lens, how far down the diver looks)
            var kinds = new (string kind, double dist, double drop, double fov, double pitch)[]
            {
                ("octopus", 3.1, 0.45, 40, -0.17), ("seahorse", 2.0, 0.1, 36, -0.02), ("snake", 2.6, 0.1, 44, -0.05), ("turtle", 3.0, 0.1, 44, -0.05),
                ("crab", 1.5, 0, 30, -0.64),
            };
            foreach (var (kind, dist, drop, fov, pitch) in kinds)
            {
                bool floor = kind == "crab" || kind == "octopus";
                Debug.Log("[AutoShot] " + game.smokeTestDiveAt(4, 38, floor ? 0.95 : 4, 0, pitch));
                game.smokeFov = fov;
                foreach (var (view, turn) in new[] { ("side", Math.PI / 2), ("front", Math.PI / 5), ("back", Math.PI * 0.8) })
                {
                    Debug.Log("[AutoShot] " + game.smokeTestCreature(kind, dist, turn, floor ? 0.95 - (kind == "crab" ? 0 : 0.15) : drop));
                    yield return Wait(1.6f);
                    yield return Shot($"70-{kind}-{view}.png");
                }
                if (kind == "octopus")
                {
                    game.smokeTestLook(0, 0.02);
                    Debug.Log("[AutoShot] " + game.smokeTestCreature(kind, dist, Math.PI / 2, 0.45, true));
                    yield return Wait(1.6f);
                    yield return Shot("70-octopus-fleeing.png");
                }
            }
            Debug.Log("[AutoShot] " + game.smokeTestDiveAt(4, 38, 4, 0, -0.02));
            game.smokeFov = 0;
            Debug.Log("[AutoShot] " + game.smokeTestCreature("fish", 3.1, 0, -0.05));
            yield return Wait(1.5f);
            yield return Shot("70-fish-all.png");
            game.smokeFov = 34;
            yield return Wait(0.4f);
            yield return Shot("70-fish-middle.png");
            foreach (var (name, yawOff) in new[] { ("left", 0.36), ("right", -0.36) })
            {
                game.smokeTestLook(yawOff, -0.02);
                yield return Wait(0.4f);
                yield return Shot($"70-fish-{name}.png");
            }
            game.smokeTestLook(0, -0.02);
            game.smokeFov = 40;
            Debug.Log("[AutoShot] " + game.smokeTestCreature("jelly", 3.6, 0, -0.7));
            yield return Wait(1.5f);
            yield return Shot("70-jellyfish.png");
            game.smokeFov = 0;
            Debug.Log("[AutoShot] " + game.smokeTestCreature("shoal", 4.5, Math.PI / 2, 0.2));
            yield return Wait(1.5f);
            yield return Shot("70-shoal.png");
            yield return Measure("creatures under the sea");
            game.smokeTestCreature("none");
            game.smokeTestGo("out");
            yield return Wait(3);
            // from the pier: the sharks and the fish at the surface
            game.smokeTestHands(false);
            game.smokeTestSeaLife(0, 0.05, 9);
            yield return Wait(2.5f);
            game.smokeTestHands(false);
            yield return Shot("70-sea-wide.png");
            game.smokeTestSeaLife(0.12, -0.02, 6);
            game.smokeFov = 36;
            yield return Wait(1.5f);
            game.smokeTestHands(false);
            yield return Shot("70-shark-leaping.png");
            // each of the other kinds of shark in its turn
            for (int k = 1; k < 4; k++)
            {
                game.smokeTestSeaLife(0.12, -0.02, 6, k);
                yield return Wait(1);
                game.smokeTestHands(false);
                yield return Shot($"70-shark-leaping-{k}.png");
            }
            game.smokeTestSeaLife(0.12, -0.02, 6);
            game.smokeTestSeaLife(-0.28, -0.12, 6);
            yield return Wait(1.5f);
            game.smokeTestHands(false);
            yield return Shot("70-shark-cruising.png");
            game.smokeTestSeaLife(-0.42, -0.28, 6);
            game.smokeFov = 24;
            yield return Wait(1.5f);
            game.smokeTestHands(false);
            yield return Shot("70-fish-at-surface.png");
            game.smokeFov = 0;
            game.smokeTestSeaLife(0, -0.5, 6);
            yield return Wait(1.5f);
            game.smokeTestHands(false);
            yield return Shot("70-schools.png");
            game.smokeFov = 30;
            game.smokeTestSeaLife(0.05, -0.62, 6);
            yield return Wait(1);
            game.smokeTestHands(false);
            yield return Shot("70-school-close.png");
            game.smokeFov = 0;
            // the aquarium with one of everything in a fully bought tank
            Debug.Log("[AutoShot] " + game.smokeTestBuyAquarium());
            game.smokeTestAquarium(true);
            yield return Wait(3);
            game.smokeTestAquariumClose(1.45);
            yield return Wait(1);
            yield return Shot("70-aquarium.png");
            game.smokeFov = 26;
            foreach (var (name, yawOff) in new[] { ("left", 0.4), ("middle", 0.0), ("right", -0.4) })
            {
                game.smokeTestLook(Aquarium.AT.rot + yawOff, -0.3);
                yield return Wait(0.8f);
                yield return Shot($"70-aquarium-{name}.png");
            }
            game.smokeFov = 0;
            game.smokeTestAquariumClose(null);
            game.smokeTestHands(true);
            if (ui != null) ui.style.display = UnityEngine.UIElements.DisplayStyle.Flex;
        }

        // -autoshot-dolphins: a run across open water with the pod called up: arriving, alongside, and left behind when the boat stops
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-autoshot-dolphins") >= 0)
        {
            Debug.Log("[AutoShot] " + game.smokeTestDolphins(0));
            game.input.held.Add("KeyW");
            yield return Wait(4);
            Debug.Log("[AutoShot] " + game.smokeTestDolphins(0));
            yield return Shot("21-dolphins-arriving.png");
            for (int i = 0; i < 5; i++)
            {
                yield return Wait(i == 0 ? 2.2f : 0.55f);
                Debug.Log("[AutoShot] " + game.smokeTestDolphins(i < 3 ? 0 : i == 3 ? 0.7 : -0.7));
                yield return Wait(0.25f);
                yield return Shot($"21-dolphins-{i}.png");
            }
            yield return Measure("dolphins");
            game.input.held.Clear();
            yield return Wait(7);
            Debug.Log("[AutoShot] " + game.smokeTestDolphins(0));
            yield return Shot("21-dolphins-gone.png");
            game.smokeTestOpen("book");
            yield return Wait(1.2f);
            yield return Shot("21-dolphins-journal.png");
            game.smokeTestClose("book");
        }

        // -autoshot-islands: the two far islands. Each from the boat, from its shore and at its landmark; the lagoon from inside,
        // with the step ashore; then the big map with all three on it
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-autoshot-islands") >= 0)
        {
            var lag = Beach.LAGOON;
            var emb = Beach.EMBER;
            // heading: the boat's forward is (-sin, -cos), so this one looks from the gap side in at the cay
            double gx = Math.Cos(Beach.LAGOON_GAP), gz = Math.Sin(Beach.LAGOON_GAP);
            Debug.Log("[AutoShot] " + game.smokeTestBoatAt(lag.x + gx * 62, lag.z + gz * 62, Math.Atan2(gx, gz)));
            yield return Wait(3);
            yield return Shot("17-lagoon-from-sea.png");
            Debug.Log("[AutoShot] " + game.smokeTestBoatAt(lag.x + gx * lag.R * 0.66, lag.z + gz * lag.R * 0.66, Math.Atan2(gx, gz)));
            yield return Wait(2);
            yield return Shot("17-lagoon-gap.png");
            Debug.Log("[AutoShot] " + game.smokeTestBoatAt(lag.x + 3, lag.z - 2, Math.Atan2(gx, gz)));
            yield return Wait(2);
            yield return Shot("17-lagoon-inside.png");
            // across the lagoon, close enough in to the far shore to step off
            for (double d = 6; d < 18; d += 1)
            {
                string msg = game.smokeTestBoatAt(lag.x - gx * d, lag.z - gz * d, Math.Atan2(gx, gz));
                if (!msg.EndsWith("near True")) continue;
                Debug.Log("[AutoShot] " + msg);
                break;
            }
            yield return Wait(1);
            Debug.Log("[AutoShot] " + game.smokeTestPrompt());
            Debug.Log("[AutoShot] " + game.smokeTestLeaveBoat());
            yield return Wait(2.5f);
            yield return Shot("17-lagoon-ashore.png");
            Debug.Log("[AutoShot] " + game.smokeTestLandmark(1, gx * 7.5, gz * 7.5, -0.12));
            yield return Wait(2.5f);
            yield return Shot("17-lagoon-camp.png");
            Debug.Log("[AutoShot] " + game.smokeTestLandmark(1, -gz * 5 + gx * 3, gx * 5 + gz * 3, -0.3));
            yield return Wait(2.5f);
            yield return Shot("17-lagoon-camp-side.png");
            // frame rate while walking on the cay and on the rock, which are the heaviest places in the world
            game.smokeTestLandmark(1, gx * 7.5, gz * 7.5, -0.12);
            game.input.held.Add("KeyW");
            yield return Wait(1);
            yield return Measure("walking on the cay");
            game.input.held.Clear();
            game.smokeTestIsland(lag.R * 0.86, Beach.LAGOON_GAP + 1.9, -0.1, 1);
            yield return Wait(2.5f);
            yield return Shot("17-lagoon-shore.png");
            Debug.Log("[AutoShot] " + game.smokeTestWhere());

            Debug.Log("[AutoShot] " + game.smokeTestLandingSweep());
            Debug.Log("[AutoShot] " + game.smokeTestLandingGrid());
            Debug.Log("[AutoShot] " + game.smokeTestBoatAt(emb.x + 30, emb.z - 52, Math.Atan2(30, -52)));
            yield return Wait(3);
            yield return Shot("18-ember-from-sea.png");
            for (double d = emb.R * 1.2; d > emb.R * 0.5; d -= 1)
            {
                string msg = game.smokeTestBoatAt(emb.x + 0.406 * d, emb.z - 0.914 * d, Math.Atan2(0.406, -0.914));
                if (!msg.EndsWith("near True")) continue;
                Debug.Log("[AutoShot] " + msg);
                break;
            }
            yield return Wait(1);
            Debug.Log("[AutoShot] " + game.smokeTestPrompt());
            Debug.Log("[AutoShot] " + game.smokeTestLeaveBoat());
            yield return Wait(2.5f);
            yield return Shot("18-ember-ashore.png");
            game.smokeTestIsland(emb.R * 0.8, -1.15, -0.02, 2);
            game.input.held.Add("KeyW");
            yield return Wait(1);
            yield return Measure("walking on the rock");
            game.input.held.Clear();
            yield return Wait(2.5f);
            yield return Shot("18-ember-columns.png");
            game.smokeTestIsland(emb.R * 0.72, 1.3, 0.1, 2);
            yield return Wait(2.5f);
            yield return Shot("18-ember-cone.png");
            Debug.Log("[AutoShot] " + game.smokeTestLandmark(2, 13, 8, 0.32));
            yield return Wait(2.5f);
            yield return Shot("18-ember-lighthouse.png");
            Debug.Log("[AutoShot] " + game.smokeTestLandmark(2, -1.4, -5.0, -0.3));
            yield return Wait(2.5f);
            yield return Shot("18-ember-cairn.png");
            // one of the vents on the cone: its steam by day, and its glow after dark
            Debug.Log("[AutoShot] " + game.smokeTestVent(0, false));
            yield return Wait(2.5f);
            Debug.Log("[AutoShot] steam: " + game.smokeTestVentSteam());
            yield return Shot("18-ember-vent.png");
            Debug.Log("[AutoShot] " + game.smokeTestVent(0, true));
            yield return Wait(2.5f);
            yield return Shot("18-ember-vent-night.png");
            game.smokeTestVent(-1, false);
            game.smokeTestOpen("map");
            yield return Wait(1.3f);
            yield return Shot("19-islands-map.png");
            game.smokeTestClose("map");
            // the first island and the beach from the open sea between them, to see how the far ones sit on the horizon
            Debug.Log("[AutoShot] " + game.smokeTestBoatAt(0, 120, Math.Atan2(-196, -172)));
            yield return Wait(3);
            yield return Shot("19-horizon-east.png");
            Debug.Log("[AutoShot] " + game.smokeTestBoatAt(0, 120, Math.Atan2(204, -192)));
            yield return Wait(3);
            yield return Shot("19-horizon-west.png");
            game.smokeTestShowItems(new[] { "spyglass", "nautilus", "red_coral", "sun_disc", "fire_opal", "obsidian_blade" });
            yield return Wait(1);
            yield return Shot("20-far-finds.png");
            // the edge of the sea: the boat must stop there, and the sky must still be overhead
            Debug.Log("[AutoShot] " + game.smokeTestBoatAt(280, 410, Math.Atan2(-1, -1)));
            yield return Wait(2);
            yield return Shot("20-sea-corner.png");
        }

        // -autoshot-crust: finds of different shapes on the workbench, still in their sand; the sand must follow each shape
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-autoshot-crust") >= 0)
        {
            var crustIds = Array.IndexOf(Environment.GetCommandLineArgs(), "-autoshot-islands") >= 0
                ? new[] { "spyglass", "nautilus", "red_coral", "sun_disc", "fire_opal", "obsidian_blade" }
                : new[] { "doubloon", "brass_key", "signet", "glass_bottle", "flip_flop", "pocket_watch" };
            foreach (var id in crustIds)
            {
                game.smokeTestCrust(id);
                yield return Wait(1.6f);
                yield return Shot($"14-crust-{id}.png");
                if (id == "doubloon")
                {
                    Debug.Log($"[AutoShot] brushed a band across the doubloon: {game.smokeTestScrub():0.00} clean");
                    yield return Wait(0.5f);
                    yield return Shot("14-crust-doubloon-brushed.png");
                }
                game.smokeTestCrust(null);
                yield return Wait(1);
            }
        }

        // -autoshot-medallion: the pirate medallion everywhere it shows (`62-medallion-*.png`), with the HUD hidden except
        // where a page is the point: 1 its pieces lying sand-caked in their holes (all three, then each close up); 2 held
        // up clean, side by side, laid out as they go together, from behind, and the whole medallion (the astrolabe's
        // pieces too, to compare); 3 each in the cleaning close-up, caked and then clean, and the card that follows; 4 the
        // workbench's page with none, one, two and three pieces and once they are put together, and the Trophy Shelf page;
        // 5 the whole medallion on the shelf over the workbench; 6 the great door's lock without it, with the noon sun on
        // it, and the medallion in the lock as the door opens and once it stands open. `-autoshot-medallion-part N` runs
        // only part N. `-autoshot-antique astrolabe` does the same for the astrolabe (`62-astrolabe-*.png`; it has no
        // part 6, and in part 5 it hangs at the other end of the shelf). Then quit
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-autoshot-medallion") >= 0)
        {
            var ui = UiRoot.Root;
            void Hud(bool on)
            {
                if (ui != null) ui.style.display = on ? UnityEngine.UIElements.DisplayStyle.Flex : UnityEngine.UIElements.DisplayStyle.None;
            }
            var cmd = Environment.GetCommandLineArgs();
            int which = Array.IndexOf(cmd, "-autoshot-antique");
            string set = which >= 0 && which + 1 < cmd.Length && cmd[which + 1] == "astrolabe" ? "astrolabe" : "medallion";
            IEnumerator Step(string what, float wait, string shot = null)
            {
                Debug.Log($"[AutoShot] {set} {what}: " + game.smokeTestMedallion(what));
                yield return Wait(wait);
                if (shot != null) yield return Shot($"62-{set}-{shot}.png");
            }
            int only = Array.IndexOf(cmd, "-autoshot-medallion-part");
            int part = only >= 0 && only + 1 < cmd.Length && int.TryParse(cmd[only + 1], out var pn) ? pn : 0;
            bool Part(int n) => part == 0 || part == n;
            Hud(false);
            yield return Step("set:" + set, 0.1f);
            // in the sand, as they are dug up
            yield return Step("holes", 1.5f, Part(1) ? "1-holes" : null);
            if (Part(1))
                for (int i = 1; i <= 3; i++) yield return Step($"holes:{i}", 1.0f, $"1-hole-{i}");
            if (Part(2))
            {
                // clean, held up
                yield return Step("holes", 0.3f);
                game.smokeTestLook(Math.PI, 0);
                yield return Wait(0.5f);
                yield return Step("row", 1.0f, "2-row");
                yield return Step("fit", 1.0f, "2-fit");
                yield return Step("whole", 1.0f, "2-whole");
                yield return Step("row:back", 1.0f, "2-row-back");
                yield return Step("whole:back", 1.0f, "2-whole-back");
                if (set == "medallion")
                {
                    yield return Step("row:astrolabe", 1.0f, "2-row-astrolabe");
                    yield return Step("fit:astrolabe", 1.0f, "2-fit-astrolabe");
                }
                yield return Step("none", 0.3f);
            }
            if (Part(3))
            {
                // cleaned: caked, clean, and the card
                for (int i = 1; i <= 3; i++)
                {
                    yield return Step($"crust:{i}", 1.6f, $"3-crust-{i}");
                    yield return Step("clean", 1.6f);
                    yield return Shot($"62-{set}-3-clean-{i}.png");
                    if (i == 1)
                    {
                        Hud(true);
                        yield return Wait(0.3f);
                        yield return Shot($"62-{set}-3-card.png");
                        Hud(false);
                    }
                    yield return Step("back", 1.0f);
                }
            }
            if (Part(4))
            {
                // the workbench's page
                Hud(true);
                for (int n = 0; n <= 3; n++)
                {
                    yield return Step($"own:{n}", 0.1f);
                    game.smokeTestOpen("camp:sell");
                    yield return Wait(0.8f);
                    game.smokeTestCampScroll(4000);
                    yield return Wait(0.4f);
                    yield return Shot($"62-{set}-4-bench-{n}.png");
                    if (n == 3)
                    {
                        yield return Step("assemble", 0.6f);
                        game.smokeTestCampScroll(4000);
                        yield return Wait(0.4f);
                        yield return Shot($"62-{set}-4-bench-assembled.png");
                        game.smokeTestClose("camp:sell");
                        game.smokeTestOpen("camp:shelf");
                        yield return Wait(0.8f);
                        yield return Shot($"62-{set}-4-shelf-page.png");
                        game.smokeTestClose("camp:shelf");
                    }
                    else game.smokeTestClose("camp:sell");
                    yield return Wait(0.4f);
                }
                Hud(false);
            }
            if (Part(5))
            {
                // on the shelf over the workbench
                yield return Step("own:3", 0.1f);
                yield return Step("assemble", 0.3f);
                yield return Step("shelf", 1.5f);
                yield return Step("shelf", 0.4f, "5-shelf");
                yield return Step("shelf:near", 0.8f);
                yield return Step("shelf:near", 0.4f, "5-shelf-near");
                yield return Step("shelf:side", 0.8f, "5-shelf-side");
                yield return Step("none", 0.2f);
            }
            if (Part(6) && set == "medallion")
            {
                // the great door
                yield return Step("door", 2.5f);
                yield return Step("door", 1.5f, "6-door");
                yield return Step("door:near", 1.0f, "6-lock");
                yield return Step("door:side", 1.0f, "6-lock-side");
                yield return Step("door:noon", 1.5f, "6-lock-noon");
                yield return Step("door:near", 0.3f);
                yield return Step("open", 0.5f, "7-opening-1");
                yield return Wait(0.7f);
                yield return Shot("62-medallion-7-opening-2.png");
                yield return Step("door", 0.9f, "7-opening-3");
                yield return Wait(1.0f);
                yield return Shot("62-medallion-7-opening-4.png");
                yield return Wait(3.0f);
                yield return Step("door", 0.6f, "7-open");
                yield return Step("open:leaf", 1.5f, "7-open-leaf");
                yield return Step("open:wide", 0.8f, "7-open-leaf-wide");
                yield return Step("open:pass", 0.8f, "7-open-passing");
                yield return Step("none", 0.1f);
            }
            Hud(true);
            game.smokeHour = null;
            Quit(0);
            yield break;
        }

        // -autoshot-finds: everything that lies buried in the beach (`64-find-*.png`), with the HUD hidden. Part 1: lying
        // sand-caked in its hole, four finds to a row seen from where the player stands, then each one close up. Part 2:
        // at the cleaning close-up, caked, with a band brushed across it, clean, and clean turned over. The log says how
        // long each find took to cake. `-autoshot-finds-part N` runs only part N; `-autoshot-finds-only a,b` keeps to the
        // finds whose id has one of those words in it. Then quit
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-autoshot-finds") >= 0)
        {
            var ui = UiRoot.Root;
            if (ui != null) ui.style.display = UnityEngine.UIElements.DisplayStyle.None;
            var cmd = Environment.GetCommandLineArgs();
            int oi = Array.IndexOf(cmd, "-autoshot-finds-only");
            var words = oi >= 0 && oi + 1 < cmd.Length ? cmd[oi + 1].Split(',') : null;
            var ids = Game.SMOKE_BEACH_FINDS.Where(id => words == null || words.Any(w => id.Contains(w))).ToArray();
            int pi = Array.IndexOf(cmd, "-autoshot-finds-part");
            int part = pi >= 0 && pi + 1 < cmd.Length && int.TryParse(cmd[pi + 1], out var pn) ? pn : 0;
            if (part == 0 || part == 1)
                for (int row = 0; row * Game.SMOKE_FIND_ROW < ids.Length; row++)
                {
                    var these = ids.Skip(row * Game.SMOKE_FIND_ROW).Take(Game.SMOKE_FIND_ROW).ToArray();
                    Debug.Log("[AutoShot] finds: " + game.smokeTestFinds("row:" + string.Join(",", these)));
                    yield return Wait(1.5f);
                    yield return Shot($"64-find-row-{row + 1}.png");
                    for (int i = 0; i < these.Length; i++)
                    {
                        game.smokeTestFinds($"look:{i + 1}");
                        yield return Wait(0.6f);
                        yield return Shot($"64-find-hole-{these[i]}.png");
                    }
                }
            if (part == 0 || part == 2)
                foreach (var id in ids)
                {
                    Debug.Log("[AutoShot] finds: " + game.smokeTestFinds("time:" + id));
                    Debug.Log("[AutoShot] finds: " + game.smokeTestFinds("crust:" + id));
                    yield return Wait(1.6f);
                    yield return Shot($"64-find-caked-{id}.png");
                    Debug.Log($"[AutoShot] finds: {id}: " + game.smokeTestFinds("scrub"));
                    yield return Wait(0.5f);
                    yield return Shot($"64-find-brushed-{id}.png");
                    game.smokeTestFinds("clean");
                    yield return Wait(1.6f);
                    yield return Shot($"64-find-clean-{id}.png");
                    game.smokeTestFinds("turn:2.6,0.5");
                    yield return Wait(0.9f);
                    yield return Shot($"64-find-turned-{id}.png");
                    game.smokeTestFinds("back");
                    yield return Wait(1.0f);
                }
            if (ui != null) ui.style.display = UnityEngine.UIElements.DisplayStyle.Flex;
            game.smokeHour = null;
            game.smokeFov = 0;
            Quit(0);
            yield break;
        }

        // -autoshot-underground: the room under the dunes and the sea cave behind the great door, with the HUD hidden and
        // nothing in the hands (`63-under-*.png`): the stone room from where the ladder comes down, from the door back, its
        // stair, lectern, stores, table, a torch between two pillars, the door, the stairwell, the ceiling's timbers, a
        // pillar, the chart on the wall and the noon sun on the lock; then, the door standing open, the stair down, the
        // cave from its foot, the gold from afar and close, the sea through the cave's mouth and at the water's edge, the
        // cave seen from the water, the skull, the bones, a chest, the roof, the whole of it, and the portal the stair
        // comes out by; the cave again at dusk and at night, and with the gold taken. Then quit.
        // `-autoshot-underground-only <word>` takes only the pictures whose name has that word in it
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-autoshot-underground") >= 0)
        {
            var ui = UiRoot.Root;
            if (ui != null) ui.style.display = UnityEngine.UIElements.DisplayStyle.None;
            var cmd = Environment.GetCommandLineArgs();
            int oi = Array.IndexOf(cmd, "-autoshot-underground-only");
            string only = oi >= 0 && oi + 1 < cmd.Length ? cmd[oi + 1] : null;
            Debug.Log("[AutoShot] underground: " + game.smokeTestCellar("go"));
            yield return Wait(3);
            IEnumerator View(string name, double x, double z, double tx, double ty, double tz, double fov = 0)
            {
                if (only != null && !name.Contains(only)) yield break;
                game.smokeTestCellarLook(x, z, tx, ty, tz, fov);
                // a second time once the floor's height there has been taken up
                yield return Wait(0.5f);
                Debug.Log($"[AutoShot] underground {name}: " + game.smokeTestCellarLook(x, z, tx, ty, tz, fov));
                yield return Wait(0.7f);
                yield return Shot($"63-under-{name}.png");
            }
            game.smokeTestCellar("hour:0.45");
            yield return View("room-01-arrive", -6.5, 0.5, 8, 1.6, 0.5);
            yield return View("room-02-back", 6.8, 2.0, -8, 1.4, -1);
            yield return View("room-03-stair", -6.5, 2.5, 2, 2.5, -4);
            yield return View("room-04-lectern", -2.6, 0.9, 0, 1.2, -0.3, 40);
            yield return View("room-05-stores", -4.0, 1.6, -6.4, 0.6, 3.8);
            yield return View("room-06-table", -4.2, -0.6, -6.3, 0.9, -1.5);
            yield return View("room-07-torch", -1, 0.5, 0, 2.4, 5);
            yield return View("room-08-door", 4.6, 0.5, 8, 1.9, 0.5);
            yield return View("room-09-stairwell", 3, -4, 7.4, 6.5, -4);
            yield return View("room-10-floor", -4.5, 0.2, -1.5, 0, 0.2);
            yield return View("room-13-ceiling", -5.5, 1.0, 1.5, 4.4, 0.6);
            yield return View("room-14-pillar", -0.6, 0.9, -3.0, 1.9, 2.6);
            yield return View("room-15-door-close", 6.0, 1.2, 8, 2.0, 0.5);
            yield return View("room-16-chart", -5.0, -1.5, -8, 2.1, -1.5);
            game.smokeTestCellar("hour:0.27");
            yield return View("room-11-noon", 2.5, 2.8, 7.5, 2.2, 0.5);
            yield return View("room-12-noon-door", 5.2, -1.2, 7.9, 1.6, 0.5);

            Debug.Log("[AutoShot] underground: " + game.smokeTestCellar("open"));
            game.smokeTestCellar("hour:0.3");
            yield return Wait(0.5f);
            yield return View("cave-01-stair", 9.5, 0.5, 25, -1.2, 1.5);
            yield return View("cave-02-enter", 14.2, 0.5, 30, -1.4, 0.5);
            yield return View("cave-03-gold", 20.3, 0.2, 25, -1.4, 1.5);
            yield return View("cave-04-gold-close", 22.0, 3.6, 25.5, -1.6, 1.8, 35);
            yield return View("cave-05-sea", 29.8, -1.5, 60, -2.4, 0.5);
            yield return View("cave-06-water-edge", 30.4, 0.5, 40, -3.0, 2);
            yield return View("cave-07-from-water", 30.2, 3.5, 20, -1.2, 0);
            yield return View("cave-08-skull", 18.6, -0.6, 15.9, -1.4, -2.9);
            yield return View("cave-09-bones", 23, -1.5, 24, 0.2, -6);
            yield return View("cave-10-chest", 25.6, 6.2, 27.6, -2.0, 5.0, 40);
            yield return View("cave-11-roof", 22, 0.5, 25, 5, 0.5);
            yield return View("cave-12-wide", 16.5, 3.5, 27, -1.0, 0, 62);
            yield return View("cave-13-portal", 19, 0.5, 13.2, -1.0, 0.5);
            yield return View("cave-25-portal-close", 16.4, 2.2, 13.4, -1.0, 0.5);
            yield return View("cave-26-stair-up", 14.6, 0.5, 8.5, 0.4, 0.5);
            yield return View("cave-21-shore", 28.4, -5.0, 31.2, -3.2, 2.5);
            yield return View("cave-22-lagoon", 29.6, 5.5, 36, -3.2, -1);
            game.smokeTestCellar("hour:0.5");
            yield return View("cave-23-evening-wide", 16.5, 3.5, 27, -1.0, 0, 62);
            yield return View("cave-24-evening-gold", 21.5, -2.2, 25.5, -1.3, 1.5);
            game.smokeTestCellar("hour:0.55");
            yield return View("cave-14-dusk-sea", 29.8, -1.5, 60, -2.4, 0.5);
            yield return View("cave-15-dusk-gold", 20.3, 0.2, 25, -1.4, 1.5);
            game.smokeTestCellar("hour:0.8");
            yield return View("cave-16-night-enter", 14.2, 0.5, 30, -1.4, 0.5);
            yield return View("cave-17-night-sea", 29.8, -1.5, 60, -2.4, 0.5);
            yield return View("cave-18-night-gold", 20.3, 0.2, 25, -1.4, 1.5);
            game.smokeTestCellar("hour:0.3");
            Debug.Log("[AutoShot] underground: " + game.smokeTestCellar("taken:1"));
            yield return View("cave-19-taken", 20.3, 0.2, 25, -1.4, 1.5);
            yield return View("cave-20-taken-close", 22.0, 3.6, 25.5, -1.6, 1.8, 35);
            yield return Measure("underground cave");
            game.smokeTestCellar("taken:0");
            yield return View("perf-room", -6.5, 0.5, 8, 1.6, 0.5);
            yield return Measure("underground room");
            if (ui != null) ui.style.display = UnityEngine.UIElements.DisplayStyle.Flex;
            game.smokeTestCellar("hour:");
            Quit(0);
            yield break;
        }

        // -autoshot-saves: three autosaves in one game, then a new game and two more; each game must keep its own two
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-autoshot-saves") >= 0)
        {
            for (int i = 0; i < 3; i++)
            {
                game.smokeTestAutosave();
                yield return Wait(0.3f);
            }
            Debug.Log("[AutoShot] game one: " + game.smokeTestSaves());
            game.smokeTestNewGame();
            float w0 = Time.realtimeSinceStartup;
            while ((GameHost.Instance == null || GameHost.Instance.game == null || GameHost.Instance.game == game || !GameHost.Instance.game.loaded)
                   && Time.realtimeSinceStartup - w0 < 180)
                yield return null;
            game = GameHost.Instance.game;
            yield return Wait(3);
            if (!game.smokeTestStarted) game.smokeTestBegin();
            yield return Wait(2);
            for (int i = 0; i < 2; i++)
            {
                game.smokeTestAutosave();
                yield return Wait(0.3f);
            }
            Debug.Log("[AutoShot] game two: " + game.smokeTestSaves());
            game.smokeTestOpen("saves-load");
            yield return Wait(1.3f);
            yield return Shot("13-load-list.png");
            game.smokeTestClose("saves");
        }

        // -autoshot-rain: a deep hole and a sandcastle in a shower; the rain must fill the one and wash the other away
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-autoshot-rain") >= 0)
        {
            Debug.Log("[AutoShot] before the rain: " + game.smokeTestRain(true));
            yield return Wait(4);
            yield return Shot("12-rain-start.png");
            foreach (var at in new[] { 20, 45, 70 })
            {
                yield return Wait(at == 20 ? 16 : 25);
                Debug.Log($"[AutoShot] after {at} s of rain: " + game.smokeTestRainStatus());
                yield return Shot($"12-rain-{at}s.png");
            }
            game.smokeTestRainShore();
            yield return Wait(1.5f);
            yield return Shot("12-rain-shore.png");
            game.smokeTestRainStop();
        }

        // -autoshot-bottles: one plastic bottle of each kind at the water's edge, close and from further up the beach; then a
        // few are picked up (the log shows the prompt and the bag)
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-autoshot-bottles") >= 0)
        {
            Debug.Log("[AutoShot] bottles at the start: " + game.smokeTestBottleStatus());
            // as the sea left them: along the shore to the east and to the west
            foreach (var (x, yaw, name) in new[] { (-20.0, -1.95, "east"), (20.0, 1.95, "west") })
            {
                game.smokeTestBottleShore(x, yaw);
                yield return Wait(2);
                yield return Shot($"60-bottles-shore-{name}.png");
            }
            foreach (var (back, pitch) in new[] { (2.2, -0.55), (7.0, -0.2) })
            {
                game.smokeTestSeeBottles(back, pitch);
                yield return Wait(2);
                yield return Shot($"60-bottles-{back:0}m.png");
            }
            for (int i = 0; i < 3; i++)
            {
                Debug.Log("[AutoShot] pick a bottle: prompt \"" + game.smokeTestPickBottle() + "\"");
                yield return Wait(1);
            }
            yield return Shot("60-bottles-picked.png");
            Debug.Log("[AutoShot] bottles after picking: " + game.smokeTestBottleStatus());
            Debug.Log("[AutoShot] every bottle: " + game.smokeTestBottlesAll());
            yield return Wait(1);
            Debug.Log("[AutoShot] bottles after recycling: " + game.smokeTestBottleStatus());
            yield return Shot("60-bottles-all.png");
            // the mayor's thanks and the town's notes, on their way and then in the post
            Debug.Log("[AutoShot] beach letters: " + game.smokeTestBeachLetters());
            game.smokeTestDeliverLetters();
            yield return Wait(1);
            Debug.Log("[AutoShot] beach letters: " + game.smokeTestBeachLetters());
            yield return Shot("60-bottles-letters-toast.png");
            game.smokeTestOpenMail(true);
            yield return Wait(1);
            yield return Shot("60-bottles-mail.png");
            game.smokeTestOpenMail(false);
        }

        // -autoshot-pier: the walk down to the pier and along it, which must be free of palms
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-autoshot-pier") >= 0)
        {
            foreach (var back in new[] { 14.0, 4.0 })
            {
                game.smokeTestOnPier(Pier.Z0 - back, Math.PI, -0.04);
                yield return Wait(2);
                yield return Shot($"11-pier-from-{back:0}m.png");
            }
        }

        // -autoshot-shore: what F offers at the water's edge: diving only when looking out over the water, and a stone pile
        // or a bottle only when looked at (`shore-<spot>.png`, the prompt in the log)
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-autoshot-shore") >= 0)
        {
            foreach (var spot in new[] { "sea", "land", "pile-at", "pile-away", "bottle-at", "bottle-away" })
            {
                Debug.Log("[AutoShot] shore " + game.smokeTestShoreSpot(spot));
                yield return Wait(1);
                Debug.Log($"[AutoShot] shore {spot}: {game.smokeTestPrompt()}");
                yield return Shot($"shore-{spot}.png");
            }
        }

        // -autoshot-seam: the edge of the playable beach, where it meets the coarse land around it; no line may show there
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-autoshot-seam") >= 0)
        {
            var spots = new (string name, double x, double z, double yaw, double pitch)[]
            {
                ("east-in", 62, -20, -Math.PI / 2, -0.18),
                ("east-out", 78, -20, Math.PI / 2, -0.18),
                ("back-in", 0, -62, 0, -0.18),
                ("back-out", 6, -78, Math.PI, -0.18),
                ("west-along", -70.5, -10, 0, -0.12),
            };
            foreach (var s in spots)
            {
                game.smokeTestStandAt(s.x, s.z, s.yaw, s.pitch);
                yield return Wait(2);
                yield return Shot($"seam-{s.name}.png");
            }
        }

        // -autoshot-banner: the golf cart parked under the banner in the gap behind the camp, from the side, from in front
        // and from a little way off (`61-banner-<view>.png`): the banner must hang clear of its roof and flag. Then quit
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-autoshot-banner") >= 0)
        {
            var ui = UiRoot.Root;
            if (ui != null) ui.style.display = UnityEngine.UIElements.DisplayStyle.None;
            foreach (var v in new (string name, double dist, double around, double pitch)[] { ("side", 6.5, Math.PI / 2, 0.05), ("front", 7, 0.25, 0.05), ("far", 14, 0.5, 0) })
            {
                Debug.Log("[AutoShot] " + game.smokeTestCartBanner(v.dist, v.around, v.pitch));
                yield return Wait(1.5f);
                yield return Shot($"61-banner-{v.name}.png");
            }
            if (ui != null) ui.style.display = UnityEngine.UIElements.DisplayStyle.Flex;
            game.smokeHour = null;
            Quit(0);
            yield break;
        }

        // -autoshot-cart: the golf cart from around it and from the driver's seat, then the same gilded (`60-cart-<paint>-<view>.png`)
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-autoshot-cart") >= 0)
        {
            var ui = UiRoot.Root;
            if (ui != null) ui.style.display = UnityEngine.UIElements.DisplayStyle.None;
            var views = new (string name, double dist, double around, double pitch)[]
            {
                ("front34", 4.6, 0.6, -0.2), ("side", 4.8, Math.PI / 2, -0.15), ("rear34", 4.6, Math.PI - 0.7, -0.2),
                ("high", 4.2, -0.9, -0.5), ("wheel", 2.2, 1.3, -0.45), ("seat", 0, 0, -0.1),
            };
            foreach (bool gold in new[] { false, true })
                foreach (var v in views)
                {
                    Debug.Log("[AutoShot] " + game.smokeTestCartView(0.3, v.dist, v.around, v.pitch, gold));
                    yield return Wait(1.5f);
                    yield return Shot($"60-cart-{(gold ? "gold" : "teal")}-{v.name}.png");
                }
            if (ui != null) ui.style.display = UnityEngine.UIElements.DisplayStyle.Flex;
            Quit(0);
            yield break;
        }

        // -autoshot-drivehands: the hands on the wheel close up, in the cart and on the boat (`71-hands-<vehicle>-<view>.png`),
        // and a boat as a game saved out at sea would load it: back at its mooring, the player on the pier
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-autoshot-drivehands") >= 0)
        {
            var ui = UiRoot.Root;
            if (ui != null) ui.style.display = UnityEngine.UIElements.DisplayStyle.None;
            void log(string what, double a = 0, double b = 0) => Debug.Log("[AutoShot] " + game.smokeTestDrive(what, a, b));
            // round the wheel: from either side, from above, and from in front
            var views = new (string name, double round, double up)[] { ("left", -1.2, 0.35), ("right", 1.2, 0.35), ("above", 0.5, 1.35), ("front-left", -2.4, 0.3), ("front-right", 2.4, 0.3) };
            foreach (var vehicle in new[] { "cart", "boat" })
            {
                if (vehicle == "cart") log("cart");
                else log("boat", 0, 150);
                log("behind");
                yield return Wait(1.0f);
                foreach (var v in views)
                {
                    log("closeup", v.round, v.up);
                    yield return Wait(0.2f);
                    yield return Shot($"71-hands-{vehicle}-{v.name}.png");
                }
                log("closeup");
                log("status");
            }
            log("strand");
            yield return Wait(1.0f);
            yield return Shot("71-boat-moored.png");
            if (ui != null) ui.style.display = UnityEngine.UIElements.DisplayStyle.Flex;
            Quit(0);
            yield break;
        }

        // -autoshot-drive: the golf cart and the boat driven, seen from behind with the player's figure at the wheel: from the
        // seat first (as driving looked before), then from behind on the move and in a turn, looked round and let go (the view
        // comes back behind), backed up to the camper and to the sea (the view keeps out of both), and the boat at sea and at
        // its mooring by the pier (`70-drive-<vehicle>-<view>.png`; the log has where the camera stood each time)
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-autoshot-drive") >= 0)
        {
            var ui = UiRoot.Root;
            IEnumerator snap(string name, bool withUi = false)
            {
                if (ui != null) ui.style.display = withUi ? UnityEngine.UIElements.DisplayStyle.Flex : UnityEngine.UIElements.DisplayStyle.None;
                Debug.Log($"[AutoShot] drive {name}: " + game.smokeTestDrive("status"));
                yield return Shot($"70-drive-{name}.png");
                if (ui != null) ui.style.display = UnityEngine.UIElements.DisplayStyle.Flex;
            }
            void log(string what, double a = 0, double b = 0) => Debug.Log("[AutoShot] " + game.smokeTestDrive(what, a, b));

            // the cart: from the seat, then from behind, standing and on the move
            log("cart");
            log("seat");
            yield return Wait(1.5f);
            yield return snap("cart-seat");
            log("behind");
            yield return Wait(1.0f);
            yield return snap("cart-behind-still", true);
            game.input.held.Add("KeyW");
            yield return Wait(1.6f);
            yield return snap("cart-behind-moving");
            game.input.held.Add("KeyA");
            yield return Wait(0.9f);
            yield return snap("cart-behind-turning");
            game.input.held.Clear();
            // looked round to the side and down over the top, then let go: it comes back behind
            log("look", 1.7, -0.35);
            yield return Wait(0.1f);
            yield return snap("cart-look-side");
            log("look", 2.9, 0.4);
            yield return Wait(0.1f);
            yield return snap("cart-look-front");
            game.input.held.Add("KeyW");
            yield return Wait(2.6f);
            game.input.held.Clear();
            yield return snap("cart-came-back");
            // solids behind: the camper and the sea
            log("camper");
            yield return Wait(1.2f);
            yield return snap("cart-camper");
            log("look", 0.6, 0);
            yield return Wait(0.6f);
            yield return snap("cart-camper-round");
            log("shore");
            yield return Wait(1.2f);
            yield return snap("cart-shore");
            log("look", 0, 0.55);
            yield return Wait(0.6f);
            yield return snap("cart-shore-low");

            // the boat: from the seat at sea, then from behind on the move and in a turn, and at the pier looked round over it
            log("boat", 0, 150);
            log("seat");
            yield return Wait(1.5f);
            yield return snap("boat-seat");
            log("behind");
            yield return Wait(1.0f);
            yield return snap("boat-behind-still", true);
            game.input.held.Add("KeyW");
            yield return Wait(2.5f);
            yield return snap("boat-behind-moving");
            game.input.held.Add("KeyD");
            yield return Wait(1.2f);
            yield return snap("boat-behind-turning");
            game.input.held.Clear();
            log("look", -2.0, -0.3);
            yield return Wait(0.1f);
            yield return snap("boat-look-side");
            yield return Wait(3.5f);
            yield return snap("boat-came-back");
            log("pier");
            yield return Wait(1.2f);
            yield return snap("boat-pier");
            log("look", 1.4, 0.5);
            yield return Wait(0.6f);
            yield return snap("boat-pier-round");
            log("look", -1.4, 0.5);
            yield return Wait(0.6f);
            yield return snap("boat-pier-round2");
            // the seat view again: no figure, as before
            log("seat");
            yield return Wait(0.6f);
            yield return snap("boat-seat-again");
            Quit(0);
            yield break;
        }

        // -autoshot-holes: deep holes up the beach, on the wet sand and at the water's edge (none may show water), then the
        // cart parked across one
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-autoshot-holes") >= 0)
        {
            foreach (var z in new[] { 5.0, 33.0, 37.5 })
            {
                Debug.Log("[AutoShot] " + game.smokeTestHole(6, z));
                yield return Wait(2);
                yield return Shot($"9-hole-z{z:0}.png");
            }
            Debug.Log("[AutoShot] " + game.smokeTestCartOnHole(6, 5));
            yield return Wait(2);
            yield return Shot("9-cart-on-hole.png");
        }

        // -autoshot-smash: a castle burst by the golf cart, watched from the side at moments through it, then the cart driven
        // through two castles in a line (the log says whether it got through and how many still stand)
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-autoshot-smash") >= 0)
        {
            Debug.Log("[AutoShot] " + game.smokeTestSmash("watch", -8, 8));
            yield return Wait(2.5f);
            yield return Shot("29-smash-0.png");
            Debug.Log("[AutoShot] " + game.smokeTestSmash("burst", -8, 8));
            float began = Now;
            foreach (var (at, name) in new[] { (0.12f, "1"), (0.35f, "2"), (0.7f, "3"), (1.3f, "4"), (2.6f, "5") })
            {
                while (Now - began < at) yield return null;
                yield return Shot($"29-smash-{name}.png");
            }
            Debug.Log("[AutoShot] " + game.smokeTestSmash("drive", -20, 0));
            yield return Wait(0.5f);
            game.input.held.Add("KeyW");
            for (int i = 0; i < 4; i++)
            {
                yield return Wait(0.6f);
                Debug.Log("[AutoShot] " + game.smokeTestSmash("status", 0, 0));
                yield return Shot($"29-drive-{i}.png");
            }
            game.input.held.Clear();
        }

        // -autoshot-castle: a whole castle built from pieces, the bucket's ghost and meter, a piece packed, the save round trip,
        // and the castle's card (unity/SANDCASTLE_PLAN.md)
        if (Array.IndexOf(args, "-autoshot-castle") >= 0)
        {
            Debug.Log("[AutoShot] castle demo: " + game.smokeTestCastle("demo", -8, 8));
            yield return Wait(2.5f);
            yield return Shot("32-castle-demo.png");
            Debug.Log("[AutoShot] castle side: " + game.smokeTestCastle("side", -8, 8));
            yield return Wait(1.2f);
            yield return Shot("32-castle-side.png");
            Debug.Log("[AutoShot] castle: " + game.smokeTestCastle("bucket", -8, 8));
            yield return Wait(1.5f);
            Debug.Log("[AutoShot] castle aim: " + game.smokeTestCastle("hint", -8, 8));
            yield return Shot("32-castle-ghost.png");
            Debug.Log("[AutoShot] castle press: " + game.smokeTestCastle("press", -8, 8));
            yield return Wait(0.55f);
            yield return Shot("32-castle-packing.png");
            yield return Wait(0.2f);
            Debug.Log("[AutoShot] castle release: " + game.smokeTestCastle("release", -8, 8));
            yield return Wait(1.2f);
            yield return Shot("32-castle-packed.png");
            yield return Wait(6);
            Debug.Log("[AutoShot] castle life: " + game.smokeTestCastle("life", -8, 8));
            yield return Shot("32-castle-life.png");
            // the dog lying by the castle once it is there: clear of where the castle can still grow and its moat be cut
            float lieT = Now;
            while (Now - lieT < 25 && !game.smokeTestCastle("life", -8, 8).Contains("(rest)")) yield return Wait(0.5f);
            Debug.Log("[AutoShot] castle dog lies: " + game.smokeTestCastle("life", -8, 8));
            yield return Shot("32-castle-dog-lies.png");
            Debug.Log("[AutoShot] castle save: " + game.smokeTestCastle("save", -8, 8));
            Debug.Log("[AutoShot] castle gate: " + game.smokeTestCastle("gate", -8, 8));
            Debug.Log("[AutoShot] castle gate mould: " + game.smokeTestCastle("gate-aim", -8, 8));
            yield return Wait(1.2f);
            Debug.Log("[AutoShot] castle gate aimed: " + game.smokeTestCastle("gate-hint", -8, 8));
            yield return Shot("32-castle-gate-taken.png");
            Debug.Log("[AutoShot] castle gate knocked: " + game.smokeTestCastle("gate-knock", -8, 8));
            yield return Wait(0.6f);
            Debug.Log("[AutoShot] castle gate free: " + game.smokeTestCastle("gate-hint", -8, 8));
            yield return Shot("32-castle-gate-ghost.png");
            Debug.Log("[AutoShot] castle gate set: " + game.smokeTestCastle("gate-click", -8, 8));
            yield return Wait(0.8f);
            yield return Shot("32-castle-gate-set.png");
            Debug.Log("[AutoShot] castle card: " + game.smokeTestCastle("card", -8, 8));
            yield return Wait(1.2f);
            yield return Shot("32-castle-card.png");
            Debug.Log("[AutoShot] castle dog run: " + game.smokeTestCastle("dogrun", -8, 8));
            for (int i = 0; i < 120; i++)
            {
                yield return Wait(0.1f);
                game.smokeTestCastle("dogat", -8, 8);
                if (i == 25) yield return Shot("32-castle-dogrun.png");
            }
            Debug.Log("[AutoShot] castle dog run: " + game.smokeTestCastle("dogdone", -8, 8));
        }

        // -autoshot-wishes: a castle wish through the post (Mo's thank-you, his wish, the castle, his thanks and the shell mould),
        // then a Sandcastle Sunday (the morning toast, the judge at noon, the letter and its prize), then the mould shop
        if (Array.IndexOf(args, "-autoshot-wishes") >= 0)
        {
            Debug.Log("[AutoShot] wishes " + game.smokeTestWishes("shop-before", -8, 8));
            yield return Wait(1.5f);
            yield return Shot("33-shop-castles-before.png");
            game.smokeTestClose("camp:castles");
            yield return Wait(0.5f);
            Debug.Log("[AutoShot] wishes setup: " + game.smokeTestWishes("setup", -8, 8));
            yield return Wait(1.5f);
            Debug.Log("[AutoShot] wishes queued: " + game.smokeTestWishes("wish-queued", -8, 8));
            yield return Wait(1.5f);
            Debug.Log("[AutoShot] wishes arrived: " + game.smokeTestWishes("wish-arrived", -8, 8));
            Debug.Log("[AutoShot] wishes build: " + game.smokeTestWishes("build", -8, 8));
            yield return Wait(2.5f);
            Debug.Log("[AutoShot] wishes met: " + game.smokeTestWishes("wish-met", -8, 8));
            yield return Shot("33-wish-met.png");
            yield return Wait(1.5f);
            Debug.Log("[AutoShot] wishes thanks: " + game.smokeTestWishes("thanks", -8, 8));
            yield return Shot("33-wish-thanks.png");
            Debug.Log("[AutoShot] wishes " + game.smokeTestWishes("noon", -8, 8));
            yield return Wait(1.5f);
            Debug.Log("[AutoShot] wishes judged: " + game.smokeTestWishes("judged", -8, 8));
            yield return Shot("33-sunday-judged.png");
            yield return Wait(1.5f);
            Debug.Log("[AutoShot] wishes sunday letter: " + game.smokeTestWishes("sunday-letter", -8, 8));
            game.smokeTestMail(0);
            yield return Wait(1.2f);
            yield return Shot("33-mail-sunday.png");
            game.smokeTestMail(1);
            yield return Wait(0.8f);
            yield return Shot("33-mail-thanks.png");
            game.smokeTestMail(1);
            yield return Wait(0.8f);
            yield return Shot("33-mail-wish.png");
            game.smokeTestMail(-1);
            yield return Wait(0.5f);
            Debug.Log("[AutoShot] wishes again: " + game.smokeTestWishes("again", -8, 8));
            yield return Wait(1.5f);
            Debug.Log("[AutoShot] wishes empty Sunday: " + game.smokeTestWishes("empty", -8, 8));
            Debug.Log("[AutoShot] wishes " + game.smokeTestWishes("shop", -8, 8));
            yield return Wait(1.5f);
            yield return Shot("33-shop-castles.png");
            game.smokeTestCampScroll(520);
            yield return Wait(0.8f);
            yield return Shot("33-shop-castles-2.png");
            game.smokeTestClose("camp:castles");
        }

        // -autoshot-newgame: New Game from the pause menu must play the opening, as New Game on the title screen does
        if (Array.IndexOf(args, "-autoshot-newgame") >= 0)
        {
            var before = game;
            game.smokeTestPauseNewGame();
            float t1 = Time.realtimeSinceStartup;
            while ((GameHost.Instance == null || GameHost.Instance.game == null || GameHost.Instance.game == before || !GameHost.Instance.game.loaded)
                   && Time.realtimeSinceStartup - t1 < 180)
                yield return null;
            game = GameHost.Instance != null ? GameHost.Instance.game : null;
            if (game == null || game == before) { Debug.LogError("[AutoShot] the new game did not come up"); Quit(1); yield break; }
            yield return Wait(3);
            Debug.Log("[AutoShot] new game from the pause menu, after 3 s: " + game.smokeTestStage());
            yield return Shot("30-newgame-opening.png");
            Quit(0);
            yield break;
        }

        // -autoshot-sweep: where the detector sweeps looking ahead and looking down; then, running, the spot it sweeps must
        // move smoothly (the log gives the biggest jump from one frame to the next, ahead and sideways)
        if (Array.IndexOf(args, "-autoshot-sweep") >= 0)
        {
            game.smokeTestStandAt(-10, 0, Math.PI, -0.02);
            yield return Wait(1);
            var a0 = game.smokeTestAim();
            Debug.Log(a0 != null ? $"[AutoShot] sweep looking ahead: {a0[0]:0.00} m ahead, {a0[1]:0.00} m aside" : "[AutoShot] sweep looking ahead: NOTHING swept");
            yield return Shot("31-sweep-ahead.png");
            game.smokeTestStandAt(-10, 0, Math.PI, -0.75);
            yield return Wait(1);
            var a1 = game.smokeTestAim();
            Debug.Log(a1 != null ? $"[AutoShot] sweep looking down: {a1[0]:0.00} m ahead, {a1[1]:0.00} m aside" : "[AutoShot] sweep looking down: NOTHING swept");
            foreach (var pitch in new[] { -0.02, -0.45 })
            {
                game.smokeTestStandAt(-10, -20, Math.PI, pitch);
                yield return Wait(0.5f);
                game.input.held.Add("KeyW");
                game.input.held.Add("ShiftLeft");
                yield return Wait(0.8f);
                double[] prev = null;
                double jumpAhead = 0, jumpSide = 0;
                int frames = 0, none = 0;
                float until = Now + 2;
                while (Now < until)
                {
                    yield return null;
                    var a = game.smokeTestAim();
                    frames++;
                    if (a == null) { none++; prev = null; continue; }
                    if (prev != null)
                    {
                        jumpAhead = Math.Max(jumpAhead, Math.Abs(a[0] - prev[0]));
                        jumpSide = Math.Max(jumpSide, Math.Abs(a[1] - prev[1]));
                    }
                    prev = a;
                }
                game.input.held.Clear();
                Debug.Log($"[AutoShot] sweep while running, pitch {pitch:0.00}: biggest jump in a frame {jumpAhead * 100:0.0} cm ahead, {jumpSide * 100:0.0} cm aside; nothing swept in {none} of {frames} frames");
                yield return Shot($"31-sweep-run{(pitch < -0.1 ? "-down" : "")}.png");
            }
        }

        // -autoshot-house: the old house past the nets, from the beach side, close to its porch, and from behind
        if (Array.IndexOf(args, "-autoshot-house") >= 0)
        {
            double hx = OldHouse.X, hz = OldHouse.Z;
            foreach (var (dx, dz, pitch, name) in new[] { (13.0, 8.0, -0.06, "beach"), (6.5, 1.5, 0.02, "porch"), (-9.0, 8.0, 0.0, "back"), (2.0, -11.0, 0.0, "side") })
            {
                double px = hx + dx, pz = hz + dz;
                game.smokeTestStandAt(px, pz, Math.Atan2(-(hx - px), -(hz - pz)), pitch);
                yield return Wait(1.2f);
                Debug.Log($"[AutoShot] house from the {name}: {game.smokeTestWhere()}");
                yield return Shot($"32-house-{name}.png");
            }
            // the pictures on the back wall: the captain and his ship, in their frames
            game.smokeTestStandAt(hx + 1.0, hz, Math.PI / 2, 0.02);
            yield return Wait(1);
            yield return Shot("32-house-pictures.png");
            game.smokeTestStandAt(hx - 0.5, hz + 0.6, Math.PI / 2, 0.05);
            yield return Wait(1);
            yield return Shot("32-house-frames.png");
            // the captain's table and chair under the left window: chart, sealing wax and green bottle
            game.smokeTestStandAt(hx - 0.1, hz + 0.3, Math.Atan2(-1.88, -1.5), -0.32);
            yield return Wait(1);
            yield return Shot("32-house-table.png");
            // and the chart itself, from close above the table
            game.smokeTestStandAt(hx + 1.0, hz + 1.5, Math.Atan2(-0.76, -0.42), -0.77);
            yield return Wait(0.8f);
            yield return Shot("32-house-chart.png");
            // the house on the minimap and the big map, seen from up the beach so the player's arrow is clear of it
            game.smokeTestStandAt(hx + 22, hz, Math.PI / 2, -0.05);
            yield return Wait(1.5f);
            yield return Shot("32-house-minimap.png");
            game.smokeTestOpen("map");
            yield return Wait(1.2f);
            yield return Shot("32-house-map.png");
            game.smokeTestClose("map");
            yield return Wait(0.5f);
            // walking in: from the sand in front of the steps, up them, across the porch, in at the door, to the back wall
            game.smokeTestStandAt(hx + 7.5, hz, Math.PI / 2, -0.05);
            yield return Wait(0.8f);
            game.input.held.Add("KeyW");
            for (int i = 0; i < 8; i++)
            {
                yield return Wait(0.5f);
                Debug.Log($"[AutoShot] walking in, {(i + 1) * 0.5:0.0} s: {game.smokeTestHouse()}");
                if (i == 2) yield return Shot("32-house-steps.png");
                if (i == 3) yield return Shot("32-house-room.png");
            }
            game.input.held.Clear();
            yield return Shot("32-house-inside.png");
            // looking back out of the door
            game.smokeTestLook(-Math.PI / 2, -0.05);
            yield return Wait(0.8f);
            yield return Shot("32-house-door-out.png");
            // and into a side wall from outside: it must stop you on the sand
            game.smokeTestStandAt(hx, hz - 7, Math.PI, -0.05);
            yield return Wait(0.5f);
            game.input.held.Add("KeyW");
            yield return Wait(3f);
            game.input.held.Clear();
            Debug.Log($"[AutoShot] walked into the end wall from outside: {game.smokeTestHouse()}");
        }

                // -autoshot-dograin: rain sends the dog to the old house, where it lies until the rain stops; no bone hunts meanwhile
        if (Array.IndexOf(args, "-autoshot-dograin") >= 0)
        {
            Debug.Log("[AutoShot] before: " + game.smokeTestDogRain("status"));
            game.smokeTestDogRain("rain");
            for (int i = 0; i < 16; i++)
            {
                yield return Wait(3);
                string st = game.smokeTestDogRain("status");
                Debug.Log($"[AutoShot] raining, {(i + 1) * 3} s: {st}");
                if (st.Contains("dog sheltered")) break;
            }
            Debug.Log("[AutoShot] a bone in the rain: " + game.smokeTestDogRain("bone"));
            game.smokeTestDogRain("watch");
            yield return Wait(1.5f);
            yield return Shot("33-dog-sheltered.png");
            // water through the hole in the roof: at the start of a rain, and after a long one; the dog's corner must stay dry
            game.smokeTestDogRain("leak");
            yield return Wait(1.0f);
            yield return Shot("33-house-leak-start.png");
            game.smokeTestDogRain("wet");
            yield return Wait(1.0f);
            yield return Shot("33-house-leak-wet.png");
            // a moment later: every drop must be lower than it was
            yield return Wait(0.06f);
            yield return Shot("33-house-leak-wet-later.png");
            game.smokeTestDogRain("watch");
            yield return Wait(1.0f);
            yield return Shot("33-house-wet-dog.png");
            // from indoors the rain still falls outside the door, and none inside the room
            game.smokeTestDogRain("lookout");
            yield return Wait(1.0f);
            yield return Shot("33-house-lookout.png");
            // the d-pad picker with four tools behind its left slot
            game.smokeTestPad(true);
            game.smokeTestDogRain("tools");
            yield return Wait(1.0f);
            yield return Shot("33-pad-tools.png");
            game.smokeTestPad(false);
            game.smokeTestDogRain("dry");
            for (int i = 0; i < 16; i++)
            {
                yield return Wait(3);
                string st = game.smokeTestDogRain("status");
                Debug.Log($"[AutoShot] dry, {(i + 1) * 3} s: {st}");
                if (st.Contains("dog rest")) break;
            }
        }

        // -autoshot-layout: where the finds land, over many fresh layouts of the beach (lost things spread over the cove)
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-autoshot-layout") >= 0)
            Debug.Log("[AutoShot] layout: " + game.smokeTestLayout(200));

        // -autoshot-ui: every menu and the HUD, as they look with the keyboard and then with a controller
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-autoshot-ui") >= 0)
        {
            foreach (var mode in new[] { "kb", "pad" })
            {
                game.smokeTestPad(mode == "pad");
                yield return Wait(0.5f);
                foreach (var what in new[] { "toast", "pause", "settings", "saves", "achievements", "help", "map", "camp:upgrades", "camp:sell", "result", "inspect", "intro" })
                {
                    game.smokeTestOpen(what);
                    yield return Wait(1.3f);
                    yield return Shot($"ui-{mode}-{what.Replace(':', '-')}.png");
                    game.smokeTestClose(what);
                    yield return Wait(0.6f);
                }
            }
            game.smokeTestPad(false);
        }

        // -autoshot-photo: raise the camera, take three photos, look at the board and the album, then save, load and look again
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-autoshot-photo") >= 0)
        {
            // the dog from a distance: lying down until the camera comes up, then sitting and posing
            game.smokeTestFaceDog(9);
            yield return Wait(3);
            yield return Shot("4a-dog-far.png");
            game.smokeTestRaiseCamera();
            yield return Wait(3);
            yield return Shot("4a-dog-far-pose.png");
            game.smokeTestFaceDog(3);
            yield return Wait(2.5f);
            game.smokeTestTakePhoto();
            yield return Wait(0.6f);
            yield return Shot("4a-dog-close-pose.png");
            // right beside the dog its "Pet the dog" prompt is due: it must not show through the viewfinder, and must come
            // back when the camera is lowered
            game.smokeTestFaceDog(1.5);
            yield return Wait(1.2f);
            Debug.Log("[AutoShot] in reach while the camera is up (its prompt is hidden): " + game.smokeTestPrompt());
            yield return Shot("4a-prompt-hidden.png");
            game.smokeTestLowerCamera();
            yield return Wait(1);
            yield return Shot("4a-prompt-back.png");
            game.smokeTestRaiseCamera();
            yield return Wait(1.5f);
            Debug.Log("[AutoShot] photo copied to: " + (game.smokeTestExportPhoto() ?? "(failed)"));
            game.smokeTestLook(0, -0.12);
            yield return Wait(1.5f);
            yield return Shot("4-viewfinder.png");
            foreach (var yaw in new[] { 0.0, Math.PI, Math.PI / 2 })
            {
                game.smokeTestLook(yaw, -0.05);
                yield return Wait(1.2f);
                game.smokeTestTakePhoto();
                yield return Wait(1.2f);
            }
            Debug.Log($"[AutoShot] photos in the album: {game.smokeTestPhotoCount}");
            game.smokeTestLowerCamera();
            game.smokeTestFacePhotoBoard();
            yield return Wait(2);
            yield return Shot("4b-board.png");
            game.smokeTestOpen("camp:photos");
            yield return Wait(1.5f);
            yield return Shot("4c-album.png");
            game.smokeTestClose("camp:photos");
            yield return Wait(0.5f);
            Debug.Log("[AutoShot] photo save written: " + game.smokeTestSave("phototest"));
            Photos.clearCache();
            SaveGame.requestLoad("phototest");
            var before = game;
            GameHost.Reload();
            yield return ReloadFrameCheck();
            t0 = Time.realtimeSinceStartup;
            while ((GameHost.Instance == null || GameHost.Instance.game == null || GameHost.Instance.game == before || !GameHost.Instance.game.loaded)
                   && Time.realtimeSinceStartup - t0 < 180)
                yield return null;
            game = GameHost.Instance.game;
            yield return Wait(4);
            Debug.Log($"[AutoShot] photos after loading: {game.smokeTestPhotoCount}");
            game.smokeTestFacePhotoBoard();
            yield return Wait(2);
            yield return Shot("4d-board-loaded.png");
        }

        // -autoshot-sealife: a shark at the top of its leap, another cruising, and fish at the surface and in the air, close up
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-autoshot-sealife") >= 0)
        {
            game.smokeTestSeaLife(0, 0.05, 9);
            yield return Wait(2.5f);
            yield return Shot("8-sea-wide.png");
            game.smokeTestSeaLife(0.12, -0.02, 6);
            yield return Wait(1.5f);
            yield return Shot("8-shark-close.png");
            game.smokeTestSeaLife(-0.42, -0.28, 6);
            yield return Wait(1.5f);
            yield return Shot("8-fish-close.png");
        }

        // -autoshot-fish: the pier and the moored boat, fishing from the bench, the net underwater, and the aquarium
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-autoshot-fish") >= 0)
        {
            game.smokeTestSeePier();
            yield return Wait(2);
            yield return Shot("7-pier-from-beach.png");
            game.smokeTestOnPier(41, Math.PI, -0.1);
            yield return Wait(2);
            yield return Shot("7-pier-walk.png");
            game.smokeTestOnPier(58, Math.PI, -0.25);
            yield return Wait(2);
            yield return Shot("7-pier-end.png");
            Debug.Log("[AutoShot] on the pier: " + game.smokeTestWhere());
            game.smokeTestSit();
            yield return Wait(1.5f);
            yield return Shot("7-fish-1-seated.png");
            Debug.Log("[AutoShot] fish rules:\n" + game.smokeTestFishRules());
            // each sign on the water, a few metres out in front of the bench
            foreach (var kind in new[] { "rings", "fin", "bubbles" })
            {
                game.smokeTestSignAt(kind, Pier.SEAT.x - 0.6, Pier.SEAT.z + 6.5);
                game.smokeTestLook(Math.PI, -0.32);
                yield return Wait(1.2f);
                yield return Shot($"7-fish-sign-{kind}.png");
            }
            game.smokeTestLook(Math.PI, -0.12);
            // fish as a player would until three are in the bucket, or a while has gone by
            float fishT0 = Now;
            string last = "";
            bool shotWait = false, shotReel = false, shotRun = false;
            while (Now - fishT0 < 110)
            {
                string now = game.smokeTestFish();
                if (now.Substring(0, 4) != (last.Length >= 4 ? last.Substring(0, 4) : "") || now.Contains("RUN") != last.Contains("RUN")) Debug.Log("[AutoShot] fishing: " + now);
                last = now;
                if (!shotWait && now.StartsWith("wait"))
                {
                    shotWait = true;
                    yield return Wait(1.2f);
                    yield return Shot("7-fish-2-waiting.png");
                    game.smokeFov = 20;
                    yield return Wait(0.2f);
                    yield return Shot("7-fish-2-float-close.png");
                    game.smokeFov = 0;
                }
                if (!shotReel && now.StartsWith("reel") && !now.Contains("RUN"))
                {
                    shotReel = true;
                    yield return Wait(0.5f);
                    game.smokeTestFish();
                    yield return Shot("7-fish-3-reeling.png");
                }
                if (!shotRun && game.smokeTestFishRunning)
                {
                    // held against the run for a moment: the rod bends hard and the bar goes red
                    shotRun = true;
                    for (int i = 0; i < 8; i++)
                    {
                        Debug.Log("[AutoShot] holding a run: " + game.smokeTestFishHoldRun());
                        yield return Wait(0.1f);
                    }
                    yield return Shot("7-fish-3-run-held.png");
                }
                if (now.Contains("caught 3")) break;
                yield return Wait(0.1f);
            }
            Debug.Log("[AutoShot] fishing ended: " + game.smokeTestFish());
            game.smokeTestLook(Math.PI - 0.9, -0.8);
            yield return Wait(1.5f);
            yield return Shot("7-fish-4-bucket.png");
            // the catch in the pail, close up: a narrow view from the same seat
            game.smokeTestLook(Math.PI - 0.9, -0.6);
            game.smokeFov = 18;
            yield return Wait(1.2f);
            yield return Shot("7-fish-5-bucket-close.png");
            game.smokeFov = 0;
            game.smokeTestStand();
            yield return Wait(1);
            Debug.Log("[AutoShot] stood up: " + game.smokeTestWhere());
            // the net, underwater
            game.smokeTestGo("dive");
            yield return Wait(3);
            Debug.Log("[AutoShot] " + game.smokeTestNet());
            yield return Wait(1.2f);
            yield return Shot("7-net-in-hand.png");
            for (int i = 0; i < 4; i++) Debug.Log("[AutoShot] " + game.smokeTestNet());
            // a new game has no aquarium yet: nothing caught so far is kept, and the Golden Fish is not in the sea
            Debug.Log("[AutoShot] before the aquarium: " + game.smokeTestTankState());
            Debug.Log("[AutoShot] before the aquarium: " + game.smokeTestGold());
            Debug.Log("[AutoShot] aquarium rules: " + game.smokeTestAquariumRules());
            game.smokeTestGo("out");
            yield return Wait(3);
            // the camp without it: no tank, no cabinet, and no Aquarium page (it opens the camper's instead)
            game.smokeTestAquarium(false);
            yield return Wait(2.5f);
            yield return Shot("7-aquarium-not-bought.png");
            game.smokeTestOpen("camp:aquarium");
            yield return Wait(1.5f);
            yield return Shot("7-aquarium-page-not-bought.png");
            game.smokeTestClose("camp:aquarium");
            yield return Wait(0.5f);
            // bought from the camper: it stands in the same place, and the Golden Fish is in the sea
            Debug.Log("[AutoShot] " + game.smokeTestBuyAquarium());
            yield return Wait(0.5f);
            Debug.Log("[AutoShot] after the aquarium: " + game.smokeTestTankState());
            game.smokeTestGo("dive");
            yield return Wait(3);
            for (int i = 0; i < 2; i++) Debug.Log("[AutoShot] " + game.smokeTestNet());
            Debug.Log("[AutoShot] " + game.smokeTestGold());
            yield return Wait(0.5f);
            Debug.Log("[AutoShot] after: " + game.smokeTestGold());
            Debug.Log("[AutoShot] netted with the aquarium: " + game.smokeTestTankState());
            game.smokeTestGo("out");
            yield return Wait(3);
            // the tank decor rules, checked and logged
            Debug.Log("[AutoShot] tank decor: " + game.smokeTestTankDecor());
            // the aquarium with what was caught: a bare tank, nothing having been bought for it yet
            game.smokeTestAquarium(false);
            yield return Wait(2.5f);
            yield return Shot("7-aquarium-bare.png");
            // then a few pieces bought through the shop, with test coins
            Debug.Log("[AutoShot] " + game.smokeTestBuyTankDecor("sand", "tallgrass", "pump"));
            yield return Wait(2.5f);
            yield return Shot("7-aquarium-some-decor.png");
            // then everything, as a fully bought tank
            game.smokeTestAquarium(true);
            yield return Wait(3);
            yield return Shot("7-aquarium-full.png");
            // close up, with nothing in hand: straight on and from a corner
            game.smokeTestAquariumClose(1.45);
            yield return Wait(1);
            yield return Shot("7-aquarium-close.png");
            game.smokeTestAquariumClose(1.5, 0.6);
            yield return Wait(1);
            yield return Shot("7-aquarium-corner.png");
            // and from behind: nothing in the tank (the sand bank at the back) may poke out through the back glass
            game.smokeTestAquariumClose(1.5, Math.PI);
            yield return Wait(1);
            yield return Shot("7-aquarium-back.png");
            game.smokeTestAquariumClose(1.5, Math.PI - 0.6);
            yield return Wait(1);
            yield return Shot("7-aquarium-back-corner.png");
            // the treasure chest's lid, timed on one of its bursts
            float liftAt = (float)game.smokeTestChestView();
            Debug.Log($"[AutoShot] chest: clock {game.smokeTestTime:0.00}, the lid next lifts at {liftAt:0.00}");
            while (game.smokeTestTime < liftAt + 1.2) yield return null;
            yield return Shot("7-aquarium-chest-lid.png");
            game.smokeTestAquariumClose(null);
            game.smokeTestAquarium(true);
            yield return Wait(0.5f);
            game.smokeTestOpen("camp:aquarium");
            yield return Wait(1.5f);
            yield return Shot("7-aquarium-page.png");
            // further down: the pier's fish with their records, and the forecast
            foreach (var y in new[] { 1600, 99999 })
            {
                game.smokeTestCampScroll(y);
                yield return Wait(0.6f);
                yield return Shot($"7-aquarium-page-{y}.png");
            }
            game.smokeTestClose("camp:aquarium");
            yield return Wait(0.5f);
            game.smokeTestOpen("camp:upgrades");
            yield return Wait(1.5f);
            yield return Shot("7-shop.png");
            // the bait and the rod's gear, among the camper's other things
            foreach (var y in new[] { 1100, 1500, 1900, 2300 })
            {
                game.smokeTestCampScroll(y);
                yield return Wait(0.6f);
                yield return Shot($"7-shop-{y}.png");
            }
            game.smokeTestClose("camp:upgrades");
            yield return Wait(0.5f);
        }

        // -autoshot-skim: the piles of flat stones at the water's edge, a stone in the hand, and throws of every kind
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-autoshot-skim") >= 0)
        {
            Debug.Log("[AutoShot] skim spot: " + game.smokeTestSkimSpot(1));
            yield return Wait(1.5f);
            yield return Shot("34-skim-pile.png");
            game.smokeTestPickStone();
            game.smokeTestLook(Math.PI, -0.02);
            yield return Wait(1);
            yield return Shot("34-skim-hand.png");
            game.smokeTestWind(0.8);
            yield return Wait(0.35f);
            yield return Shot("34-skim-wind.png");
            Debug.Log("[AutoShot] skim hint while winding: " + game.smokeTestHint());
            // a good throw, photographed while it skips, then each kind of throw for the log
            var throws = new (double power, double pitch, string name)[]
            {
                (1, -0.02, "full and level"), (0.97, 0.0, "full, flat"), (0.6, -0.02, "medium"), (0.25, -0.02, "weak"),
                (1, 0.3, "too high"), (1, -0.65, "into the sand"), (1, 0.08, "a little up"), (0.9, -0.1, "a little down"),
            };
            for (int i = 0; i < throws.Length; i++)
            {
                var (power, pitch, name) = throws[i];
                // a fresh stone comes to hand once the last one has stopped
                float waitT0 = Now;
                while (!game.smokeTestSkim().Contains("ready True") && Now - waitT0 < 8) yield return Wait(0.1f);
                game.smokeTestThrow(power, pitch);
                if (i == 0)
                {
                    yield return Wait(0.55f);
                    yield return Shot("34-skim-flying.png");
                }
                float st0 = Now;
                while (game.smokeTestSkim().StartsWith("fly") || game.smokeTestSkim().StartsWith("sink"))
                {
                    if (Now - st0 > 10) break;
                    yield return Wait(0.05f);
                }
                Debug.Log($"[AutoShot] skim throw '{name}' (power {power}, pitch {pitch}): {game.smokeTestSkim()}");
                if (i == 0)
                {
                    yield return Wait(0.2f);
                    yield return Shot("34-skim-result.png");
                }
            }
        }

        // -autoshot-kite: the kite over the camp, from the camp and from down the beach
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-autoshot-kite") >= 0)
        {
            Debug.Log("[AutoShot] kite: " + game.smokeTestKite(true, "camp"));
            yield return Wait(2.5f);
            yield return Shot("35-kite-camp.png");
            game.smokeTestKite(true, "beach");
            yield return Wait(2);
            yield return Shot("35-kite-beach.png");
            game.smokeTestOpen("camp:upgrades");
            yield return Wait(1);
            game.campModal.smokeScroll(900);
            yield return Wait(1);
            yield return Shot("35-kite-shop.png");
            game.smokeTestClose("camp:upgrades");
            yield return Wait(0.5f);
        }

        // -autoshot-ach: the newer achievements: the journal pages and the counters earn them, and the list is shown
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-autoshot-ach") >= 0)
        {
            Debug.Log("[AutoShot] achievements before: " + game.smokeTestAchievements("status"));
            Debug.Log("[AutoShot] after the pages: " + game.smokeTestAchievements("pages"));
            yield return Wait(0.5f);
            Debug.Log("[AutoShot] after the counts: " + game.smokeTestAchievements("counts"));
            yield return Wait(1);
            game.smokeTestAchievements();
            yield return Wait(1);
            game.ui.smokeScrollAchievements(99999);
            yield return Wait(0.5f);
            yield return Shot("36-achievements-end.png");
            UIManager.removeFirst("achievements");
        }

        // -autoshot-surf: the rack, the board picker, and out on the water, seen from behind the rider: paddling out, the
        // whitewater dived under and not, a wave paddled for, caught and stood up on, and four rides: a clean line ahead of
        // the curl; turns up and down the face, a stall, a cutback that comes back off the whitewater and a fall; the tube;
        // and one left alone to the end
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-autoshot-surf") >= 0)
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            string Surf(string what = "") => game.smokeTestSurf(what);
            double Num(string what) => game.smokeTestSurfNum(what);
            bool Riding() => game.smokeTestSurfPhase() == "ride";
            // the view's own motion since the last time: a jolt would show as a great speed
            void View(string stage) => Debug.Log($"[AutoShot] the view through {stage}: moved at most {Num("camMove"):0.0} m/s against the rider, turned at most {Num("camTurn"):0.00} rad/s; the rider moved at most {Num("riderMove"):0.0} m/s");
            void Forget()
            {
                Num("camMove");
                Num("camTurn");
                Num("riderMove");
            }
            float st0;

            Debug.Log("[AutoShot] at the rack: " + game.smokeTestRack());
            yield return Wait(1.5f);
            yield return Shot("33-rack.png");
            game.smokeTestOpen("camp:surf");
            yield return Wait(1.2f);
            yield return Shot("33-rack-page.png");
            game.smokeTestSurfStart("fish");
            yield return Wait(2.5f);
            Debug.Log("[AutoShot] surf start: " + Surf());
            yield return Shot("33-surf-start.png");
            // from here the test sends its own waves
            Surf("calm:60");
            Forget();
            // paddling out; and the rider up close, from the side
            Surf("fwd:1");
            yield return Wait(1.6f);
            yield return Shot("33-surf-paddle-out.png");
            View("paddling out");
            Surf("zoom:0.5");
            Surf("look:1.2:-0.05");
            yield return Wait(0.5f);
            yield return Shot("33-surf-paddle-close.png");
            Surf("zoom:1");
            Surf("look:0:0");
            Surf("fwd:null");
            yield return Wait(0.6f);
            Forget();
            // a wall of whitewater rolls in: first watched coming, then dived under
            Debug.Log("[AutoShot] whitewater: " + Surf("wave:24:1"));
            st0 = Now;
            while (Now - st0 < 8 && !Surf().Contains("cue dive")) yield return Wait(0.1f);
            yield return Wait(0.6f);
            yield return Shot("33-surf-whitewater.png");
            Debug.Log("[AutoShot] dive cue: " + Surf("dive:1"));
            yield return Wait(0.1f);
            yield return Shot("33-surf-duck.png");
            st0 = Now;
            while (Now - st0 < 6 && !Surf().Contains("ducks 1")) yield return Wait(0.1f);
            Debug.Log("[AutoShot] after the duck dive: " + Surf("dive:0"));
            yield return Wait(0.25f);
            yield return Shot("33-surf-duck-up.png");
            yield return Wait(1.3f);
            View("a duck dive");
            // the same again without diving: knocked off the board, and a moment later under the water with the fish
            Surf("wave:16:1");
            st0 = Now;
            while (Now - st0 < 8 && !Surf().StartsWith("wipe")) yield return Wait(0.05f);
            yield return Wait(0.3f);
            yield return Shot("33-surf-wipe.png");
            Debug.Log("[AutoShot] wiped out: " + Surf());
            yield return Wait(1.6f);
            yield return Shot("33-surf-wipe-under.png");
            st0 = Now;
            while (Now - st0 < 6 && Surf().StartsWith("wipe")) yield return Wait(0.1f);
            yield return Wait(1);
            Debug.Log("[AutoShot] back on the inside: " + Surf());
            // a big wave breaking along its length toward the rider: the lip throwing out over the face, the barrel behind it,
            // and the whitewater beyond
            Surf("place:30:100:-1.5708");
            Surf("wave:14:1:18:3.9");
            yield return Wait(1.3f);
            Debug.Log("[AutoShot] the curl coming: at 9 m " + Surf("profile:9") + " | at 13 m " + Surf("profile:13") + " | at 16 m " + Surf("profile:16"));
            yield return Shot("33-surf-peel.png");
            yield return Wait(0.5f);
            yield return Shot("33-surf-peel-2.png");
            st0 = Now;
            while (Now - st0 < 8 && !Surf().StartsWith("wipe")) yield return Wait(0.1f);
            st0 = Now;
            while (Now - st0 < 6 && Surf().StartsWith("wipe")) yield return Wait(0.1f);
            yield return Wait(1);
            // out back, facing the beach, a clean wave coming up behind: paddle, catch it, stand and ride it along
            bool shotFall = false;
            for (int ride = 0; ride < 4; ride++)
            {
                Surf("place:16:119:0");
                Surf("wave:14:0:-8");
                Surf("fwd:0");
                Surf("turn:0");
                Surf("auto:null");
                yield return Wait(0.5f);
                Forget();
                if (ride == 0)
                {
                    Debug.Log("[AutoShot] a wave to paddle for: " + Surf());
                    yield return Shot("33-surf-wave-behind.png");
                }
                Surf("fwd:1");
                st0 = Now;
                while (Now - st0 < 10 && !Surf().StartsWith("catch")) yield return Wait(0.05f);
                Debug.Log($"[AutoShot] ride {ride} catch: " + Surf());
                if (ride == 0)
                {
                    yield return Wait(0.3f);
                    yield return Shot("33-surf-catch.png");
                }
                if (ride == 3) yield return Wait(0.3f);
                Surf("stand");
                Surf("fwd:null");
                Surf("turn:null");
                double away = Num("away");
                string toBeach = "turn:" + (-away).ToString(inv), toWave = "turn:" + away.ToString(inv);
                bool shotTube = false, shotTrim = false, shotIn = false;
                float rideT0 = Now, nextLog = 0;
                if (ride == 0)
                {
                    // a safe line ahead of the curl, as a player would ride it
                    yield return Wait(0.16f);
                    yield return Shot("33-surf-popup.png");
                    Surf("auto:4");
                    yield return Wait(1.3f);
                    yield return Shot("33-surf-ride.png");
                    // what the waves, their spray, the rider and the ride cost a frame, while riding
                    yield return Measure("surf ride");
                    Debug.Log("[AutoShot] ride 0 after the measure: " + Surf());
                    View("the take-off and the ride");
                    // the rider up close: from behind and beside, and from in front
                    Surf("zoom:0.45");
                    Surf("look:0.5:0");
                    yield return Wait(0.15f);
                    yield return Shot("33-surf-rider.png");
                    Surf("look:-2.2:0");
                    yield return Wait(0.15f);
                    yield return Shot("33-surf-rider-front.png");
                    Surf("zoom:1");
                    Surf("look:0:0");
                    yield return Wait(0.3f);
                    Forget();
                }
                else if (ride == 1)
                {
                    // the heading on the wave, the way of the ride taken as positive: 1.57 runs along the wave, less points
                    // down the face (0: straight at the beach), more points up it
                    double Heading() => away * Num("alpha");
                    Surf("auto:6");
                    yield return Wait(1.3f);
                    // down the face, then a bottom turn back up it
                    Surf("auto:null");
                    Surf(toBeach);
                    st0 = Now;
                    while (Now - st0 < 0.8f && Heading() > 0.8 && Riding()) yield return null;
                    Surf("turn:0");
                    st0 = Now;
                    while (Now - st0 < 0.9f && Num("up") > 0.2 && Riding()) yield return null;
                    Surf(toWave);
                    st0 = Now;
                    while (Now - st0 < 1 && Heading() < 1.35 && Riding()) yield return null;
                    Debug.Log("[AutoShot] bottom turn: " + Surf());
                    yield return Shot("33-surf-bottom-turn.png");
                    st0 = Now;
                    while (Now - st0 < 1 && Heading() < 2.05 && Riding()) yield return null;
                    Surf("turn:0");
                    st0 = Now;
                    while (Now - st0 < 1 && Num("up") < 0.62 && Riding()) yield return null;
                    // off the top
                    Surf(toBeach);
                    st0 = Now;
                    while (Now - st0 < 1 && Heading() > 1.6 && Riding()) yield return null;
                    Debug.Log("[AutoShot] top turn: " + Surf());
                    yield return Shot("33-surf-top-turn.png");
                    st0 = Now;
                    while (Now - st0 < 1 && Heading() > 1.0 && Riding()) yield return null;
                    Surf("turn:null");
                    Debug.Log("[AutoShot] after the top turn: " + Surf());
                    View("the turns");
                    // weight back to stall
                    Surf("fwd:-1");
                    yield return Wait(0.35f);
                    Debug.Log("[AutoShot] stalling: " + Surf());
                    yield return Shot("33-surf-stall.png");
                    Surf("fwd:null");
                    // a cutback: turned right round toward the curl and run back at it, until the whitewater knocks the board
                    // round and sends it out along the wave again
                    Debug.Log("[AutoShot] before the cutback: " + Surf());
                    Surf(toBeach);
                    st0 = Now;
                    while (Now - st0 < 2 && Heading() > -0.3 && Riding()) yield return null;
                    Debug.Log("[AutoShot] cutback: " + Surf());
                    yield return Shot("33-surf-cutback.png");
                    st0 = Now;
                    while (Now - st0 < 1 && Heading() > -1.3 && Riding()) yield return null;
                    Surf("turn:0");
                    st0 = Now;
                    while (Now - st0 < 5 && Num("shove") <= 0 && Riding()) yield return null;
                    Debug.Log("[AutoShot] off the foam: " + Surf());
                    View("the run back at the curl");
                    yield return Wait(0.12f);
                    yield return Shot("33-surf-rebound.png");
                    st0 = Now;
                    while (Now - st0 < 3 && Num("shove") > 0 && Riding()) yield return null;
                    Debug.Log("[AutoShot] after the cutback: " + Surf());
                    View("the whitewater's shove");
                    yield return Wait(0.5f);
                    Debug.Log("[AutoShot] and on: " + Surf());
                    View("riding on from it");
                    // straight back for more: this time the whitewater has the board, and the rider is thrown
                    Surf(toBeach);
                    st0 = Now;
                    while (Now - st0 < 1.5f && Heading() > -1.3 && Riding()) yield return null;
                    Surf("turn:0");
                    st0 = Now;
                    while (Now - st0 < 5 && Riding()) yield return null;
                }
                else if (ride == 2)
                {
                    // deep, behind the curl: the tube
                    Surf("auto:-2.5");
                }
                while (Now - rideT0 < 30)
                {
                    string st = Surf();
                    if (!st.StartsWith("ride")) break;
                    if (ride == 2 && !shotIn && Num("camTube") > 0.25)
                    {
                        // the view on its way in under the lip
                        shotIn = true;
                        Debug.Log("[AutoShot] the view going in: " + st);
                        yield return Shot("33-surf-tube-in.png");
                        yield return Wait(0.1f);
                        yield return Shot("33-surf-tube-in-2.png");
                    }
                    if (ride == 2 && !shotTube && Num("tube") > 0.3)
                    {
                        shotTube = true;
                        Debug.Log("[AutoShot] in the tube: " + st);
                        yield return Shot("33-surf-tube.png");
                        yield return Wait(0.25f);
                        yield return Shot("33-surf-tube-2.png");
                        yield return Wait(0.5f);
                        yield return Shot("33-surf-tube-3.png");
                    }
                    if (ride == 3 && !shotTrim && Now - rideT0 > 2.5f)
                    {
                        shotTrim = true;
                        yield return Shot("33-surf-trim.png");
                    }
                    if (Now - rideT0 >= nextLog)
                    {
                        nextLog = Now - rideT0 + 1.5f;
                        Debug.Log($"[AutoShot] ride {ride} at {Now - rideT0:0.0}s: " + st);
                    }
                    // frame by frame until the tube's pictures are taken, so the view is caught on its way in
                    if (ride == 2 && !shotTube) yield return null;
                    else yield return Wait(0.1f);
                }
                Surf("auto:null");
                Surf("fwd:null");
                Surf("turn:null");
                string ended = Surf();
                Debug.Log($"[AutoShot] ride {ride} ended: " + ended);
                View($"ride {ride}");
                if (ended.StartsWith("wipe") && !shotFall)
                {
                    // thrown off the board in the middle of a ride
                    shotFall = true;
                    yield return Wait(0.22f);
                    yield return Shot("33-surf-fall.png");
                }
                else if (ride == 0 || ride == 3) yield return Shot(ride == 0 ? "33-surf-ride-end.png" : "33-surf-trim-end.png");
                // until the fade has taken the rider back to the inside (a wipeout spends a while under the water first)
                st0 = Now;
                while (Now - st0 < 6 && (Surf().StartsWith("wipe") || Surf().StartsWith("done"))) yield return Wait(0.1f);
                yield return Wait(1);
            }
            Surf("fwd:null");
            Surf("turn:null");
            game.smokeTestSurfLeave();
            yield return Wait(1.5f);
            Debug.Log("[AutoShot] back on the beach: " + game.smokeTestWhere());
            yield return Shot("33-surf-back.png");
            game.smokeTestOpen("camp:surf");
            yield return Wait(1);
            yield return Shot("33-rack-page-after.png");
            game.smokeTestClose("camp:surf");
            yield return Wait(0.5f);
        }

        // -autoshot-volley-board: just the scoreboard by the court, without playing a game: as it stands before a game, from
        // the player's place at the serve, with a score and a point's reason set by the test, at a finished game, and after
        // leaving (the finished game stays up); and no counter over the view
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-autoshot-volley-board") >= 0)
        {
            double bx = Volleyball.BOARD_X, bz = Volleyball.BOARD_Z;
            double yawTo(double fromX, double fromZ) => Math.Atan2(-(bx - fromX), -(bz - fromZ));
            Debug.Log("[AutoShot] volleyball court: " + game.smokeTestCourt());
            var (sx, sz, _) = Volleyball.playerStart;
            game.smokeTestStandAt(sx, sz, Math.PI, -0.02);
            yield return Wait(1.5f);
            yield return Shot("36-board-idle.png");
            // up close, in front of it
            double ny = Volleyball.BOARD_YAW;
            double cx2 = bx + Math.Sin(ny) * 4.5, cz2 = bz + Math.Cos(ny) * 4.5;
            game.smokeTestStandAt(cx2, cz2, yawTo(cx2, cz2), 0.12);
            yield return Wait(1);
            yield return Shot("36-board-close.png");
            game.smokeTestStandAt(sx - 2, sz - 2, Math.PI, -0.05);
            yield return Wait(0.5f);
            game.smokeTestVolley("own:1");
            game.smokeTestVolley("start");
            yield return Wait(1.8f);
            game.smokeTestLook(Math.PI, -0.02);
            yield return Wait(0.4f);
            Debug.Log("[AutoShot] board at the serve: " + game.smokeTestVolley());
            yield return Shot("36-board-serve.png");
            Debug.Log("[AutoShot] board 4-2: " + game.smokeTestVolley("score:4:2:dog_in"));
            yield return Wait(0.4f);
            yield return Shot("36-board-point.png");
            Debug.Log("[AutoShot] board 5-6: " + game.smokeTestVolley("score:5:6:my_out"));
            game.smokeTestLook(yawTo(sx, sz), 0.04);
            yield return Wait(0.4f);
            yield return Shot("36-board-behind.png");
            Debug.Log("[AutoShot] board over 7-5: " + game.smokeTestVolley("over:7:5"));
            game.smokeTestLook(Math.PI, -0.02);
            yield return Wait(0.4f);
            yield return Shot("36-board-over.png");
            game.smokeTestVolley("leave");
            game.smokeTestStandAt(CoveNets.SIDE_X - 3, Volleyball.CZ, -Math.PI / 2, -0.02);
            yield return Wait(1.2f);
            Debug.Log("[AutoShot] board after leaving: " + game.smokeTestVolley());
            yield return Shot("36-board-left.png");
        }

        // -autoshot-volley-figure: the player's figure on the court, held in each thing it does and looked at from the side,
        // from in front and from behind (where the game's view is): waiting to serve and through the serve's swing, ready,
        // running and shuffling, going for a ball (low, wide, behind, over the head, a spike), and after a point; then, as
        // the game shows it, a ball lobbed to the net and spiked
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-autoshot-volley-figure") >= 0)
        {
            var (sx, sz, _) = Volleyball.playerStart;
            game.smokeTestStandAt(sx, sz, Math.PI, 0);
            yield return Wait(0.8f);
            game.smokeTestVolley("own:1");
            game.smokeTestVolley("start");
            yield return Wait(2.0f);
            Debug.Log("[AutoShot] figure on the court: " + game.smokeTestVolley());
            yield return Shot("37-fig-serve-behind.png");
            // (the view: from its left side, from in front and a little to its right, and from behind)
            const string SIDE = "orbit:1.5708:-0.3:0.75:0", FRONT = "orbit:2.7:-0.3:0.75:0", BEHIND = "orbit:0.5:-0.3:0.75:0";
            var poses = new (string name, string pose, string view)[]
            {
                ("serve-hold", "pose:4:1:0:0:1.5:-6", FRONT),
                ("serve-hold-side", "pose:4:1:0:0:1.5:-6", SIDE),
                ("serve-toss", "pose:4:1:0.2:0:2.2:-3", SIDE),
                ("serve-wind", "pose:4:1:0.32:0:2.6:-2", SIDE),
                ("serve-wind-front", "pose:4:1:0.32:0:2.6:-2", FRONT),
                ("serve-up", "pose:4:1:0.45:0:2.6:-2", SIDE),
                ("serve-hit", "pose:4:1:0.55:0:2.6:-2", SIDE),
                ("serve-hit-front", "pose:4:1:0.55:0:2.6:-2", FRONT),
                ("serve-hit-behind", "pose:4:1:0.55:0:2.6:-2", BEHIND),
                ("serve-thru", "pose:4:1:0.8:0:1.5:-6", SIDE),
                ("serve-done", "pose:4:1:1:0:1.5:-6", SIDE),
                ("easy", "pose:0:0:0:0:1.4:-6:0", FRONT),
                ("ready", "pose:0:0:0:0:1.4:-6:1", FRONT),
                ("ready-side", "pose:0:0:0:0:3:-3:1", SIDE),
                ("run-1", "pose:0:0:0:0:1.4:-6:1:4.4:0:0.05", SIDE),
                ("run-2", "pose:0:0:0:0:1.4:-6:1:4.4:0:0.3", SIDE),
                ("run-3", "pose:0:0:0:0:1.4:-6:1:4.4:0:0.55", SIDE),
                ("run-4", "pose:0:0:0:0:1.4:-6:1:4.4:0:0.8", SIDE),
                ("back-1", "pose:0:0:0:0:1.4:-6:1:-4.4:0:0.3", SIDE),
                ("shuffle-1", "pose:0:0:0:0:1.4:-6:1:0:4.4:0.05", FRONT),
                ("shuffle-2", "pose:0:0:0:0:1.4:-6:1:0:4.4:0.55", FRONT),
                ("bump", "pose:1:1:0:0.05:0.95:-0.75", SIDE),
                ("bump-front", "pose:1:1:0:0.05:0.95:-0.75", FRONT),
                ("bump-thru", "pose:1:1:0.45:0.05:0.95:-0.75", SIDE),
                ("bump-low-far", "pose:1:1:0:0.4:0.3:-1.5", SIDE),
                ("bump-right", "pose:1:1:0:1.5:0.7:-0.4", FRONT),
                ("bump-left", "pose:1:1:0:-1.3:0.5:-0.2", FRONT),
                ("bump-behind", "pose:1:1:0:0.3:0.8:1.0", SIDE),
                ("bump-feet", "pose:1:1:0:0.0:0.25:-0.25", SIDE),
                ("wait", "pose:1:0.6:0:0.3:0.95:-0.9", FRONT),
                ("set", "pose:2:1:0:0.0:2.0:-0.2", SIDE),
                ("set-front", "pose:2:1:0:0.3:1.8:-0.5", FRONT),
                ("set-jump", "pose:2:1:0:0.2:2.6:-0.6", SIDE),
                ("spike", "pose:3:1:0:0.1:2.7:-0.6", SIDE),
                ("spike-front", "pose:3:1:0:0.1:2.7:-0.6", FRONT),
                ("spike-thru", "pose:3:1:0.6:0.1:2.7:-0.6", SIDE),
                ("spike-behind", "pose:3:1:0:0.1:2.7:-0.6", BEHIND),
                ("cheer", "pose:5:1:0.11:0:3:-3", FRONT),
                ("cheer-down", "pose:5:1:0.0:0:3:-3", FRONT),
                ("slump", "pose:6:1:0:0.1:0.3:-1.1", FRONT),
                ("slump-side", "pose:6:1:0:0.1:0.3:-1.1", SIDE),
            };
            foreach (var (name, pose, look) in poses)
            {
                game.smokeTestVolley(look);
                game.smokeTestVolley(pose);
                yield return Wait(0.25f);
                yield return Shot("37-fig-" + name + ".png");
            }
            game.smokeTestVolley("pose");
            game.smokeTestVolley("orbit:0:0:1:0.08");
            yield return Wait(0.5f);
            // a spike as the game shows it: the player by the net, a lob over to them, and a hit while the ball is still high
            game.smokeTestStandAt(Volleyball.CX + 0.3, Volleyball.CZ - 1.5, Math.PI, 0);
            yield return Wait(0.6f);
            game.smokeTestVolley("lob:0.4:-1.0:1.7");
            float lob0 = Now;
            string spiked = "";
            while (Now - lob0 < 4 && !spiked.Contains("figure spike"))
            {
                spiked = game.smokeTestVolley("spike");
                yield return null;
            }
            Debug.Log("[AutoShot] a spike: " + spiked);
            for (int i = 0; i < 12; i++) yield return Shot($"37-fig-spike-live-{i}.png");
            Debug.Log("[AutoShot] after the spike: " + game.smokeTestVolley());
            yield return Wait(1.5f);
            game.smokeTestVolley("leave");
            yield return Wait(1.5f);
        }

        // -autoshot-volley: the court past the nets at the east end; F there starts a game with the dog, a few rallies are
        // played (the test plays the player's side: under the ball, a hit when it is in reach, back to the dog and then into
        // the far corner), first to seven; then E, and the dog trots home
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-autoshot-volley") >= 0)
        {
            double cx = Volleyball.CX, cz = Volleyball.CZ;
            Debug.Log("[AutoShot] volleyball court: " + game.smokeTestCourt());
            // from the gap in the cove's side nets, looking out east at it
            game.smokeTestStandAt(CoveNets.SIDE_X + 4, cz, -Math.PI / 2, -0.04);
            yield return Wait(1.5f);
            yield return Shot("35-volley-from-gap.png");
            // the court on the island map (and on the little map in the corner)
            game.smokeTestOpen("map");
            yield return Wait(0.8f);
            yield return Shot("35-volley-map.png");
            game.smokeTestClose("map");
            yield return Wait(0.3f);
            // the whole court from a back corner of the player's half
            game.smokeTestStandAt(cx - 9, cz - 11, Math.Atan2(-(cx - (cx - 9)), -(cz - (cz - 11))), -0.2);
            yield return Wait(1.2f);
            yield return Shot("35-volley-court.png");
            // the net up close, from the side line
            game.smokeTestStandAt(cx - Volleyball.HW - 2.2, cz - 2.2, Math.Atan2(-(cx - (cx - Volleyball.HW - 2.2)), -(cz - (cz - 2.2))), -0.12);
            yield return Wait(1);
            yield return Shot("35-volley-net.png");
            // what a frame costs stood in the player's half, through their own eyes (to set against the game's, below)
            var (footX, footZ, footYaw) = Volleyball.playerStart;
            game.smokeTestStandAt(footX, footZ, footYaw, 0);
            yield return Wait(1);
            yield return Shot("35-volley-on-foot.png");
            yield return Measure("court, on foot");
            // walking up to it: F offers a game
            game.smokeTestStandAt(cx - Volleyball.HW - 6, cz - 4, -Math.PI / 2, -0.1);
            yield return Wait(0.5f);
            game.input.held.Add("KeyW");
            yield return Wait(1.6f);
            game.input.held.Clear();
            yield return Wait(0.4f);
            Debug.Log("[AutoShot] at the court: " + game.smokeTestVolley());
            yield return Shot("35-volley-prompt.png");
            // with no ball bought, F only says the camper sells one; bought, the ball is by the post and the game starts
            Debug.Log("[AutoShot] before the ball: " + game.smokeTestVolley("own:0"));
            game.smokeTestVolley("start");
            yield return Wait(0.8f);
            Debug.Log("[AutoShot] start without a ball: " + game.smokeTestVolley());
            yield return Shot("35-volley-no-ball.png");
            Debug.Log("[AutoShot] ball bought: " + game.smokeTestVolley("own:1"));
            yield return Wait(0.3f);
            game.smokeTestVolley("start");
            yield return Wait(1.6f);
            Debug.Log("[AutoShot] game on: " + game.smokeTestVolley());
            yield return Shot("35-volley-start.png");
            game.smokeTestVolley("auto:1");
            float vt0 = Now, lastLog = 0;
            bool shotServe = false, shotDog = false, shotRally = false, shotPoint = false, shotJump = false, shotRing = false, shotDogPoint = false;
            bool measured = false;
            // each thing the figure does, the first time it does it: a run of pictures a few frames apart
            var seen = new System.Collections.Generic.HashSet<string>();
            string was = "";
            while (Now - vt0 < 320)
            {
                string st = game.smokeTestVolley();
                if (st.StartsWith("over")) break;
                foreach (var kind in new[] { "catch", "serve", "bump", "set", "spike", "cheer", "slump" })
                {
                    if (seen.Contains(kind) || !st.Contains("figure " + kind) || st.Contains("figure serve 0.00")) continue;
                    seen.Add(kind);
                    Debug.Log($"[AutoShot] the figure's {kind}: " + st);
                    for (int i = 0; i < 9; i++) yield return Shot($"35-volley-{kind}-{i}.png");
                }
                // the serve on its way over, the dog's nose on the ball, the ball coming back down to the player, a point
                if (!shotServe && st.StartsWith("rally") && st.Contains("last me") && st.Contains("rally 1 "))
                {
                    shotServe = true;
                    yield return Wait(0.45f);
                    yield return Shot("35-volley-serve.png");
                }
                if (!shotJump && st.Contains("last me") && game.smokeTestDogHop() > 0.12)
                {
                    shotJump = true;
                    yield return Shot("35-volley-dog-jump.png");
                }
                if (!shotDog && st.StartsWith("rally") && st.Contains("last dog") && Now - vt0 > 3)
                {
                    shotDog = true;
                    yield return Shot("35-volley-dog-hit.png");
                }
                if (!shotRally && st.StartsWith("rally") && st.Contains("last me") && game.smokeTestVolleyBall() > Volleyball.CZ + 1.5 && Now - vt0 > 6)
                {
                    shotRally = true;
                    yield return Shot("35-volley-rally.png");
                }
                if (!shotPoint && st.StartsWith("dead") && !was.StartsWith("dead"))
                {
                    shotPoint = true;
                    yield return Wait(0.3f);
                    yield return Shot("35-volley-point.png");
                }
                if (!shotRing && st.StartsWith("rally") && st.Contains("last dog") && game.smokeTestVolleyRing() && game.smokeTestVolleyBall() < Volleyball.CZ)
                {
                    shotRing = true;
                    yield return Shot("35-volley-ring.png");
                }
                if (!shotDogPoint && st.StartsWith("dead") && !was.StartsWith("dead") && st.Contains("Biscuit's point"))
                {
                    shotDogPoint = true;
                    yield return Wait(0.3f);
                    yield return Shot("35-volley-dog-point.png");
                }
                if (st.StartsWith("dead") && !was.StartsWith("dead")) Debug.Log("[AutoShot] point: " + st);
                // what a frame costs in the game, from behind the figure, over a few rallies
                if (!measured && st.StartsWith("rally") && Now - vt0 > 30)
                {
                    measured = true;
                    yield return Measure("volleyball rally", 8);
                }
                was = st;
                if (Now - lastLog > 2.5f)
                {
                    lastLog = Now;
                    Debug.Log($"[AutoShot] volley at {Now - vt0:0.0}s: " + st);
                }
                yield return Wait(0.05f);
            }
            game.smokeTestVolley("auto:0");
            yield return Wait(0.8f);
            Debug.Log("[AutoShot] game over: " + game.smokeTestVolley());
            yield return Shot("35-volley-over.png");
            // and off: the dog heads home through the gap in the nets
            game.smokeTestVolley("leave");
            game.smokeTestLook(Math.PI / 2, -0.05);
            yield return Wait(2.5f);
            Debug.Log("[AutoShot] left the court: " + game.smokeTestVolley() + "; " + game.smokeTestWhere());
            yield return Shot("35-volley-leave.png");
        }

        // -autoshot-brush: the cleaning bench at each cleaning tier; each tier has its own brush
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-autoshot-brush") >= 0)
        {
            for (int tier = 1; tier <= 3; tier++)
            {
                game.smokeTestBrushTier(tier);
                yield return Wait(1.6f);
                yield return Shot($"11-brush-tier{tier}.png");
                game.smokeTestCrust(null);
                yield return Wait(0.8f);
            }
        }

        // -autoshot-bath: Instant Clean puts the find through the camp's ultrasonic bath: the bath comes up, the find goes
        // in, it hums and fizzes, and the find comes out clean
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-autoshot-bath") >= 0)
        {
            game.smokeTestBrushTier(3);
            yield return Wait(1.6f);
            game.smokeTestInstantClean();
            float[] at = { 0.6f, 1.2f, 2.0f, 3.1f, 3.6f };
            float was = 0;
            for (int i = 0; i < at.Length; i++)
            {
                yield return Wait(at[i] - was);
                was = at[i];
                Debug.Log($"[AutoShot] bath at {at[i]:0.0}s: {game.smokeTestBath()}");
                yield return Shot($"11-bath-{i + 1}.png");
            }
            yield return Wait(1.0f);
            Debug.Log($"[AutoShot] bath done: {game.smokeTestBath()}");
            yield return Shot("11-bath-done.png");
        }

        // -autoshot-mail: three letters arrive; the HUD counts them, and the count goes down as each letter is opened
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-autoshot-mail") >= 0)
        {
            game.smokeTestLettersArrive(3);
            yield return Wait(0.6f);
            Debug.Log($"[AutoShot] mail: {game.smokeTestUnreadLetters} unread after arriving");
            yield return Shot("10-mail-hud-3.png");
            game.smokeTestMail(0);
            yield return Wait(0.8f);
            Debug.Log($"[AutoShot] mail: {game.smokeTestUnreadLetters} unread with the first letter open");
            yield return Shot("10-mail-open-1.png");
            game.smokeTestMail(1);
            yield return Wait(0.6f);
            Debug.Log($"[AutoShot] mail: {game.smokeTestUnreadLetters} unread after turning to the second");
            game.smokeTestMail(-1);
            yield return Wait(0.6f);
            Debug.Log($"[AutoShot] mail: {game.smokeTestUnreadLetters} unread after closing the post");
            yield return Shot("10-mail-hud-1.png");
            game.smokeTestMail(0);
            yield return Wait(0.6f);
            game.smokeTestMail(-1);
            yield return Wait(0.6f);
            Debug.Log($"[AutoShot] mail: {game.smokeTestUnreadLetters} unread after reopening the post");
            yield return Shot("10-mail-hud-0.png");
        }

        // -autoshot-post: looking at the camp's post box, at its stick and at the box on top: both must offer the post
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-autoshot-post") >= 0)
        {
            foreach (var dist in new[] { 2.0, 1.2 })
                foreach (var (part, y) in new[] { ("stick", 0.7), ("box", 1.43), ("roof", 1.6) })
                {
                    game.smokeTestPostAim(y, dist);
                    yield return Wait(0.4f);
                    game.smokeTestPostAim(y, dist);
                    yield return Wait(0.4f);
                    Debug.Log($"[AutoShot] {dist:0.0} m: " + game.smokeTestPostAim(y, dist));
                    yield return Wait(0.2f);
                    yield return Shot($"9-post-{part}-{dist:0.0}m.png");
                }
        }

        // -autoshot-binoc: the binoculars held in the hands (the hands ignore the field of view, so one shot shows them)
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-autoshot-binoc") >= 0)
        {
            game.smokeTestHoldBinoculars(true);
            yield return Wait(1.5f);
            yield return Shot("8-binoculars-in-hand.png");
            game.smokeTestHoldBinoculars(false);
            yield return Wait(0.5f);
        }

        // -autoshot-settings: the settings screen, then the same view at the narrowest, the usual and the widest field of view
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-autoshot-settings") >= 0)
        {
            game.smokeTestSettings(true);
            yield return Wait(1.5f);
            yield return Shot("6-settings.png");
            game.smokeTestSettings(false);
            Debug.Log("[AutoShot] invert look: " + game.smokeTestInvert());
            foreach (var fov in new[] { 40.0, 50.0, 70.0 })
            {
                game.smokeTestFov(fov);
                yield return Wait(1.5f);
                yield return Shot($"6-fov-{fov:0}.png");
            }
            game.smokeTestFov(50);
        }

        // -autoshot-photo-alt: the camera under the sea and in the room under the dunes
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-autoshot-photo-alt") >= 0)
        {
            foreach (var place in new[] { "dive", "underground" })
            {
                game.smokeTestGo(place);
                yield return Wait(3);
                yield return Shot($"5-{place}-1-arrived.png");
                game.smokeTestAltCamera(true);
                yield return Wait(0.3f);
                game.smokeTestLowerCamera();
                yield return Wait(1.2f);
                yield return Shot($"5-{place}-2-camera-in-hand.png");
                game.smokeTestAltCamera(false);
                game.smokeTestAltCamera(true);
                yield return Wait(1.2f);
                yield return Shot($"5-{place}-3-viewfinder.png");
                int had = game.smokeTestPhotoCount;
                game.smokeTestTakePhoto();
                yield return Wait(1.2f);
                Debug.Log($"[AutoShot] {place}: photos {had} -> {game.smokeTestPhotoCount}, copied to {game.smokeTestExportPhoto() ?? "(failed)"}");
                // under the dunes the camera only comes down from the eye (it is never put away); underground the picture
                // shows it lowered, with the hint along the bottom
                if (place == "underground") game.smokeTestLowerCamera();
                else game.smokeTestAltCamera(false);
                yield return Wait(1);
                yield return Shot($"5-{place}-4-put-away.png");
                if (place == "underground") Debug.Log("[AutoShot] underground hint with the camera lowered: " + game.smokeTestHint() + (game.smokeTestHint().Contains("puts it away") ? " FAILED" : " ok"));
                if (place == "underground")
                {
                    // the hint never offers to put the camera away down here, and the ladder stops below the shaft's rim
                    yield return Wait(0.5f);
                    game.smokeTestLadderTop();
                    yield return Wait(1.5f);
                    string top = game.smokeTestLadderTop();
                    Debug.Log("[AutoShot] underground ladder top: " + top + (top.Contains("puts it away") ? " FAILED (put-away hint)" : "") + (top.Contains("Climb out") ? "" : " FAILED (no way out)"));
                    yield return Shot("5-underground-5-ladder-top.png");
                }
                game.smokeTestGo("out");
                yield return Wait(3);
                Debug.Log($"[AutoShot] back from {place}: {game.smokeTestWhere()}");
            }
            yield return Shot("5-back-on-the-beach.png");
        }

        // three.js yaw: 0 looks toward -z (the camp), PI toward +z (the sea)
        game.smokeTestLook(Math.PI, -0.05);
        yield return Wait(3);
        yield return Measure("sea");
        yield return Shot("3-sea.png");

        Quit(0);
    }

    /// <summary>What this run is on and with which graphics settings, so a log line can be read without knowing the machine.</summary>
    private static string Context()
    {
        var a = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline as UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset;
        string urp = a == null ? "no URP asset"
            : $"render scale {a.renderScale:0.00}, MSAA {a.msaaSampleCount}x, SMAA {NativeRender.UrpSettings.EdgeSmoothing?.ToString() ?? "off"}, shadows {a.mainLightShadowmapResolution} px / {a.shadowCascadeCount} cascade(s) / {a.shadowDistance:0} m, soft {NativeRender.UrpSettings.SoftShadowQualityName()}";
        var g = GameHost.Instance?.game;
        return $"{Platform.Describe()}; quality {g?.settings?.quality}; {urp}; UI ratio {Page.PixelRatio:0.000}, OS ratio {Page.OsRatio:0.00}; " +
               $"scripting {(IsIl2Cpp() ? "IL2CPP" : "Mono")}, development build {Debug.isDebugBuild}";
    }

    private static bool IsIl2Cpp()
    {
#if ENABLE_IL2CPP
        return true;
#else
        return false;
#endif
    }

    private static IEnumerator Wait(float seconds)
    {
        float end = Now + seconds;
        while (Now < end) yield return null;
    }

    /// <summary>
    /// What the game holds in memory now: Unity's totals, the managed heap, the graphics driver, and the largest textures,
    /// meshes and sounds (their sizes are known in development builds only). For the perf tour; on the Deck the CPU and the
    /// GPU share its 16 GB.
    /// </summary>
    private static void MemoryReport(string label)
    {
        const double MB = 1024.0 * 1024.0;
        string Top<T>(int n) where T : UnityEngine.Object
        {
            var all = Resources.FindObjectsOfTypeAll<T>();
            long sum = 0;
            var sized = new System.Collections.Generic.List<(string name, long bytes)>(all.Length);
            foreach (var o in all)
            {
                long b = UnityEngine.Profiling.Profiler.GetRuntimeMemorySizeLong(o);
                sum += b;
                string name = string.IsNullOrEmpty(o.name) ? "(unnamed)" : o.name;
                if (o is Texture t) name += $" {t.width}x{t.height}";
                sized.Add((name, b));
            }
            sized.Sort((a, b) => b.bytes.CompareTo(a.bytes));
            return $"{typeof(T).Name} {all.Length} = {sum / MB:0.0} MB; largest: " +
                   string.Join(", ", sized.Take(n).Select(x => $"{x.name} {x.bytes / MB:0.0}"));
        }
        Debug.Log($"[AutoShot] {label}: Unity used {UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong() / MB:0} MB " +
                  $"(reserved {UnityEngine.Profiling.Profiler.GetTotalReservedMemoryLong() / MB:0}), managed heap " +
                  $"{UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong() / MB:0} of {UnityEngine.Profiling.Profiler.GetMonoHeapSizeLong() / MB:0} MB, " +
                  $"graphics driver {UnityEngine.Profiling.Profiler.GetAllocatedMemoryForGraphicsDriver() / MB:0} MB, " +
                  $"textures {Texture.totalTextureMemory / MB:0} MB; GameObjects {Resources.FindObjectsOfTypeAll<GameObject>().Length}");
        Debug.Log($"[AutoShot] {label}, textures: {Top<Texture2D>(12)}");
        Debug.Log($"[AutoShot] {label}, render textures: {Top<RenderTexture>(8)}");
        Debug.Log($"[AutoShot] {label}, meshes: {Top<Mesh>(10)}");
        Debug.Log($"[AutoShot] {label}, sounds: {Top<AudioClip>(6)}");
        Debug.Log($"[AutoShot] {label}, materials: {Resources.FindObjectsOfTypeAll<Material>().Length}, shaders: {Resources.FindObjectsOfTypeAll<Shader>().Length}");
    }

    /// <summary>
    /// Times each of Unity's own steps of a frame (test runs only, from the first Measure on): which of them a hitch
    /// outside the game's own code was spent in. A marker runs before every step of the player loop; the time from one
    /// marker to the next is the step's.
    /// </summary>
    private static class LoopProbe
    {
        private static readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
        private static double mark;
        private static string running;
        private static bool installed;
        /// <summary>the frame going on, and the last whole one, by step (ms)</summary>
        private static System.Collections.Generic.Dictionary<string, double> now = new System.Collections.Generic.Dictionary<string, double>(),
            last = new System.Collections.Generic.Dictionary<string, double>();
        public static System.Collections.Generic.Dictionary<string, double> Last => last;

        public static void Install()
        {
            if (installed) return;
            installed = true;
            var loop = UnityEngine.LowLevel.PlayerLoop.GetCurrentPlayerLoop();
            var phases = loop.subSystemList;
            for (int p = 0; p < phases.Length; p++)
            {
                var subs = phases[p].subSystemList;
                if (subs == null || subs.Length == 0) continue;
                var list = new System.Collections.Generic.List<UnityEngine.LowLevel.PlayerLoopSystem>(subs.Length * 2);
                for (int i = 0; i < subs.Length; i++)
                {
                    string name = $"{phases[p].type?.Name}.{subs[i].type?.Name}";
                    UnityEngine.LowLevel.PlayerLoopSystem.UpdateFunction probe = list.Count == 0 && p == 0 ? () => FrameStart(name) : () => Enter(name);
                    list.Add(new UnityEngine.LowLevel.PlayerLoopSystem { type = typeof(LoopProbe), updateDelegate = probe });
                    list.Add(subs[i]);
                }
                phases[p].subSystemList = list.ToArray();
            }
            loop.subSystemList = phases;
            UnityEngine.LowLevel.PlayerLoop.SetPlayerLoop(loop);
        }

        private static void Enter(string name)
        {
            double t = clock.Elapsed.TotalMilliseconds;
            if (running != null)
            {
                now.TryGetValue(running, out var was);
                now[running] = was + t - mark;
            }
            running = name;
            mark = t;
        }

        private static void FrameStart(string name)
        {
            // the step running last (to the end of the frame, its wait for the screen included) closes the frame
            Enter(name);
            (last, now) = (now, last);
            // (cleared, it keeps its room: no garbage from the watching itself)
            now.Clear();
        }
    }

    private static IEnumerator Measure(string label, float seconds = 3, int parts = 14)
    {
        LoopProbe.Install();
        var loopWorst = new System.Collections.Generic.Dictionary<string, double>();
        int frames = 0, timed = 0;
        float start = Now, worst = 0;
        double mainMs = 0, renderMs = 0, gpuMs = 0;
        // the most any one frame took on each (which of them a hitch was spent on)
        double mainMax = 0, renderMax = 0, gpuMax = 0;
        var ft = new FrameTiming[1];
        NativeRender.FrameStats.Reset();
        // the memory the frame threw away (the garbage collector's work later), and how uneven the frames were: a frame
        // longer than a screen refresh misses it, which with VSync on costs a whole refresh
        var gcRec = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Memory, "GC Allocated In Frame");
        double gcSum = 0;
        bool gcValid = false;
        int gc0 = GC.CollectionCount(0);
        long allocLast = NativeRender.FrameStats.Allocated(), allocBytes = 0;
        var times = new System.Collections.Generic.List<float>(4096);
        double refreshMs = 1000.0 / Math.Max(30, Screen.currentResolution.refreshRateRatio.value);
        // what the slowest frame spent its time on: the named parts' time in it and in the frame before (a frame's length is
        // known only once the next one starts), the game's whole tick in those two frames, and the collections in them. The
        // dictionaries are kept, so the watching itself makes no garbage once every part has been seen.
        var secNow = new System.Collections.Generic.Dictionary<string, double>();
        var secPrev = new System.Collections.Generic.Dictionary<string, double>();
        var secLast = new System.Collections.Generic.Dictionary<string, double>();
        var secWorst = new System.Collections.Generic.Dictionary<string, double>();
        double tickPrev = NativeRender.FrameStats.tickMs, tickLast = 0, tickWorst = 0;
        int gcPrev = GC.CollectionCount(0), gcLast = 0, gcWorst = 0;
        while (Now - start < seconds)
        {
            yield return null;
            frames++;
            long allocNow = NativeRender.FrameStats.Allocated();
            if (allocNow > allocLast) allocBytes += allocNow - allocLast;
            allocLast = allocNow;
            NativeRender.FrameStats.CopySections(secNow);
            double tickNow = NativeRender.FrameStats.tickMs;
            int gcNow = GC.CollectionCount(0);
            if (Time.unscaledDeltaTime > worst)
            {
                secWorst.Clear();
                foreach (var kv in secNow)
                {
                    secPrev.TryGetValue(kv.Key, out var was);
                    secLast.TryGetValue(kv.Key, out var before);
                    secWorst[kv.Key] = kv.Value - was + before;
                }
                tickWorst = tickNow - tickPrev + tickLast;
                gcWorst = gcNow - gcPrev + gcLast;
                // Unity's steps in the last whole frame (the one this delta time mostly measured)
                loopWorst.Clear();
                foreach (var kv in LoopProbe.Last) loopWorst[kv.Key] = kv.Value;
            }
            foreach (var kv in secNow)
            {
                secPrev.TryGetValue(kv.Key, out var was);
                secLast[kv.Key] = kv.Value - was;
            }
            foreach (var kv in secNow) secPrev[kv.Key] = kv.Value;
            tickLast = tickNow - tickPrev;
            tickPrev = tickNow;
            gcLast = gcNow - gcPrev;
            gcPrev = gcNow;
            worst = Mathf.Max(worst, Time.unscaledDeltaTime);
            times.Add(Time.unscaledDeltaTime * 1000f);
            gcValid |= gcRec.Valid && gcRec.Count > 0;
            gcSum += gcRec.LastValue;
            // where Unity's frame went: the main thread, the render thread, the GPU (needs Frame Timing Stats, see ProjectSetup)
            FrameTimingManager.CaptureFrameTimings();
            if (FrameTimingManager.GetLatestTimings(1, ft) > 0)
            {
                timed++;
                // (Unity's wait for the screen can be counted past the frame's own end, which made this sum negative)
                double mainNow = Math.Max(0, ft[0].cpuMainThreadFrameTime - ft[0].cpuMainThreadPresentWaitTime);
                mainMs += mainNow;
                renderMs += ft[0].cpuRenderThreadFrameTime;
                gpuMs += ft[0].gpuFrameTime;
                mainMax = Math.Max(mainMax, mainNow);
                renderMax = Math.Max(renderMax, ft[0].cpuRenderThreadFrameTime);
                gpuMax = Math.Max(gpuMax, ft[0].gpuFrameTime);
            }
        }
        float secs = Now - start;
        int n = Math.Max(1, timed);
        Debug.Log($"[AutoShot] {label}: {frames / secs:0.0} fps average, slowest frame {worst * 1000:0} ms; " +
                  $"Unity main thread {mainMs / n:0.00} ms, render thread {renderMs / n:0.00} ms, GPU {gpuMs / n:0.00} ms; " +
                  NativeRender.FrameStats.Report());
        Debug.Log($"[AutoShot] {label} slowest parts (ms/frame): {NativeRender.FrameStats.SectionReport()}");
        Debug.Log($"[AutoShot] {label} slowest frame {worst * 1000:0} ms: game tick {tickWorst:0.0} ms in it and the frame before, " +
                  $"{gcWorst} collections; the most a frame took (Unity's frame timing): main thread {mainMax:0.0} ms, " +
                  $"render thread {renderMax:0.0} ms, GPU {gpuMax:0.0} ms; its parts (ms): " +
                  string.Join(", ", secWorst.Where(kv => kv.Value >= 0.05).OrderByDescending(kv => kv.Value).Take(8).Select(kv => $"{kv.Key} {kv.Value:0.0}")));
        // the garbage the main thread made, by .NET's own count (in any build), and which parts made it
        Debug.Log($"[AutoShot] {label} slowest frame's Unity steps (ms): " +
                  string.Join(", ", loopWorst.Where(kv => kv.Value >= 0.3).OrderByDescending(kv => kv.Value).Take(8).Select(kv => $"{kv.Key} {kv.Value:0.0}")));
        Debug.Log($"[AutoShot] {label} garbage: {(allocBytes > 0 ? $"{allocBytes / Math.Max(1, frames)} bytes/frame on the main thread" : "not counted by this runtime")}; by part (bytes/frame): {NativeRender.FrameStats.GarbageReport(parts)}");
        times.Sort();
        int fr = Math.Max(1, frames);
        float P(double q) => times.Count > 0 ? times[Math.Min(times.Count - 1, (int)(q * times.Count))] : 0;
        int late = 0;
        foreach (var t in times) if (t > refreshMs * 1.5) late++;
        Debug.Log($"[AutoShot] {label} pacing: frame ms median {P(0.5):0.00}, 90% {P(0.9):0.00}, 99% {P(0.99):0.00}; {late} of {times.Count} frames took over 1.5 refreshes ({refreshMs:0.00} ms); " +
                  // Unity records the garbage a frame makes only in development players: in a release build the collection count is the signal
                  $"garbage {(gcValid ? $"{gcSum / fr / 1024:0.0} KB/frame" : "not recorded in this build")}, {GC.CollectionCount(0) - gc0} collections; vsync {QualitySettings.vSyncCount}, target fps {Application.targetFrameRate}");
        gcRec.Dispose();
    }

    /// <summary>
    /// The frame drawn right after a reload is asked for stays on screen while the new world is built (about a second):
    /// the old world must still look itself in it, not magenta (materials destroyed before the old scene went).
    /// </summary>
    private IEnumerator ReloadFrameCheck()
    {
        yield return new WaitForEndOfFrame();
        var tex = ScreenCapture.CaptureScreenshotAsTexture();
        var px = tex.GetPixels32();
        int pink = 0;
        foreach (var c in px) if (c.r > 200 && c.g < 60 && c.b > 200) pink++;
        Destroy(tex);
        double share = px.Length > 0 ? 100.0 * pink / px.Length : 0;
        Debug.Log($"[AutoShot] reload frame: {pink} magenta pixels ({share:0.00}%) " + (share < 0.5 ? "ok" : "FAILED"));
    }

    private IEnumerator Shot(string name)
    {
        yield return new WaitForEndOfFrame();
        var path = Path.Combine(dir, name);
        ScreenCapture.CaptureScreenshot(path);
        if (dumpScenes)
        {
            try { SceneDump.Write(Path.ChangeExtension(path, ".scene.json")); }
            catch (Exception e) { Debug.LogWarning($"[AutoShot] scene dump for {name} failed: {e.Message}"); }
        }
        yield return null;
        yield return null;
        Debug.Log($"[AutoShot] saved {path}");
    }

    private static void Quit(int code)
    {
        Debug.Log("[AutoShot] done");
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit(code);
#endif
    }
}
