namespace Settlement.Simulation.Law;

/// <summary>Food taken from the common stores by night (stage С8). Plain data, saved as it is; the names outlive the people.</summary>
public sealed record TheftCase
{
    public int Id { get; init; }
    public long Day { get; init; }
    /// <summary>Settler id.</summary>
    public int Thief { get; init; }
    public string ThiefName { get; init; } = "";
    public string Resource { get; init; } = "";
    public int Amount { get; init; }
    /// <summary>Days of hunger that led to it, and whether it was more the children's than their own.</summary>
    public double Want { get; init; }
    public bool ForChildren { get; init; }
    /// <summary>The house it was carried to (building id).</summary>
    public int House { get; init; }
    /// <summary>Who saw it (settler id); null = nobody knows who it was.</summary>
    public int? Witness { get; set; }
    public string? WitnessName { get; set; }
    /// <summary>The watch stopped the thief, and the food went back.</summary>
    public bool Stopped { get; set; }
    /// <summary>It lies in the house.</summary>
    public bool Hidden { get; set; }
    /// <summary>The settlement has heard of it in the morning.</summary>
    public bool Told { get; set; }
}

/// <summary>What the settlement keeps of crimes, and what leads to them. Saved as it is.</summary>
public sealed class LawState
{
    /// <summary>Food set aside for those who cannot wait, in units of the food need.</summary>
    public int Larder { get; set; }
    /// <summary>Days of hunger still remembered, by settler id.</summary>
    public SortedDictionary<int, double> Want { get; init; } = [];
    public List<TheftCase> Cases { get; init; } = [];
    public int NextCase { get; set; } = 1;
    /// <summary>Food hidden at home: building id → resource → amount.</summary>
    public SortedDictionary<int, SortedDictionary<string, int>> Hoards { get; init; } = [];
    /// <summary>Who goes to steal this night (settler id), whether they have set out, and the case once they have the food.</summary>
    public int? Thief { get; set; }
    public bool Begun { get; set; }
    public int? Open { get; set; }
    /// <summary>This night it has been settled whether somebody goes; this morning what happened has been told.</summary>
    public bool Tempted { get; set; }
    public bool Dawned { get; set; }

    public LawState Copy() => new()
    {
        Larder = Larder, Want = new(Want), Cases = [.. Cases.Select(x => x with { })], NextCase = NextCase,
        Hoards = new(Hoards.ToDictionary(x => x.Key, x => new SortedDictionary<string, int>(x.Value, StringComparer.Ordinal))),
        Thief = Thief, Begun = Begun, Open = Open, Tempted = Tempted, Dawned = Dawned,
    };
}
