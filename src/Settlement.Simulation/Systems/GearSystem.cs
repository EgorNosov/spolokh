using Settlement.Simulation.Military;
using Settlement.Simulation.World;

namespace Settlement.Simulation.Systems;

/// <summary>What lies on the field rusts away, and banners pass from hand to hand (stage С7, К2). Mending and gathering are work of the settlers (<see cref="SettlerSystem"/>).</summary>
public sealed class GearSystem : ISimulationSystem
{
    public int Interval => 5;

    public void Tick(SimContext c)
    {
        var w = c.World;
        if (w.FieldGear.Count > 0)
        {
            var now = c.Tick * c.Dt / w.Defs.Calendar.SecondsPerDay;
            w.FieldGear.RemoveAll(g => g.Taker is null && now - g.Since > GearRules.Settings(w).FieldDays);
        }
        var today = c.Tick * c.Dt / w.Defs.Calendar.SecondsPerDay;
        foreach (var b in w.Buildings)
        {
            var state = w.GetState(b.Id)!;
            if (state.Arrows > 0 && today >= state.ArrowsUntil) state.Arrows = 0;
            if (state.Buckets > 0 && today >= state.BucketsUntil) state.Buckets = 0;
        }
        // Mended while the stores were full: put away once there is room.
        if (w.WornGear.Find(g => g.Name is null && !GearRules.IsOrdered(w, g.Item) && g.Condition >= GearRules.Settings(w).AsNewFrom) is { } waits)
        {
            w.WornGear.Remove(waits);
            GearRules.PutAway(w, waits, w.Map.StartPosition);
        }
        CraftRules.HandOver(w);
        foreach (var squad in w.Squads.Values)
        {
            if (squad.Banner) Carry(c, squad);
            LeaderRules.HandOver(w, squad);
        }
    }

    private static void Carry(SimContext c, Squad squad)
    {
        var w = c.World;
        var bearer = BannerRules.Bearer(w, squad);
        if (bearer is { Soldier.Broken: false }) { squad.BannerAt = bearer.Position; return; }
        // Away with the bearer on a campaign.
        if (bearer is null && squad.Bearer is { } away && squad.Members.Any(m => m.Value == away)) return;
        var near = MoraleRules.Settings(w).Near;
        var danger = MoraleRules.Foes(w, squad.BannerAt).Any();
        var next = BannerRules.Choose(w, squad, danger ? s => s.Position.DistanceTo(squad.BannerAt) <= near : null);
        if (next is not null)
        {
            squad.Bearer = next.Id.Value;
            squad.BannerAt = next.Position;
            c.Events.Publish(new BannerPassed(squad.Id, next.Id));
            return;
        }
        if (!danger && squad.Members.Count > 0) return; // they all ran, but nobody is there to take it: whoever is calm first picks it up
        (squad.Banner, squad.Bearer) = (false, null);
        foreach (var id in squad.Members)
            if (w.GetSettler(id) is { } s) MoraleRules.Scare(w, s, BannerRules.Settings(w).Lost);
        c.Events.Publish(new BannerLost(squad.Id, squad.BannerAt));
    }
}
