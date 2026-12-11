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

// Game: digging, and which island the player is on. The fields shared by every part, and the setup, are in Game.cs.

public partial class Game
{
    // ---------------------------------------------------------------- digging

    private THREE.Vector3 toolHit = null;

    private void tryDig(THREE.Vector3 hit)
    {
        if (onIsland)
        {
            audio.error();
            ui.toast(noDigHint());
            return;
        }
        if (!beach.canDig(hit.x, hit.z))
        {
            ui.toast(Loc.T("toast.dig_dunes"));
            audio.error();
            return;
        }
        if (state.data.warmth <= 0)
        {
            ui.toast(Loc.T("toast.dig_chilly"));
            audio.error();
            return;
        }
        if (grate != null && JS.Hypot(hit.x - grate.x, hit.z - grate.z) < GRATE_R)
        {
            ui.toast(Loc.T("toast.dig_grate"));
            audio.error();
            return;
        }
        if (skim.nearestPile(hit.x, hit.z, 0.6 + state.digRadius) >= 0)
        {
            ui.toast(Loc.T("toast.dig_stones"));
            audio.error();
            return;
        }
        // the dig itself happens as the tool in hand bites into the sand: a moment into the trowel's and the shovel's own
        // swings, at once with the scoop
        double hx = hit.x, hz = hit.z;
        int which = DigTool.toolOf(state.tier("digging"));
        view.doDig(state.tier("digging"));
        dig.after(DigTool.BITE[which], () => digNow(hx, hz));
    }

    /// <summary>One dig at (x, z): the hole, the crunch, and whatever it turns up.</summary>
    private void digNow(double x, double z)
    {
        dig.dig(x, z, beach, state);
        tidyGrateGround();
        // a crab that dug itself in here comes flying out, offended
        if (ecology.digOut(x, z, state.digRadius + 0.45))
        {
            state.data.crabsDug++;
            if (state.data.crabsDug >= 3) achievements.unlock("CRAB_CATCHER");
        }
        discover("dig_first");
        if (!holes.Any(h => JS.Hypot(h[0] - x, h[1] - z) < 0.9)) holes.Add(new[] { x, z });
        audio.crunch();
        rumble("scoop", 0.16, 0.06, 0.09);
        // a find a little to the side of the scoop (just past its edge, even) comes up in the middle of the hole once it is deep enough
        var fresh = spawner.checkReveals(x, z, state.digRadius + 0.35, (player.x, player.z));
        grass.trimDug();
        if (fresh.Count > 0) rumble("find revealed", 0.1, 0.28, 0.18);
        // the guide's own line says what to do with a find it led to, so that reveal has no toast
        bool guided = guideAfterDig(x, z, fresh.Count > 0);
        foreach (var it in fresh)
        {
            dig.particles.burst(new THREE.Vector3(it.x, beach.heightAt(it.x, it.z) + 0.2, it.z), 24, 1.6, 3.4, 1, new THREE.Color(0xf3e2b8));
            audio.coin();
            if (!guided) ui.toast(Loc.Hint("toast.dig_found"));
        }
        double max = state.maxWarmth;
        if (!chillWarned && state.data.warmth / max < 0.25)
        {
            chillWarned = true;
            ui.toast(Loc.T("toast.getting_chilly"));
        }
        if (state.data.warmth / max > 0.6) chillWarned = false;
    }

    /// <summary>The island under a point, or null on the beach and out at sea.</summary>
    private Island islandAt(double x, double z)
    {
        foreach (var i in islands) if (i.contains(x, z)) return i;
        return null;
    }

    /// <summary>True while the player is on foot on one of the islands.</summary>
    private bool onIsland => started && vehicle == null && islandAt(player.x, player.z) != null;

    /// <summary>Why the trowel and the detector are no use on the island the player is standing on.</summary>
    private string noDigHint()
    {
        var isl = islandAt(player.x, player.z);
        return isl != null && isl.kind == 1 ? Loc.T("hint.no_dig_lagoon")
            : isl != null && isl.kind == 2 ? Loc.T("hint.no_dig_ember")
            : Loc.T("hint.no_dig_island");
    }
}
