namespace Settlement.Core.Defs;

public sealed partial class DefDatabase
{
    public const string LawFile = "law.json";

    public LawSettings Law => Set.Law;

    private static void ValidateLaw(LawSettings x, List<string> errors)
    {
        void Need(bool ok, string what) { if (!ok) errors.Add("law: " + what); }
        var t = x.Theft;
        Need(x.FromDay >= 0 && x.WantEases >= 0, "fromDay or wantEases out of range");
        Need(t.Want > 0 && t.Chance >= 0 && t.MostChance is >= 0 and <= 1 && t.ScarceDays >= 0 && t.TakesDays >= 0 && t.PlentyDays >= t.ScarceDays, "theft: a value out of range");
        Need(t.BarkWakes >= 0 && t.Neighbours >= 0 && t.Noticed is >= 0 and <= 1, "theft: who notices it is out of range");
        var c = x.Court;
        Need(c.Earlier is >= 0 and < 0.5 && c.Length is >= 0 and < 0.5 && c.Reach >= 0 && c.Quorum >= 0 && c.Evenings >= 1 && c.Remembers >= 0 && c.SuspectAfter >= 0, "court: the meeting is out of range");
        Need(c.SuspectRight is >= 0 and <= 1 && c.TruthAfter is [>= 0, _] && c.TruthAfter[1] >= c.TruthAfter[0] && c.WorkDays >= 0 && c.JailDays >= 0 && c.SpouseFollows is >= 0 and <= 1 && c.PartingGrief >= 0, "court: a value out of range");
        Need(x.Larder is { Step: > 0, Most: >= 0, Below: >= 0 and < 1, WeakBelow: >= 0 and < 1 }, "larder: a value out of range");
    }
}
