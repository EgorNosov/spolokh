using Settlement.Simulation.Population;

namespace Settlement.Presentation.People;

/// <summary>What is read in a face from close by (stage С6).</summary>
public enum Face { Calm, Glad, Sad, Sick }

public static class Faces
{
    private const double GladFrom = 0.75, SadBelow = 0.4;
    /// <summary>A face does not change to and fro at the very line.</summary>
    private const double Slack = 0.04;

    /// <param name="was">The face it has now.</param>
    public static Face Of(Settler s, Face was = Face.Calm)
    {
        if (s.Disease is not null) return Face.Sick;
        if (s.Grief > 0 || s.Soldier is { Broken: true } || s.Mood < SadBelow + (was == Face.Sad ? Slack : 0)) return Face.Sad;
        return s.Mood >= GladFrom - (was == Face.Glad ? Slack : 0) ? Face.Glad : Face.Calm;
    }
}
