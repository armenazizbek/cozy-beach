using System;
using System.Linq;
using static Items;

// Game: the empty plastic bottles at the water's edge. The fields shared by every part, and the setup, are in Game.cs.

public partial class Game
{
    // ---------------------------------------------------------------- bottles on the beach

    /// <summary>The bottles at the water's edge: where they may lie, and what pushes them aside.</summary>
    private void makeBottles()
    {
        bottles = new BeachBottles(beach);
        // away from the stone piles and anything standing on the sand
        bottles.free = (x, z) =>
            skim.nearestPile(x, z, 2.2) < 0 &&
            camp.obstacles.All(o => JS.Hypot(o.x - x, o.z - z) > o.r + 1);
        bottles.covered = (x, z) => castles.nearest(x, z, 1.4) != null;
        bottles.Place();
    }

    /// <summary>The bottles not picked up yet lie along the water's edge, once the world (holes, castles) is laid out.</summary>
    private void layBottles() => bottles.lay(state.data.bottlesTaken ??= new System.Collections.Generic.List<int>());

    /// <summary>Picks a bottle up off the sand and puts it in the bag, for the recycling bin.</summary>
    private void pickBottle(int i)
    {
        if (gameState != "EXPLORE" || transitioning) return;
        string id = bottles.take(i);
        if (id == null || !DEF_BY_ID.TryGetValue(id, out var def)) return;
        var taken = state.data.bottlesTaken ??= new System.Collections.Generic.List<int>();
        if (!taken.Contains(i)) taken.Add(i);
        state.addFound(id);
        audio.ui();
        rumble("bottle", 0.04, 0.05, 0.08);
        discover("find_trash");
        ui.toast("♻️ " + Loc.F("toast.bottle_picked", Loc.ItemName(id, def.name)));
    }
}
