using Settlement.Core.Geometry;

namespace Settlement.Simulation.Military;

/// <summary>One weapon or suit of armour and how good it still is (stage С7, К2): 1 = new, 0 = of hardly any use.</summary>
public sealed record GearPiece
{
    /// <summary>The resource it is made as.</summary>
    public string Item { get; init; } = "";
    public double Condition { get; set; } = 1;
    /// <summary>The name it was given for a deed (С7, К4), what for, and whose it was before (null = the one who earned it still has it).</summary>
    public string? Name { get; set; }
    public string? Deed { get; set; }
    public string? From { get; set; }
}

/// <summary>A piece lying where its owner fell, until somebody brings it in or it rusts away.</summary>
public sealed record FieldGear
{
    public int Id { get; init; }
    public GearPiece Piece { get; init; } = new();
    public Vec2 Position { get; set; }
    /// <summary>Game days with the fraction.</summary>
    public double Since { get; init; }
    /// <summary>The settler who goes for it or carries it.</summary>
    public int? Taker { get; set; }
    public bool Carried { get; set; }
}

public enum DuelPhase { Offered, Fighting, Won, Lost, Refused, Drawn }

/// <summary>The leader of a band calls the commander of a squad out (С7, К2). While it is offered or fought, the others stand and watch.</summary>
public sealed record Duel
{
    public int Squad { get; init; }
    public int Champion { get; init; }
    public int Chief { get; init; }
    /// <summary>The leader is so many times stronger than he looks.</summary>
    public double Luck { get; init; } = 1;
    public DuelPhase Phase { get; set; }
    /// <summary>Game seconds left to answer, then to fight it out.</summary>
    public double Left { get; set; }
    public bool Going => Phase is DuelPhase.Offered or DuelPhase.Fighting;
}
