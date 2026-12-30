using Settlement.Simulation.Military;
using Settlement.Simulation.Population;
using Settlement.Simulation.World;

namespace Settlement.Presentation.Interface;

/// <summary>The leader of a squad and their armour in words (Д1).</summary>
public static class LeaderText
{
    /// <summary>Who leads, why, and in what.</summary>
    public static string Of(GameWorld w, Squad squad)
    {
        if (squad.Levy) return "";
        if (MoraleRules.Commander(w, squad) is not { } leader) return "";
        var fights = MoraleRules.Experience(w, leader);
        return $"Командир: {ClanRules.KnownAs(w, leader)} ({(squad.Leader == leader.Id.Value ? "ваш вибір" : "найдосвідченіший")}{(fights > 0 ? $", досвід боїв {fights}" : "")})"
            + (LeaderRules.PieceOf(w, leader) is not null ? ", у своєму обладунку" : squad.ArmourOrdered ? ", обладунок замовлено" : LeaderRules.Wearer(w, squad) is { } other ? $", обладунок поки носить {other.Name}" : "");
    }

    /// <summary>The next (or the one before) of a squad to lead after the present leader.</summary>
    public static int? Next(GameWorld w, Squad squad, int step)
    {
        var all = squad.Members.Where(id => w.GetSettler(id) is not null).Select(id => id.Value).ToList();
        if (all.Count == 0) return null;
        var at = all.IndexOf(MoraleRules.Commander(w, squad)?.Id.Value ?? all[0]);
        return all[((at + step) % all.Count + all.Count) % all.Count];
    }

    /// <summary>What the armour gives and costs, and why it cannot be ordered.</summary>
    public static string Armour(GameWorld w, Squad? squad)
    {
        var rules = LeaderRules.Settings(w);
        if (!rules.Enabled || GearRules.Def(w, rules.Gear) is not { } def) return "";
        var shop = w.Defs.Building(rules.Building).Name;
        var why = !LeaderRules.HasShop(w) ? $"\nСпершу поставте: {shop}"
            : squad is { ArmourOrdered: false } q && LeaderRules.Refuses(w, q) == PlacementError.NotEnoughResources ? "\nБракує матеріалу" : "";
        return $"Захист +{def.Armour:0.#}, удар +{(def.Power - 1) * 100:0}%. Командира видно здалеку.\n" +
               $"Робить {shop.ToLowerInvariant()}: {string.Join(", ", rules.Cost.Select(kv => $"{w.Defs.Resource(kv.Key).Name.ToLowerInvariant()} {kv.Value}"))}.\nЗміните командира — обладунок перейде до нового." + why;
    }
}
