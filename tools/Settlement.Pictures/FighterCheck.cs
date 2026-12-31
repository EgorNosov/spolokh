using Settlement.Core.Defs;
using Settlement.Presentation.Beasts;
using Settlement.Presentation.People;
using Settlement.Simulation.World;

namespace Settlement.Pictures;

/// <summary>
/// What a new soldier or enemy still lacks (stage "New troops", Д3; docs/NEW_FIGHTERS.md). The loader of the data already refuses wrong ids and numbers;
/// this finds what would run but look wrong: nobody trains or sends it, it borrows somebody's look, the wiki is silent about it.
/// </summary>
public static class FighterCheck
{
    public static IReadOnlyList<string> Lacking(DefDatabase defs, PeopleLook people, BeastLooks beasts)
    {
        var lacks = new List<string>();
        void Need(bool there, string who, string what) { if (!there) lacks.Add($"{who}: {what}"); }
        var melee = defs.Military.MeleeRange;
        bool Shoots(SoldierGear g) => people.Prop(g.Weapon)?.Kind == "bow";

        foreach (var u in defs.Units)
        {
            var who = $"боєць «{u.Id}»";
            Need(u.Name.Length > 0 && u.Label.Length > 0, who, "немає назви (name) або позначки (label) у military.json");
            Need(defs.Units.All(x => x == u || x.Name != u.Name && x.Label != u.Label), who, "така назва або позначка вже є в іншого");
            Need(u.Id == defs.Military.LevyUnit || defs.Buildings.Any(b => b.Barracks?.Units.Contains(u.Id) == true), who, "ніде не навчають: додайте до buildings.json, barracks → units");
            Need(people.SoldierUnits.Contains(u.Id), who, "немає вигляду: додайте до people.json, soldiers (поки вдягнений як «default»)");
            Need(Shoots(people.Soldier(u.Id)) == u.Range > melee, who, $"зброя на малюнку не збігається з дальністю {u.Range:0.#} м (лук — лише тим, хто б'є далі ніж на {melee:0.#} м)");
            Need(u.Shield is null || people.Soldier(u.Id).Shield is not null, who, "має щит у military.json, але не на малюнку");
            Need(Wiki.Knows(u), who, "вікі про нього мовчить: додайте речення до WikiTexts.cs, AboutUnits");
        }
        foreach (var e in defs.Threats.Enemies)
        {
            var who = $"ворог «{e.Id}»";
            Need(e.Name.Length > 0 && e.Label.Length > 0, who, "немає назви (name) або позначки (label) у threats.json");
            var look = people.Enemy(e.Id);
            Need(look is not null || beasts.Beast(e.Id) is not null, who, "немає вигляду: людині — people.json, enemies; звірові й чудовиську — beasts.json");
            Need(look is null || look.Gear.All(g => Shoots(g) == e.Range > melee), who, $"зброя на малюнку не збігається з дальністю {e.Range:0.#} м");
            var troops = defs.Factions.Where(f => f.Troops?.Kinds.Any(k => k.Unit == e.Id) == true || f.Troops?.Leader?.Unit == e.Id).ToList();
            Need(troops.Count > 0 || e.Id == defs.Diplomacy.WarEnemy || e.Id == defs.Diplomacy.Deals.Thief || e.Id == defs.Threats.Risen.Enemy || defs.Threats.Events.Any(x => x.Enemy == e.Id || x.Along == e.Id) || defs.Threats.Enemies.Any(x => x.Thrown?.Rider == e.Id || x.Thrown?.Beast == e.Id), who,
                "ніхто його не приводить: додайте подію в threats.json, events, або військо фракції в diplomacy.json, troops");
            Need(troops.Count == 0 || e.Names.Length > 0, who, "служить фракції, але немає назви кількох (names)");
            Need(troops.All(f => f.Troops!.Leader?.Unit != e.Id) || look?.Chief is not null, who, "веде загін, але немає вигляду лідера: people.json, enemies, chief");
            Need(Wiki.Knows(e), who, "вікі про нього мовчить: додайте речення до WikiTexts.cs, AboutEnemies");
        }
        return lacks;
    }
}
