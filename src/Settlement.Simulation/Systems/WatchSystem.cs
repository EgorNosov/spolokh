using Settlement.Simulation.Military;
using Settlement.Simulation.Population;
using Settlement.Simulation.Threats;
using Settlement.Simulation.World;

namespace Settlement.Simulation.Systems;

/// <summary>
/// The night watch (realism stage С4). By night enemies and fires are a secret until somebody notices them; at dawn
/// everything comes to light. A watchman who gets close to a thief scares it off, and it drops what it took.
/// </summary>
public sealed class WatchSystem : ISimulationSystem
{
    public int Interval => 5;

    public void Tick(SimContext c)
    {
        var w = c.World;
        w.Night = WatchRules.IsNight(w, c.Tick * c.Dt);
        var now = c.Tick * c.Dt / w.Defs.Calendar.SecondsPerDay;
        foreach (var raid in w.Raids.Where(r => r.Unseen).ToList())
        {
            // What lies in a marsh is noticed by whoever comes near enough, at any hour (Д5).
            if (raid.Members.Select(w.GetEnemy).OfType<Enemy>().FirstOrDefault(e => LurkerRules.Lies(w, e)) is { } lies)
            {
                if (w.Settlers.FirstOrDefault(s => !s.Sheltered && !SleepRules.IsAsleep(s) && s.Position.DistanceTo(lies.Position) <= w.InSight(WatchRules.Settings(w).Awake)) is { } near) Sightings.See(w, raid, near);
                continue;
            }
            if (!w.Night) { Sightings.See(w, raid, null, "На світанку помічено"); continue; }
            foreach (var id in raid.Members)
            {
                if (w.GetEnemy(id) is not { } e) continue;
                if (WatchRules.Spotter(w, e) is { } by) { Sightings.See(w, raid, by); break; }
                if (WorgRules.Guard(w, e.Position) is { } wolf)
                {
                    Sightings.See(w, raid, null, $"Загарчав лютововк {wolf.Name}");
                    c.Events.Publish(new Worgs.WorgHeard(wolf.Id, wolf.Position, true));
                    break;
                }
                if (YardRules.Guard(w, e.Position, now) is not { } dog) continue;
                Sightings.See(w, raid, null, $"Загавкав {dog.Name}");
                c.Events.Publish(new Livestock.DogBarked(dog.Id, dog.Position));
                break;
            }
        }
        foreach (var b in w.Buildings)
        {
            if (w.GetState(b.Id) is not { FireUnseen: true } state) continue;
            if (!state.Burning) { state.FireUnseen = false; continue; }
            var by = w.Night ? WatchRules.SpotterOfFire(w, b) : null;
            if (by is null && w.Night && state.Fire < WatchRules.Settings(w).FireRoars) continue;
            state.FireUnseen = false;
            c.Events.Publish(new FireStarted(b.Id));
            w.Log(LogEntry.NightFire, $"Уночі пожежа: {w.Defs.Building(b.DefId).Name}. {(by is null ? "Помітили пізно." : $"{Sightings.Who(w, by)}.")}", new EventPlace(b.Position, b.Id), bad: true, major: true);
        }
        if (w.Night && w.EnemyCount > 0) ScareThieves(w);
    }

    private static void ScareThieves(GameWorld w)
    {
        foreach (var e in w.Enemies)
        {
            var timid = w.Defs.Enemy(e.DefId).FearsTorch;
            if (!timid && !WatchRules.IsThief(w, e) || e.Leaving && !e.Laden || WatchRules.IsUnseen(w, e)) continue;
            var by = w.Settlers.FirstOrDefault(s => WatchRules.IsOnWatch(w, s) && s.Position.DistanceTo(e.Position) <= WatchRules.Settings(w).Scares);
            if (by is null) continue;
            e.Leaving = true;
            if (timid)
            {
                w.Log(w.Raids.FirstOrDefault(r => r.Id == e.Raid)?.EventId ?? e.DefId, $"{w.Defs.Enemy(e.DefId).Name} злякався смолоскипа й побрів туди, де лежав ({by.Name})", new EventPlace(e.Position), major: true);
                continue;
            }
            if (e.LootResource is { } loot && e.LootAmount > 0)
            {
                w.AddToStorages(loot, e.LootAmount, e.Position);
                w.Log(LogEntry.Theft, $"Сторожа наздогнала злодія: {w.Defs.Resource(loot).Name} {e.LootAmount} повернуто ({by.Name}).", new EventPlace(e.Position));
                SkillRules.Did(w, by, "thief");
            }
            if (e.Driving is { } led && w.Livestock.Animals.GetValueOrDefault(led) is { } saved)
            {
                w.Log(LogEntry.Theft, $"Сторожа наздогнала злодія й відбила худобу: {HerdRules.Def(w, saved).Name} ({by.Name}).", new EventPlace(e.Position));
                SkillRules.Did(w, by, "thief");
            }
            (e.LootResource, e.LootAmount, e.Driving) = (null, 0, null);
        }
    }
}

/// <summary>What happens when enemies are noticed: shared by the watch and by those who are attacked (not a system itself).</summary>
internal static class Sightings
{
    public static string Who(GameWorld w, Settler s) =>
        s.IsSoldier ? $"Помітив пост: {s.Name}" : WatchRules.IsOnWatch(w, s) ? $"Помітила сторожа: {s.Name}" : SleepRules.IsAsleep(s) ? $"Розбудив шум: {s.Name}" : $"Помітили випадково: {s.Name}";

    /// <param name="by">Who noticed them; null = see <paramref name="how"/>.</param>
    public static void See(GameWorld w, Raid raid, Settler? by, string how = "Їх виказав шум")
    {
        if (!raid.Unseen) return;
        raid.Unseen = false;
        var here = raid.Members.Select(w.GetEnemy).OfType<Enemy>().ToList();
        if (here.Count == 0) return;
        var what = w.Defs.Threats.Events.FirstOrDefault(e => e.Id == raid.EventId)?.Message
            ?? (WatchRules.IsThief(w, here[0]) ? "Злодій у селі! Він повільний: пошліть солдатів або озбройте людей." : $"{w.Defs.Enemy(raid.Enemy).Name} ×{here.Count} біля села!");
        w.Log(raid.EventId, $"{what} {(by is null ? how : Who(w, by))}.", new EventPlace(here[0].Position, Raid: raid.Id), bad: true, major: true);
    }
}
