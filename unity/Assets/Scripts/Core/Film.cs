using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using UnityEngine;

/// <summary>
/// -autoshot-film &lt;scene&gt;[,&lt;scene&gt;...]: the game plays itself in front of the recorder (Core/FilmRecorder.cs), for
/// the gameplay videos and photographs kept in the project's `media` folder (unity/Tools/Media/capture.ps1 runs it).
///   Tidefinder.exe -autoshot &lt;work folder&gt; -autoshot-fixedstep -autoshot-film treasure -film-out &lt;media folder&gt;
/// Each scene is a stretch of play written out step by step (Film.Scenes.cs): the director walks, looks and uses the tools
/// through the same handlers the keyboard and the mouse use, so what is filmed is the game as a player sees it, HUD and
/// all. A clip is one take from start to stop, the whole window at its own size: nothing is cropped, cut or scaled.
/// Videos go to `&lt;media&gt;/videos/&lt;scene&gt;.mp4`, photographs to `&lt;media&gt;/photos/&lt;name&gt;.png`.
/// The run is its own new game in the work folder's saves, like every -autoshot run, and it never takes the real mouse
/// (Page.PretendLock), so the PC can be used while a film is made.
/// </summary>
internal partial class Film
{
    internal static bool Requested => Array.IndexOf(Environment.GetCommandLineArgs(), "-autoshot-film") >= 0;

    private readonly MonoBehaviour host;
    private readonly string videos, photos;
    private readonly string[] scenes;
    private Game game => GameHost.Instance != null ? GameHost.Instance.game : null;
    private InputManager input => game.input;

    /// <summary>Before the first scene loads: the recorder takes the sound, and the mouse capture is only pretended.</summary>
    internal static void Setup(string dir)
    {
        Page.PretendLock = true;
        FilmRecorder.Setup(Environment.GetCommandLineArgs(), Path.Combine(dir, "film"));
    }

    /// <summary>Every frame of a film run, from the first: hands the finished frame to the recorder.</summary>
    internal static IEnumerator Frames()
    {
        var end = new WaitForEndOfFrame();
        while (true)
        {
            yield return end;
            FilmRecorder.EndOfFrame();
        }
    }

    internal Film(MonoBehaviour host, string dir)
    {
        this.host = host;
        var args = Environment.GetCommandLineArgs();
        int i = Array.IndexOf(args, "-autoshot-film");
        scenes = i >= 0 && i + 1 < args.Length && !args[i + 1].StartsWith("-") ? args[i + 1].Split(',') : new[] { "list" };
        int o = Array.IndexOf(args, "-film-out");
        string media = o >= 0 && o + 1 < args.Length ? args[o + 1] : Path.Combine(dir, "media");
        videos = Path.Combine(media, "videos");
        photos = Path.Combine(media, "photos");
    }

    /// <summary>Plays the scenes asked for, one after another.</summary>
    internal IEnumerator Run()
    {
        var all = Scenes();
        host.StartCoroutine(Ticker());
        foreach (string name in scenes)
        {
            if (!all.TryGetValue(name, out var scene))
            {
                Debug.Log($"[Film] scenes: {string.Join(", ", all.Keys)}");
                if (name != "list") Debug.LogError($"[Film] there is no scene called {name}");
                continue;
            }
            Debug.Log($"[Film] scene: {name}");
            yield return scene();
            if (FilmRecorder.Recording) Cut();
            LetGo();
            Debug.Log($"[Film] scene {name} done");
        }
    }

    // ---------------------------------------------------------------- the camera

    /// <summary>Starts a clip.</summary>
    private IEnumerator Roll(string name)
    {
        FilmRecorder.Begin(Path.Combine(videos, name + ".mp4"));
        yield return null;
    }

    /// <summary>Ends the clip.</summary>
    private void Cut() => FilmRecorder.End();

    /// <summary>A photograph of the frame on screen now.</summary>
    private IEnumerator Photo(string name)
    {
        FilmRecorder.Photo(Path.Combine(photos, name + ".png"));
        yield return null;
        yield return null;
    }

    /// <summary>Shows or hides the whole HUD, for a picture of the world alone.</summary>
    private static void Hud(bool show)
    {
        var ui = UiRoot.Root;
        if (ui != null) ui.style.display = show ? UnityEngine.UIElements.DisplayStyle.Flex : UnityEngine.UIElements.DisplayStyle.None;
    }

    // ---------------------------------------------------------------- time

    private static double Now => TestClock.Seconds;

    private static IEnumerator Wait(double seconds)
    {
        double end = Now + seconds;
        while (Now < end) yield return null;
    }

