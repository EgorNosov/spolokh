namespace Settlement.Core.Defs;

/// <summary>Livestock (livestock.json, stage С5).</summary>
public sealed record LivestockSettings
{
    /// <summary>TEMP (Х1): without hay the satiety does not fall below this in winter.</summary>
    public double WinterFloor { get; init; }
    public double StarveDays { get; init; } = 5;
    public double RecoverDays { get; init; } = 8;
    public double StrayDays { get; init; } = 3;
    public double FillTime { get; init; } = 130;
    public double[] GrazeTime { get; init; } = [8, 20];
    public double Spread { get; init; } = 9;
    public double HerderLeaves { get; init; } = 90;
    public double BackBeforeSunset { get; init; }
    public double MaxSnow { get; init; } = 1;
    public List<string> IndoorWeather { get; init; } = [];
    public double BreedHealth { get; init; }
    public double BreedSatiety { get; init; }
    public GrassSettings Grass { get; init; } = new();
    public List<AnimalDef> Kinds { get; init; } = [];
    public DroverSettings Drover { get; init; } = new();
    public OutingSettings Outing { get; init; } = new();
}

public sealed record GrassSettings
{
    public double Square { get; init; } = 8;
    public List<string> Terrain { get; init; } = [];
    public double PerCell { get; init; }
    public double Growth { get; init; }
    public double Roots { get; init; }
    public double Least { get; init; }
    public double Leave { get; init; }
}

public sealed record AnimalDef
{
    public string Id { get; init; } = "";
    /// <summary>A grown female.</summary>
    public string Name { get; init; } = "";
    public string Male { get; init; } = "";
    public string Young { get; init; } = "";
    /// <summary>"Five …".</summary>
    public string Many { get; init; } = "";
    /// <summary>Places it takes in a pen.</summary>
    public double Room { get; init; } = 1;
    /// <summary>Units of grass a grown one eats a day.</summary>
    public double Eats { get; init; }
    /// <summary>Days from full to empty.</summary>
    public double HungerDays { get; init; } = 1;
    public double Speed { get; init; } = 1;
    public double AdultDays { get; init; }
    public double LifeDays { get; init; }
    public string BreedSeason { get; init; } = "";
    /// <summary>Chance a day in the season that a female with a male in the herd conceives.</summary>
    public double Conceive { get; init; }
    public double Gestation { get; init; }
    public double Twins { get; init; }
    /// <summary>Names; empty = nobody names them.</summary>
    public List<string> Names { get; init; } = [];
    public List<string> MaleNames { get; init; } = [];
}

public sealed record DroverSettings
{
    /// <summary>First and last day of the year he may come.</summary>
    public int[] Days { get; init; } = [0, 0];
    public double StayDays { get; init; }
    public double WalkSpeed { get; init; } = 1;
    /// <summary>What he takes in place of coins.</summary>
    public string Barter { get; init; } = "";
    /// <summary>Empty = he never comes.</summary>
    public List<DroverOfferDef> Offers { get; init; } = [];
}

public sealed record DroverOfferDef
{
    public string Kind { get; init; } = "";
    /// <summary>"female" or "male".</summary>
    public string Sex { get; init; } = "female";
    public double AgeDays { get; init; }
    public int Coins { get; init; }
    public int Grain { get; init; }
}

public sealed record OutingSettings
{
    public string Season { get; init; } = "";
    public int Heads { get; init; }
    public string Need { get; init; } = "";
    public double Value { get; init; }
}

/// <summary>A pen: room for a herd, and how far its herder takes it.</summary>
public sealed record HerdingDef
{
    public double Radius { get; init; }
    public double Places { get; init; }
}
