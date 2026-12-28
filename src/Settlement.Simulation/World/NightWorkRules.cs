using Settlement.Core.Defs;
using Settlement.Simulation.Buildings;
using Settlement.Simulation.Population;

namespace Settlement.Simulation.World;

/// <summary>
/// The night shift of a workshop (realism stage С4): a second set of workers who sleep by day and work from the evening
/// to the morning by the light of a fire. Pure functions of the state; who is on it is up to <see cref="Systems.LaborSystem"/>.
/// </summary>
public static class NightWorkRules
{
    public static NightWorkSettings Settings(GameWorld w) => w.Defs.Population.NightWork;

    /// <summary>Such a building may have a night shift.</summary>
    public static bool Allows(GameWorld w, BuildingDef def) => Settings(w).Enabled && SleepRules.Settings(w).Enabled && EveningRules.Settings(w).Enabled && def.NightShift;

    /// <summary>The player has set one up here.</summary>
    public static bool IsOn(GameWorld w, BuildingId id) => w.GetState(id) is { NightShift: true } && w.GetBuilding(id) is { } b && Allows(w, w.Defs.Building(b.DefId));

    /// <summary>Belongs to a night shift: works by night, sleeps by day.</summary>
    public static bool Keeps(GameWorld w, Settler s) => s is { NightShift: true, IsSoldier: false, Workplace: { } job } && IsOn(w, job);

    /// <summary>How many people the building may take in all its shifts.</summary>
    public static int Places(GameWorld w, BuildingId id, int perShift) => IsOn(w, id) ? perShift * 2 : perShift;

    /// <summary>The hours of the night shift: from the end of the others' work until they get up.</summary>
    public static bool IsShift(GameWorld w, double seconds) =>
        w.DayPosition(seconds) is var now && (now >= EveningRules.Begins(w, seconds) || now < SleepRules.Hours(w, seconds).Wake);

    public static bool HasLight(GameWorld w, BuildingId id, long tick) => w.GetState(id) is { } state && state.LightUntil > tick;

    /// <summary>Candles for one light are in the stores (С5).</summary>
    public static bool HasCandles(GameWorld w) =>
        Settings(w).Candles is { Resource.Length: > 0 } candles && w.Storages().Any(x => x.Storage.Available(candles.Resource) >= candles.Amount);

    /// <summary>What the next light is made with: candles while there are any, else wood.</summary>
    public static (string Resource, int Amount) Light(GameWorld w) =>
        HasCandles(w) ? (Settings(w).Candles.Resource, Settings(w).Candles.Amount) : (Settings(w).Fuel, Settings(w).Wood);

    /// <summary>Candles, or wood to spare for light: the homes come first.</summary>
    public static bool MayBurn(GameWorld w) =>
        HasCandles(w) || w.Storages().Sum(x => x.Storage.Available(Settings(w).Fuel)) >= Settings(w).Wood + Settings(w).FuelKept * w.SettlerCount;

    /// <summary>Works by the fire now.</summary>
    public static bool IsWorking(GameWorld w, Settler s) => s is { CurrentStep.Kind: StepKind.Produce, StepStarted: true } && Keeps(w, s);

    private static bool ByCandles(GameWorld w, Settler s) => s.Workplace is { } job && w.GetState(job) is { Candlelight: true };

    /// <summary>By a small fire work goes slower than by daylight; by candles nearly as fast.</summary>
    public static double WorkSpeed(GameWorld w, Settler s) => !Keeps(w, s) ? 1 : ByCandles(w, s) ? Settings(w).Candles.WorkSpeed : Settings(w).WorkSpeed;

    /// <summary>Chance, in so many days, that this worker's light sets the workshop on fire; the tired take less care.</summary>
    public static double FireChance(GameWorld w, Settler s, double days) =>
        Settings(w).FirePerDay * days * (ByCandles(w, s) ? Settings(w).Candles.Fire : 1) * (1 + (Settings(w).TiredFire - 1) * SleepRules.Burden(w, s));

    /// <summary>Wood one workshop burns in a night.</summary>
    public static double WoodPerNight(GameWorld w, double seconds) => LightsPerNight(w, seconds) * Settings(w).Wood;

    /// <summary>How many times a night the light is made anew.</summary>
    public static double LightsPerNight(GameWorld w, double seconds) =>
        Math.Ceiling((1 - EveningRules.Begins(w, seconds) + SleepRules.Hours(w, seconds).Wake) / Settings(w).LightDays);
}
