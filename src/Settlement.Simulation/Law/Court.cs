using Settlement.Core.Geometry;

namespace Settlement.Simulation.Law;

/// <summary>What may be said over somebody accused (stage С8, Л2); there is no death penalty by design.</summary>
public enum Verdict
{
    /// <summary>There is no proof.</summary>
    LetGo,
    Forgive,
    /// <summary>Works for the village in the evenings too.</summary>
    Work,
    Jail,
    Exile,
}

/// <summary>A case before the community: it gathers in the evening and waits for the player's word. Plain data, saved as it is.</summary>
public sealed record Trial
{
    /// <summary>Id of the <see cref="TheftCase"/>.</summary>
    public int Case { get; init; }
    /// <summary>Settler id.</summary>
    public int Accused { get; init; }
    public string Name { get; init; } = "";
    /// <summary>Nobody saw it: this one is only suspected.</summary>
    public bool Doubt { get; init; }
    /// <summary>The player's word; it may be changed until it is said aloud.</summary>
    public Verdict? Said { get; set; }
    /// <summary>People stand around the accused now.</summary>
    public bool Sits { get; set; }
    public Vec2 Place { get; set; }
    /// <summary>Evenings they have waited in vain, and the day of the last one.</summary>
    public int Evenings { get; set; }
    public long Evening { get; set; } = -1;
}

/// <summary>Under lock in a stockade (building id) until a moment in game days.</summary>
public sealed record Sentence(int Prison, double Until);

/// <summary>On the way out of the settlement for ever; gone at the latest at <paramref name="Until"/> (game days).</summary>
public sealed record Departure(Vec2 To, double Until);

/// <summary>Somebody driven out, or one who went with them (<paramref name="With"/> = whom).</summary>
public sealed record Exile(int Id, string Name, string Race, long Day, int? With);
