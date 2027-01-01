using Settlement.Core.Defs;
using Settlement.Simulation.Buildings;
using Settlement.Simulation.Military;
using Settlement.Simulation.Population;
using Settlement.Simulation.World;

namespace Settlement.Presentation.Interface;

/// <summary>What the village needs most now.</summary>
/// <param name="Id">Which advice it is.</param>
/// <param name="Building">The building that would help; null = something else.</param>
public sealed record Advice(string Id, string Text, string Why, string? Building = null);

/// <summary>One piece of advice at a time, the most pressing first (stage «Перші кроки»): only reads the world, changes nothing.</summary>
public static class Advisor
{
    /// <summary>Food in the stores for so many days: nobody needs the seed any more.</summary>
    private const double FedDays = 5;

    /// <summary>Null when all is in order, or in the creative mode where nothing is wanting.</summary>
    public static Advice? Of(GameWorld w)
    {
        if (w.Creative.Enabled || w.SettlerCount == 0) return null;
        foreach (var advice in All(w))
            // What is being built already, or cannot be built yet, needs no advice.
            if (advice.Building is not { } id || w.Research.IsDone(w.Defs.Building(id).RequiresTech) && w.Buildings.All(b => b.DefId != id || w.IsComplete(b.Id)))
                return advice;
        return null;
    }

    /// <summary>The only mill or bakery burnt down or fell in a storm, and its site waits behind mended roofs while the bread runs out.</summary>
    private static Advice? Last(GameWorld w)
    {
        var need = w.Defs.NeedSettings.FoodNeed;
        if (w.StockTotal("grain") + w.StockTotal("flour") == 0 || w.StockValueFor(need) / Math.Max(1, w.SettlerCount * w.Defs.NeedPerDay(need)) >= FedDays) return null;
        foreach (var id in new[] { "mill", "bakery" })
            if (w.Buildings.Where(b => b.DefId == id).ToList() is { Count: > 0 } all && all.All(b => !w.IsComplete(b.Id) && w.GetState(b.Id)!.Priority < BuildingState.MaxPriority) && w.ConstructionSites().Count() > all.Count)
                return new("chain", $"{w.Defs.Building(id).Name} ще не добудовано, а їжі обмаль. Підніміть цій будові пріоритет.", "Інакше люди спершу закінчать інші будови й ремонти, а зерно лежатиме.", null);
        return null;
    }