    /// <summary>Waits until something is so, or `timeout` seconds have gone by.</summary>
    private static IEnumerator Until(Func<bool> done, double timeout)
    {
        double end = Now + timeout;
        while (!done() && Now < end) yield return null;
    }

    // ---------------------------------------------------------------- the keys and the mouse

    private void Hold(string code) => input.held.Add(code);
    private void Release(string code) => input.held.Remove(code);

    /// <summary>Holds a key down or lets it go.</summary>
    private void Set(string code, bool down)
    {
        if (down) input.held.Add(code);
        else input.held.Remove(code);
    }

    /// <summary>A key press, as the keyboard gives it.</summary>
    private void Press(string code) => input.handlers.onKey?.Invoke(Controls.Bound(code));

    private static int Bit(int button) => button == 0 ? 1 : button == 2 ? 2 : 4;

    private void MouseDown(int button = 0)
    {
        input.buttons |= Bit(button);
        input.handlers.onPointerDown?.Invoke(button);
    }

    /// <summary>Lets the button go; `click` says whether that makes a click (a button held for long does not).</summary>
    private void MouseUp(int button = 0, bool click = true)
    {
        input.buttons &= ~Bit(button);
        input.handlers.onPointerUp?.Invoke(button, false);
        if (click) input.handlers.onClick?.Invoke(button);
    }

    private IEnumerator Click(int button = 0, double hold = 0.07)
    {
        MouseDown(button);
        yield return Wait(hold);
        MouseUp(button);
    }

    /// <summary>Lets go of every key and button, and of the view.</summary>
    private void LetGo()
    {
        var g = game;
        if (g == null) return;
        g.input.held.Clear();
        g.input.buttons = 0;
        looking = false;
        follow = null;
        sweepAmp = 0;
        rideLook = null;
    }

    // ---------------------------------------------------------------- looking

    /// <summary>radians of look for a pixel of mouse (Game.Input.cs)</summary>
    private const double MOUSE = 0.0022;

    private bool looking;
    private double aimYaw, aimPitch, yawVel, pitchVel, lookSmooth = 0.3;
    /// <summary>at the wheel: how far round the vehicle the look is held (null: left alone), how far up, and how gently</summary>
    private double? rideLook;
    private double ridePitch, rideSmooth = 0.6;
    private Func<THREE.Vector3> follow;
    private double sweepAmp, sweepRate, sweepPhase, sweepNow;

    private static double Wrap(double a) => Math.Atan2(Math.Sin(a), Math.Cos(a));

    /// <summary>Critically damped approach (as Mathf.SmoothDamp): the way a hand brings the mouse to rest on something.</summary>
    private static double Damp(double cur, double target, ref double vel, double smooth, double dt)
    {
        smooth = Math.Max(1e-4, smooth);
        double omega = 2 / smooth, x = omega * dt, exp = 1 / (1 + x + 0.48 * x * x + 0.235 * x * x * x);
        double change = cur - target;
        double temp = (vel + omega * change) * dt;
        vel = (vel - omega * temp) * exp;
        return target + (change + temp) * exp;
    }

    /// <summary>The yaw and pitch that look from the eye at a point.</summary>
    private (double yaw, double pitch) AnglesTo(double x, double y, double z)
    {
        var eye = game.filmEye;
        double dx = x - eye.x, dz = z - eye.z;
        return (Math.Atan2(-dx, -dz), Math.Atan2(y - eye.y, Math.Max(0.05, Math.Sqrt(dx * dx + dz * dz))));
    }

    /// <summary>Turns the view to this yaw and pitch, easing in and out over about `smooth` seconds.</summary>
    private void LookTo(double yaw, double pitch, double smooth = 0.3)
    {
        looking = true;
        follow = null;
        aimYaw = yaw;
        aimPitch = pitch;
        lookSmooth = smooth;
    }

    /// <summary>Turns the view to a point in the world.</summary>
    private void LookAt(double x, double y, double z, double smooth = 0.3)
    {
        var a = AnglesTo(x, y, z);
        LookTo(a.yaw, a.pitch, smooth);
    }

    /// <summary>Turns the view to a spot on the ground.</summary>
    private void LookAtGround(double x, double z, double smooth = 0.3) => LookAt(x, game.filmGround(x, z), z, smooth);

    /// <summary>Keeps the view on something that moves.</summary>
    private void Follow(Func<THREE.Vector3> point, double smooth = 0.25)
    {
        looking = true;
        follow = point;
        lookSmooth = smooth;
    }

    /// <summary>Swings the view from side to side around where it is aimed, as the detector is swept (0 stops it).</summary>
    private void Sweep(double amp, double rate = 0.75)
    {
        sweepAmp = amp;
        sweepRate = rate;
    }

