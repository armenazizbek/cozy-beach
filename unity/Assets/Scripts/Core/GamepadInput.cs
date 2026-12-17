using System;
using System.Collections.Generic;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

// Port of src/core/GamepadInput.ts: the "standard" gamepad layout read from the Input System's Gamepad.

public class StickValue
{
    public double x, y;
}

/// <summary>Reads the first connected controller once per frame and turns it into presses, sticks and menu steps.</summary>
public class GamepadInput
{
    /// <summary>'a' | 'b' | 'x' | 'y' | 'lb' | 'rb' | 'lt' | 'rt' | 'back' | 'start' | 'l3' | 'r3' | 'up' | 'down' | 'left' | 'right'</summary>
    private static readonly string[] BUTTONS = { "a", "b", "x", "y", "lb", "rb", "lt", "rt", "back", "start", "l3", "r3", "up", "down", "left", "right" };

    private const double DEAD = 0.2;

    private static void dead(double x, double y, StickValue o)
    {
        double m = JS.Hypot(x, y);
        if (m < DEAD)
        {
            o.x = o.y = 0;
            return;
        }
        double k = Math.Min(1, (m - DEAD) / (1 - DEAD)) / m;
        o.x = x * k;
        o.y = y * k;
    }

    /// <summary>left stick: x right, y down (like the browser), dead zone already removed</summary>
    public readonly StickValue move = new StickValue();
    /// <summary>right stick</summary>
    public readonly StickValue look = new StickValue();
    public double lt = 0, rt = 0;
    public bool connected = false;
    public Action<string, bool> onButton;
    /// <summary>a menu step: d-pad or left stick, with key repeat</summary>
    public Action<string> onNav;
    /// <summary>any real input at all, so the game can switch its prompts to controller wording</summary>
    public Action onActivity;

    private readonly HashSet<string> held = new HashSet<string>();
    private string navDir;
    private double navT;

    // dual-motor controller vibration (Gamepad.SetMotorSpeeds)
    private Gamepad rumblePad;
    private float liveLow, liveHigh;
    private float previewLow, previewHigh;
    private double previewT;
    private float sentLow, sentHigh;
    private double rumbleHold;

    // short one-shot gameplay pulses (a scoop, a shot, a bump), layered over the continuous rumble and fading out on their own
    private struct Pulse
    {
        public float low, high;
        public double t, dur, decay;
    }
    private readonly Pulse[] pulses = new Pulse[6];
    private int pulseCount;

    public bool isDown(string b) => held.Contains(b);
    /// <summary>True while any button at all is held.</summary>
    public bool anyDown => held.Count > 0;
    /// <summary>The motor speeds currently commanded (preview while active, else live gameplay vibration).</summary>
    public (float low, float high) currentRumble
    {
        get
        {
            mixed(out float low, out float high);
            return (low, high);
        }
    }

    /// <summary>How many one-shot pulses are still fading out.</summary>
    public int activePulses => pulseCount;

    /// <summary>Sets the continuous gameplay vibration (0..1 per motor). Does not cancel an active Settings preview pulse.</summary>
    public void setRumble(float low, float high)
    {
        low = Clamp01(low);
        high = Clamp01(high);
        if (low == liveLow && high == liveHigh) return;
        liveLow = low;
        liveHigh = high;
        if (previewT > 0) return;
        mixed(out float l, out float h);
        pushRumble(Gamepad.current, l, h, false);
    }

    /// <summary>
    /// A one-shot gameplay pulse: starts at `low`/`high` (0..1 per motor) and fades to nothing over `seconds`, the envelope
    /// (1 - t/seconds)^decay (1 is a straight fade, higher dies away faster). Pulses mix with the continuous rumble and with
    /// each other without ever passing full strength; a Settings preview still overrides them all.
    /// </summary>
    public void addPulse(float low, float high, double seconds, double decay = 1.5)
    {
        low = Clamp01(low);
        high = Clamp01(high);
        if ((low <= 0f && high <= 0f) || !(seconds > 0)) return;
        if (pulseCount == pulses.Length)
        {
            // full: the oldest gives way
            Array.Copy(pulses, 1, pulses, 0, pulses.Length - 1);
            pulseCount--;
        }
        pulses[pulseCount++] = new Pulse { low = low, high = high, t = 0, dur = seconds, decay = Math.Max(0.2, decay) };
        if (previewT > 0) return;
        mixed(out float l, out float h);
        pushRumble(Gamepad.current, l, h, true);
    }

