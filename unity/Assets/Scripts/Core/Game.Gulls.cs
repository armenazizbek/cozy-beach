using System;
using static Beach;

// Game: feeding the gulls. A handful of fish scraps from the camper, scattered on the sand near them: they come and eat, and
// each feeding (a couple a day at most) lets the player a little closer before they fly off, until they no longer do.
// The gulls themselves are in World/Birds.cs; the counting and the save in StateManager.

public partial class Game
{
    /// <summary>
    /// Where a handful thrown from here lands: THROW metres ahead, kept on the sand above the water's edge; null off the beach.
    /// Far enough that wary gulls eating it (Birds.updateFeeding) still feel safe from a player who stays where they threw from.
    /// </summary>
    private (double x, double z)? scatterSpot()
    {
        const double THROW = 7;
        double x = player.x - Math.Sin(player.yaw) * THROW, z = player.z - Math.Cos(player.yaw) * THROW;
        x = Math.Max(-62, Math.Min(62, x));
        z = Math.Min(SHORE_Z - 2, z);
        if (z < DIG_MIN_Z) return null;
        return (x, z);
    }

    /// <summary>how near a standing gull must be for the prompt to offer the scraps</summary>
    private const double FEED_PROMPT_RANGE = 22;

    private bool canFeedGulls => state.data.gullScraps > 0 && birds.nearestStanding(player.x, player.z) < FEED_PROMPT_RANGE && scatterSpot() != null;

    /// <summary>a handful on its way: where it will land, and the seconds until it leaves the hand (below 0: none)</summary>
    private (double x, double z) tossSpot;
    private double tossIn = -1;

    private void feedGulls()
    {
        if (tossIn >= 0) return;
        var spot = scatterSpot();
        if (spot == null || !state.useGullScraps()) return;
        // binoculars or camera at the eye come down first, so the hand can be seen
        if (binocView || camView) setBinocView(false);
        stopStandPet();
        view.toss();
        tossSpot = spot.Value;
        tossIn = ViewModel.TOSS_TIME * ViewModel.TOSS_RELEASE;
    }

    /// <summary>Each frame: the handful leaves the hand on time, and the bits fly from there to the sand.</summary>
    private void updateToss(double dt)
    {
        if (tossIn < 0) return;
        tossIn -= dt;
        if (tossIn > 0) return;
        tossIn = -1;
        camera.updateMatrixWorld(true);
        var from = camera.localToWorld(ViewModel.TOSS_FROM.clone());
        birds.scatter(tossSpot.x, tossSpot.z, from);
        audio.scatter();
    }

    /// <summary>The first gull has started on a handful: a feeding, which may count towards their trust.</summary>
    private void gullsFed()
    {
        discover("gull_first");
        if (!state.countGullFeeding()) return;
        discover("gull_friends");
        audio.discover();
        ui.toast(Loc.T("toast.gulls_trust"));
    }
}
