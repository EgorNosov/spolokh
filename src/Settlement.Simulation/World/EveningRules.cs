using Settlement.Core.Defs;
using Settlement.Core.Geometry;
using Settlement.Simulation.Buildings;
using Settlement.Simulation.Population;

namespace Settlement.Simulation.World;

/// <summary>The bonfire of an evening. <paramref name="Lit"/> once somebody has brought the wood; it goes out at <paramref name="Until"/> (game days).</summary>
public sealed record EveningFire(Vec2 Place, double Until, bool Lit);

/// <summary>
/// The hours between work and bed (realism stage С4): supper at home, the tavern, a bonfire, the tales of the old.
/// Pure functions of the state; who goes where is up to <see cref="Systems.SettlerSystem"/>.
/// </summary>
public static class EveningRules
{
    public static EveningSettings Settings(GameWorld w) => w.Defs.Population.Evening;

    /// <summary>The hour (0..1) work ends: sunset within bounds, so the winter evenings are the long ones.</summary>
    public static double Begins(GameWorld w, double seconds)
    {
        var set = w.Defs.SunTimes(w.YearPosition(seconds / w.Defs.Calendar.SecondsPerDay - w.Day)).Sunset;
        var from = Math.Clamp(set, Settings(w).From[0], Settings(w).From[1]);
        return TolokaRules.IsToday(w) ? Math.Min(from, TolokaRules.Settings(w).Until) : from; // the meadows are far
    }

    /// <summary>This one's work is over and it is not bedtime yet. In danger and in famine nobody sits about; an hour a creative player holds still is no evening.</summary>
    public static bool IsEvening(GameWorld w, Settler s, double seconds) =>
        Settings(w).Enabled && SleepRules.Settings(w).Enabled && w.Creative.TimeOfDay is null && !w.Famine && w.EnemyCount == 0
        && w.DayPosition(seconds) >= Begins(w, seconds) + SleepRules.Habit(w, s) && !SleepRules.IsBedtime(w, s, seconds) && !(w.Night && WatchRules.Keeps(w, s)) && !NightWorkRules.Keeps(w, s);

    /// <summary>How far somebody goes this evening, metres: no farther than leaves half of what is left of it to sit there.</summary>
    public static double Reach(GameWorld w, Settler s, double seconds)
    {
        var left = SleepRules.Hours(w, seconds).Bed + SleepRules.Habit(w, s) - w.DayPosition(seconds);
        return Math.Min(Far(w), Math.Max(0, left) * w.Defs.Calendar.SecondsPerDay * w.Defs.Population.WalkSpeed / 2);
    }

    /// <summary>From how far people come: from the farthest meadow on the day the village makes hay.</summary>
    public static double Far(GameWorld w) => TolokaRules.IsToday(w) ? Math.Max(Settings(w).Reach, TolokaRules.Settings(w).Reach) : Settings(w).Reach;

    /// <summary>Fit and in the mood for company away from home.</summary>
    public static bool GoesOut(Settler s) => s is { Disease: null, Wound: null, Grief: <= 0, FadesUntil: null };

    public static bool HadCompany(GameWorld w, Settler s) => s.Evening is not null && (long)s.EveningAt == w.Day;

    public static double Mood(GameWorld w, Settler s, double now) =>
        s.Evening is { } kind && now - s.EveningAt < Settings(w).LastsDays ? Settings(w).Mood.GetValueOrDefault(Key(kind)) : 0;

    /// <summary>How much faster a child learns after an evening of tales.</summary>
    public static double Learning(GameWorld w, Settler s, double now) =>
        s.Evening == EveningKind.Tale && now - s.EveningAt < Settings(w).LastsDays ? Settings(w).TaleLearning : 1;

    public static string Key(EveningKind kind) => kind.ToString().ToLowerInvariant();

    public static bool IsAt(Settler s, SettlerActivity activity) => s.Activity == activity && s.CurrentStep is { Kind: StepKind.SpendEvening } && s.StepStarted;

    // ----- Bonfire -----

    /// <summary>Nobody sits outdoors in such weather.</summary>
    public static bool KeepsIndoors(GameWorld w) => Settings(w).IndoorWeather.Contains(w.Weather.Id);

    /// <summary>Fair weather, and wood to spare after what the homes may need.</summary>
    public static bool MayBurn(GameWorld w)
    {
        var rules = Settings(w);
        return rules.FireWood > 0 && !KeepsIndoors(w)
            && w.Storages().Sum(x => x.Storage.Available(rules.Fuel)) >= rules.FireWood + rules.FuelKept * w.SettlerCount;
    }

    /// <summary>Every so many days, and wherever there is no tavern, people gather by the fire.</summary>
    public static bool IsFireDay(GameWorld w) => TolokaRules.IsToday(w) || w.Day % Settings(w).FireEveryDays == 0;