    /// <summary>All there is to say, the most pressing first.</summary>
    public static IEnumerable<Advice> All(GameWorld w)
    {
        var defs = w.Defs;
        int Count(string id) => w.Buildings.Count(b => b.DefId == id);
        var people = w.SettlerCount;

        if (Count("well") == 0) yield return new("well", "У селі немає колодязя.", "Без води люди гинуть за кілька днів.", "well");

        if (Foe(w) is { } foe) yield return foe;
        if (Restless(w) is { } restless) yield return restless;
        if (Lurker(w) is { } lurker) yield return lurker;
        if (OldWell(w) is { } old) yield return old;
        if (Seed(w) is { } seed) yield return seed;

        var homeless = w.Settlers.Count(s => s.Home is null && !s.IsSoldier && s.Embassy is null);
        if (homeless > 0) yield return new("homes", $"Без даху над головою: {homeless}. Поставте хату.", "Без ліжка погано сплять і не гріються, а новачки не приходять.", "house");

        if (Count("woodcutter") == 0) yield return new("wood", "Немає кому рубати ліс. Поставте лісоруба біля дерев.", "Дерево йде майже на кожну будівлю й на дрова.", "woodcutter");
        if (Count("gatherer") + Count("hunter") + Count("farm") == 0)
            yield return new("food-first", "Село нічого не їсть, крім запасу. Поставте збирача біля ягід.", "Стартової їжі вистачить лише на кілька днів.", "gatherer");

        if (Stone(w) is { } stone) yield return stone;

        if (Last(w) is { } last) yield return last;

        var food = FoodOutlookRules.Of(w);
        if (food.Missing > 0)
        {
            if (Count("farm") == 0) { if (food.SowDaysLeft > 0) yield return new("farm", "До нового врожаю їжі не вистачить. Поставте ферму.", "Поле годує краще за ліс, а сіяти треба вчасно.", "farm"); }
            else if (food.SowDaysLeft > 0) yield return new("fields", $"До нового врожаю бракує їжі. Додайте полів: {food.MissingFields}.", $"Сіяти ще {food.SowDaysLeft} дн. Потім буде пізно.", "field");
            if (Count("hunter") == 0) yield return new("hunt", "Сіяти пізно, а їжі бракує. Поставте мисливця біля лісу.", "Полювати можна навіть узимку.", "hunter");
            if (Count("gatherer") == 0 && !w.IsHarvestBlocked("berries")) yield return new("gather", "Їжі бракує. Поставте збирача біля ягід.", "Ягоди є, поки не настане зима.", "gatherer");
        }
        // A sickness takes days, and so does the hut: this cannot wait for the bread.
        if (Count("healer") == 0 && w.Settlers.FirstOrDefault(s => HealingRules.IsDying(w, s)) is { } dying)
            yield return new("dying", $"Хвороба може забрати життя: {dying.Name}. Поставте хату травниці.", "Діти, старі, голодні й невиспані без неї часто вмирають.", "healer");
        if (Count("farm") > 0 && Count("mill") == 0) yield return new("mill", "Зерна не їдять. Поставте млин.", "Він меле зерно на борошно для пекарні.", "mill");
        if (Count("mill") > 0 && Count("bakery") == 0) yield return new("bakery", "Борошно є кому молоти, а пекти хліб — ні. Поставте пекарню.", "Хліб — найситніша їжа.", "bakery");

        if (Firewood(w) is { } wood) yield return wood;

        if (w.StorageCapacityTotal > 0 && w.StorageCapacityTotal - w.StorageUsedTotal < 0.1 * w.StorageCapacityTotal)
            yield return new("store", "Склади майже повні. Поставте ще один.", "Коли складати нікуди, люди перестають працювати, а врожай лишається просто неба.", "storehouse");

        if (w.ThreatsEnabled && Count("belfry") == 0 && defs.Threats.Events.FirstOrDefault(e => e.Id == "wolves") is { } wolves && w.Day >= wolves.MinDay - 3)
            yield return new("belfry", "Скоро з лісу вийдуть вовки. Поставте дзвіницю.", "Дзвін зажене людей по хатах, а сторожа побачить ворога вночі.", "belfry");
        if (Sickness(w) is { } sickness) yield return sickness;
        if (Count("healer") == 0 && w.Settlers.Any(s => s.Disease is not null || s.Wound is not null))
            yield return new("healer", "У селі хворі або поранені. Поставте хату травниці.", "Без догляду рана може загноїтися, а слабкі вмирають від хвороб.", "healer");
        if (Herbs(w) is { } herbs) yield return herbs;
        if (w.Outbreak is not null && Count("sickhouse") == 0 && w.Settlers.Any(s => s is { Disease: not null, SickFrom: SicknessCause.Neighbour }))
            yield return new("sickhouse", "Пошесть: хворі заражають тих, з ким живуть. Поставте хату для хворих.", "Вони лежатимуть там окремо, а їжу, воду й дрова їм носитимуть сусіди.", "sickhouse");
        if (!QuarantineRules.IsClosed(w) && w.Caravans.Any(c => c.Phase == Settlement.Simulation.Trade.CaravanPhase.Arriving && SicknessRules.IsSick(w, c)))
            yield return new("close", "Іде караван із хворим купцем. Можна нікого не впускати.", "Кнопка «Нікого не впускати» вгорі. Торг пропаде, зате люди не заразяться.", null);
        if (w.ClosedSince is { } closed && w.Day - closed >= ClosedDays && w.Settlers.All(s => s.Disease is null))
            yield return new("open", "Хворих уже немає, а чужих досі не впускають. Можна відчинити поселення.", "Без торговців і переселенців село не росте, а сусіди ображаються.", null);

        if (Count("bathhouse") == 0 && w.SettlerCount >= BathPeople && w.Settlers.Count(s => s.Disease is not null) >= SickEnough)
            yield return new("bathhouse", "Люди часто хворіють. Поставте лазню біля колодязя.", $"Хто помився, той кілька днів хворіє рідше на {(1 - w.Defs.Threats.Sickness.Washed) * 100:0}%. Їй потрібні дрова.", "bathhouse");
        if (HayRules.Of(w) is { Missing: > 0 } hay)
        {
            if (Count("haybarn") == 0 && hay.DaysToWinter > 0)
                yield return new("haybarn", "Худобі взимку нічого буде їсти. Поставте сінник біля луки.", $"Косять улітку й восени, до зими {hay.DaysToWinter} дн. Треба сіна: {hay.Need}.", "haybarn");
            else if (hay.DaysToWinter is > 0 and <= 12) yield return new("hay", $"До зими {hay.DaysToWinter} дн., а сіна бракує: {hay.Missing}.", w.Diplomacy.Factions.Any(f => HayLoanRules.Offer(w, f) > 0) ? "Сіна може позичити дружній сусід (вікно «Фракції»), або лишіть у загоні менше голів." : "Дайте сіннику людей або лишіть у загоні менше голів. Без сіна худоба загине.", null);
            else if (hay.DaysToWinter == 0 && w.Diplomacy.Factions.Any(f => HayLoanRules.Offer(w, f) > 0)) yield return new("hay-loan", $"Стаду бракує сіна: {hay.Missing}. Його може позичити дружній сусід.", "Вікно «Фракції», кнопка «Позичити сіна». Віддати треба восени.", null);
        }
        if (w.StockTotal("milk") >= 8 && Count("dairy") == 0) yield return new("dairy", "Молоко кисне. Поставте сироварню.", "Сир із нього лежить усю зиму.", "dairy");
        if (w.StockTotal("salt") >= 5 && w.StockTotal("meat") + w.StockTotal("fish") >= 20 && Count("smokehouse") == 0)
            yield return new("smokehouse", "Є сіль, а м'ясо й риба псуються. Поставте коптильню.", "Копченина долежить до весни.", "smokehouse");
        if (w.Livestock.Drover is { Phase: Settlement.Simulation.Livestock.DroverPhase.Staying } && food.Missing <= 0 && Count("pen") == 0)
            yield return new("pen", "Прийшов мандрівний пастух, а тримати худобу ніде. Поставте загін.", "Він приходить раз на рік і стоїть три дні.", "pen");

        // He stays but three days: the pen should stand by then.
        if (w.Livestock.Drover is null && food.Missing <= 0 && Count("pen") == 0 && w.SettlerCount >= 10
            && w.Defs.Livestock.Drover.Days is [var first, ..] && first - w.Day % w.Defs.Calendar.DaysPerYear is > 0 and <= 5 and var days)
            yield return new("pen-early", $"Днів за {days} може прийти мандрівний пастух із худобою. Поставте загін біля луки.", "Корова коштує монет або зерна. Годують стадо лука влітку й сіно взимку.", "pen");

        foreach (var b in w.Buildings.Where(b => w.Defs.Building(b.DefId).Herding is not null))
            if (MurrainRules.SickIn(w, b.Id) > 0 && !w.GetState(b.Id)!.CullSick)
            {
                yield return new("murrain", $"У загоні мор, хворих: {MurrainRules.SickIn(w, b.Id)}. Вирішіть, чи забивати їх.", "Кнопка є в панелі загону. Хвора заражає інших, але може й одужати; з забитої лишиться тільки шкура.", null);
                break;
            }
            else if (MurrainRules.IsCrowded(w, b.Id) && MurrainRules.IsDirty(w, b.Id))
            {
                yield return new("pen-dirty", "У загоні тісно й брудно: так починається мор.", "Лишіть менше голів, поставте ще загін і дайте пастухові час вигребти гній.", "pen");
                break;
            }

        if (w.Worgs.All.Count > 0)
        {
            if (WorgRules.DaysOfFood(w) is < 4 and var meat) yield return new("worg-meat", $"М'яса для лютововків лишилося на {meat:0} дн. Поставте мисливця або рибалку.", "Голодні вовки спершу скиглять, потім ріжуть худобу, кусають людей і тікають до лісу.", Count("hunter") == 0 ? "hunter" : "fisher");
            if (Count("kennel") == 0) yield return new("kennel", "Лютововкам ніде жити. Поставте псарню.", "Без псарні немає цуценят, і нікому їх приручати.", "kennel");
        }
        if (Oxen(w) is { } oxen) yield return oxen;
        if (w.Captives.FirstOrDefault(x => x.State == CaptiveState.Held && x.Food <= CaptiveRules.Settings(w).Hungry) is { } starving)
            yield return new("captive-hungry", $"Полонений голодує: {starving.Name}. Нагодуйте його або відпустіть.", "Якщо помре з голоду, сусіди довго це пам'ятатимуть.");
        if (Count("stockade") == 0 && (w.Captives.Count > 0 || Count("barracks") > 0 && w.Raids.Any(r => r.Killed > 0)))
            yield return new("stockade", "Вороги можуть здатися, а вести їх нікуди. Поставте острог.", "За полоненого дають викуп, його міняють на своїх, а дехто проситься лишитися.", "stockade");
        if (WarRules.Debt(w) > 0)
            yield return new("pay", $"Солдатам не заплачено, винні {WarRules.Debt(w)} монет.", "Дух у них падає, а після кількох сезонів без плати вони складуть зброю. Монети дають торгівля, викуп і здобич; ополченцям платити не треба.");
        if (WarRules.Debt(w) == 0 && w.Diplomacy.Factions.Any(f => f.Stance == Settlement.Simulation.Diplomacy.Stance.War)
            && w.Settlers.Where(s => s.IsSoldier).ToList() is { Count: > 0 } army && CampaignRules.Heart(w, army) < 0.8)
            yield return new("spirit", $"Війська мають мало духу: {string.Join(", ", FactionWords.WhyLow(w, army))}. Не ведіть їх у похід.", "Без духу військо слабше на штурмі й швидше тікає. Дайте йому відпочити й поїсти.");
        // Nobody in the army is of the two kinds that are best against those we are at war with (Д8).
        if (w.Diplomacy.Factions.FirstOrDefault(f => f.Stance == Settlement.Simulation.Diplomacy.Stance.War) is { } enemy && w.Settlers.Where(s => s.IsSoldier).ToList() is { Count: >= 3 } ours
            && CampaignRules.BestAt(w, enemy.Id).Take(2).ToList() is { Count: 2 } best && ours.All(s => best.All(u => u.Id != s.Soldier!.Unit)))
            yield return new("match", $"Ви воюєте: {DiplomacyRules.Name(w, enemy.Id)}. Найкращі проти них: {string.Join(" і ", best.Select(u => u.Name.ToLowerInvariant()))}.", $"Їхні міста боронять {TroopRules.Kinds(w, enemy.Id)}. У війську таких бійців ще немає.");
        if (w.Law.Court is { Said: null } trial) yield return new("court", $"Громада чекає вашого слова: {trial.Name}. Відкрийте вікно «Суд» угорі.", "Якщо мовчати кілька вечорів, справу закриють без покарання.");
        if (Hungry(w) is { } hungry) yield return hungry;
        if (w.IsWeary && Count("memorial_stone") == 0)
            yield return new("weary", "Село втомилося від війни. Поставте камінь пам'яті.", "Настрій падає, коли гине багато людей. Час і мир лікують, а біля каменя це минає швидше.", "memorial_stone");
        if (w.WarlordBids.Count > 0) yield return new("warlord", "Військо просить полководця. Виберіть його в панелі «Військо».", "Хто б'ється поруч із ним, той б'ється краще. Вибір — до кінця його життя.");
        if (Worn(w) is { } worn) yield return worn;
        if (YardRules.All(w).Any(a => a.Satiety < 0.1)) yield return new("yard", "Свині й кури голодують: у дворах бракує решток, а зайвого зерна немає.", "Вони їдять те, що лишають люди. Восени зайвих заріжуть, а взимку стане в пригоді запас зерна.", null);
        if (w.StockTotal("tallow") >= 6 && Count("chandler") == 0 && w.Buildings.Any(b => NightWorkRules.IsOn(w, b.Id)))
            yield return new("chandler", "Є лій, а нічна зміна світить дровами. Поставте свічкарню.", "Зі свічками вночі працюють швидше, і пожежі рідші.", "chandler");

        if (food.Missing <= 0 && FamilyRules.FreeBeds(w) <= 0 && w.Day > 3)
            yield return new("grow", "Їжі досить, а вільних ліжок немає. Поставте ще хату.", "Новачки приходять, лише коли є де спати.", "house");
        if (people >= 12 && Count("tavern") == 0) yield return new("tavern", "Людям ніде відпочити. Поставте таверну.", "Веселі люди працюють швидше.", "tavern");
    }

