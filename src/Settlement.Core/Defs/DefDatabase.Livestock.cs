namespace Settlement.Core.Defs;

public sealed partial class DefDatabase
{
    private static void ValidateLivestock(DefSet s, HashSet<string> resourceIds, List<string> errors)
    {
        var l = s.Livestock;
        foreach (var b in s.Buildings.Where(b => b.Herding is not null))
        {
            if (b.Herding!.Radius <= 0 || b.Herding.Places <= 0 || b.Herding.Trough <= 0 || b.Herding.Larder <= 0 || b.Workers <= 0 || !b.Walkable) errors.Add($"building '{b.Id}': a pen is walkable and needs a positive radius, places, trough, larder and workers");
            if (b.Levels.Any(x => x.Places <= 0 || x.Barn is <= 0 || x.Barn >= b.Depth)) errors.Add($"building '{b.Id}': places must be positive and the barn smaller than the pen");
            if (!l.Herded.Any()) errors.Add($"building '{b.Id}': a pen, but livestock.json has no animals");
        }
        foreach (var b in s.Buildings)
        {
            foreach (var id in b.Stores.Where(id => !resourceIds.Contains(id))) errors.Add($"building '{b.Id}': stores unknown '{id}'");
            if (b.Stores.Count > 0 && (b.StorageCapacity <= 0 || b.FoodOnly)) errors.Add($"building '{b.Id}': stores needs storageCapacity and no foodOnly");
            if (b.Harvest is { Mowing: true } mow && (mow.Resource != l.Hay.Resource || mow.Hunting)) errors.Add($"building '{b.Id}': mowing brings the hay of livestock.json");
        }
        foreach (var r in s.Resources.Where(r => r.Bulky && s.Buildings.All(b => !b.Stores.Contains(r.Id)))) errors.Add($"resource '{r.Id}': bulky, but no building stores it");
        if (l.Kinds.Count == 0) return;
        var hay = l.Hay;
        if (!resourceIds.Contains(hay.Resource) || hay.PerGrass <= 0 || hay.Leave is < 0 or >= 1 || hay.MaxWet < 0 || hay.Reserve < 1 || hay.DryDays <= 0 || hay.Rot < 0 || hay.GatherTime < 0 || hay.Hungry is < 0 or >= 1) errors.Add("livestock: hay needs a known resource, perGrass > 0, leave 0..<1, maxWet >= 0, reserve >= 1, dryDays > 0, rot and gatherTime >= 0");
        if (l.Cold.Eats < 1 || l.Cold.Harm < 0) errors.Add("livestock: cold.eats must be >= 1, harm >= 0");
        foreach (var id in l.Cold.Weather.Where(id => s.Climate.Weather.All(t => t.Id != id))) errors.Add($"livestock: cold in unknown weather '{id}'");
        if (l.Horses is { Resource.Length: > 0 } horses && (!resourceIds.Contains(horses.Resource) || !resourceIds.Contains(horses.Feed) || horses.Hay <= 0 || horses.Grain <= 0 || horses.StarveDays <= 0)) errors.Add("livestock: horses need a known resource, hay, grain and starveDays > 0");
        if (l.Helper.Time < 0 || l.Helper.Radius < 0 || l.Helper.Spread is <= 0 or > 1 || l.Nurse.Calves < 1 || l.Nurse.GriefDays < 0) errors.Add("livestock: helper and nurse out of range");
        var seasons = s.Climate.Seasons.Select(x => x.Id).ToHashSet();
        if (l.Toloka.Hay > 0 && (!seasons.Contains(l.Toloka.Season) || l.Toloka.People < 1 || l.Toloka.Until is <= 0 or > 1 || s.Needs.Needs.All(n => n.Id != l.Toloka.Need))) errors.Add("livestock: the toloka needs a known season and need, people, and 'until' within (0, 1]");
        if (l.Kinds.Any(k => k.Milk > 0) && (!resourceIds.Contains(l.Milk.Resource) || l.Milk.Days <= 0 || l.Milk.BoughtDays < 0 || l.Milk.Holds <= 0 || l.Milk.Time <= 0)) errors.Add("livestock: milk needs a known resource, days, holds and time > 0");
        if (l.Kinds.Any(k => k.Wool > 0) && (!resourceIds.Contains(l.Wool.Resource) || l.Wool.Days <= 0 || l.Wool.Time <= 0)) errors.Add("livestock: wool needs a known resource, days and time > 0");
        if (l.Kinds.Any(k => k.Meat + k.Hides > 0) && (!resourceIds.Contains(l.Slaughter.Meat) || !resourceIds.Contains(l.Slaughter.Hides) || l.Slaughter.Time <= 0)) errors.Add("livestock: slaughter needs known meat and hides and time > 0");
        foreach (var id in l.Wool.Seasons.Concat(l.Slaughter.Seasons).Where(id => !seasons.Contains(id))) errors.Add($"livestock: unknown season '{id}'");
        if (l.StarveDays <= 0 || l.RecoverDays <= 0 || l.StrayDays <= 0 || l.FillTime <= 0 || l.Spread <= 0 || l.HerderLeaves <= 0
            || l.GrazeTime is not [> 0, _] || l.GrazeTime[1] < l.GrazeTime[0])
            errors.Add("livestock: the times, days and spread positive, grazeTime [from, to]");
        var g = l.Grass;
        if (g.Square <= 0 || g.PerCell <= 0 || g.Growth is <= 0 or > 1 || g.Roots <= 0 || g.Least is < 0 or >= 1 || g.Leave <= g.Least || g.Leave >= 1 || g.Way is < 0 or > 1)
            errors.Add("livestock: grass needs square, perCell, roots > 0, growth in 0<..1 and 0 <= least < leave < 1");
        foreach (var id in g.Terrain.Where(id => s.Terrains.All(t => t.Id != id))) errors.Add($"livestock: grass on unknown terrain '{id}'");
        foreach (var id in l.IndoorWeather.Where(id => s.Climate.Weather.All(t => t.Id != id))) errors.Add($"livestock: unknown weather '{id}'");
        foreach (var dup in l.Kinds.GroupBy(k => k.Id).Where(x => x.Count() > 1)) errors.Add($"livestock: '{dup.Key}' is there twice");
        foreach (var k in l.Kinds)
        {
            if (k.Id.Length == 0 || k.Name.Length == 0 || k.Male.Length == 0 || k.Young.Length == 0 || k.Many.Length == 0) errors.Add($"livestock '{k.Id}': needs id, name, male, young and many");
            if (k.Room <= 0 || k.Eats <= 0 || k.HungerDays <= 0 || k.Speed <= 0 || k.AdultDays <= 0 || k.LifeDays <= k.AdultDays || k.Gestation <= 0) errors.Add($"livestock '{k.Id}': room, eats, hungerDays, speed, adultDays and gestation must be positive, lifeDays longer than adultDays");
            if (k.Milk < 0 || k.Wool < 0 || k.Meat < 0 || k.Hides < 0) errors.Add($"livestock '{k.Id}': milk, wool, meat and hides must not be negative");
            foreach (var b in s.Buildings.Where(b => k.Yard == 0 && b.Herding is { } pen && Math.Max(k.Meat + k.Hides + k.Tallow, Math.Max(k.Milk * l.Milk.Holds, k.Wool)) > pen.Larder)) errors.Add($"building '{b.Id}': its larder is too small for one '{k.Id}'");
            if (k.Conceive is < 0 or > 1 || k.Twins is < 0 or > 1) errors.Add($"livestock '{k.Id}': conceive and twins are chances 0..1");
            if (!seasons.Contains(k.BreedSeason)) errors.Add($"livestock '{k.Id}': unknown breedSeason '{k.BreedSeason}'");
        }
        if (l.Kinds.Any(k => k.Dung > 0) && (l.Dung.Strength <= 0 || l.Dung.Least < 1 || l.Dung.Time < 0)) errors.Add("livestock: dung needs strength > 0, least >= 1 and time >= 0");
        foreach (var k in l.Kinds.Where(k => k.Dung < 0)) errors.Add($"livestock '{k.Id}': dung must not be negative");
        var ox = l.Oxen;
        if (l.Kinds.Any(k => k.Ox.Length > 0) && (ox.TrainDays <= 0 || ox.TrainTime <= 0 || ox.YokeTime < 0 || ox.Plough < 1 || ox.Yield < 1 || ox.Bond < 0 || ox.BondDays <= 0 || ox.Speed <= 0 || ox.Satiety is < 0 or >= 1 || ox.Idle <= 0))
            errors.Add("livestock: oxen need trainDays, trainTime, bondDays, speed and idle > 0, plough and yield >= 1, satiety 0..<1");
        if (s.Buildings.Any(b => b.Carting) && (l.Cart.Load <= s.Population.CarryCapacity || l.Cart.MudOpen < 0 || l.Cart.MudRoad < 0 || l.Kinds.All(k => k.Ox.Length == 0)))
            errors.Add("livestock: a cart needs a load above what a person carries, mud >= 0 and a kind that draws it");
        foreach (var b in s.Buildings.Where(b => b.Carting && b.Workers <= 0)) errors.Add($"building '{b.Id}': carting needs workers");
        if (l.Dowry.Kind.Length > 0 && (l.Kinds.All(k => k.Id != l.Dowry.Kind) || s.Needs.Needs.All(n => n.Id != l.Dowry.Need))) errors.Add("livestock: the dowry needs a known kind and need");
        if (l.Oxen.Retire is <= 0 or > 1) errors.Add("livestock: oxen.retire is a share of their life, 0<..1");
        if (l.Kinds.Any(k => k.Tallow > 0) && !resourceIds.Contains(l.Slaughter.Tallow)) errors.Add($"livestock: slaughter gives unknown tallow '{l.Slaughter.Tallow}'");
        var y = l.Yard;
        if (l.Yarded.Any() && (y.Scraps < 0 || y.Spoilt < 0 || y.Holds <= 0 || y.Range <= 0 || y.Larder <= 0 || y.Carry <= 0 || y.WinterEggs is < 0 or > 1
            || y.Grain.Length > 0 && (!resourceIds.Contains(y.Grain) || y.GrainWorth <= 0 || y.GrainKept < 0)))
            errors.Add("livestock: the yard needs holds, range, larder and carry > 0, a known grain worth something, winterEggs 0..1");
        if (l.Kinds.Any(k => k.Eggs > 0) && !resourceIds.Contains(y.Eggs)) errors.Add($"livestock: hens lay unknown '{y.Eggs}'");
        foreach (var k in l.Yarded)
        {
            if (k.Milk > 0 || k.Wool > 0 || k.Dung > 0 || k.Ox.Length > 0) errors.Add($"livestock '{k.Id}': milk, wool, dung and oxen come from pens, not from yards");
            if (k.EveryHomes < 0 || k.Litter < 1 || k.Eggs < 0 || k.Guards < 0 || k.Tallow < 0 || k.Breeders is not ([] or [>= 0, >= 0])) errors.Add($"livestock '{k.Id}': everyHomes, eggs, guards must not be negative, litter >= 1, breeders [males, females]");
            foreach (var (id, share) in k.Forage.Where(f => !seasons.Contains(f.Key) || f.Value is < 0 or > 1)) errors.Add($"livestock '{k.Id}': forage '{id}' {share} is no share of a known season");
            if (k.Meat + k.Hides + k.Tallow > y.Larder) errors.Add($"livestock '{k.Id}': the larder of a yard is too small for one");
        }
        foreach (var k in l.Herded.Where(k => k.Eggs > 0 || k.Guards > 0 || k.Breeders.Length > 0)) errors.Add($"livestock '{k.Id}': eggs, guards and breeders are for yards");
        foreach (var k in l.Kinds.Where(k => k.Hp <= 0 || k.Roots && k.Yard == 0)) errors.Add($"livestock '{k.Id}': hp must be positive; only kinds of the yards root");
        foreach (var e in s.Threats.Enemies)
        {
            foreach (var id in e.Preys.Concat(e.Drives).Where(id => l.Kinds.All(k => k.Id != id))) errors.Add($"enemy '{e.Id}': unknown livestock '{id}'");
            if (e.Preys.Count > 0 && e.Behavior != EnemyBehavior.Predator || e.Drives.Count > 0 && e.Behavior is not (EnemyBehavior.Raider or EnemyBehavior.Thief)) errors.Add($"enemy '{e.Id}': predators have preys, raiders and thieves drive");
        }
        if (l.Beasts.Radius < 0 || l.Beasts.Dog < 0 || l.Beasts.Safe <= 0 || l.Beasts.Fill <= 0 || l.Beasts.Flight < 0 || l.Beasts.Panic < 1 || l.Driving.Most < 0 || l.Driving.Speed is <= 0 or > 1 || l.Driving.Nearer < 0)
            errors.Add("livestock: beasts need safe and fill > 0, panic >= 1, no negative numbers; driving a speed 0<..1");
        var m = l.Murrain;
        if (m.Chance is < 0 or > 1 || m.Spread is < 0 or > 1 || m.Crowd is < 0 or >= 1 || m.Dirt is < 0 or >= 1 || m.Days <= 0 || m.Harm < 0 || m.ImmuneDays < 0 || m.Muck < 1 || m.MuckTime < 0) errors.Add("livestock: murrain needs chances 0..1, crowd and dirt 0..<1, days > 0, muck >= 1");
        if (l.Fox is { Kind.Length: > 0 } fox && (l.Yarded.All(k => k.Id != fox.Kind) || fox.Chance is < 0 or > 1 || fox.From <= 0 || fox.Speed <= 0 || fox.Fears < 0 || fox.Time < 0)) errors.Add("livestock: the fox needs a kind of the yards, a chance 0..1, from and speed > 0");
        if (l.Rooting.Below is < 0 or >= 1 || l.Rooting.Reach < 0 || l.Rooting.Harm < 0 || l.Crow.Reach < 0 || l.Crow.Earlier is < 0 or > 0.2) errors.Add("livestock: rooting or crow out of range");
        if (l.Pup is { Need.Length: > 0 } pup && (s.Needs.Needs.All(n => n.Id != pup.Need) || pup.Chance is < 0 or > 1 || pup.Follow < 0)) errors.Add("livestock: the pup needs a known need, a chance 0..1 and follow >= 0");
        var d = l.Drover;
        if (d.Offers.Count > 0)
        {
            if (d.Days is not [>= 0, _] || d.Days[1] < d.Days[0] || d.Days[1] >= s.Calendar.DaysPerYear || d.StayDays <= 0 || d.WalkSpeed <= 0) errors.Add("livestock: the drover needs days [from, to] of the year, stayDays and walkSpeed > 0");
            if (!resourceIds.Contains(d.Barter)) errors.Add($"livestock: the drover barters for unknown '{d.Barter}'");
        }
        foreach (var o in d.Offers)
        {
            if (o.Trained is { } t && (t is < 0 or > 1 || o.Sex != "male" || l.Kinds.Any(k => k.Id == o.Kind && k.Ox.Length == 0))) errors.Add($"livestock: the drover's ox '{o.Kind}' must be a male of a kind that works, trained 0..1");
            if (l.Kinds.All(k => k.Id != o.Kind)) errors.Add($"livestock: the drover sells unknown '{o.Kind}'");
            if (o.Sex is not ("female" or "male")) errors.Add($"livestock: the drover's '{o.Kind}' is neither female nor male");
            if (o.AgeDays < 0 || o.Coins <= 0 || o.Grain <= 0) errors.Add($"livestock: the drover's '{o.Kind}' needs an age and prices");
        }
        if (l.Outing.Heads > 0 && (!seasons.Contains(l.Outing.Season) || s.Needs.Needs.All(n => n.Id != l.Outing.Need))) errors.Add("livestock: the outing needs a known season and need");
    }
}
