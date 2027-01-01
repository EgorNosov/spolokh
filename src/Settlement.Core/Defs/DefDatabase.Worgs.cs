namespace Settlement.Core.Defs;

public sealed partial class DefDatabase
{
    private static void ValidateWorgs(DefSet s, HashSet<string> resourceIds, List<string> errors)
    {
        var x = s.Worgs;
        var races = s.Races.Select(r => r.Id).ToHashSet();
        foreach (var b in s.Buildings)
        {
            if (b.Race is { } race && !races.Contains(race)) errors.Add($"building '{b.Id}': unknown race '{race}'");
            if (b.Kennel < 0 || b.Kennel > 0 && (b.Workers <= 0 || x.Race.Length == 0)) errors.Add($"building '{b.Id}': a kennel needs a keeper and worgs.json");
        }
        foreach (var u in s.Military.Units)
            if (u.Mount && x.Race.Length == 0) errors.Add($"unit '{u.Id}': there is nothing to ride (worgs.json)");
        foreach (var p in s.Diplomacy.Prejudices)
        {
            if (!races.Contains(p.Race)) errors.Add($"diplomacy: a prejudice against an unknown race '{p.Race}'");
            foreach (var id in p.Friends.Keys)
                if (s.Diplomacy.Factions.All(f => f.Id != id)) errors.Add($"diplomacy: a prejudice names an unknown faction '{id}'");
            if (p.Markup < 1) errors.Add($"diplomacy: prejudice against '{p.Race}': markup must be at least 1");
        }
        if (x.Race.Length == 0) return;
        void Need(bool ok, string what) { if (!ok) errors.Add("worgs: " + what); }
        Need(races.Contains(x.Race), $"unknown race '{x.Race}'");
        Need(s.Threats.Enemies.Any(e => e.Id == x.Enemy), $"unknown enemy '{x.Enemy}'");
        Need(s.Buildings.Any(b => b.Id == x.Start.Building && b.Kennel >= (x.Start.Pair ? 2 : 0)), $"start: '{x.Start.Building}' is no kennel for two");
        Need(x.Start.Within > 0 && x.Start.Food.All(f => resourceIds.Contains(f.Key) && f.Value > 0), "start: a value out of range or an unknown resource");
        Need(x.Food.Count > 0 && x.Food.All(resourceIds.Contains), "they eat nothing, or an unknown resource");
        Need(x.Eats > 0 && x.CubEats >= 0 && x.Kept >= 0 && x.GrownDays > 0 && x.TameDays > 0 && x.BreedDays > 0 && x.LitterMin >= 1 && x.LitterMax >= x.LitterMin && x.BreedFood >= 0, "growing or breeding out of range");
        Need(x.Whines >= 1 && x.Kills > x.Whines && x.Bites > x.Kills && x.Leaves > x.Bites && x.BiteHarm >= 0, "hunger must go from whines to kills, bites and leaves");
        Need(x.Hears >= x.HearsDay && x.HearsDay >= 0 && x.Post > 0 && x.Power >= 1 && x.FallsWithRider is >= 0 and <= 1 && x.HealPerDay >= 0, "the guard or the rider: a value out of range");
        Need(x.Bond is { Days: >= 1, Mourns: >= 0, Growls: >= 0 } && x.Hunt is { Yield: >= 1, Near: >= 0 } && x.Song.Sleep >= 1, "bond, hunt or song: a value out of range");
        Need(x.Faction.Length == 0 || s.Diplomacy.Factions.Any(f => f.Id == x.Faction) && x.CubPrice >= 0, $"unknown faction '{x.Faction}'");
        Need(x.MaleNames.Count > 0 && x.FemaleNames.Count > 0, "names are missing");
    }
}
