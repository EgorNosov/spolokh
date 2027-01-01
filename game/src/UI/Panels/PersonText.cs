using Settlement.Core.Defs;
using Settlement.Presentation.Interface;
using System.Text;
using Settlement.Game.Bridge;
using Settlement.Simulation.Buildings;
using Settlement.Simulation.Diplomacy;
using Settlement.Simulation.Military;
using Settlement.Simulation.Population;
using Settlement.Simulation.World;

namespace Settlement.Game.UI.Panels;

/// <summary>What the selection panel says about a settler, a party of a faction or an enemy.</summary>
public static class PersonText
{
    /// <param name="inside">The building the settler is in, if any.</param>
    /// <param name="now">Game days with the fraction.</param>
    public static PanelInfo OfSettler(GameWorld w, Settler s, BuildingId? inside, double now)
    {
        var defs = w.Defs;
        var head = new StringBuilder();
        head.AppendLine($"{FamilyText.Who(w, s)}");
        head.AppendLine($"Зараз: {Units.Describe(s.Activity)}");
        if (Names.Building(w, inside) is { } within) head.AppendLine($"Усередині: {within}");
        if (s.HasCargo) head.AppendLine($"Несе: {defs.Resource(s.CargoResource!).Name} × {s.CargoAmount}");
        if (SleepText.Of(w, s, w.Day) is { Length: > 0 } sleep) head.AppendLine(sleep);
        if (WatchText.Of(w, s) is { Length: > 0 } watch) head.AppendLine(watch);
        if (NightWorkText.Of(w, s) is { Length: > 0 } shift) head.AppendLine(shift);
        if (EveningText.Of(w, s, now) is { Length: > 0 } evening) head.AppendLine(evening);
        if (KinText.OldAge(w, s) is { Length: > 0 } old) head.AppendLine(old);
        if (s.Disease is { } disease) head.AppendLine($"Хворіє: {defs.Disease(disease).Name} (ще ≈{HealingRules.DaysToRecover(w, s):0.#} дн.)" + (SicknessRules.Origin(w, s) is { } why ? $"\nЗвідки хвороба: {why}" : ""));
        if (CareText.Of(w, s) is { Length: > 0 } care) head.AppendLine(care);
        if (s.Disease is null && SicknessRules.Weaknesses(w, s).ToList() is { Count: > 0 } weak) head.AppendLine($"Легко захворіє: {string.Join(", ", weak)}");
        if (WaterText.Of(w, s, now) is { Length: > 0 } water) head.AppendLine(water);
        if (WarText.Of(w, s) is { Length: > 0 } war) head.AppendLine(war);
        if (WoundText.Of(w, s) is { Length: > 0 } wound) head.AppendLine(wound);
        if (CourtText.Person(w, s, now) is { Length: > 0 } court) head.AppendLine(court);
        if (LawText.Of(w, s) is { Length: > 0 } law) head.AppendLine(law);

        var sections = new List<InfoSection>
        {
            new("needs", "Потреби", "", [.. defs.Needs.Select((n, i) => InfoBar.Level(n.Name, s.Needs[i], $"{s.Needs[i] * 100:0}%{(s.Needs[i] <= 0 ? " !" : "")}"))]),
        };
        if (s.Soldier is { } soldier)
        {
            var unit = defs.Unit(soldier.Unit);
            var squad = w.Squads.GetValueOrDefault(soldier.Squad);
            sections.Add(new InfoSection("soldier", "Солдат", $"{unit.Name} (атака {unit.Attack:0}, захист {unit.Defense:0}, дальність {unit.Range:0.#} м)\n" +
                (FighterText.Strengths(defs, unit) is { Length: > 0 } strong ? strong + "\n" : "") +
                $"Загін: {squad?.Name ?? "—"}, наказ: {Units.Describe(squad?.Order.Kind ?? OrderKind.None)}" +
                (WarlordText.Of(w, s) is { Length: > 0 } lord ? "\n" + lord : "") +
                (WorgText.Rider(w, s) is { Length: > 0 } rides ? "\n" + rides : "") +
                (FighterText.Wall(w, s) is { Length: > 0 } wall ? "\n" + wall : "") +
                (GearText.Of(w, s) is { Length: > 0 } gear ? "\n" + gear : "") +
                (MoraleText.Of(w, s) is { Length: > 0 } heart ? "\n" + heart : ""),
                []));
        }
        sections.Add(new InfoSection("life", "Побут", (NicknameRules.Of(w, s) is { } nickname ? $"Прізвисько: {NicknameRules.Text(w, s)}, {nickname.For}\n" : "") + $"Раса: {defs.Race(s.RaceId).Name}\nЖитло: {Names.Building(w, s.Home) ?? "немає"}\n" +
            $"Робота: {Names.Building(w, s.Workplace) ?? (FamilyRules.IsChild(w, s) ? "ще мала дитина" : "різнороб (будівництво)")}\n" +
            $"Інструменти: {(s.HasTools ? $"є ({s.ToolLife / defs.Population.ToolLifetime * 100:0}%)" : "немає")}\n" +
            $"Одяг: {(s.Wears is { } wears ? defs.Resource(wears).Name.ToLowerInvariant() : "звичайний")}" +
            (s.Journeys > 0 ? $"\nПосольства: {s.Journeys} (дар слова +{EmbassyRules.Practice(w, s) * 100:0}%)" : "") + (s.Herbalist ? "\nЗнає трави: домашні засоби трохи допомагають усім, а травницю може заступити" : "") +
            (DealRules.CraftOf(w, s) is { } craft ? $"\nВміння від гостя ({craft.Name}): половина його користі" : "") +
            SkillText.Lines(w, s) + FamilyText.Lines(w, s), []));
        if (KinText.Of(w, s) is { Length: > 0 } kin) sections.Add(new InfoSection("kin", "Родовід", kin, []));
        return new PanelInfo(ClanRules.FullName(w, s), head.Tidy(),
        [
            InfoBar.Level("Здоров'я", s.Health, $"{s.Health * w.MaxHpOf(s):0}/{w.MaxHpOf(s):0}"),
            .. s.Soldier is { } fighter && MoraleRules.Enabled(w) ? new[] { InfoBar.Level("Бойовий дух", fighter.Spirit) } : [],
            InfoBar.Level("Настрій", s.Mood),
            .. SleepRules.Settings(w).Enabled && !s.Nursed ? new[] { InfoBar.Level("Бадьорість", s.Rest) } : [],
            .. FamilyRules.IsChild(w, s) ? [] : new[] { InfoBar.Level("Працездатність", s.Efficiency) },
        ], sections);
    }