    /// <summary>People have hungered so long that they begin to steal, or soon will (С8).</summary>
    private static Advice? Hungry(GameWorld w)
    {
        if (w.Law.Larder > 0) return null;
        var rules = LawRules.Settings(w).Theft;
        const string why = "Хто довго голодує, той зрештою краде. У складі можна відкласти їжу для тих, хто вже не може чекати.";
        if (w.Law.Cases.Any(x => x.Told && !x.Stopped && w.Day - x.Day <= 3)) return new("theft", "Зі складу крадуть їжу. Заведіть комору для бідних: вибирається в панелі складу.", why);
        return LawRules.IsActive(w) && LawRules.FoodDays(w) < rules.ScarceDays && w.Settlers.Where(s => LawRules.Drive(w, s) >= rules.Want / 2).MaxBy(s => LawRules.Drive(w, s)) is { } s
            ? new("want", $"Люди натерпілися голоду, найбільше {s.Name}. Голодні можуть почати красти.", why) : null;
    }

    /// <summary>Somebody lies unburied so long that they may rise by night (Д5).</summary>
    private static Advice? Restless(GameWorld w)
    {
        if (w.Bodies.FirstOrDefault(b => b is { Warned: true, Still: false }) is not { } body || !RisenRules.Enabled(w)) return null;
        const string why = "Уночі він може встати упирем і ходити від хати до хати. Упир боїться смолоскипа нічної сторожі.";
        return BurialRules.HasRoom(w) ? new("restless", $"{body.Name} лежить без могили. Звільніть людям руки, щоб поховали до ночі.", why)
            : w.Defs.Buildings.FirstOrDefault(b => b.Graves > 0) is { } yard ? new("restless", $"{body.Name} лежить без могили. Поставте: {yard.Name.ToLowerInvariant()}.", why, yard.Id) : null;
    }

