using Settlement.Core.Events;
using Settlement.Core.Geometry;

namespace Settlement.Simulation.Roads;

public readonly record struct RoadId(int Value)
{
    public override string ToString() => $"R{Value}";
}

/// <summary>Straight road segment. Segments may overlap each other to form junctions.</summary>
public sealed record Road(RoadId Id, string DefId, Vec2 Start, Vec2 End, OrientedRect Footprint);

/// <summary>The stones of a road that is being cobbled (С5): so many of the needed ones lie already.</summary>
public sealed class RoadWork(string resource, int needed)
{
    public string Resource { get; } = resource;
    public int Needed { get; } = needed;
    public int Laid { get; set; }
    public double Share => (double)Laid / Needed;
}

public sealed record RoadPlaced(Road Road) : IDomainEvent;
/// <summary>Another load of stones lies on a road.</summary>
public sealed record RoadPaved(RoadId Id, bool Finished) : IDomainEvent;
public sealed record RoadRemoved(RoadId Id) : IDomainEvent;
/// <summary>Nobody walked a dirt road, and grass has taken it.</summary>
public sealed record RoadOvergrown(RoadId Id, Vec2 Place) : IDomainEvent;
/// <summary>A building took the place of parts of some roads.</summary>
public sealed record RoadsCut : IDomainEvent;