    /// <summary>Drops every one-shot pulse still fading, leaving the continuous rumble as it is.</summary>
    public void clearPulses()
    {
        if (pulseCount == 0) return;
        pulseCount = 0;
        if (previewT > 0) return;
        mixed(out float l, out float h);
        pushRumble(Gamepad.current, l, h, true);
    }

    /// <summary>What the motors should do now: a Settings preview alone, else the continuous rumble with the pulses over it.</summary>
    private void mixed(out float low, out float high)
    {
        if (previewT > 0)
        {
            low = previewLow;
            high = previewHigh;
            return;
        }
        low = liveLow;
        high = liveHigh;
        for (int i = 0; i < pulseCount; i++)
        {
            var p = pulses[i];
            float e = (float)Math.Pow(Math.Max(0, 1 - p.t / p.dur), p.decay);
            // a soft sum: both are felt, and it never goes past 1
            low += p.low * e * (1f - low);
            high += p.high * e * (1f - high);
        }
    }

    /// <summary>A brief timed vibration pulse (for feeling changes in Settings), overriding live rumble until it finishes.</summary>
    public void pulseRumble(float low, float high, double seconds = 0.14)
    {
        low = Clamp01(low);
        high = Clamp01(high);
        if ((low <= 0f && high <= 0f) || seconds <= 0)
        {
            previewLow = previewHigh = 0f;
            previewT = 0;
            mixed(out float l, out float h);
            pushRumble(Gamepad.current, l, h, true);
            return;
        }
        bool fresh = previewT <= 0;
        previewLow = low;
        previewHigh = high;
        previewT = seconds;
        pushRumble(Gamepad.current, previewLow, previewHigh, fresh);
    }

    /// <summary>Stops both live and preview vibration immediately.</summary>
    public void stopRumble()
    {
        liveLow = liveHigh = 0f;
        previewLow = previewHigh = 0f;
        previewT = 0;
        pulseCount = 0;
        var pad = Gamepad.current;
        if (rumblePad != null && !ReferenceEquals(rumblePad, pad)) SafeSetMotors(rumblePad, 0f, 0f);
        if (pad != null) SafeSetMotors(pad, 0f, 0f);
        rumblePad = null;
        sentLow = sentHigh = 0f;
        rumbleHold = 0;
    }

    /// <summary>Stops vibration on every connected gamepad (used on focus loss, scene reload and quit).</summary>
    public static void StopAllRumble()
    {
        var all = Gamepad.all;
        for (int i = 0; i < all.Count; i++) SafeSetMotors(all[i], 0f, 0f);
    }

    private void tickRumble(Gamepad pad, double dt)
    {
        bool previewEnded = false;
        if (previewT > 0)
        {
            previewT -= dt;
            if (previewT <= 0)
            {
                previewT = 0;
                previewLow = previewHigh = 0f;
                previewEnded = true;
            }
        }
        bool pulseEnded = false;
        int n = 0;
        for (int i = 0; i < pulseCount; i++)
        {
            var p = pulses[i];
            p.t += dt;
            if (p.t >= p.dur)
            {
                pulseEnded = true;
                continue;
            }
            pulses[n++] = p;
        }
        pulseCount = n;
        rumbleHold += dt;
        mixed(out float low, out float high);
        pushRumble(pad, low, high, previewEnded || pulseEnded);
    }

    private void pushRumble(Gamepad pad, float low, float high, bool immediate)
    {
        if (rumblePad != null && !ReferenceEquals(rumblePad, pad))
        {
            SafeSetMotors(rumblePad, 0f, 0f);
            rumblePad = null;
            sentLow = sentHigh = 0f;
            rumbleHold = 0;
        }
        if (pad == null) return;

        bool off = low <= 0f && high <= 0f;
        bool wasOff = sentLow <= 0f && sentHigh <= 0f;
        if (off)
        {
            if (!wasOff || rumblePad != null)
            {
                SafeSetMotors(pad, 0f, 0f);
                sentLow = sentHigh = 0f;
                rumblePad = null;
                rumbleHold = 0;
            }
            return;
        }

        // avoid flooding USB/Bluetooth HID packets at high frame rates: send immediately on start, big jumps or a fresh
        // pulse; throttle smooth sweeps to ~30 Hz, and refresh every 0.5 s so drivers do not time out while hovering
        bool bigChange = Math.Abs(low - sentLow) >= 0.08f || Math.Abs(high - sentHigh) >= 0.08f;
        bool smallChange = Math.Abs(low - sentLow) >= 0.01f || Math.Abs(high - sentHigh) >= 0.01f;
        if (!immediate && !wasOff && !bigChange && !(smallChange && rumbleHold >= 1.0 / 30.0) && rumbleHold < 0.5)
            return;

        SafeSetMotors(pad, low, high);
        rumblePad = pad;
        sentLow = low;
        sentHigh = high;
        rumbleHold = 0;
    }