    /// <summary>Something is, or will be, in the marsh (Д5).</summary>
    private static Advice? Lurker(GameWorld w) =>
        LurkerRules.Danger(w).Any() ? new("lurker", "У болоті неспокійно. Не лишайте людей працювати там поодинці.", $"Болотяник хапає самотніх, а гурту від {w.Defs.Threats.Company.Safe} людей не чіпає. Двоє дорослих або солдат можуть відбити людину.") : null;

    /// <summary>Soldiers go about with worn things and there is no workshop to mend them (С7, К2).</summary>
    /// <summary>An enemy is coming, and there is nobody of those who are good against its kind, though the barracks could train one (Д4).</summary>
    private static Advice? Foe(GameWorld w)
    {
        var barracks = w.Buildings.Where(b => w.IsComplete(b.Id)).Select(b => w.Defs.Building(b.DefId).Barracks).OfType<BarracksDef>().ToList();
        if (barracks.Count == 0) return null;
        foreach (var kind in w.Enemies.Where(e => !e.Leaving && !WatchRules.IsUnseen(w, e)).Select(e => e.DefId).Distinct().Select(w.Defs.Enemy).OrderByDescending(e => e.Hp))
        {
            var best = FighterRules.BestAgainst(w.Defs, kind).Where(u => FighterRules.Against(u, kind.Kind) >= MuchBetter).ToList();
            if (best.Count == 0 || best.Any(u => w.Settlers.Any(s => s.Soldier?.Unit == u.Id))) continue;
            var may = best.Where(u => w.Research.IsDone(u.RequiresTech) && barracks.Any(b => b.Units.Contains(u.Id))).ToList();
            if (may.Count == 0) continue;
            return new("foe", $"Іде {kind.Name.ToLowerInvariant()}, а проти нього нікого немає. Кого навчити: {string.Join(", ", may.Select(u => u.Name.ToLowerInvariant()))}.",
                $"Його удар проти такого ворога сильніший у {FighterRules.Against(may[0], kind.Kind):0.#} раза.");
        }
        return null;
    }

