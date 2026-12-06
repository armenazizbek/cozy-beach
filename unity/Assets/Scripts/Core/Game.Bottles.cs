using System;
using System.Linq;
using static Items;
using static Mail;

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
    private void layBottles()
    {
        bottles.lay(state.data.bottlesTaken ??= new System.Collections.Generic.List<int>());
        // a beach left clean in a save from before the letters were written still gets them
        thankForCleanBeach();
    }

    /// <summary>
    /// Once the last bottle is off the beach, the mayor writes to say thank you, with a few notes from the town. Each is sent
    /// only once (queueLetter skips one already sent or on its way).
    /// </summary>
    private void thankForCleanBeach()
    {
        if ((state.data.bottlesTaken?.Count ?? 0) < BeachBottles.TOTAL) return;
        // they come in one envelope, so they arrive together; the post shows the newest first, so the notes go in before the
        // mayor's letter and the mayor's is read first, with the notes behind it
        for (int i = BEACH_LETTERS.Length - 1; i >= 0; i--) state.queueLetter(BEACH_LETTERS[i], 45);
    }

    /// <summary>Picks a bottle up off the sand and puts it in the bag, for the recycling bin.</summary>
    private void pickBottle(int i)
    {
        if (gameState != "EXPLORE" || transitioning) return;
        string id = bottles.take(i);
        if (id == null || !DEF_BY_ID.TryGetValue(id, out var def)) return;
        var taken = state.data.bottlesTaken ??= new System.Collections.Generic.List<int>();
        if (!taken.Contains(i)) taken.Add(i);
        state.addFound(id);
        thankForCleanBeach();
        audio.ui();
        rumble("bottle", 0.04, 0.05, 0.08);
        discover("find_trash");
        ui.toast("♻️ " + Loc.F("toast.bottle_picked", Loc.ItemName(id, def.name)));
    }
}
