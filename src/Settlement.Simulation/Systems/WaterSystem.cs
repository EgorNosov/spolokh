using Settlement.Simulation.Buildings;
using Settlement.Simulation.Population;
using Settlement.Simulation.World;

namespace Settlement.Simulation.Systems;

/// <summary>Wells gather mud, most of it in storms, and people notice when the water goes foul (С6, Б2).</summary>
public sealed class WaterSystem : ISimulationSystem
{
    public int Interval => 10;

    public void Tick(SimContext c)
    {
        var w = c.World;
        var rules = w.Defs.Threats.Sickness.Silt;
        var mud = WaterRules.MudPerDay(w) * c.Dt * Interval / w.Defs.Calendar.SecondsPerDay;
        foreach (var b in w.Buildings)
        {
            if (!WaterRules.IsWell(w, b.Id) || w.GetState(b.Id) is not { IsComplete: true } state) continue;
            state.Silt = Math.Max(state.Silt, Math.Min(rules.Most, state.Silt + mud));
            var dirt = WaterRules.Dirt(w, b.Id);
            if (state.Foul) state.Foul = dirt >= rules.Foul / 2; // a little better is not yet good
            else if (dirt >= rules.Foul)
            {
                state.Foul = true;
                // Told by whoever drank from it last.
                var by = w.Settlers.Where(s => s.DrankAt == b.Id && !FamilyRules.IsChild(w, s)).OrderByDescending(s => s.DrankWhen).ThenBy(s => s.Id.Value).FirstOrDefault();
                c.Events.Publish(new WellFouled(b.Id, by?.Id));
            }
        }
    }
}
