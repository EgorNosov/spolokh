using Settlement.Core.Defs;
using Settlement.Simulation.Engine;
using Settlement.Simulation.Military;
using Settlement.Simulation.World;

namespace Settlement.Balance;

/// <summary>Who is good against whom (Д8), from the numbers alone: in the open, one against one, and at the storm of every faction's towns.</summary>
public static class UnitTable
{
    public static void Print(DefDatabase defs)
    {
        var w = new GameSimulation(defs, 1, race: defs.Worgs.Race.Length > 0 ? defs.Worgs.Race : null).World;
        var foes = defs.Threats.Enemies.Where(e => e.Attack > 2).ToList();
        string Row(string name, IEnumerable<double> values) => $"{name,-16}" + string.Concat(values.Select(v => $"{v,9:0.00}"));
        Console.WriteLine("In the open: strength against one of these (1 = even; two of ours count twice as much)");
        Console.WriteLine($"{"",-16}" + string.Concat(foes.Select(f => $"{f.Id,9}")));
        foreach (var u in defs.Units)
            Console.WriteLine(Row(u.Id, foes.Select(f => Math.Sqrt(
                u.Hp * Combat.Damage(u.Attack * (u.Mount ? defs.Worgs.Power : 1) * FighterRules.Against(u, f.Kind), f.Defense, 1, defs.Military) / u.Cooldown
                / (f.Hp * Combat.Damage(f.Attack, u.Defense, 1, defs.Military) / f.Cooldown)))));
        var factions = w.Diplomacy.Factions.ToList();
        Console.WriteLine("At a storm: how many plain warriors one is worth against those who hold the towns");
        Console.WriteLine($"{"",-16}" + string.Concat(factions.Select(f => $"{f.Id,9}")));
        foreach (var u in defs.Units) Console.WriteLine(Row(u.Id, factions.Select(f => CampaignRules.Match(w, u, f.Id))));
        Console.WriteLine("Defence of the capital and of the smallest town, in plain warriors:");
        foreach (var f in factions)
            Console.WriteLine($"{f.Id,-16}" + string.Concat(new[] { f.Capital, f.Towns.OrderBy(t => t.Population).First() }.Select(t => $"{CampaignRules.Defence(w, f, t, 0) / defs.Diplomacy.StrengthPerWarrior,9:0.0}")));
    }
}