    private bool Aimed(double tol = 0.03) =>
        Math.Abs(Wrap(aimYaw - game.filmYaw)) < tol && Math.Abs(aimPitch - game.filmPitch) < tol;

    private IEnumerator Turn(double yaw, double pitch, double smooth = 0.3)
    {
        LookTo(yaw, pitch, smooth);
        yield return Until(() => Aimed(0.02), 5);
    }

    private IEnumerator TurnTo(double x, double y, double z, double smooth = 0.3)
    {
        LookAt(x, y, z, smooth);
        yield return Until(() => Aimed(0.02), 5);
    }

    private IEnumerator Ticker()
    {
        while (true)
        {
            Tick();
            yield return null;
        }
    }

    /// <summary>Once a frame: the view eases towards where the director is looking.</summary>
    private void Tick()
    {
        var g = game;
        if (g == null || !g.loaded) return;
        double dt = TestClock.STEP;
        if (g.filmVehicle != null)
        {
            // at the wheel the mouse turns the look round the vehicle; left alone, the game brings it back behind
            if (rideLook.HasValue)
            {
                double o = g.filmLookOffset, p = g.filmPitch;
                double no = Damp(o, rideLook.Value, ref yawVel, rideSmooth, dt), np = Damp(p, ridePitch, ref pitchVel, rideSmooth, dt);
                g.input.handlers.onPointerMove?.Invoke(-(no - o) / MOUSE, -(np - p) / MOUSE, 0);
            }
            return;
        }
        if (!looking) return;
        if (follow != null)
        {
            var p = follow();
            if (p != null)
            {
                var a = AnglesTo(p.x, p.y, p.z);
                aimYaw = a.yaw;
                aimPitch = a.pitch;
            }
        }
        // the sweep eases in and out with its size, so starting and stopping it never jerks the view
        sweepNow += (sweepAmp - sweepNow) * Math.Min(1, dt * 3);
        sweepPhase += dt * sweepRate * Math.PI * 2;
        double side = sweepNow * Math.Sin(sweepPhase);
        double yaw = g.filmYaw, pitch = g.filmPitch;
        yaw = Damp(yaw, yaw + Wrap(aimYaw + side - yaw), ref yawVel, lookSmooth, dt);
        pitch = Damp(pitch, aimPitch, ref pitchVel, lookSmooth, dt);
        g.smokeTestLook(yaw, pitch);
    }

    // ---------------------------------------------------------------- walking

    /// <summary>
    /// Walks to a spot: turns towards it, then holds W (and Shift to run), steering on the way. `pitch` is where the eyes
    /// rest meanwhile. Stops within `stop` metres.
    /// </summary>
    private IEnumerator WalkTo(double x, double z, bool run = false, double stop = 0.4, double pitch = -0.08, double timeout = 90)
    {
        double end = Now + timeout;
        bool walking = false;
        // the palms, boulders and the rest that stand in the way are walked round (not the ones the spot itself is beside)
        const double BODY = 0.45;
        var solids = game.filmSolids().Where(s => Math.Sqrt(Math.Pow(s.x - x, 2) + Math.Pow(s.z - z, 2)) > s.r + BODY + 0.15).ToList();
        double markX = game.filmX, markZ = game.filmZ, markT = Now, stepAside = 0;
        string side = null;
        while (Now < end)
        {
            double dx = x - game.filmX, dz = z - game.filmZ, d = Math.Sqrt(dx * dx + dz * dz);
            if (d < stop) break;
            double yaw = ClearWay(game.filmX, game.filmZ, Math.Atan2(-dx, -dz), Math.Min(d, 3.5), solids, BODY);
            // close in, the way to the spot swings round fast: the view follows it more tightly
            LookTo(yaw, pitch, d < 2 ? 0.12 : 0.3);
            bool facing = Math.Abs(Wrap(yaw - game.filmYaw)) < (walking ? 0.9 : 0.35);
            if (facing != walking)
            {
                walking = facing;
                if (walking)
                {
                    Hold("KeyW");
                    if (run) Hold("ShiftLeft");
                }
                else
                {
                    Release("KeyW");
                    Release("ShiftLeft");
                }
                markT = Now;
            }
            // held up by something all the same (a thing no list knows of): a step to the side, as anyone would take
            if (side != null && Now > stepAside)
            {
                Release(side);
                side = null;
                markX = game.filmX;
                markZ = game.filmZ;
                markT = Now;
            }
            if (walking && side == null && Now - markT > 1.2)
            {
                if (Math.Sqrt(Math.Pow(game.filmX - markX, 2) + Math.Pow(game.filmZ - markZ, 2)) < 0.35)
                {
                    side = Wrap(Math.Atan2(-dx, -dz) - game.filmYaw) > 0 ? "KeyA" : "KeyD";
                    Hold(side);
                    stepAside = Now + 0.9;
                }
                markX = game.filmX;
                markZ = game.filmZ;
                markT = Now;
            }
            yield return null;
        }
        if (side != null) Release(side);
        Release("KeyW");
        Release("ShiftLeft");
    }

