using Settlement.Simulation.World;

namespace Settlement.Balance;

/// <summary>What became of the great wolves of an orc settlement (stage "New troops", Д7).</summary>
public sealed class WolfTally(GameWorld w)
{
    public override string ToString() => $"{w.Worgs.All.Count} (of {w.Worgs.NextId - 1} ever), bitten {Said("покусав")}, cattle lost {Said("загриз")}, ran off {Said("утік до лісу")}, meat for {WorgRules.DaysOfFood(w) ?? 0:0} days";

    private int Said(string what) => w.EventLog.Count(e => e.Text.Contains(what, StringComparison.Ordinal));
}
