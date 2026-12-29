using Settlement.Presentation.Noise;

namespace Settlement.Presentation.People;

/// <summary>
/// The sick cough and sneeze (stage С6): people.json "coughs" says which sickness makes which sound.
/// When a person does is a pure function of the person and the game time, so nothing is kept or saved.
/// </summary>
public sealed record Coughs
{
    /// <summary>Game seconds between two of one person, on the average; how long one lasts; the pixels the head goes down at zoom 1.</summary>
    public double Every { get; init; } = 9;
    public double Lasts { get; init; } = 0.7;
    public double Bow { get; init; } = 1.5;
    /// <summary>Disease → the sounds it makes (sound.json).</summary>
    public Dictionary<string, List<string>> Of { get; init; } = [];

    /// <summary>The cough a person has at a moment: which one it is (to be heard once), its sound, and how far it is through (0..1). Null = is quiet.</summary>
    public (long Turn, string Sound, double Through)? At(string? disease, long person, double time)
    {
        if (disease is null || !Of.TryGetValue(disease, out var sounds) || sounds.Count == 0) return null;
        var turn = (long)Math.Floor(time / Every + LatticeHash.Unit(person, 0, Salt));
        var start = (turn - LatticeHash.Unit(person, 0, Salt) + LatticeHash.Unit(person, turn, Salt) * (1 - Lasts / Every)) * Every;
        if (time < start || time >= start + Lasts) return null;
        return (turn, sounds[(int)(LatticeHash.Unit(person, turn, Salt + 1) * sounds.Count)], (time - start) / Lasts);
    }

    private const ulong Salt = 0xC0_06_4A_11UL;
}
