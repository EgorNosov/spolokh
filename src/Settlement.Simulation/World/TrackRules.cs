using Settlement.Core.Defs;
using Settlement.Core.Geometry;
using Settlement.Simulation.Diplomacy;
using Settlement.Simulation.Population;
using Settlement.Simulation.Threats;

namespace Settlement.Simulation.World;

/// <summary>
/// Tracks near the village before riders come (stage "New troops", Д6; threats.json, "tracks" of an enemy): a hunter finds them and tells
/// how many will come. Without a hunter at work nobody notices.
/// </summary>
public static class TrackRules
{
    /// <summary>The kind in a band on the road that leaves tracks, and how many of them there are.</summary>
    public static (EnemyDef Kind, int Count)? Of(GameWorld w, Journey j)
    {
        if (!j.AgainstPlayer) return null;
        var kinds = TroopRules.Muster(w, j.Faction, j.Count);
        return kinds.Select(w.Defs.Enemy).FirstOrDefault(e => e.Tracks is not null) is { } kind ? (kind, kinds.Count(k => k == kind.Id)) : null;
    }

    /// <summary>Somebody who goes about the woods: a hunter at work.</summary>
    public static Settler? Finder(GameWorld w) => w.Buildings
        .Where(b => w.IsComplete(b.Id) && w.Defs.Building(b.DefId).Harvest is { Hunting: true })
        .SelectMany(b => w.GetState(b.Id)!.Workers).Select(w.GetSettler).OfType<Settler>().FirstOrDefault(s => s.Embassy is null);

    /// <summary>Once a day: whether any band on the road is so near that its tracks are found.</summary>
    internal static bool Find(GameWorld w)
    {
        var found = false;
        foreach (var j in w.Diplomacy.Journeys)
        {
            if (j.Tracks is not null || Of(w, j) is not var (kind, count) || j.ArrivesDay - w.Day > kind.Tracks!.Days || j.ArrivesDay <= w.Day || w.Diplomacy.Find(j.Faction) is not { } f) continue;
            if (Finder(w) is not { } hunter || PlaceFor(w, f.Home, kind.Tracks.Apart) is not { } place) continue;
            j.Tracks = place;
            w.Log(LogEntry.War + f.Id, $"{hunter.Name}: " + string.Format(kind.Tracks.Message, count), new EventPlace(place), bad: true, major: true);
            found = true;
        }
        return found;
    }

    /// <summary>Open ground so far from the heart of the village, on the side they come from.</summary>
    private static Vec2? PlaceFor(GameWorld w, Vec2 from, double apart)
    {
        var heart = w.SettlementHeart();
        var side = from - heart;
        var angle = side.Length < 1 ? 0 : Math.Atan2(side.Y, side.X);
        for (var i = 0; i < 24; i++)
        {
            // To the right and to the left by turns, further round each time; the second time round a little nearer.
            var turn = angle + (i % 12 + 1) / 2 * (i % 2 == 0 ? 1 : -1) * 0.35;
            var p = heart + new Vec2(Math.Cos(turn), Math.Sin(turn)) * (apart * (i < 12 ? 1 : 0.7));
            if (w.Map.InWorldBounds(p) && w.Nav.IsGround(p) && w.Nav.RegionOf(p) == w.Nav.RegionOf(heart) && w.FindBuildingAt(p) is null) return p;
        }
        return null;
    }
}
