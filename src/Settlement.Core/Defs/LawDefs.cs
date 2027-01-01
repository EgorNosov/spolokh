namespace Settlement.Core.Defs;

/// <summary>Order in the community (law.json, stage С8).</summary>
public sealed record LawSettings
{
    /// <summary>The first day on which somebody may steal, counted from 1; 0 = there is no crime at all.</summary>
    public int FromDay { get; init; }
    public double WantEases { get; init; }
    public TheftDef Theft { get; init; } = new();
    public LarderDef Larder { get; init; } = new();
}

public sealed record TheftDef
{
    public double Want { get; init; } = 1;
    public double Chance { get; init; }
    public double MostChance { get; init; } = 1;
    public double ScarceDays { get; init; }
    public double TakesDays { get; init; }
    public double BarkWakes { get; init; }
    public double Neighbours { get; init; }
    public double Noticed { get; init; }
    public double PlentyDays { get; init; }
}

public sealed record LarderDef
{
    public int Step { get; init; } = 10;
    public int Most { get; init; }
    public double Below { get; init; }
    public double WeakBelow { get; init; }
}
