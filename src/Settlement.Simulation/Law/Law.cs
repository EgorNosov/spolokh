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
    /// <summary>The thief owned up, or the truth came out by itself (Л2).</summary>
    public bool Confessed { get; set; }
    /// <summary>People had somebody in mind though nobody saw it.</summary>
    public bool Suspected { get; set; }
    /// <summary>What was said, over whom (settler id), and whether without proof; when the truth comes out after that.</summary>
    public Verdict? Verdict { get; set; }
    public int? Accused { get; set; }
    public bool Doubt { get; set; }
    public long? TruthDay { get; set; }
    /// <summary>The one punished for it without guilt (settler id).</summary>
    public int? Wronged { get; set; }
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
    /// <summary>The case before the community now (Л2).</summary>
    public Trial? Court { get; set; }
    /// <summary>Who works off a theft until when, who sits in a stockade, and who is leaving for ever: by settler id.</summary>
    public SortedDictionary<int, double> Penance { get; init; } = [];
    public SortedDictionary<int, Sentence> Jailed { get; init; } = [];
    public SortedDictionary<int, Departure> Leaving { get; init; } = [];
    public List<Exile> Exiles { get; init; } = [];

    public LawState Copy() => new()
    {
        Larder = Larder, Want = new(Want), Cases = [.. Cases.Select(x => x with { })], NextCase = NextCase,
        Hoards = new(Hoards.ToDictionary(x => x.Key, x => new SortedDictionary<string, int>(x.Value, StringComparer.Ordinal))),
        Thief = Thief, Begun = Begun, Open = Open, Tempted = Tempted, Dawned = Dawned,
        Court = Court is null ? null : Court with { }, Penance = new(Penance), Jailed = new(Jailed), Leaving = new(Leaving), Exiles = [.. Exiles],
    };
}
