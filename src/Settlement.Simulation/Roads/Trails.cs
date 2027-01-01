namespace Settlement.Simulation.Roads;

/// <summary>How trodden a map cell is: <paramref name="Wear"/> 0..1, and the stage it counts as (0 none, 1 a path, 2 a trodden road).</summary>
public readonly record struct TrailCell(double Wear, int Stage);

/// <summary>
/// Ground trodden by those who walk over it (cell index → how much). Steps wear it down as they are made;
/// once a day it grows over and its stage is looked at again (<see cref="Systems.TrailSystem"/>).
/// </summary>
public sealed class Trails
{
    /// <summary>Sorted, so that every walk through it goes in the same order.</summary>
    internal SortedDictionary<int, TrailCell> Cells { get; } = [];

    /// <summary>The day it was last looked at.</summary>
    public long Day { get; internal set; }

    /// <summary>Changes when the stage of any cell does (for the view; not saved).</summary>
    public int Version { get; internal set; }

    /// <summary>Changes when a drawn road grows over a little more (for the view; not saved).</summary>
    public int RoadVersion { get; internal set; }

    public IEnumerable<KeyValuePair<int, TrailCell>> All => Cells;
    public TrailCell At(int index) => Cells.GetValueOrDefault(index);
}
