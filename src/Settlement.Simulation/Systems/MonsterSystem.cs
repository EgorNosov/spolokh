using Settlement.Simulation.Military;
using Settlement.Simulation.World;

namespace Settlement.Simulation.Systems;

/// <summary>The unburied dead (Д5): tells of those who lie too long, and lets one rise by night. What it does then is the business of <see cref="EnemySystem"/>.</summary>
public sealed class MonsterSystem : ISimulationSystem
{
    public int Interval => 10;

    public void Tick(SimContext c)
    {
        var w = c.World;
        if (w.BodyCount == 0 || !RisenRules.Enabled(w)) return;
        var now = c.Tick * c.Dt / w.Defs.Calendar.SecondsPerDay;
        foreach (var body in w.Bodies)
        {
            if (body.Warned || body.Bearer is not null || !RisenRules.IsRestless(w, body, now)) continue;
            body.Warned = true;
            c.Events.Publish(new BodyRestless(body.Id, body.Position));
        }
        // Once a night, when everybody is in bed.
        if (!w.Night || w.LastRisenRoll == w.Day || w.DayPosition(c.Tick * c.Dt) < Midnight) return;
        w.LastRisenRoll = w.Day;
        if (w.Day >= w.RisenRestsUntil && RisenRules.Rises(w, now) is { } risen) RisenRules.Rise(w, c.Events, risen, c.Tick * c.Dt);
    }

    /// <summary>The hour it happens, as a share of the day: past bedtime, and still in the day that began in the morning.</summary>
    private const double Midnight = 0.93;
}