    public static PanelInfo OfParty(GameWorld w, Party party)
    {
        var defs = w.Defs;
        var fdef = defs.Factions.First(x => x.Id == party.Faction);
        var text = new StringBuilder();
        text.AppendLine($"Фракція: {fdef.Name} ({(w.Diplomacy.Get(party.Faction)?.Stance == Stance.War ? "війна" : "мир")})");
        text.AppendLine($"Раса: {defs.Race(fdef.Race).Name}");
        text.AppendLine($"Мета: {Units.PartyGoal(w, party)}");
        if (party.Kind == PartyKind.Guest) text.AppendLine("Їсть із ваших складів; голодний гість піде ображений.");
        else text.AppendLine($"Склад: {TroopRules.Count(w, party.Members.Select(m => TroopRules.Unit(w, m).Id))}{(party.Led && TroopRules.Title(w, party.Faction, party.Warlord is not null) is { } leads ? $"; веде {leads.ToLowerInvariant()}" : "")} (втрачено {party.Lost})");
        return new PanelInfo(Units.PartyCaption(w, party), text.Tidy(),
            [Strength(party.Members.Sum(m => m.Hp), TroopRules.MaxHp(w, party))], []);
    }

    public static PanelInfo OfEnemy(GameWorld w, Enemy enemy)
    {
        var defs = w.Defs;
        var def = defs.Enemy(enemy.DefId);
        var text = new StringBuilder();
        text.AppendLine(enemy.Leaving ? enemy.Spirit < MoraleRules.Settings(w).BreaksBelow ? "Злякався й тікає з карти" : "Тікає з карти" : enemy.TargetSettler is not null ? "Нападає на мешканця"
            : enemy.TargetAnimal is { } ta && w.Livestock.Animals.GetValueOrDefault(ta) is { } beast ? $"Ціль: {LivestockText.Title(w, beast, w.Livestock.Day)}"
            : enemy.TargetBuilding is { } tb ? $"Ціль: {Names.Building(w, tb)}" : "Шукає здобич");
        if (DuelRules.IsTruce(w, enemy)) text.AppendLine(DuelRules.FoeOf(w, enemy) is { } rival ? $"Б'ється на поєдинку: {rival.Name}" : "Стоїть і чекає, чим скінчиться поєдинок");
        text.AppendLine($"Атака {w.EnemyAttack(enemy):0}, захист {w.EnemyDefense(enemy):0}{(TroopRules.Shoots(w, def) ? $", стріляє на {def.Range:0} м" : "")}");
        if (w.Raids.FirstOrDefault(r => r.Id == enemy.Raid)?.Risen is { } dead) text.AppendLine($"За життя: {dead.Name}. Поховайте, коли впаде, і більше не встане");
        if (enemy.Holding is { } held && w.GetSettler(held) is { } victim) text.AppendLine($"Тягне в болото: {victim.Name}");
        if (WarlordText.Of(w, enemy) is { Length: > 0 } lord) text.AppendLine(lord);
        if (FighterText.Weakness(defs, def) is { Length: > 0 } weak) text.AppendLine(weak);
        if (Settlement.Presentation.People.EnemyLooks.HasTorch(w, enemy)) text.AppendLine("Зі смолоскипом: підпалить першу хату, до якої добереться");
        if (w.Raids.FirstOrDefault(r => r.Id == enemy.Raid) is { Faction: not null, Members.Count: > 1 } band) text.AppendLine($"Загін: {TroopRules.Band(w, band)}");
        if (enemy.LootResource is { } loot && enemy.LootAmount > 0) text.AppendLine($"Несе: {defs.Resource(loot).Name} × {enemy.LootAmount}");
        if (enemy.Driving is { } led && w.Livestock.Animals.GetValueOrDefault(led) is { } herded) text.AppendLine($"Жене з собою: {LivestockText.Title(w, herded, w.Livestock.Day)}");
        return new PanelInfo(Settlement.Presentation.People.EnemyLooks.NameOf(View.PeopleSprites.Look, w, enemy), text.Tidy(), [Strength(enemy.Hp, w.EnemyMaxHp(enemy)), .. MoraleRules.Fears(w, enemy) ? new[] { InfoBar.Level("Дух", enemy.Spirit) } : []], []);
    }

    /// <summary>A cow or a sheep (stage С5).</summary>
    public static PanelInfo OfAnimal(GameWorld w, Settlement.Simulation.Livestock.Animal a, double now) =>
        new(LivestockText.Title(w, a, now), LivestockText.Of(w, a, now), [InfoBar.Level("Ситість", a.Satiety), InfoBar.Level("Здоров'я", a.Health)], []);

    public static PanelInfo OfWorg(GameWorld w, Settlement.Simulation.Worgs.Worg x) =>
        new(WorgText.Title(w, x), WorgText.Of(w, x), [InfoBar.Level("Сили", x.Health), InfoBar.Level("Приручення", x.Tame)], []);

    private static InfoBar Strength(double hp, double max) => InfoBar.Level("Сили", max > 0 ? hp / max : 0, $"{hp:0}/{max:0}");
}
