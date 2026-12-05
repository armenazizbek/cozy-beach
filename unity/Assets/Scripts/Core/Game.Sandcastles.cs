using System;
using VisualElement = UnityEngine.UIElements.VisualElement;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Newtonsoft.Json;
using UnityEngine;
using static Achievements;
using static Beach;
using static ItemPhotos;
using static Items;
using static Journal;
using static Mail;
using static MapView;
using static Rain;
using static Sandcastles;
using static SaveGame;
using static SeaCave;
using static SeaTreasure;
using static Settings;
using static StateManager;
using static Story;
using static Underground;
using static Underwater;

// Game: sandcastles. The fields shared by every part, and the setup, are in Game.cs.

public partial class Game
{
    private CastleNoteState lastCastleNote = new CastleNoteState();

    /// <summary>A short warning from the bucket, never repeated while the player keeps clicking.</summary>
    private void castleNote(string msg)
    {
        double now = JS.Now();
        if (msg == lastCastleNote.msg && now - lastCastleNote.at < 4000) return;
        lastCastleNote = new CastleNoteState { msg = msg, at = now };
        audio.error();
        ui.toast(msg);
    }

    /// <summary>The bucket: start a castle on the sand, or add the next stage to the one you are aiming at. Success is shown by the castle itself, not by messages.</summary>
    private void buildCastle()
    {
        var at = toolHit;
        if (at == null) return;
        double h = beach.heightAt(at.x, at.z);
        var near = castles.nearest(at.x, at.z, 1.7);
        void puff() => dig.particles.burst(new THREE.Vector3(at.x, h + 0.15, at.z), 16, 1.2, 1.6, 0.7, new THREE.Color(0xdcc38f));
        if (near != null)
        {
            if (!castles.upgrade(near)) return; // finished: the hint at the bottom already says so
            puff();
            audio.sandBuild();
            if (near.stage >= 3) discover("castle_grand");
            return;
        }
        if (h < WATER_LEVEL + 0.35) { castleNote(Loc.T("toast.castle_water")); return; }
        if (JS.Hypot(at.x, at.z - CAMP_Z) < 12) { castleNote(Loc.T("toast.castle_camp")); return; }
        if (castles.nearest(at.x, at.z, 2.6) != null) { castleNote(Loc.T("toast.castle_close")); return; }
        if (castles.count >= MAX_CASTLES) { castleNote(Loc.Hint("toast.castle_max", MAX_CASTLES)); return; }
        castles.add(at.x, at.z);
        puff();
        audio.sandBuild();
        discover("castle_first");
    }

    /// <summary>The cart has burst a sandcastle: sand sprays up, it crumbles loudly, and the cart loses a little speed.</summary>
    private void onCartSmash(Castle k, double speed)
    {
        double y = beach.heightAt(k.x, k.z);
        dig.particles.burst(new THREE.Vector3(k.x, y + 0.35, k.z), 40, 2.4, 2.2, 1.1, new THREE.Color(0xdcc38f));
        dig.particles.burst(new THREE.Vector3(k.x, y + 0.1, k.z), 20, 1.4, 1.2, 0.8, new THREE.Color(0xc9ab72));
        audio.crumble();
        audio.thud();
        rumble("cart smash", 0.22, 0.1, 0.18);
        cart.speed *= 0.82;
    }

    /// <summary>Knocks down the castle you are aiming at.</summary>
    private void knockCastle()
    {
        var at = toolHit;
        if (at == null) return;
        var c = castles.nearest(at.x, at.z, 1.7);
        if (c == null) return;
        dig.particles.burst(new THREE.Vector3(c.x, beach.heightAt(c.x, c.z) + 0.3, c.z), 28, 1.8, 1.6, 0.9, new THREE.Color(0xdcc38f));
        castles.remove(c);
        audio.crumble();
    }
}
