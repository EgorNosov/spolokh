namespace Settlement.Core.Defs;

/// <summary>Great wolves of the settlement (worgs.json, stage "New troops", Д7). No race = nobody keeps them.</summary>
public sealed record WorgSettings
{
    public string Race { get; init; } = "";
    /// <summary>How one fights and how fast it runs: an enemy of threats.json.</summary>
    public string Enemy { get; init; } = "";
    public WorgStartDef Start { get; init; } = new();
    public List<string> Food { get; init; } = [];
    public double Eats { get; init; }
    public double CubEats { get; init; }
    /// <summary>People leave the wolves the last meat for so many days.</summary>
    public double Kept { get; init; }
    public double GrownDays { get; init; }
    public double TameDays { get; init; } = 1;
    public double BreedDays { get; init; }
    public int LitterMin { get; init; } = 1;
    public int LitterMax { get; init; } = 1;
    public double BreedFood { get; init; }
    public int Whines { get; init; }
    public int Kills { get; init; }
    public int Bites { get; init; }
    public int Leaves { get; init; }
    /// <summary>The bite of a hungry one against the blow it strikes an enemy with.</summary>
    public double BiteHarm { get; init; }
    public double Hears { get; init; }
    public double HearsDay { get; init; }
    public double Post { get; init; }
    public double Power { get; init; } = 1;
    public double FallsWithRider { get; init; }
    public double HealPerDay { get; init; }
    public WorgBondDef Bond { get; init; } = new();
    public WorgHuntDef Hunt { get; init; } = new();
    public WorgSongDef Song { get; init; } = new();
    public string Faction { get; init; } = "";
    public double CubFrom { get; init; }
    public int CubPrice { get; init; }
    public double GiftFrom { get; init; }
    public List<string> MaleNames { get; init; } = [];
    public List<string> FemaleNames { get; init; } = [];
}

/// <summary>It mourns a rider it carried for <see cref="Days"/>.</summary>
public sealed record WorgBondDef
{
    public int Days { get; init; } = 1;
    /// <summary>For so many days; 0 = it does not.</summary>
    public double Mourns { get; init; }
    public double Growls { get; init; }
}

public sealed record WorgHuntDef
{
    public double Yield { get; init; } = 1;
    public double Near { get; init; }
}

public sealed record WorgSongDef
{
    public double Sleep { get; init; } = 1;
}

public sealed record WorgStartDef
{
    public bool Pair { get; init; }
    public string Building { get; init; } = "";
    public double Within { get; init; }
    public Dictionary<string, int> Food { get; init; } = [];
}

/// <summary>What the neighbours think of a settlement founded by a race before they know it (diplomacy.json, "prejudices", Д7).</summary>
public sealed record PrejudiceDef
{
    public string Race { get; init; } = "";
    /// <summary>Added to the temper of everybody who does not trust the settlement yet.</summary>
    public double Attitude { get; init; }
    /// <summary>Their merchants ask so many times more.</summary>
    public double Markup { get; init; } = 1;
    /// <summary>From this attitude on they trust it, for good. Until then they send no specialists.</summary>
    public double TrustFrom { get; init; }
    /// <summary>Its own kind (faction id → added to its temper): they trust from the first day and ask for no tribute.</summary>
    public Dictionary<string, double> Friends { get; init; } = [];
}
