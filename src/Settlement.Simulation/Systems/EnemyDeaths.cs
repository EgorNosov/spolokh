using Settlement.Core.Randomness;
using Settlement.Simulation.Military;
using Settlement.Simulation.Population;
using Settlement.Simulation.World;

namespace Settlement.Simulation.Systems;

/// <summary>Shared rule for an enemy's death, used by every system that deals damage (not a system itself).</summary>
internal static class EnemyDeaths
{
    /// <summary>Removes a dead enemy; goods it carried go back to the nearest storages.</summary>
    /// <param name="by">Who struck the last blow, if one of the people did.</param>
    public static void Kill(SimContext c, Enemy target, Settler? by = null)
    {
        var w = c.World;
        if (Throw(c, target)) return;
        if (!w.RemoveEnemy(target.Id)) return;
        GearRules.DropOf(w, target, w.Raids.FirstOrDefault(r => r.Id == target.Raid) is { } band && MoraleRules.IsChief(band, target), c.Tick * c.Dt / w.Defs.Calendar.SecondsPerDay);
        MoraleRules.Lost(w, target, w.Raids.FirstOrDefault(r => r.Id == target.Raid), w.Defs.Military.Morale.Fallen);
        if (by is not null) SkillRules.Slew(w, by, target.DefId);
        if (target.LootResource is { } res && target.LootAmount > 0) w.AddToStorages(res, target.LootAmount, target.Position);
        if (w.Raids.FirstOrDefault(r => r.Id == target.Raid) is { } raid)
        {
            raid.Killed++;
            if (raid.Risen is { } risen)
            {
                RisenRules.Fall(w, raid, target.Position, slain: true);
                w.Log(raid.EventId, $"Упиря здолано. {risen.Name} більше не встане: поховайте тіло", new Threats.EventPlace(target.Position), major: true);
            }
            CaptiveRules.TakeBanner(w, c.Events, raid, target);
            if (HeadRules.Hunter(w, target) is { } hunter)
            {
                w.Heads.Add(new MonsterHead(target.DefId, ClanRules.KnownAs(w, hunter), w.Day));
                c.Events.Publish(new HeadTaken(target.DefId, hunter.Id));
            }
            // A faction's warrior killed: that faction's army is smaller.
            if (raid.Faction is { } id && w.Diplomacy.Get(id) is { } faction)
                faction.Strength = Math.Max(0, faction.Strength - w.Defs.Diplomacy.StrengthPerKill * TroopRules.Worth(w, target.DefId));
        }
        c.Events.Publish(new EnemyKilled(target.Id, target.DefId));
        c.Events.Publish(new EnemyRemoved(target.Id));
    }

    /// <summary>A rider who is no leader may leave the saddle alive, or his beast may fight on alone: one of the two falls, the other takes the place in the band.</summary>
    private static bool Throw(SimContext c, Enemy e)
    {
        var w = c.World;
        if (w.Defs.Enemy(e.DefId).Thrown is not { } fall || w.GetEnemy(e.Id) is null || w.Raids.FirstOrDefault(r => r.Id == e.Raid) is not { } raid || raid.Led && MoraleRules.IsChief(raid, e)) return false;
        var roll = new DeterministicRng(w.Seed ^ (0x9E3779B97F4A7C15UL * (ulong)(e.Id + 1)) ^ 0x7A11UL).NextDouble();
        var beastLives = roll >= fall.Chance;
        if (roll >= fall.Chance + fall.BeastChance) return false;
        w.RemoveEnemy(e.Id);
        if (e.LootResource is { } res && e.LootAmount > 0) w.AddToStorages(res, e.LootAmount, e.Position);
        var now = w.AddEnemy(beastLives ? fall.Beast : fall.Rider, raid.Id, e.Position);
        (now.PreviousPosition, now.Hp, now.Spirit) = (e.Position, w.EnemyMaxHp(now) * fall.Health, e.Spirit);
        raid.Members[raid.Members.IndexOf(e.Id)] = now.Id;
        // What fell was a part of the faction's strength; the rest is counted when the other falls.
        if (raid.Faction is { } id && w.Diplomacy.Get(id) is { } faction)
            faction.Strength = Math.Max(0, faction.Strength - w.Defs.Diplomacy.StrengthPerKill * Math.Max(0, TroopRules.Worth(w, e.DefId) - TroopRules.Worth(w, now.DefId)));
        c.Events.Publish(new RiderThrown(e.Id, now.Id, beastLives));
        c.Events.Publish(new EnemyRemoved(e.Id));
        c.Events.Publish(new EnemySpawned(now));
        return true;
    }
}
