using Settlement.Simulation.Military;
using Settlement.Simulation.Population;
using Settlement.Simulation.World;

namespace Settlement.Presentation.Interface;

/// <summary>The spirit of fighters in words (stage С7, К1).</summary>
public static class MoraleText
{
    /// <summary>From here down the player had better call the squad back: the line of breaking is near.</summary>
    public static bool Wavers(GameWorld w, double spirit) => MoraleRules.Enabled(w) && spirit < (MoraleRules.Settings(w).BreaksBelow + MoraleRules.Settings(w).RalliesAt) / 2 + 0.05;

    /// <summary>What the panel says of a squad after its strength.</summary>
    public static string Of(GameWorld w, Squad squad)
    {
        if (!MoraleRules.Enabled(w) || squad.Members.Count == 0) return "";
        var spirit = MoraleRules.SpiritOf(w, squad);
        var ran = squad.Members.Count(id => w.GetSettler(id) is { Soldier.Broken: true });
        return $"; дух {spirit * 100:0}%" + (ran > 0 ? $", втекли: {ran}" : Wavers(w, spirit) ? " (от-от побіжать!)" : "");
    }

    /// <summary>Why a soldier's spirit is as it is.</summary>
    public static string Of(GameWorld w, Settler s)
    {
        if (!MoraleRules.Enabled(w) || s.Soldier is not { } soldier) return "";
        var lines = new List<string>();
        var squad = w.Squads.GetValueOrDefault(soldier.Squad);
        if (soldier.Broken) lines.Add("Дух зламався: тікає до казарми й наказів не слухає, доки не заспокоїться");
        else if (squad is not null && MoraleRules.Commander(w, squad)?.Id == s.Id) lines.Add("Командир загону: поруч інші бояться менше");
        var (up, down) = (new List<string>(), new List<string>());
        if (MoraleRules.HasCommander(w, s)) up.Add("командир поруч");
        if (WarlordRules.Over(w, s) is { Holds: < 1 }) up.Add("полководець поруч");
        if (soldier.GarrisonedIn is not null) up.Add("у вежі не страшно");
        else if (MoraleRules.BehindWalls(w, s)) up.Add("мури поруч");
        if (MoraleRules.HearsBell(w, s)) up.Add("дзвін");
        if (MoraleRules.Experience(w, s) is > 0 and var fights) up.Add($"досвід боїв ({fights})");
        var weak = MoraleRules.Settings(w).WeakBelow;
        if (s.Needs[w.Defs.NeedIndex(w.Defs.NeedSettings.FoodNeed)] < weak) down.Add("голод");
        if (s.Rest < weak) down.Add("утома");
        if (s.Wound is not null) down.Add("рана");
        if (MoraleRules.Odds(w, s.Position) > 0) down.Add("ворог сильніший");
        if (WarRules.Grudge(w, s) > 0) down.Add("без плати");
        if (WarRules.SpiritLoss(w) > 0) down.Add("втома від війни");
        if (up.Count > 0) lines.Add($"Тримає дух: {string.Join(", ", up)}");
        if (down.Count > 0) lines.Add($"Гнітить: {string.Join(", ", down)}");
        return string.Join("\n", lines);
    }
}