    private static bool motorWarned;

    private static void SafeSetMotors(Gamepad pad, float low, float high)
    {
        if (pad == null || !pad.added) return;
        try { pad.SetMotorSpeeds(low, high); }
        catch (Exception e)
        {
            // expected when the pad disconnects mid-vibration or is a virtual device without haptics; said once, not
            // once per frame, so a real fault (a driver that stops answering) is not lost either
            if (!motorWarned)
            {
                motorWarned = true;
                UnityEngine.Debug.LogWarning($"GamepadInput: rumble stopped working ({e.Message}); no more warnings this run");
            }
        }
    }

    private static float Clamp01(float v) => float.IsNaN(v) || v <= 0f ? 0f : v >= 1f ? 1f : v;

    private static bool Pressed(Gamepad p, int i)
    {
        switch (i)
        {
            case 0: return p.buttonSouth.isPressed;
            case 1: return p.buttonEast.isPressed;
            case 2: return p.buttonWest.isPressed;
            case 3: return p.buttonNorth.isPressed;
            case 4: return p.leftShoulder.isPressed;
            case 5: return p.rightShoulder.isPressed;
            case 6: return p.leftTrigger.ReadValue() > 0.4f || p.leftTrigger.isPressed;
            case 7: return p.rightTrigger.ReadValue() > 0.4f || p.rightTrigger.isPressed;
            case 8: return p.selectButton.isPressed;
            case 9: return p.startButton.isPressed;
            case 10: return p.leftStickButton.isPressed;
            case 11: return p.rightStickButton.isPressed;
            case 12: return p.dpad.up.isPressed;
            case 13: return p.dpad.down.isPressed;
            case 14: return p.dpad.left.isPressed;
            case 15: return p.dpad.right.isPressed;
        }
        return false;
    }

    public void poll(double dt)
    {
        var pad = Gamepad.current;
        connected = pad != null;
        if (pad == null)
        {
            if (held.Count > 0)
            {
                held.Clear();
                navDir = null;
            }
            move.x = move.y = look.x = look.y = lt = rt = 0;
            if (rumblePad != null)
            {
                SafeSetMotors(rumblePad, 0f, 0f);
                rumblePad = null;
                sentLow = sentHigh = 0f;
                rumbleHold = 0;
            }
            previewLow = previewHigh = 0f;
            previewT = 0;
            pulseCount = 0;
            return;
        }
        tickRumble(pad, dt);
        bool active = false;
        for (int i = 0; i < BUTTONS.Length; i++)
        {
            string name = BUTTONS[i];
            bool down = Pressed(pad, i);
            if (down != held.Contains(name))
            {
                if (down) held.Add(name);
                else held.Remove(name);
                active = true;
                onButton?.Invoke(name, down);
            }
        }
        lt = pad.leftTrigger.ReadValue();
        rt = pad.rightTrigger.ReadValue();
        var ls = pad.leftStick.ReadValue();
        var rs = pad.rightStick.ReadValue();
        // the browser's axes point down for y
        dead(ls.x, -ls.y, move);
        dead(rs.x, -rs.y, look);
        if (JS.Hypot(move.x, move.y) > 0.4 || JS.Hypot(look.x, look.y) > 0.4) active = true;
        if (active) onActivity?.Invoke();

        // menu stepping
        string dir = null;
        if (held.Contains("up")) dir = "up";
        else if (held.Contains("down")) dir = "down";
        else if (held.Contains("left")) dir = "left";
        else if (held.Contains("right")) dir = "right";
        else if (JS.Hypot(move.x, move.y) > 0.6)
            dir = Math.Abs(move.x) > Math.Abs(move.y) ? (move.x > 0 ? "right" : "left") : move.y > 0 ? "down" : "up";
        if (dir != navDir)
        {
            navDir = dir;
            navT = 0.4;
            if (dir != null) onNav?.Invoke(dir);
        }
        else if (dir != null)
        {
            navT -= dt;
            if (navT <= 0)
            {
                navT = 0.14;
                onNav?.Invoke(dir);
            }
        }
    }
}