    // ---------------------------------------------------------------- driving

    /// <summary>Where the cart or the boat is, where it points and how fast it goes.</summary>
    private (double x, double z, double heading, double speed) Ride => game.filmVehicle == "boat" ? game.filmBoat : game.filmCart;

    /// <summary>At the wheel: turns the look round the vehicle with the mouse (0 is from straight behind), or lets it go (null).</summary>
    private void RideLook(double? round, double up = 0, double smooth = 0.6)
    {
        rideLook = round;
        ridePitch = up;
        rideSmooth = smooth;
    }

    /// <summary>
    /// Drives the cart or the boat to a spot with the keys: W for the throttle (eased off above `cruise` metres a second and
    /// through a sharp turn), A and D for the wheel, round whatever stands in the way (`solids`). The throttle is left as
    /// it is at the end, for the next leg; Coast or Brake stops.
    /// </summary>
    private IEnumerator DriveTo(double x, double z, double stop = 4, double cruise = 99, double timeout = 60, List<(double x, double z, double r)> solids = null)
    {
        looking = false;
        double end = Now + timeout, was = Ride.heading;
        while (Now < end)
        {
            var v = Ride;
            double dx = x - v.x, dz = z - v.z, d = Math.Sqrt(dx * dx + dz * dz);
            if (d < stop) break;
            double want = Math.Atan2(-dx, -dz);
            if (solids != null) want = ClearWay(v.x, v.z, want, Math.Min(d, 13), solids);
            // the wheel: turned while the heading is off, and brought back a little early, as it keeps turning for a moment
            double rate = Wrap(v.heading - was) / TestClock.STEP;
            was = v.heading;
            double err = Wrap(want - v.heading) - rate * 0.22;
            Set("KeyA", err > 0.035);
            Set("KeyD", err < -0.035);
            Set("KeyW", v.speed < cruise && !(Math.Abs(err) > 0.8 && v.speed > 5));
            yield return null;
        }
        Release("KeyA");
        Release("KeyD");
    }

    /// <summary>Foot off the throttle and on the brake until the vehicle stands.</summary>
    private IEnumerator Brake()
    {
        Release("KeyW");
        Release("KeyA");
        Release("KeyD");
        Hold("Space");
        yield return Until(() => Math.Abs(Ride.speed) < 0.3, 8);
        Release("Space");
    }

    /// <summary>The heading nearest to `want` along which the next `ahead` metres are clear of everything solid.</summary>
    private static double ClearWay(double x, double z, double want, double ahead, List<(double x, double z, double r)> solids, double half = 1.7)
    {
        for (int k = 0; k <= 13; k++)
        {
            for (int sgn = 1; sgn >= -1; sgn -= 2)
            {
                double h = want + sgn * k * 0.11;
                double fx = -Math.Sin(h), fz = -Math.Cos(h);
                bool clear = true;
                foreach (var s in solids)
                {
                    double rx = s.x - x, rz = s.z - z, along = rx * fx + rz * fz;
                    if (along < -0.5 || along > ahead + s.r) continue;
                    if (Math.Abs(rx * fz - rz * fx) < s.r + half)
                    {
                        clear = false;
                        break;
                    }
                }
                if (clear) return h;
                if (k == 0) break;
            }
        }
        return want;
    }

    // ---------------------------------------------------------------- swimming

    /// <summary>
    /// Under the sea: swims to a point (the dive goes the way the eyes look, so it is a look at the point and W held),
    /// faster with `fast` (Shift). Stops within `stop` metres.
    /// </summary>
    private IEnumerator SwimTo(double x, double y, double z, double stop = 1.5, bool fast = false, double smooth = 0.6, double timeout = 40)
    {
        double end = Now + timeout;
        Hold("KeyW");
        if (fast) Hold("ShiftLeft");
        while (Now < end)
        {
            var eye = game.filmEye;
            double dx = x - eye.x, dy = y - eye.y, dz = z - eye.z;
            if (Math.Sqrt(dx * dx + dy * dy + dz * dz) < stop) break;
            LookAt(x, y, z, smooth);
            yield return null;
        }
        Release("KeyW");
        Release("ShiftLeft");
    }
}