    /// <summary>From so many times harder a blow on it is worth training one in haste.</summary>
    private const double MuchBetter = 1.5;

    private static Advice? Worn(GameWorld w)
    {
        var worn = w.Settlers.Where(s => s.IsSoldier).SelectMany(s => s.Soldier!.Gear).Where(g => GearRules.IsWorn(w, g)).ToList();
        if (worn.Count < 2) return null;
        var item = worn.GroupBy(g => g.Item).OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal).First().Key;
        if (w.Defs.Buildings.FirstOrDefault(b => w.Defs.RecipesFor(b.Id).Any(r => r.Outputs.ContainsKey(item))) is not { } shop || w.Buildings.Any(b => b.DefId == shop.Id)) return null;
        return new("worn", $"Спорядження солдатів зношене, а лагодити його нікому. Поставте: {shop.Name}.", "Зношена зброя б'є слабше, а зношені обладунки гірше захищають.", shop.Id);
    }

    /// <summary>An older game whose wells are about to go foul: there are only some days, so this goes first.</summary>
    private static Advice? OldWell(GameWorld w)
    {
        if (w.ThreatsEnabled && WaterRules.DaysOfGrace(w) is > 0 and var left
            && w.Buildings.Where(b => WaterRules.IsWell(w, b.Id) && w.IsComplete(b.Id)).SelectMany(b => WaterRules.Taints(w, b.Id).Take(1)).Cast<WaterRules.Taint?>().FirstOrDefault() is { } near)
            return new("water-grace", $"Через {left} дн. вода в колодязі зіпсується: поруч {w.Defs.Building(near.By.DefId).Name.ToLowerInvariant()}. Поставте колодязь далі.",
                $"Тепер загони й могили псують воду, і від неї хворіють на кривавку. Безпечно від {w.Defs.Threats.Sickness.WaterReach:0} м між стінами; старий колодязь знесіть, бо люди йдуть до найближчого.");
        return null;
    }

    /// <summary>The healer lies ill and nobody can stand in, or the herbs will not last the winter (С6).</summary>
    private static Advice? Herbs(GameWorld w)
    {
        if (HealingRules.Settings(w) is not { } rules || !w.ThreatsEnabled) return null;
        var huts = HealingRules.Huts(w).Where(b => w.GetState(b.Id)!.Workers.Count > 0).ToList();
        if (huts.Count == 0) return null;
        if (huts.All(b => !HealingRules.IsStaffed(w, b.Id)) && w.Settlers.Any(WoundRules.NeedsHealer))
            return new("healer-sick", "Травниця сама хвора, а лікувати більше нікому.", "Її могла б заступити дитина-учень або той, хто колись там працював.", null);
        var (have, want) = (HealingRules.Stock(w), HealingRules.Wanted(w));
        if (have * 2 >= want) return null;
        var days = HayRules.Of(w).DaysToWinter;
        if (days is > 0 and <= 12) return new("herbs", $"До зими {days} дн., а трав мало: {have} із {want}.", $"Взимку вони не ростуть. Травниця збирає їх на луках за {rules.Radius:0} м від хати, коли немає хворих; їх можна й купити.", null);
        return null;
    }

    /// <summary>Shut off for so long, the player may have forgotten.</summary>
    private const int ClosedDays = 2;
    /// <summary>So many sick of one cause, and it is worth a word.</summary>
    private const int SickEnough = 2;
    /// <summary>A smaller village has more urgent things to build than a bathhouse.</summary>
    private const int BathPeople = 14;

    /// <summary>What makes people sick now and how to be rid of it (С6).</summary>
    private static Advice? Sickness(GameWorld w)
    {
        var causes = w.Settlers.Where(s => s.Disease is not null && s.SickFrom is not null).GroupBy(s => s.SickFrom!.Value)
            .Where(g => g.Count() >= SickEnough || g.Key == SicknessCause.Water).OrderByDescending(g => g.Count()).ThenBy(g => g.Key);
        foreach (var g in causes)
            switch (g.Key)
            {
                case SicknessCause.Water:
                    var foul = g.Select(s => s.SickBy).OfType<int>().Select(id => new BuildingId(id)).Where(id => w.GetBuilding(id) is not null)
                        .SelectMany(id => WaterRules.Taints(w, id).Take(1)).Cast<WaterRules.Taint?>().FirstOrDefault();
                    if (foul is not { } taint) break;
                    return new("sick-water", $"Вода в колодязі брудна: поруч {w.Defs.Building(taint.By.DefId).Name.ToLowerInvariant()}. Поставте колодязь далі.",
                        $"Від брудної води хворіють на кривавку. Безпечно від {w.Defs.Threats.Sickness.WaterReach:0} м між стінами; старий колодязь знесіть, бо люди йдуть до найближчого.");
                case SicknessCause.Bodies:
                    return new("sick-bodies", "Непоховані тіла розносять гарячку. Поставте цвинтар ближче до села.", "Тіло стає небезпечним уже наступного дня.", "cemetery");
                case SicknessCause.Cold:
                    return new("sick-cold", "Люди хворіють від холоду. Заготуйте дров і дайте кожному хату.", "Хто не може нагріти хату, той застуджується.");
                case SicknessCause.Wet when w.StockTotal("clothes") == 0:
                    return new("sick-wet", "Люди застуджуються в негоду, а одягу на складі немає.", "Добрий одяг береже від дощу й морозу.");
            }
        return null;
    }

    /// <summary>Bulls that stand idle where fields are ploughed by hand, a pair without a cart, a cart in the mud.</summary>
    private static Advice? Oxen(GameWorld w)
    {
        if (!w.Buildings.Any(b => b.DefId == "farm" && w.IsComplete(b.Id))) return null;
        var pairs = OxRules.Pairs(w).Any();
        if (!pairs && w.Livestock.Animals.Values.Count(a => a.Ox) < 2 && w.Buildings.Where(b => w.Defs.Building(b.DefId).Herding is not null)
            .Any(b => HerdRules.HerdOf(w, b.Id).Count(a => a.Ox || OxRules.CanTrain(w, a, w.Livestock.Day)) >= 2))
            return new("oxen", "У загоні є з кого зробити пару волів. Відкрийте загін і натисніть «Привчити вола».", "Волами орють швидше, і врожай більший.");
        if (!pairs) return null;
        if (w.Buildings.All(b => !w.Defs.Building(b.DefId).Carting)) return new("cart", "Воли стоять без діла між сівбою. Поставте возівню.", "Віз бере стільки, скільки четверо людей.", "cart_shed");
        return w.Climate.Wet > 0.6 && w.Livestock.Teams.Values.Any(t => t.Cart && OxRules.Mud(w, t.Rig) > 0.5) && w.Roads.All(r => !w.Defs.Road(r.DefId).Paved)
            ? new("cobbles", "Віз грузне в багні. Прокладіть бруківку там, де він їздить найчастіше.", "Бруківка не розкисає, але бере камінь.") : null;
    }

    /// <summary>People starve beside the grain the miller keeps for sowing: only the player may let them have it. And once all are fed, it is to be kept again.</summary>
    private static Advice? Seed(GameWorld w)
    {
        if (w.Defs.Crops.FirstOrDefault(c => c.SeedPer100M2 > 0 && w.Defs.FoodWorth(c.Resource) > 0) is not { } crop) return null;
        var grain = w.Defs.Resource(crop.Resource).Name;
        if (w.EatSeed)
            return w.Famine || w.StockValueFor(w.Defs.NeedSettings.FoodNeed) < FedDays * w.SettlerCount * w.Defs.NeedPerDay(w.Defs.NeedSettings.FoodNeed) ? null
                : new("seed-keep", $"Голод минув, а насіння досі дозволено їсти. Натисніть «{grain}» угорі й заберіть дозвіл.", "Без насіння поля навесні вродять погано.");
        var kept = Math.Min(SoilRules.SeedKept(w, crop.Resource), w.StockTotal(crop.Resource));
        return !w.Famine || kept <= 0 || !w.Buildings.Any(b => b.DefId == "mill" && w.IsComplete(b.Id)) ? null
            : new("seed-eat", $"Люди голодують, а на посів відкладено зерна: {kept}. Натисніть «{grain}» угорі, тоді «З'їсти насіння».", "Навесні поля вродять гірше, зате люди доживуть до весни.");
    }

    /// <summary>Repairs wait for stone and no quarry brings any: houses and stores fall down in the end.</summary>
    private static Advice? Stone(GameWorld w)
    {
        const string stone = "stone";
        if (w.StockTotal(stone) > 0 || !w.Buildings.Any(b => w.GetState(b.Id)?.Repair is { } r && r.Required.GetValueOrDefault(stone) > r.DeliveredAmount(stone))) return null;
        var quarries = w.Buildings.Where(b => b.DefId == "quarry").ToList();
        if (quarries.Any(b => w.GetState(b.Id)!.Status != WorkStatus.NoDeposits)) return null;
        return new("stone", quarries.Count == 0 ? "Будівлі нічим лагодити: немає каменю. Поставте каменоломню біля скель."
            : "Будівлі нічим лагодити, а каменоломня не має звідки брати камінь. Поставте нову ближче до скель.", "Стару будівлю без ремонту врешті завалить буря.", "quarry");
    }

    /// <summary>Firewood for the winter: told from the end of summer on, or whenever the winter is here and there is little left.</summary>
    private static Advice? Firewood(GameWorld w)
    {
        var defs = w.Defs;
        const string warmth = "warmth";
        var coldest = Enumerable.Range(0, defs.Seasons.Count).MaxBy(i => defs.Seasons[i].NeedDecay.GetValueOrDefault(warmth, 1));
        var winter = defs.Seasons[coldest];
        var into = (int)(w.Day % defs.Calendar.DaysPerYear);
        var starts = defs.Seasons.Take(coldest).Sum(s => s.Days);
        var toWinter = starts - into;
        if (toWinter > 18) return null;
        var left = toWinter > 0 ? winter.Days : Math.Max(0, starts + winter.Days - into);
        var days = StockWatch.DaysLeft(w, warmth, winter.NeedDecay.GetValueOrDefault(warmth, 1));
        if (left == 0 || days >= left) return null;
        var when = toWinter > 0 ? $"До зими {toWinter} дн., а дров" : "Зима, а дров";
        var many = $"{when} — на {Math.Floor(days):0} дн.";
        var sheds = w.Buildings.Count(b => b.DefId == "woodshed");
        const string why = "Узимку без дров люди мерзнуть у власних хатах.";
        return sheds == 0 || days < left / 2.0 && sheds * 25 < w.SettlerCount
            ? new("firewood", many + (sheds == 0 ? " Поставте дровітню." : " Поставте ще одну дровітню."), why, "woodshed")
            : new("firewood-more", many + " Підніміть запас або пріоритет дровітні.", why);
    }
}
