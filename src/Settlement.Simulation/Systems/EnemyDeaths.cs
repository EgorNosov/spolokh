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
}
