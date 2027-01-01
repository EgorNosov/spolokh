using Settlement.Simulation.Roads;
using Settlement.Simulation.World;

namespace Settlement.Simulation.Systems;

/// <summary>
/// Paths people tread by themselves: once a day grass grows back over the trodden ground (not in winter),
/// and what is trodden enough turns into a path and then into a road. A stage once reached is kept
/// until the ground is well below its limit, so paths do not flicker. Drawn dirt roads nobody walks grow over too.
/// </summary>
public sealed class TrailSystem : ISimulationSystem
{
    public int Interval => 10;

    public void Tick(SimContext c)
    {
        var w = c.World;
        if (w.Day <= w.Trails.Day) return;
        var days = w.Day - w.Trails.Day;
        w.Trails.Day = w.Day;
        var rules = w.Defs.Trails;
        var fade = rules.Fade * w.Season.Growth * days;
        var changed = new List<int>();
        foreach (var (cell, was) in w.Trails.Cells.ToList())
        {
            var bare = w.CanBeTrodden(cell);
            var wear = bare ? Math.Max(0, was.Wear - fade) : 0;
            var stage = StageOf(rules, wear, was.Stage);
            if (wear <= 0) w.Trails.Cells.Remove(cell);
            else w.Trails.Cells[cell] = new TrailCell(wear, stage);
            if (stage != was.Stage && bare) changed.Add(cell);
        }
        w.RefreshTrails(changed);
        foreach (var road in w.GrowOverRoads(rules.RoadFade * w.Season.Growth * days))
        {
            var place = (road.Start + road.End) * 0.5;
            c.Events.Publish(new RoadRemoved(road.Id));
            c.Events.Publish(new RoadOvergrown(road.Id, place));
        }
    }

    public static int StageOf(Settlement.Core.Defs.TrailSettings rules, double wear, int before)
    {
        var stage = 0;
        for (var i = 0; i < rules.Stages.Count; i++)
            if (wear >= rules.Stages[i] - (before > i ? rules.Keep : 0)) stage = i + 1;
        return stage;
    }
}