    /// <summary>Open ground near the stores the wood comes from, with room around it and away from walls that could catch fire.</summary>
    public static Vec2? FirePlace(GameWorld w)
    {
        var start = w.Map.StartPosition;
        var centre = w.StoragesByDistance(start).Select(x => w.AccessPoint(x.Building.Id)).FirstOrDefault(x => x is not null);
        if (centre is not { } from) return null;
        var region = w.Nav.RegionOf(from);
        foreach (var room in new[] { 8, 6, 4.5, 3 }) // where the village is crowded, less will do
            for (var far = 4.0; far <= 24; far += 1.5)
                for (var i = 0; i < 12; i++)
                {
                    var at = from + Around(i * Math.PI / 6, far);
                    if (Clear(w, at, region, room)) return at;
                }
        return null;
    }

    /// <param name="room">Metres to the nearest building.</param>
    private static bool Clear(GameWorld w, Vec2 at, int region, double room)
    {
        if (region < 0 || w.Nav.RegionOf(at) != region) return false;
        for (var i = 0; i < 8; i++)
            for (var far = 1.5; far <= room; far += 1.5)
                if (at + Around(i * Math.PI / 4, far) is var p && (far <= 3 && !w.Nav.IsWalkable(p) || w.FindBuildingAt(p) is not null)) return false;
        return true;
    }

    private static Vec2 Around(double angle, double far) => new Vec2(Math.Cos(angle), Math.Sin(angle)) * far;

    /// <summary>A place of one's own around the fire.</summary>
    public static Vec2 SeatBy(GameWorld w, Vec2 fire, Settler s)
    {
        var seat = fire + Around(s.Id.Value * 2.39996, 1.8 + s.Id.Value % 3 * 0.7);
        return w.Nav.IsWalkable(seat) && w.Nav.RegionOf(seat) == w.Nav.RegionOf(fire) ? seat : fire + Around(0, 1.5);
    }

    /// <summary>Somebody is on the way with the wood.</summary>
    public static bool IsKindled(GameWorld w) =>
        w.EveningFire is { } fire && (fire.Lit || w.Settlers.Any(s => s.Plan.Skip(s.StepIndex).Any(p => p.Kind == StepKind.Kindle)));

    // ----- Tales -----

    /// <summary>A child old enough to listen, near enough and well; one that mourns is told a tale all the more.</summary>
    public static bool Listens(GameWorld w, Settler child, Vec2 to) =>
        FamilyRules.IsChild(w, child) && child is { Nursed: false, Disease: null, Wound: null } && child.Position.DistanceTo(to) <= Settings(w).TaleReach;

    /// <summary>The old one that tells tales now, or is about to, nearest to the child.</summary>
    public static Settler? TellerFor(GameWorld w, Settler child) =>
        w.Settlers.Where(o => TaleStep(o) is not null && Listens(w, child, o.Position) && w.Nav.RegionOf(o.Position) == w.Nav.RegionOf(child.Position))
            .OrderBy(o => FamilyRules.AreKin(o, child) ? 0 : 1).ThenBy(o => o.Position.DistanceTo(child.Position)).ThenBy(o => o.Id.Value).FirstOrDefault();

    public static TaskStep? TaleStep(Settler s) => s.Plan.Skip(s.StepIndex).FirstOrDefault(p => p.Activity == SettlerActivity.TellingTales);

    // ----- Company -----

    /// <summary>Who shares the evening with somebody where it is now.</summary>
    public static IEnumerable<Settler> Company(GameWorld w, Settler s)
    {
        if (s.CurrentStep is not { } step) return [];
        return w.Settlers.Where(o => o.Id != s.Id && step.Activity switch
        {
            SettlerActivity.HavingSupper => o.Home == s.Home && (o.Nursed || IsAt(o, SettlerActivity.HavingSupper)),
            SettlerActivity.TellingTales => IsAt(o, SettlerActivity.ListeningToTales) && o.CurrentStep!.Amount == s.Id.Value,
            SettlerActivity.ListeningToTales => IsAt(o, SettlerActivity.TellingTales) && o.Id.Value == step.Amount,
            SettlerActivity.ByTheFire => w.EveningFire is { Lit: true } && o.CurrentStep is { Building: null }
                && (IsAt(o, SettlerActivity.ByTheFire) || IsAt(o, SettlerActivity.TellingTales) || IsAt(o, SettlerActivity.ListeningToTales)),
            _ => IsAt(o, step.Activity) && o.CurrentStep!.Building == step.Building,
        });
    }

    public static EveningKind KindOf(SettlerActivity activity) => activity switch
    {
        SettlerActivity.HavingSupper => EveningKind.Supper,
        SettlerActivity.AtTheTavern => EveningKind.Tavern,
        SettlerActivity.ByTheFire => EveningKind.Fire,
        _ => EveningKind.Tale,
    };
}
