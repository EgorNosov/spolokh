using Settlement.Core.Geometry;
using Settlement.Simulation.Buildings;

namespace Settlement.Simulation.Population;

/// <summary>Military part of a settler who became a soldier (squads live in the Military module).</summary>
public sealed class SoldierInfo(string unit, int squad)
{
    public string Unit { get; } = unit;
    public int Squad { get; set; } = squad;
    /// <summary>Controlled by the military system this tick (fighting or following an order).</summary>
    public bool OnDuty { get; set; }
    /// <summary>Its weapons and armour, those that wear out (С7, К2).</summary>
    public List<Military.GearPiece> Gear { get; init; } = [];
    /// <summary>The will to fight, 0..1 (С7, <see cref="World.MoraleRules"/>).</summary>
    public double Spirit { get; set; } = 1;
    /// <summary>Lost heart: runs to the barracks and heeds no orders until calm again.</summary>
    public bool Broken { get; set; }
    /// <summary>Seasons it has served without pay (С7, К4).</summary>
    public int Unpaid { get; set; }
    /// <summary>Was taught by a veteran.</summary>
    public bool Drilled { get; set; }
    /// <summary>Its turn to sleep at the post.</summary>
    public bool Resting { get; set; }
    /// <summary>In the saddle of its great wolf (Д7).</summary>
    public bool Mounted { get; set; }
    /// <summary>Tower the soldier sits in, if garrisoned.</summary>
    public BuildingId? GarrisonedIn { get; set; }
    public double Cooldown { get; set; }
    /// <summary>Enemy being fought.</summary>
    public int? Target { get; set; }
    public double RepathTimer { get; set; }
    public Vec2 PathGoal { get; set; }
}
