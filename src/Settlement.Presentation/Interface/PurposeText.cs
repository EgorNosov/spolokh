using System.Text;
using Settlement.Core.Defs;

namespace Settlement.Presentation.Interface;

/// <summary>What a building is for: its own words, and its place in the chain from the data (what it takes and from whom, where its goods go).</summary>
public static class PurposeText
{
    public static string About(BuildingDef def, int width = 0) => width > 0 ? Wrap(def.About, width) : def.About;

    /// <summary>"Бере: Зерно (Ферма)" and "Віддає: Борошно → Пекарня"; empty for a building that makes nothing.</summary>
    public static string Chain(DefDatabase defs, BuildingDef def)
    {
        var text = new StringBuilder();
        var recipe = defs.RecipeFor(def.Id);
        if (recipe is { Inputs.Count: > 0 })
            text.AppendLine("Бере: " + string.Join(", ", recipe.Inputs.Keys.Select(r => Makers(defs, r) is { Count: > 0 } from ? $"{defs.Resource(r).Name} ({string.Join(", ", from)})" : defs.Resource(r).Name)));
        foreach (var product in ProductsOf(defs, def))
            text.AppendLine($"Віддає: {defs.Resource(product).Name} → {string.Join(", ", Users(defs, product))}");
        return text.ToString().TrimEnd();
    }

    private static IEnumerable<string> ProductsOf(DefDatabase defs, BuildingDef def)
    {
        if (def.Harvest is { } h) yield return h.Resource;
        if (def.Farming is not null) foreach (var c in defs.Crops) yield return c.Resource;
        if (defs.RecipeFor(def.Id) is { } recipe) foreach (var r in recipe.Outputs.Keys) yield return r;
    }

    private static List<string> Makers(DefDatabase defs, string resource) =>
        [.. defs.Buildings.Where(b => ProductsOf(defs, b).Contains(resource)).Select(b => b.Name)];

    private static List<string> Users(DefDatabase defs, string resource)
    {
        var users = new List<string>();
        if (defs.Resource(resource).Needs.Count > 0) users.Add("людям");
        users.AddRange(defs.Buildings.Where(b => defs.RecipeFor(b.Id)?.Inputs.ContainsKey(resource) == true).Select(b => b.Name));
        if (resource == defs.Population.ToolResource) users.Add("усім, хто працює");
        if (defs.Units.Any(u => u.Equipment.ContainsKey(resource))) users.Add("солдатам");
        if (defs.Buildings.Count(b => b.Cost.ContainsKey(resource)) > 2) users.Add("на будівництво");
        return users.Count > 0 ? users : ["на торгівлю"];
    }

    /// <summary>Breaks a text into lines: hints of the engine do not wrap by themselves.</summary>
    public static string Wrap(string text, int width)
    {
        var (result, line) = (new StringBuilder(), 0);
        foreach (var word in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (line > 0 && line + 1 + word.Length > width) { result.Append('\n'); line = 0; }
            else if (line > 0) { result.Append(' '); line++; }
            result.Append(word);
            line += word.Length;
        }
        return result.ToString();
    }
}
