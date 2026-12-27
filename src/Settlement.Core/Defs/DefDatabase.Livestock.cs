namespace Settlement.Core.Defs;

public sealed partial class DefDatabase
{
    private static void ValidateLivestock(DefSet s, HashSet<string> resourceIds, List<string> errors)
    {
        var l = s.Livestock;
        foreach (var b in s.Buildings.Where(b => b.Herding is not null))
        {
            if (b.Herding!.Radius <= 0 || b.Herding.Places <= 0 || b.Workers <= 0 || !b.Walkable) errors.Add($"building '{b.Id}': a pen is walkable and needs a positive radius, places and workers");
            if (l.Kinds.Count == 0) errors.Add($"building '{b.Id}': a pen, but livestock.json has no animals");
        }
        if (l.Kinds.Count == 0) return;
        var seasons = s.Climate.Seasons.Select(x => x.Id).ToHashSet();
        if (l.WinterFloor is < 0 or >= 1 || l.StarveDays <= 0 || l.RecoverDays <= 0 || l.StrayDays <= 0 || l.FillTime <= 0 || l.Spread <= 0 || l.HerderLeaves <= 0
            || l.GrazeTime is not [> 0, _] || l.GrazeTime[1] < l.GrazeTime[0])
            errors.Add("livestock: winterFloor must be 0..<1, the times, days and spread positive, grazeTime [from, to]");
        var g = l.Grass;
        if (g.Square <= 0 || g.PerCell <= 0 || g.Growth is <= 0 or > 1 || g.Roots <= 0 || g.Least is < 0 or >= 1 || g.Leave <= g.Least || g.Leave >= 1)
            errors.Add("livestock: grass needs square, perCell, roots > 0, growth in 0<..1 and 0 <= least < leave < 1");
        foreach (var id in g.Terrain.Where(id => s.Terrains.All(t => t.Id != id))) errors.Add($"livestock: grass on unknown terrain '{id}'");
        foreach (var id in l.IndoorWeather.Where(id => s.Climate.Weather.All(t => t.Id != id))) errors.Add($"livestock: unknown weather '{id}'");
        foreach (var dup in l.Kinds.GroupBy(k => k.Id).Where(x => x.Count() > 1)) errors.Add($"livestock: '{dup.Key}' is there twice");
        foreach (var k in l.Kinds)
        {
            if (k.Id.Length == 0 || k.Name.Length == 0 || k.Male.Length == 0 || k.Young.Length == 0 || k.Many.Length == 0) errors.Add($"livestock '{k.Id}': needs id, name, male, young and many");
            if (k.Room <= 0 || k.Eats <= 0 || k.HungerDays <= 0 || k.Speed <= 0 || k.AdultDays <= 0 || k.LifeDays <= k.AdultDays || k.Gestation <= 0) errors.Add($"livestock '{k.Id}': room, eats, hungerDays, speed, adultDays and gestation must be positive, lifeDays longer than adultDays");
            if (k.Conceive is < 0 or > 1 || k.Twins is < 0 or > 1) errors.Add($"livestock '{k.Id}': conceive and twins are chances 0..1");
            if (!seasons.Contains(k.BreedSeason)) errors.Add($"livestock '{k.Id}': unknown breedSeason '{k.BreedSeason}'");
        }
        var d = l.Drover;
        if (d.Offers.Count > 0)
        {
            if (d.Days is not [>= 0, _] || d.Days[1] < d.Days[0] || d.Days[1] >= s.Calendar.DaysPerYear || d.StayDays <= 0 || d.WalkSpeed <= 0) errors.Add("livestock: the drover needs days [from, to] of the year, stayDays and walkSpeed > 0");
            if (!resourceIds.Contains(d.Barter)) errors.Add($"livestock: the drover barters for unknown '{d.Barter}'");
        }
        foreach (var o in d.Offers)
        {
            if (l.Kinds.All(k => k.Id != o.Kind)) errors.Add($"livestock: the drover sells unknown '{o.Kind}'");
            if (o.Sex is not ("female" or "male")) errors.Add($"livestock: the drover's '{o.Kind}' is neither female nor male");
            if (o.AgeDays < 0 || o.Coins <= 0 || o.Grain <= 0) errors.Add($"livestock: the drover's '{o.Kind}' needs an age and prices");
        }
        if (l.Outing.Heads > 0 && (!seasons.Contains(l.Outing.Season) || s.Needs.Needs.All(n => n.Id != l.Outing.Need))) errors.Add("livestock: the outing needs a known season and need");
    }
}
