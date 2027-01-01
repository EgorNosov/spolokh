using Settlement.Presentation.Interface;
using Settlement.Core.Defs;

namespace Settlement.Pictures;

/// <summary>
/// The wiki of the site: every number is read from data/defs, so it changes with the game.
/// What the data does not say is in WikiTexts.cs. SitePageTests fails when the pages fall behind.
/// </summary>
public sealed partial class Wiki
{
    private readonly DefDatabase _d;
    private readonly List<(string Name, string Link, string Kind)> _entries = [];

    private Wiki(DefDatabase defs) => _d = defs;

    /// <summary>File name → the whole page.</summary>
    public static IReadOnlyDictionary<string, string> Pages(DefDatabase defs)
    {
        var w = new Wiki(defs);
        var pages = new SortedDictionary<string, string>(StringComparer.Ordinal)
        {
            ["first-year.html"] = w.FirstYear(), ["food.html"] = w.Food(), ["people.html"] = w.PeoplePage(), ["generations.html"] = w.Generations(), ["herd.html"] = w.Herd(), ["buildings.html"] = w.BuildingsPage(),
            ["goods.html"] = w.GoodsPage(), ["weather.html"] = w.WeatherPage(), ["threats.html"] = w.Threats(), ["neighbours.html"] = w.Neighbours(),
        };
        pages["index.html"] = w.Index(); // last: it lists what the others tell of
        return pages;
    }

    // ----- What follows from the data -----

    private NeedDef Need(string id) => _d.Needs.First(n => n.Id == id);
    private double EatenPerDay(string food) => _d.NeedPerDay(_d.NeedSettings.FoodNeed) / Goods(food).Needs[_d.NeedSettings.FoodNeed];
    private RecipeDef RecipeFor(string product) => _d.Recipes.First(r => r.Outputs.ContainsKey(product));
    private CropDef Grain => _d.Crops.First(c => c.Id == "grain");
    private double FieldArea => Building("field").Width * Building("field").Depth / 100;
    private double Harvest(CropDef c) => FieldArea * c.YieldPer100M2;
    private double BreadPerGrain
    {
        get
        {
            var (mill, bake) = (RecipeFor("flour"), RecipeFor("bread"));
            return (double)mill.Outputs["flour"] / mill.Inputs["grain"] * bake.Outputs["bread"] / bake.Inputs["flour"];
        }
    }
    /// <summary>People one field of wheat feeds for a year, at the share of a full harvest the game itself counts on.</summary>
    private double FedByField =>
        (Harvest(Grain) * _d.NeedSettings.Outlook.HarvestShare - FieldArea * Grain.SeedPer100M2) * BreadPerGrain / EatenPerDay("bread") / _d.Calendar.DaysPerYear;
    private double FirewoodPerDay(SeasonDef s) => Need("warmth").DecayPerDay * s.NeedDecay.GetValueOrDefault("warmth", 1) / Goods("firewood").Needs["warmth"];
    private SeasonDef Winter => _d.Seasons.First(s => s.Id == "winter");
    private EventDef Event(string id) => _d.Threats.Events.First(e => e.Id == id);

    // ----- Pages -----

    private string Index()
    {
        var o = _d.Threats.Company;
        var c = _d.Threats.Memorial;
        var facts = new[]
        {
            $"Рік у грі триває {Days(_d.Calendar.DaysPerYear)}, а доба — {Count(_d.Calendar.SecondsPerDay / 60, "хвилину", "хвилини", "хвилин", "хвилини")} на звичайній швидкості.",
            $"Вовки не наважуються напасти, коли поруч тримаються {People(o.Safe)} чи більше. Восени й узимку ті, хто працює в лісі, самі чекають одне одного, щоб іти гуртом.",
            $"На {c.Day}-й день осені все село йде на цвинтар згадати померлих. Кому є кого згадувати, тому потім кілька днів легше на душі.",
            $"Кульгавий залишиться кульгавим. Після глибокої рани це стається з кожним другим, а якщо рану перев'язала травниця — лише з {P(_d.Threats.Wounds.LameChanceTreated)}.",
            $"Сусіди дають вашому селу прізвисько за вчинками: {string.Join(", ", new[] { "refugeesTaken", "loanRepaid", "treatyBroken", "plundered" }.Select(k => $"«{T(_d.Diplomacy.Fame.Nicknames[k])}»"))}.",
            $"Чутка про вас іде дорогами від міста до міста й забувається за {Days(_d.Diplomacy.Fame.Days)}. Кобзар, якого нагодували, нагадає всім про найкраще.",
            "Нічна зміна подвоює людей у майстерні, але не подвоює вироби: при вогні працюють повільніше, та ще й дрова треба принести.",
            "Замерзле озеро — це коротша дорога. Але коли починає танути, люди самі його обходять.",
            "Слабша фракція знає, що вона слабша, і не піде на вас війною, якщо за вами стоять сильні друзі.",
            "Пожежа за вітром перекидається далі. Хати, що стоять із навітряного боку від палаючої, у більшій безпеці.",
            "Вашого мешканця можна одружити з кимось із дружньої фракції. Поки молоді живуть у вас, та фракція війни не оголосить.",
        };
        var all = _entries.OrderBy(e => e.Name, StringComparer.Create(Uk, false)).ThenBy(e => e.Link, StringComparer.Ordinal).ToList();
        return Shell("index", "Вікі", "Усе про гру: що скільки коштує, хто на кого нападає і чому люди голодують поруч із повним складом. Усі числа — для звичайної складності.", $"""
            <p>Уперше в грі? Прочитайте <a href="first-year.html">«Перший рік»</a>: там по кроках, що будувати до зими. Якщо люди голодують, вам на сторінку <a href="food.html">«Їжа й поля»</a>.</p>
            <div class="find">
            <label for="find">Що шукаєте?</label>
            <input id="find" type="search" autocomplete="off" placeholder="хліб, вовк, казарма">
            <p id="found" aria-live="polite"></p>
            <ul class="all">
            {string.Concat(all.Select(e => $"<li><a href=\"{e.Link}\">{T(e.Name)}</a> <span>{e.Kind}</span></li>\n"))}</ul>
            </div>
            <h2>Чи знали ви</h2>
            {List(facts)}
            """);
    }

    private string FirstYear()
    {
        var s = _d.Start;
        var need = _d.NeedSettings;
        var steps = new[]
        {
            $"<strong>Поставте хати.</strong> У вас {People(s.Settlers)}, а в хаті {Count(Building("house").Beds, "ліжко", "ліжка", "ліжок")}. Без хати не зігрітися, і нові люди не прийдуть.",
            $"<strong>Ліс і ягоди.</strong> Потрібні {InText("woodcutter")} біля лісу й {InText("gatherer")} там, де видно ягідні кущі. Ягоди годують, поки не дозріє перше поле.",
            $"<strong>{LinkBuilding("hunter")}.</strong> М'ясо можна мати й узимку, коли ягід немає. Дичини в лісі не безмежно: якщо полювати забагато, її меншає, а розплоджується вона лише в теплу пору.",
            $"<strong>{LinkBuilding("farm")} і поля — ще навесні.</strong> Пшениця росте щонайменше {Days(Grain.GrowDays)}, а восени вже ледве-ледве. Шукайте місце з доброю родючістю: її видно, коли ставите поле.",
            $"<strong>Млин і пекарня до жнив.</strong> Зерна не їдять. Спершу {InText("mill")} робить із нього борошно, потім {InText("bakery")} пече хліб. Поставте їх поруч, так виходить швидше.",
            $"<strong>{LinkBuilding("woodshed")} до осені.</strong> Узимку одній людині треба {N(FirewoodPerDay(Winter))} дров на день, тобто {N(FirewoodPerDay(Winter) * Winter.Days)} на всю зиму.",
            $"<strong>{LinkBuilding("watchtower")} і кілька списів.</strong> Вовки виходять із лісу з {Event("wolves").MinDay}-го дня, бандити з {Event("bandits").MinDay}-го. {LinkBuilding("belfry")} зажене всіх по хатах, а наказ «До зброї!» роздасть списи.",
            $"<strong>{LinkBuilding("healer")} і {InText("cemetery")}.</strong> Хтось обов'язково захворіє або потрапить вовкові на зуб. Краще, щоб травниця вже була.",
            $"<strong>Дивіться на рядок про їжу вгорі.</strong> Він каже, чи вистачить її до наступного врожаю. Поки там «бракує», не будуйте нових хат, а досівайте поля.",
        };
        var mistakes = new[]
        {
            $"Багато хат і мало полів. Нові люди їдять із першого дня, а поле дозріває щонайменше {Days(Grain.GrowDays)}.",
            $"Один склад на все. Коли він повний, зерно лишається в полі. Другий коштує {Amounts(Building("storehouse").Cost)}.",
            "Далекий колодязь. По воду ходять щодня, і кожен зайвий метр забирає час у роботи.",
            "Жодного вільного мешканця. Нести поранених, гасити пожежу й лагодити дахи теж комусь треба.",
            $"Старі дахи перед осінніми бурями. Зношена будівля втрачає від бурі до {N(1 + _d.Condition.StormWearFactor)} разів більше, ніж нова.",
        };
        return Shell("first-year", "Перший рік", "Навесні у вас кілька людей і запас на кілька днів. До зими треба мати дах, хліб і дрова.", $"""
            <p>Якщо граєте вперше, почніть із навчання: кнопка «Навчання: перші кроки» в головному меню. Воно веде за руку, і нападів у цей час немає.</p>
            <h2>З чим ви починаєте</h2>
            <p>{People(s.Settlers)}, {string.Join(" і ", s.Buildings.Select(b => InText(b.Id)))}. На складі:</p>
            <p>{Amounts(s.Resources)}</p>
            <h2>Що робити по черзі</h2>
            {List(steps, "ol")}
            <h2>Коли прийдуть нові люди</h2>
            <p>Раз на {Days(need.Immigration.IntervalDays)} можуть прийти до {need.Immigration.MaxPerArrival} новачків, якщо є вільні ліжка, настрій у селі не нижчий за {P(need.Immigration.MinMood)}, на складі є їжа, і її має вистачити до врожаю. Після {Event("migrants").MinDay}-го дня часом приходить і цілий гурт переселенців. Інколи це <a href="generations.html#newcomers">родина з дітьми</a>, але тільки коли в хатах є місце на всіх.</p>
            <h2>На чому спотикаються</h2>
            {List(mistakes)}
            <h2 id="difficulty">Складність</h2>
            {Table("Складність", ["", "Початкові запаси", "Урожай", "Голод шкодить", "Шанс біди", "Розмір нападу"], _d.Difficulties.Select(l => (IReadOnlyList<string>)
                [T(l.Name), P(l.StartGoods), P(l.Harvest), P(l.Hunger), P(l.ThreatChance), P(l.RaidSize)]))}
            <p>Складність вибирають у головному меню перед новою грою. Є ще «Творчість»: там можна будувати вільно й самому викликати бурю.</p>
            """);
    }

    private string Food()
    {
        var foods = _d.Resources.Where(r => r.Category == "food").ToList();
        var soil = _d.Soil;
        var hunt = Building("hunter").Harvest!;
        var game = _d.WorldGen.Wildlife;
        var (line, water) = (Building("fisher").Harvest!, _d.WorldGen.Fish);
        var h = _d.NeedSettings;
        var food = Need(h.FoodNeed);
        var hunger = (food.DamagePerDay ?? h.Health.DamagePerDay);
        return Shell("food", "Їжа й поля", "Більшість сіл гине не від мечів, а від того, що навесні забули порахувати зерно.", $"""
            <h2>Скільки їдять</h2>
            <p>Одній людині на день вистачить чогось одного: {string.Join(" або ", foods.Where(f => f.Needs.ContainsKey(h.FoodNeed)).Select(f => Amount(f.Id, EatenPerDay(f.Id))))}. Зерно й борошно сирими не їдять.</p>
            <p>З повного поля пшениці виходить {N(Harvest(Grain))} зерна, а з нього {N(Harvest(Grain) * BreadPerGrain)} хліба. Але повний урожай — рідкість: погода, пізній посів і виснажена земля забирають своє. Рахуйте, що <strong>одне поле годує {N(Math.Floor(FedByField * 2) / 2)} людини на рік</strong>. Гра рахує так само обережно.</p>

            <h2>Голод</h2>
            <p>Голодні працюють на {P(food.LackWorkSpeed)} звичайної швидкості й слабнуть на {P(hunger)} здоров'я за день. Тобто від першого голодного дня до смерті десь {Days(Math.Round(1 / hunger))}, у кожного по-своєму. Без води все стається швидше: здоров'я падає на {P(Need("water").DamagePerDay ?? h.Health.DamagePerDay)} за день.</p>
            <p>Якщо голод уже почався, посіяне не врятує. Ставте збирачів ягід або мисливця, купуйте зерно в каравану, просіть допомоги в союзника. На крайній випадок лишається зерно на посів: натисніть «Зерно» вгорі, тоді «З'їсти насіння».</p>

            <h2 id="theft">Крадіжки й комора для бідних</h2>
            <p>Довгий голод люди пам'ятають, і свій, і дитячий. Від {_d.Law.FromDay}-го дня той, у чиїй хаті натерпілися за {Days(_d.Law.Theft.Want)} або довше, може вночі взяти їжу зі складу й сховати вдома, якщо спільного запасу лишилося менш як на {Days(_d.Law.Theft.ScarceDays)}. Сите село не краде.</p>
            <p>Уранці в журналі видно, скільки зникло. Злодія може побачити той, хто не спить; собака чи лютововк розбудить сусіда, а сторож або солдат на посту спинить, і їжа повернеться на склад. Якщо ніхто нічого не бачив, сусіди згодом можуть помітити, що в одній хаті їдять, коли в інших порожньо.</p>
            <p>У панелі складу можна відкласти їжу в комору для бідних. Коли спільного запасу лишається не більше за відкладене, його беруть лише ті, хто вже зовсім зголоднів, а діти, хворі й поранені трохи раніше. Решта чекає, тож настрій гірший, зато ніхто довго не голодує.</p>

            <h2 id="court">Суд громади</h2>
            <p>Коли злодія впізнали, увечері громада збирається навколо нього біля вогнища й чекає вашого слова. У вікні «Суд» видно, хто винен, чому крав і хто свідок. Вирок можна сказати зранку й передумати до вечора. Після {_d.Law.Court.Evenings}-го вечора мовчання справу закриють без покарання.</p>
            <ul>
            <li><b>Пробачити.</b> Рештки вкраденого родина доїсть. Якщо крали вперше й для голодних дітей, про це просить саме село.</li>
            <li><b>Відпрацювати.</b> {Days(_d.Law.Court.WorkDays)} без вечірнього відпочинку.</li>
            <li><b>Острог.</b> {Days(_d.Law.Court.JailDays)} під замком: людина не працює, а їжу й воду їй носять інші. Потрібен острог із вільним місцем. Вагітну й матір із немовлям не замикають.</li>
            <li><b>Вигнати.</b> Людина йде назавжди. Чоловік чи дружина може піти слідом, а діти йдуть, якщо в селі не лишається нікого з батьків.</li>
            </ul>
            <p>Після будь-якого покарання схована їжа повертається на склад. Рада старійшин, якщо вона є, підказує, як би вчинила сама.</p>
            <p>Якщо ніхто нічого не бачив, підозра може впасти на невинного. Тоді людину можна відпустити або ризикнути. Правда однаково випливе за {_d.Law.Court.TruthAfter[0]}–{_d.Law.Court.TruthAfter[1]} днів після покарання: невинного звільнять, а судитимуть справжнього злодія. Вигнаний уже не повернеться.</p>

            <h2 id="crops">Що сіють</h2>
            {Table("Культури", ["", "Росте", "З повного поля", "Насіння на поле", "Виснажує землю", "Сіють"], _d.Crops.Select(c => (IReadOnlyList<string>)
                [T(c.Name), "від " + Days(c.GrowDays).Replace("день", "дня").Replace("дні", "днів").Replace("днівв", "днів"), Amount(c.Resource, Harvest(c)), c.SeedPer100M2 > 0 ? N(Math.Ceiling(FieldArea * c.SeedPer100M2)) : "не треба", "на " + P(c.Exhausts), Seasons(c.SowSeasons)]))}
            <p>Насіння беруть із того самого зерна, що й на хліб. Мірошник залишає його сам, доки ви не натиснете «З'їсти насіння». Без насіння поле вродить лише {P(soil.WildSowing)} звичайного.</p>

            <h2>Земля втомлюється</h2>
            <p>Кожні жнива забирають у землі силу. Якщо сіяти по черзі різне, то вдвічі менше. Поле без посіву відпочиває, а з кнопкою «Під пар» відновлюється в {N(soil.RestFactor)} рази швидше. Гірше за {P(soil.Floor)} земля не стає ніколи.</p>
            <p>Родючість залежить і від місця: {string.Join(", ", _d.Terrains.Where(t => t.Buildable && t.Fertility > 0).OrderByDescending(t => t.Fertility).Select(t => $"{T(t.Name.ToLower(Uk))} — {P(t.Fertility)}"))}. Волога земля після дощу родить краще.</p>

            <h2 id="hunting">Полювання</h2>
            <p>{LinkBuilding("hunter")} ставиться там, де довкола є ліс: мисливці ходять на {N(hunt.Radius)} м і за раз приносять {Amount(hunt.Resource, hunt.AmountPerTrip)}. Полюють і взимку, коли ягід немає.</p>
            <p>Звірів у лісі стільки, скільки він прогодує. Що менше їх лишилося, то довше шукати, у спустілому лісі до {N(1 / game.SlowestHunt)} раза довше. Останніх {P(game.Leave)} мисливці не чіпають, і від них дичина розплодиться знову, але не взимку. Вирубаєте ліс — звірі зникнуть разом із ним.</p>
            <p>Друга хатина поруч із першою додає м'яса лише спершу: звірі ті самі. Краще поставте її в іншому лісі.</p>

            <h2 id="fishing">Рибалка</h2>
            <p>{LinkBuilding("fisher")} ставиться біля річки чи озера: рибалки ловлять із берега в межах {N(line.Radius)} м і за раз приносять {Amount(line.Resource, line.AmountPerTrip)}. З водою те саме, що й із лісом: виловлене відростає помалу, а останніх {P(water.Leave)} рибалки не чіпають. Узимку ловлять крізь лід, це в {N(water.IceTime)} раза довше.</p>

            <h2 id="smoking">Коптильня й сир</h2>
            <p>Свіжа риба псується за кілька днів, молоко ще швидше. {LinkBuilding("smokehouse")} робить із м'яса чи риби копченину, яка долежить до весни, але просить солі й дров. Солі в цих краях немає: її продають каравани. {LinkBuilding("dairy")} варить із молока сир, йому сіль не потрібна.</p>

            <h2 id="spoil">Що псується</h2>
            {Table("Псування", ["", "За день на складі", "За день у льоху"], foods.OrderByDescending(f => f.SpoilPerDay).Select(f => (IReadOnlyList<string>)
                [LinkGoods(f.Id), P(f.SpoilPerDay), P(f.SpoilPerDay * Building("cellar").SpoilFactor)]))}
            <p>Так навесні. Інакше {string.Join(", ", _d.Seasons.Where(s => s.Spoil != 1).Select(s => $"{When(s)} {Change(s.Spoil)}"))}. Тому зерно зберігайте зерном, а печіть потроху; ягоди, яких забагато, <a href="buildings.html#drying_shed">сушіть</a>.</p>
            """);
    }

    private string WorkName(string key) => key == "construction" ? "будівництво"
        : _d.Buildings.FirstOrDefault(b => b.Id == key) is { } b ? LinkBuilding(b.Id)
        : T(_d.Categories.First(c => c.Id == key).Name.ToLower(Uk)) + " будівлі";

    private static readonly Dictionary<SicknessCause, string> AboutCauses = new()
    {
        [SicknessCause.Cold] = "холодна хата", [SicknessCause.Wet] = "негода надворі", [SicknessCause.Rough] = "життя без хати",
        [SicknessCause.Water] = "брудна вода", [SicknessCause.Bodies] = "непоховане тіло поруч", [SicknessCause.Strangers] = "хворі чужинці",
    };

    private string PeoplePage()
    {
        var w = _d.Threats.Wounds;
        var b = _d.Threats.Burial;
        var sleep = _d.Population.Sleep;
        var evening = _d.Population.Evening;
        var watch = _d.Threats.Watch;
        var shift = _d.Population.NightWork;
        var ill = _d.Threats.Sickness;
        var heal = _d.Buildings.First(b => b.Healing is not null).Healing!;
        var races = _d.Races.Select(r => Entry("people", r.Id, r.Name, Picture($"people/race_{r.Id}", "folk-pic"),
            $"<p>{T(r.Description)} {Told(AboutRaces, r.Id)}</p>" + Rows(
                ("Ходять", r.SpeedMultiplier == 1 ? null : Change(r.SpeedMultiplier)),
                ("Краще", string.Join(", ", r.WorkSpeed.Where(k => k.Value > 1).Select(k => $"{WorkName(k.Key)} {Change(k.Value)}"))),
                ("Гірше", string.Join(", ", r.WorkSpeed.Where(k => k.Value < 1).Select(k => $"{WorkName(k.Key)} {Change(k.Value)}"))),
                ("Потреби", string.Join(", ", r.NeedRates.Select(k => $"{T(Need(k.Key).Name.ToLower(Uk))} {Change(k.Value)}"))),
                ("Хвороби", string.Join(", ", r.Sickness.OrderBy(k => k.Key, StringComparer.Ordinal).Select(k => $"{T(_d.Disease(k.Key).Name.ToLower(Uk))} {(k.Value < 1 ? "рідше" : "частіше")} на {P(Math.Abs(k.Value - 1))}"))),
                ("Витривалість", r.HpMultiplier == 1 ? null : Change(r.HpMultiplier)),
                ("Удар", r.AttackMultiplier == 1 ? null : Change(r.AttackMultiplier))), "раса"));
        return Shell("people", "Люди", "Ви не керуєте кожним. Люди самі знаходять роботу, самі голоднішають і самі вирішують, куди тікати.", $"""
            <h2 id="needs">Чого вони хочуть</h2>
            {Table("Потреби", ["", "Як задовольнити", "Чого варта для настрою"], _d.Needs.Select(n => (IReadOnlyList<string>)
                [T(n.Name) + (n.Vital ? " <small>без цього гинуть</small>" : ""), Told(AboutNeeds, n.Id), P(Math.Round(n.Weight / _d.Needs.Sum(x => x.Weight), 2))]))}
            <p>З потреб складається настрій. Щасливі працюють на повну, а зовсім нещасні лише на {P(_d.NeedSettings.Mood.MinEfficiency)}. Інструмент у руках додає ще {P(_d.Population.ToolBonus)} швидкості.</p>

            <h2 id="sleep">Сон</h2>
            <p>Після заходу сонця люди йдуть спати, а на світанку, коли проспіває півень, встають. Уночі не працюють: добудова чекає ранку. Не сплять лише <a href="#watch">сторожа</a> й <a href="#nightwork">нічна зміна</a>. Хто не має дому, лягає просто неба біля складу, і такий сон дає лише {P(sleep.Rough)} від сну в теплому ліжку. У холодній хаті сон дає {P(sleep.Cold)}, а в жалобі чи з кошмарами {P(sleep.Nightmare)}.</p>
            <p>Зовсім невиспана людина працює на {P(sleep.TiredWork)} звичайної швидкості, а її настрій гірший на {P(sleep.TiredMood)}. Коли сил не лишається, вона засинає й посеред дня. Після дня в укритті від ворогів кошмари мучать приблизно {P(sleep.NightmareChance)} людей ще {Days(sleep.NightmareDays)}.</p>

            <h2 id="evening">Вечір</h2>
            <p>На заході сонця роботу кидають. Хто має дім, бере зі складу щось поїсти й вечеряє з рідними. Хто занудьгував, іде до <a href="buildings.html#tavern">таверни</a> або до вогнища біля складу. Вогнище бере {evening.FireWood} дрова, і палять його лише тоді, коли дров удосталь (по {evening.FuelKept} на людину в запасі), а надворі не дощить і не мете.</p>
            <p>Старі розповідають дітям казки: біля вогнища або в себе вдома. Після такого вечора наступний урок дитини вартий на {P(evening.TaleLearning - 1)} більше. Вечір у товаристві поліпшує настрій ще на день: казки на {P(evening.Mood["tale"])}, решта на {P(evening.Mood["supper"])}.</p>
            <p>Поки достигле поле чекає серпа, хлібороби вечір пропускають. Коли ворог близько або люди голодують, не сидить ніхто.</p>

            <h2 id="watch">Нічна сторожа</h2>
            <p>Поки село спить, ворога чи пожежу хтось має помітити. Працівники <a href="buildings.html#belfry">дзвіниці</a> і є нічна сторожа: удень сплять, уночі вартують. Найстарший сидить біля дзвона й бачить на {N(watch.Bell)} м, другий обходить хати з вогнем і бачить на {N(watch.Torch)} м. Людина без вогню помітить когось лише за {N(watch.Awake)} м.</p>
            <p>Без сторожі дзвін уночі мовчить. Злодій спокійно набере мішок, а про пожежу дізнаються, коли вона вже розгориться. Вартовий із вогнем наздоганяє злодія, і той кидає крадене. Вовки вогню бояться.</p>
            <p>Солдати на посту бачать уночі на {N(watch.Post)} м і сплять по черзі, щонайбільше половина загону одразу. Самотній солдат теж мусить колись спати, і тоді пост порожній. Невиспані б'ють слабше.</p>

            <h2 id="nightwork">Праця при світлі</h2>
            <p>Майстерня може працювати й уночі: натисніть «Нічна зміна» в її панелі. Туди візьмуть ще стільки ж людей. Удень вони сплять, а стають до роботи, коли решта йде вечеряти. Нічну зміну можуть мати: {string.Join(", ", _d.Buildings.Where(b => b.NightShift).Select(b => LinkBuilding(b.Id)))}.</p>
            <p>За ніч майстерня спалить на світло {N(shift.Wood)} дрова, а працюють при вогні на {P(1 - shift.WorkSpeed)} повільніше. Якщо на складах лишається менш ніж {N(shift.FuelKept)} дрова на людину, їх бережуть на обігрів, і вночі ніхто не працює.</p>
            <p>Від вогню майстерня може зайнятися. Невиспаний майстер ризикує до {N(shift.TiredFire)} разів більше, ніж бадьорий. Зате зміна не спить і помітить пожежу одразу. Тримайте поруч <a href="buildings.html#well">колодязь</a>.</p>

            <h2 id="races">Хто живе у вашому світі</h2>
            {string.Concat(races)}
            <p>Расу засновників вибирають перед новою грою. Згодом можуть прийти й інші: дружні сусіди відпускають до вас своїх.</p>

            <h2 id="wounds">Рани</h2>
            <p>Після сильного удару людина не працює, а лежить удома. Сама рана гоїться {Days(w.HealDays)}, перев'язана — {Days(w.TreatedHealDays)}. Неперев'язана може загноїтися: шанс {P(w.FesterPerDay)} на день, і тоді здоров'я тане на {P(w.FesterLossPerDay)} щодня. Тяжкопораненого до травниці донесе сусід.</p>
            <p>Глибока рана лишає слід назавжди: шрам або кульгавість. Кульгавий ходить на {P(1 - w.LameSpeed)} повільніше.</p>

            <h2 id="fever">Хвороби</h2>
            <p>Жодна хвороба не приходить просто так. Виділіть хворого, і гра скаже, звідки недуга. Приберіть причину, і хворих поменшає.</p>
            {Table("Хвороби", ["", "Звідки береться", "Триває", "Забирає здоров'я за день"], _d.Threats.Diseases.Select(x => (IReadOnlyList<string>)
                [T(x.Name), string.Join("; ", x.From.OrderByDescending(f => f.Value).ThenBy(f => f.Key).Select(f => AboutCauses[f.Key])), Days(x.DurationDays), P(x.HealthLossPerDay)]))}
            <p><b>Від холоду</b> рятують дрова й хата, від негоди добрий одяг: він затримує {P(ill.ClothesShelter)} дощу й морозу. <b>Воду псують</b> загони з худобою, гній і могили, ближчі за {N(ill.WaterReach)} м до <a href="buildings.html#well">колодязя</a>; гра попереджає про це, коли ви ставите колодязь, загін чи цвинтар. <b>Тіло</b> стає небезпечним уже наступного дня й лише для тих, хто поруч. <b>Караван</b> із хворим купцем краще не підпускати близько: про нього попередить літопис.</p>
            <p>Голодні, невиспані, поранені, діти й старі хворіють частіше, і хвороба забирає в них більше сил: у дитини чи старого в {N(1 + ill.Tender * ill.WeakHarm)} раза. Здоровий дорослий зазвичай видужає й сам, хоч і ледве живий, а слабкі без травниці часто вмирають. Хвороба переходить на тих, хто поруч або в одній хаті. Хто одужав, той деякий час на неї не хворіє. У перші {Days(ill.FromDay)} і в мирній грі ніхто не хворіє.</p>

            <h2 id="herbs">Трави й лікування</h2>
            <p>{LinkBuilding("healer")} не зцілює миттєво, а доглядає, і це триває дні. Хворий приходить приблизно раз на день і дістає одну порцію трав: з ними хвороба минає у {N(heal.Cure)} раза швидше й забирає лише {P(heal.Harm)} здоров'я від звичайного. Без трав користі менше: у {N(heal.BareCure)} раза швидше. Рани теж швидше гояться з травами. Хто в селі знає трави, той і без хати допомагає всім домашніми засобами, тобто як травниця без трав, а гість-лікар із фракції, поки він у вас, лікує всіх значно краще.</p>
            <p>Трави травниця збирає сама на луках за {N(heal.Radius)} м від хати, коли немає хворих і дощу. Витоптаної чи скошеної трави мало, тож і збирати там довше. Узимку нічого не росте: на село бажано мати по порції на людину. Перші {N(heal.Shelf)} лежать на полиці в хаті, решта на складі.</p>
            <p>Травниця може захворіти й сама. Тоді хворих приймає її учень (дитина від {Years(_d.Skills.ApprenticeAge)}) або дорослий, який знає цю справу; користі з цього {P(heal.StandIn)} від звичайної. Якщо заступити нікому, лікувати нікому. Лікує вона й <a href="herd.html#woes">худобу від мору</a>.</p>
            <p>Застуджений із теплою хатою бере м'ясо чи рибу й варить <b>гарячу юшку</b>: {Days(ill.Soup.Days)} застуда минає у {N(ill.Soup.Cure)} раза швидше. Хворі кашляють і чхають, це видно й чути зблизька.</p>

            <h2 id="quarantine">Карантин</h2>
            <p>Хворі не працюють і самі лягають удома. Їжу, воду й дрова їм носять: рідні й ті, з ким вони живуть, приходять раніше, інші сусіди трохи згодом. Якщо носити нікому, хворий устане сам. Безхатній, якому ніде лягти, працює й далі, але повільніше. Хто лежить за дверима, може заразити лише своїх по хаті, а той, хто ходить, усіх поруч.</p>
            <p>{LinkBuilding("sickhouse")} має {N(_d.Building("sickhouse").SickBeds)} місць. Хворі самі йдуть туди, спершу бездомні, потім ті, чия хвороба найзаразніша, і рідних удома вже не заражають.</p>
            <p>Кнопка <b>«Нікого не впускати»</b> з'являється вгорі, коли в селі хтось хворий або йде караван із хворим купцем. Поки вона натиснута, не приходять переселенці, торговці, мандрівний пастух і посланці. Фракція, чийого посланця завернули, ображається ({N(_d.Diplomacy.TurnedAwayAttitude)} до ставлення), а завернути того, хто прийшов по данину, те саме, що відмовити. Лікаря впускають завжди.</p>
            <p>Коли хворіє кожен четвертий, починається пошесть. Її пам'ятають: рік можуть назвати Роком лихоманки, а якщо померло {N(ill.Quarantine.Deadly)} чи більше, Роком пошесті. Хто часто доглядав хворих, того люди можуть прозвати Добрим чи Милосердною.</p>

            <h2 id="water">Чиста вода</h2>
            <p>Сильна злива наносить у колодязі мулу, трохи його назбирується й саме собою. Люди без постійної роботи самі чистять колодязь, а якщо мулу багато, роботу кине будь-хто. Проти загону й могил чистка не допоможе: колодязь треба ставити далі. Криницю звуть іменем того, хто її викопав.</p>
            <p>{LinkBuilding("bathhouse")} працює ввечері: хто прийшов першим, приносить дрова ({_d.Building("bathhouse").Bath!.Wood}) і топить, далі миються по {_d.Building("bathhouse").Bath!.Places} людей. Чистий хворіє на {P(1 - ill.Washed)} рідше, і так {Days(_d.Building("bathhouse").Bath!.LastsDays)}. Потрібен колодязь із доброю водою в межах {N(_d.Building("bathhouse").Bath!.WellReach)} м; лазню топлять лише тоді, коли дров на хати стане ще хоча б на {Days(_d.Building("bathhouse").Bath!.KeptDays)}.</p>

            <h2 id="death">Коли хтось помирає</h2>
            <p>Тіло несуть на цвинтар. Поки воно лежить непоховане, настрій у всіх падає. Чоловік чи дружина сумує {Days(b.GriefDays)}, сусіди по хаті {Days(b.HouseGriefDays)}; похорон скорочує жалобу до {Days(b.BuriedGriefDays).Replace("1 день", "одного дня")}.</p>
            """);
    }

    private string BuildingsPage()
    {
        string Fact(BuildingDef b)
        {
            var level = b.Levels.FirstOrDefault();
            string? Upgrade()
            {
                if (level is null) return null;
                var gives = new List<string>();
                if (level.Beds is { } beds) gives.Add($"ліжок {beds}");
                if (level.StorageCapacity is { } room) gives.Add($"місць {room}");
                if (level.Workers is { } hands) gives.Add($"робітників {hands}");
                if (level.Places is { } places) gives.Add($"місць для худоби {N(places)}");
                if (level.Barn is not null) gives.Add("<a href=\"herd.html#barn\">хлів</a>");
                if (level.WorkSpeed != 1) gives.Add($"робота {Change(level.WorkSpeed)}");
                return $"{Amounts(level.Cost)} → {string.Join(", ", gives)}" + (level.RequiresTech is { } t ? $"; технологія {Tech(t)}" : "");
            }
            var combos = _d.Combos.Where(c => c.A == b.Id || c.B == b.Id).Select(c => LinkBuilding(c.A == b.Id ? c.B : c.A)).Distinct();
            return Rows(
                ("Коштує", Amounts(b.Cost)),
                ("Технологія", b.RequiresTech is { } tech ? Tech(tech) : null),
                ("Розмір", $"{N(b.Width)} × {N(b.Depth)} м"),
                ("Робітників", b.Workers > 0 ? N(b.Workers) : null),
                ("Потрібні", b.ToolsRequired ? LinkGoods(_d.Population.ToolResource) : null),
                ("Добуває", b.Harvest is { } h ? $"{LinkGoods(h.Resource)} у межах {N(h.Radius)} м" : null),
                ("Робить", _d.RecipesFor(b.Id) is { Count: > 0 } made ? string.Join("<br>", made.Select(r => $"{Amounts(r.Inputs)} → {Amounts(r.Outputs)}")) : null),
                ("Поля", b.Farming is { } f ? $"у межах {N(f.Radius)} м" : null),
                ("Ліжок", b.Beds > 0 ? N(b.Beds) : null),
                ("Вміщує", b.StorageCapacity > 0 ? N(b.StorageCapacity) + (b.FoodOnly ? ", лише їжу" : b.Stores.Count > 0 ? ", лише " + string.Join(", ", b.Stores.Select(LinkGoods)) : "") : null),
                ("Їжа псується", b.SpoilFactor != 1 ? Change(b.SpoilFactor) : null),
                ("Заспокоює", b.CoverageRadius > 0 ? $"хати в межах {N(b.CoverageRadius)} м" : null),
                ("Солдатів на вежі", b.Defense is { } def ? $"{def.Garrison}, стріляють на {N(def.Range)} м" : null),
                ("Чує ворога", b.Alarm is { } bell ? $"за {N(bell.Notice)} м, а вночі, якщо є сторожа, за {N(_d.Threats.Watch.Bell)} м; скликає людей у межах {N(bell.Hearing)} м" : null),
                ("Місць для хворих", b.SickBeds > 0 ? N(b.SickBeds) : null),
                ("Могил", b.Graves > 0 ? N(b.Graves) : null),
                ("Міцність", b.Wall || b.Gate || b.Defense is not null || b.Barracks is not null ? N(b.Hp) : null),
                ("Горить", b.Flammable ? null : "ні"),
                ("Покращення", Upgrade()),
                ("Добре поруч", string.Join(", ", combos)));
        }
        var c = _d.Condition;
        string Bonus(ComboDef k) => string.Join("; ", k.Bonuses.Select(x =>
        {
            var who = x.Target switch { ComboTarget.A => T(Building(k.A).Name), ComboTarget.B => T(Building(k.B).Name), _ => "обидві" };
            return x.Kind switch
            {
                ComboBonusKind.WorkSpeed => $"{who}: робота +{P(x.Amount)}",
                ComboBonusKind.Carry => $"{who}: +{N(x.Amount)} за ходку",
                _ => $"{who}: настрій +{P(x.Amount)}",
            };
        }));
        var groups = _d.Categories.Where(g => _d.Buildings.Any(b => b.Category == g.Id)).Select(g =>
            $"<h2 id=\"group-{g.Id}\">{T(g.Name)}</h2>\n" + string.Concat(_d.Buildings.Where(b => b.Category == g.Id).Select(b =>
                Entry("buildings", b.Id, b.Name, Picture(b.Id), $"<p>{T(b.About)}</p>{Fact(b)}", "будівля"))));
        return Shell("buildings", "Будівлі", "Матеріали носять зі складу, будують люди. Що далі від складу, то довше.", $"""
            <p class="jump">{string.Join(" ", _d.Categories.Where(g => _d.Buildings.Any(b => b.Category == g.Id)).Select(g => $"<a href=\"#group-{g.Id}\">{T(g.Name)}</a>"))} <a href="#combos">Сусідство</a> <a href="#wear">Старіння</a> <a href="#techs">Технології</a></p>
            {string.Concat(groups)}
            <h2 id="combos">Хто з ким дружить</h2>
            <p>Деякі будівлі працюють краще поруч. Відстань міряють між стінами, а пошкоджена чи недобудована не рахується.</p>
            {Table("Сусідство будівель", ["", "Хто", "Не далі", "Що дає"], _d.Combos.Select(k => (IReadOnlyList<string>)
                [T(k.Name), $"{LinkBuilding(k.A)} і {LinkBuilding(k.B)}", $"{N(k.Within)} м", Bonus(k)]))}

            <h2 id="wear">Старіння й ремонт</h2>
            <p>Будівля зношується за {Days(c.WearDays)}, себто за {Count(c.WearDays / _d.Calendar.DaysPerYear, "рік", "роки", "років")}, трохи швидше або повільніше. На півдорозі її вже треба лагодити, і люди беруться до цього самі, якщо є матеріали. Ремонт дешевий, до {P(c.RepairCostShare)} вартості. Занедбана врешті розвалиться.</p>
            <p>Пошкоджена працює на {P(c.DamagedWorkPenalty)} повільніше. Згоріла чи розвалена лишає руїну: її можна розчистити або відбудувати за {P(c.RestoreCostShare)} ціни. Якщо знести цілу будівлю самому, повернеться {P(_d.Population.DemolishRefund)} матеріалів.</p>

            <h2 id="techs">Технології</h2>
            <p>Їх відкриває {LinkBuilding("school")}: виберіть технологію, і вчителі назбирають очки.</p>
            {Table("Технології", ["", "Очок", "Спершу треба", "Що дає"], _d.Techs.Select(t => (IReadOnlyList<string>)
                [T(t.Name), N(t.Cost), t.Requires.Count == 0 ? "нічого" : string.Join(", ", t.Requires.Select(Tech)), TechGives(t)]))}
            """);
    }

    /// <summary>From the buildings, levels and soldiers themselves, so nothing is left out.</summary>
    private string TechGives(TechDef t) => string.Join(", ",
        _d.Buildings.Where(b => b.RequiresTech == t.Id).Select(b => LinkBuilding(b.Id))
            .Concat(_d.Buildings.Where(b => b.Levels.Any(l => l.RequiresTech == t.Id)).Select(b => $"{LinkBuilding(b.Id)} 2 рівня"))
            .Concat(_d.Units.Where(u => u.RequiresTech == t.Id).Select(u => $"<a href=\"threats.html#{u.Id}\">{T(u.Name)}</a>")));

    private string GoodsPage()
    {
        string From(ResourceDef r)
        {
            var from = _d.Buildings.Where(b => b.Harvest?.Resource == r.Id).Select(b => LinkBuilding(b.Id))
                .Concat(_d.Crops.Any(c => c.Resource == r.Id) ? [LinkBuilding("farm")] : [])
                .Concat(_d.Recipes.Where(x => x.Outputs.ContainsKey(r.Id)).Select(x => $"{LinkBuilding(x.Building)}: {Amounts(x.Inputs)} → {Amount(r.Id, x.Outputs[r.Id])}")).ToList();
            return from.Count > 0 ? string.Join(", ", from) : r.Id == _d.Trade.Currency ? "торгівля" : "лише купити";
        }
        string Use(ResourceDef r)
        {
            var use = r.Needs.Select(n => $"{T(Need(n.Key).Name.ToLower(Uk))} +{P(n.Value)}")
                .Concat(_d.Recipes.Where(x => x.Inputs.ContainsKey(r.Id)).Select(x => LinkBuilding(x.Building)))
                .Concat(_d.Units.Where(u => u.Equipment.ContainsKey(r.Id)).Select(u => $"<a href=\"threats.html#{u.Id}\">{T(u.Name)}</a>")).ToList();
            if (_d.Buildings.Any(b => b.Cost.ContainsKey(r.Id) || b.Levels.Any(l => l.Cost.ContainsKey(r.Id)))) use.Add("будівництво");
            if (r.Id == _d.Population.ToolResource) use.Add($"робота +{P(_d.Population.ToolBonus)}");
            if (r.Id == _d.Livestock.Hay.Resource) use.Add("<a href=\"herd.html#hay\">худоба й коні взимку</a>");
            if (r.Id == _d.Trade.Currency) use.Add("торгівля й дипломатія");
            return string.Join(", ", use);
        }
        var trade = _d.Trade;
        var all = _d.ResourceCategories.Where(g => _d.Resources.Any(r => r.Category == g.Id)).Select(g => $"<h2 id=\"group-{g.Id}\">{T(g.Name)}</h2>\n" +
            string.Concat(_d.Resources.Where(r => r.Category == g.Id).Select(r => Entry("goods", r.Id, r.Name, Picture($"goods/{r.Id}", "goods-pic"), Rows(
                ("Звідки", From(r)), ("Навіщо", Use(r)), ("Псується", r.SpoilPerDay > 0 ? $"{P(r.SpoilPerDay)} на день" : null),
                ("Ціна", r.Price > 0 ? Coins(r.Price) : null)), "товар"))));
        return Shell("goods", "Товари й ремесла", "Від колоди до обладунку: звідки все береться і на що йде.", $"""
            <p class="jump">{string.Join(" ", _d.ResourceCategories.Where(g => _d.Resources.Any(r => r.Category == g.Id)).Select(g => $"<a href=\"#group-{g.Id}\">{T(g.Name)}</a>"))} <a href="#trade">Торгівля</a></p>
            {string.Concat(all)}
            <h2 id="trade">Торгівля</h2>
            <p>Каравани приходять до <a href="buildings.html#trading_post">торгового пункту</a>, пори: {Seasons(trade.Seasons)}. Зазвичай раз на {Days(trade.IntervalDays)}. Узимку дороги порожні, тож закупіться восени.</p>
            <p>Продаєте ви за ціною з цієї сторінки, купуєте на {P(trade.Markup - 1)} дорожче. Кожна продана одиниця збиває ціну на {P(trade.PriceStep)}, кожна куплена піднімає; за кілька днів ціни повертаються. За один раз караван забере до {trade.BuyCapacity} одиниць. Договір із сусідом зменшує націнку й приводить його купців частіше.</p>
            """);
    }

    private string WeatherPage()
    {
        var ground = _d.Climate.Ground;
        return Shell("weather", "Пори року й погода", "Погода приходить фронтами й тримається днями. Надворі все видно раніше, ніж стане пізно.", $"""
            <h2 id="seasons">Пори року</h2>
            {Table("Пори року", ["", "Днів", "Посіви ростуть", "Дров на людину за день", "Їжа псується", "Будівлі старіють"], _d.Seasons.Select(s => (IReadOnlyList<string>)
                [T(s.Name), N(s.Days), s.Growth == 0 ? "ні, гинуть" : P(s.Growth), N(FirewoodPerDay(s)), P(s.Spoil), P(s.Wear)]))}
            <p>Узимку поля гинуть, а {string.Join(", ", Winter.BlockedHarvest.Select(g => T(Low(Goods(g).Name))))} не збирають. Що не прибрали восени, те втрачено.</p>

            <h2 id="weather">Погода</h2>
            {string.Concat(_d.Weather.Select(x => $"<article class=\"entry plain\" id=\"{x.Id}\">\n<div>\n<h3>{T(x.Name)}</h3>\n<p>{Told(AboutWeather, x.Id)}</p>\n" + Rows(
                ("Шанс прийти", string.Join(", ", _d.Seasons.Where(s => x.Chance.GetValueOrDefault(s.Id) > 0).Select(s => $"{T(s.Name.ToLower(Uk))} {P(x.Chance[s.Id])}"))),
                ("Посіви ростуть", x.Growth == 1 ? null : Change(x.Growth)),
                ("Посіви гинуть", x.CropDamage > 0 ? $"{P(x.CropDamage)} на день" : null),
                ("Ходьба", x.WalkSpeed == 1 ? null : Change(x.WalkSpeed)),
                ("Потреби", string.Join(", ", x.NeedDecay.Select(k => $"{T(Need(k.Key).Name.ToLower(Uk))} {Change(k.Value)}"))),
                ("Видно", x.Visibility == 1 ? null : $"на {P(x.Visibility)} звичайного"),
                ("Шкодить будівлям", x.BuildingDamage > 0 ? $"{P(x.BuildingDamage)} міцності на день, старим більше" : null)) + "\n</div>\n</article>\n"))}
            <p>Це за найсильнішої погоди. Легкий дощ чи слабкий мороз діють м'якше.</p>

            <h2 id="ground">Сніг і лід</h2>
            <p>Глибокий сніг робить шлях поза дорогою на {P(ground.SnowMoveCost[^1] - 1)} довшим, на дорогах його протоптують. Тож прокладіть дорогу хоча б до лісу й складу. Міцний лід на озері тримає людей, тонкий вони обходять; річка не замерзає ніколи.</p>

            <h2 id="paths">Стежки й дороги</h2>
            <p>Де люди часто ходять, трава витоптується: спершу з'являється стежка (йдуть у {N(_d.Trails.Speed[0])} раза швидше), а потім справжня дорога (у {N(_d.Trails.Speed[^1])} раза), яку сніг не засипає. Креслити її не треба. Якщо шлях покинули, він поволі заростає, лише взимку трава не росте. Стадо теж протоптує шлях від загону до паші: воно важче за людей.</p>
            <p>Ґрунтову дорогу можна провести й самому, вона безкоштовна. Якщо нею ніхто не ходить, вона заростає травою, стає повільнішою, а десь за {Days(Math.Round(1 / _d.Trails.RoadFade / 6) * 6)} зникає зовсім; бруківка не заростає. Будівлю можна поставити просто на неї: зникне тільки те, що під будівлею. Бруківка місця не поступається, а мур зупиняється перед дорогою, щоб лишилося місце для брами. Якщо нова будівля закриє комусь вихід, гра попередить: люди крізь стіни не ходять.</p>

            <h2 id="fire">Пожежа</h2>
            <p>Блискавка підпалює будівлю, вогонь перекидається на сусідні, найохочіше за вітром. Гасити біжать до {_d.Threats.Fire.Firefighters} людей, якщо колодязь не далі як за {N(_d.Threats.Fire.WaterRadius)} м. Коли в селі помітять палія, люди біля колодязя заздалегідь наберуть до {_d.Threats.Fire.Ready.Buckets} відер: із повним відром не треба чекати, і гасить воно у {N(_d.Threats.Fire.Ready.Worth)} рази краще. Дощ допомагає, а згорілий склад забирає з собою все, що в ньому було. Не горять лише {string.Join(", ", _d.Buildings.Where(b => !b.Flammable).Select(b => InText(b.Id)))}.</p>
            """);
    }

    private string? Versus(UnitDef u, Func<double, bool> which) =>
        _d.Threats.Kinds.Where(k => u.Against.TryGetValue(k.Id, out var x) && which(x)).Select(k => $"{T(k.Whom)} ×{N(u.Against[k.Id])}").ToList() is { Count: > 0 } kinds ? string.Join(", ", kinds) : null;

    private string Threats()
    {
        string When(EventDef e) => string.Join("; ", new[]
        {
            $"з {e.MinDay}-го дня", e.MinPopulation > 0 ? $"у селі від {e.MinPopulation} людей" : "", e.NightChance > 0 ? "буває й уночі" : "", e.Seasons.Count > 0 ? Seasons(e.Seasons) : "",
            e.Weather.Count > 0 ? "погода: " + string.Join(", ", e.Weather.Select(x => T(_d.Weather.First(y => y.Id == x).Name.ToLower(Uk)))) : "",
        }.Where(x => x != ""));
        string HowMany(EventDef e) => e.Kind != ThreatKind.Raid ? "" : $"{e.Count}" + (e.CountPerSettlers > 0 ? $" і ще по одному на кожні {e.CountPerSettlers} людей" : "");
        var m = _d.Military;
        return Shell("threats", "Напасті й військо", "Гра попереджає про ворога, щойно його помітять. Далі все залежить від того, що ви збудували раніше.", $"""
            <h2 id="enemies">Хто приходить</h2>
            {string.Concat(_d.Threats.Enemies.Select(e => Entry("threats", e.Id, e.Name, Picture($"people/enemy_{e.Id}", "folk-pic"), $"<p>{Told(AboutEnemies, e.Id)}</p>" + Rows(
                ("Коли", _d.Threats.Events.FirstOrDefault(x => x.Enemy == e.Id) is { } ev ? When(ev) : null),
                ("Скільки", _d.Threats.Events.FirstOrDefault(x => x.Enemy == e.Id) is { } raid ? HowMany(raid) : null),
                ("Кому служить", _d.Diplomacy.Factions.Where(f => f.Troops?.Kinds.Any(k => k.Unit == e.Id) == true).Select(f => LinkFaction(f)).ToList() is { Count: > 0 } lords ? string.Join(", ", lords) : null),
                ("Здоров'я", N(e.Hp)), ("Удар", N(e.Attack)), ("Захист", N(e.Defense)), ("Дальність", e.Range > m.MeleeRange ? $"{N(e.Range)} м" : null),
                ("Хто це", _d.Threats.Kinds.FirstOrDefault(k => k.Id == e.Kind)?.Name), ("Добрі проти нього", Settlement.Simulation.World.FighterRules.BestAgainst(_d, e) is { Count: > 0 } best ? string.Join(", ", best.Select(u => T(u.Name.ToLower(Uk)))) : null),
                ("Швидкість", e.Speed == 1 ? "як у людини" : Change(e.Speed)), ("Забирає", e.Loot > 0 ? $"до {e.Loot} одиниць" : null)), "ворог")))}

            <h2 id="events">Інші біди й радощі</h2>
            {Table("Події", ["", "Коли"], _d.Threats.Events.Where(e => e.Kind != ThreatKind.Raid && !e.OnDemand).Select(e => (IReadOnlyList<string>)[T(e.Name), When(e)]))}
            <p>Після кожної події є щонайменше {Days(_d.Threats.MinDaysBetween)} спокою. Напади сусідів і крадіжки йдуть своїм ладом.</p>

            <h2 id="defence">Як не втратити людей</h2>
            {List([
                $"{LinkBuilding("belfry")} посеред села. Поки люди помітять ворога самі, він уже за {N(_d.Threats.AlarmRadius)} м від них.",
                "<a href=\"people.html#watch\">Нічна сторожа</a> в дзвіниці. Без неї вночі ворога, злодія чи пожежу помічають пізно.",
                $"{LinkBuilding("watchtower")} біля складу, бо туди йдуть грабіжники. Порожня лише заспокоює хати, стріляють солдати на ній.",
                $"Списи на складі. «До зброї!» перетворює здорових мешканців на ополчення, «Відбій» повертає їх до роботи.",
                "Мур із воротами навколо складу зупиняє злодія. Але незамкнене коло не зупинить нікого.",
                $"Зі зграєю вовків упораються {People(3)} гуртом. Не відправляйте одного збирача на край лісу.",
            ])}

            <h2 id="soldiers">Ваші солдати</h2>
            {string.Concat(m.Units.Select(u => Entry("threats", u.Id, u.Name, Picture($"people/unit_{u.Id}", "folk-pic"), $"<p>{Told(AboutUnits, u.Id)}</p>" + Rows(
                ("Озброєння", u.Equipment.Count > 0 ? Amounts(u.Equipment) : "не треба"),
                ("Звідки", u.Id == m.LevyUnit ? "наказ «До зброї!»" : LinkBuilding("barracks")),
                ("Технологія", u.RequiresTech is { } t ? Tech(t) : null),
                ("Здоров'я", N(u.Hp)), ("Удар", N(u.Attack)), ("Захист", N(u.Defense)),
                ("Дальність", u.Range > m.MeleeRange ? $"{N(u.Range)} м" : null), ("Швидкість", u.Speed == 1 ? null : Change(u.Speed)),
                ("Сильніший проти", Versus(u, x => x > 1)), ("Слабший проти", Versus(u, x => x < 1)),
                ("Щит", u.Shield is { } sh ? $"знімає {P(sh.Arrows)} шкоди від стріл на {N(sh.Radius)} м довкола" : null), ("Плата", u.Pay > 0 ? $"{u.Pay} за сезон" : null)), "солдат")))}
            <p>Після стрільби стріли ще день стирчать у дерев'яних стінах. Діти їх витягають, і з {m.Arrows.PerOne} наконечників виходить одне {Goods(m.Arrows.Gives).Name.ToLowerInvariant()}.</p>
            <p>Перемагає той, хто знає, проти кого йде. На троля беріть списників або ловця чудовиськ, проти воїнів сусідів — піхоту зі щитоносцем, а коли в них є стрільці, без щитоносця не виходьте. Хто добрий проти ворога, написано в його картці.</p>
            <p>Шкода від удару — це удар нападника мінус захист того, кого б'ють. Тому бандитові важко пробити важкого піхотинця, а тролеві ні. Під деревами удар слабший на {P(1 - _d.Terrains.First(t => t.Id == "forest").Cover)}. Звичайний мешканець має {N(m.CivilianHp)} здоров'я й відбивається з силою {N(m.CivilianAttack)}.</p>

            <h2 id="morale">Бойовий дух</h2>
            <p>У кожного бійця є дух. Його забирають рани, смерть і втеча тих, хто поруч (до {N(m.Morale.Near)} м), та сильніший ворог. Коли падає командир, решті вдвічі страшніше. Голодний, невиспаний чи поранений виходить у бій із меншим духом.</p>
            <p>Коли духу менше ніж {P(m.Morale.BreaksBelow)}, солдат тікає до казарми, ховається там і наказів не слухає. Він повернеться, коли заспокоїться (від {P(m.Morale.RalliesAt)}) і ворога поруч не буде. Грабіжники за втікачами не женуться, тож програний бій забирає не всіх. А звірі женуться.</p>
            <p>Що допомагає триматися: командир поруч (найдосвідченіший у загоні), мури чи вежа ближче ніж за {N(m.Morale.WallReach)} м, дзвін, перемоги в минулих боях. У вежі не страшно зовсім. Важка піхота боїться найменше, ополчення з жителів — найбільше.</p>
            <p>Бандити й воїни фракцій теж тікають поодинці. Найшвидше їх лякає смерть отамана. Троль і вовки духу не втрачають: вони відступають за своїми звичками.</p>
            <p>Дух загону видно в панелі «Військо». Якщо там написано «от-от побіжать», відступіть самі, поки солдати ще слухають наказів.</p>

            <h2 id="gear">Спорядження</h2>
            <p>Зброя й обладунки псуються від кожного удару. Поки річ має понад {P(m.Gear.GoodFrom)} стану, вона служить як нова. Далі солдат б'є слабше, а захищений гірше. Стан видно в картці солдата й у панелі «Військо».</p>
            {Table("Ремонт", ["Річ", "Де лагодять", "Матеріал", "На скільки речей"], m.Gear.Items.Where(kv => kv.Value.Name is null).Select(kv => (IReadOnlyList<string>)[T(Goods(kv.Key).Name), string.Join(", ", _d.Buildings.Where(b => _d.RecipesFor(b.Id).Any(r => r.Outputs.ContainsKey(kv.Key))).Select(b => LinkBuilding(b.Id))), Amounts(kv.Value.Mend), N(kv.Value.Pieces)]))}
            <p>Майстер спершу лагодить старе, а потім робить нове. Речі солдата він бере, лише коли той удома й не на посту. Якщо розпустити солдата, його зношена зброя чекатиме на майстра, а не стане новою.</p>
            <p>Після бою зброя полеглих і частина ворожої лежить на полі. Коли небезпека мине, вільні люди принесуть її додому. За {Days(m.Gear.FieldDays)} незібране заіржавіє.</p>

            <h2 id="leader">Командир загону</h2>
            <p>Загін веде найдосвідченіший, а в панелі «Військо» можна поставити іншого. Командира впізнати легко: на шоломі в нього червоний гребінь. Поруч із ним решта боїться менше, а його смерть лякає всіх. Посеред бою командира не змінюють.</p>
            <p>Там же можна замовити {m.Gear.Items[m.Leader.Armour.Gear].Name!.ToLowerInvariant()}: робить {LinkBuilding(m.Leader.Armour.Building)} за {Amounts(m.Leader.Armour.Cost)}. Він додає {N(m.Gear.Items[m.Leader.Armour.Gear].Armour)} захисту, удар стає сильнішим на {P(m.Gear.Items[m.Leader.Armour.Gear].Power - 1)}. {m.Gear.Items[m.Leader.Weapon.Gear].Name} теж робиться на замовлення: {LinkBuilding(m.Leader.Weapon.Building)}, {Amounts(m.Leader.Weapon.Cost)}, удар сильніший на {P(m.Gear.Items[m.Leader.Weapon.Gear].Power - 1)}. Зміниться командир — речі перейдуть до нового. Коли командир гине, вони лишаються на полі, і їх ще треба забрати.</p>

            <h2 id="warlord">Полководець</h2>
            <p>Коли у вас від {N(m.Warlord.Squads)} загонів і хтось із солдатів вистояв у {N(m.Warlord.Battles)} боях, військо просить полководця. У панелі «Військо» з'являються кандидати, кожен зі своєю вдачею. Кого виберете, той лишиться ним до кінця, а в селі буде невелике свято.</p>
            {Table("Вдача полководця", ["Вдача", $"Що дає тим, хто ближче ніж за {N(m.Warlord.Near)} м"], m.Warlord.Tempers.Select(t => (IReadOnlyList<string>)[T(t.Name), T(WarlordText.Gives(t))]))}
            <p>У поході, куди він пішов, це дістається всьому війську. Сам він на {P(m.Warlord.Hp - 1)} міцніший і б'є на {P(m.Warlord.Power - 1)} сильніше. Йому роблять власні речі: {m.Gear.Items[m.Warlord.Armour.Gear].Name!.ToLowerInvariant()} ({Amounts(m.Warlord.Armour.Cost)}) і {m.Gear.Items[m.Warlord.Weapon.Gear].Name!.ToLowerInvariant()} ({Amounts(m.Warlord.Weapon.Cost)}). Упізнати його легко: синій плащ і білий гребінь на шоломі.</p>
            <p>Бережіть його. Якщо полководець загине або потрапить у полон, злякається все військо, а нового не буде {Days(m.Warlord.MourningDays)}. Із ворогом так само: військо від {N(m.Warlord.Enemy.From)} воїнів може вести полководець фракції, і його смерть лякає всіх, кого він привів.</p>

            <h2 id="wall">Стіна щитів</h2>
            {string.Concat(m.Units.Where(u => u.Shield?.Wall is not null).Select(u => $"<p>{u.Name}: якщо поруч стоять {N(u.Shield!.Wall!.From)} таких бійців і в них стріляють, вони змикають щити. Разом вони знімають {P(u.Shield.Wall.Arrows)} шкоди від стріл, але йдуть повільніше: {P(u.Shield.Wall.Speed)} звичайної швидкості.</p>"))}

            <h2 id="march">Збір перед походом</h2>
            <p>Військо збирається біля казарми, стає в ряди й виходить разом. Перед дорогою солдати їдять і висипляються, тому вночі військо не вирушає. На останніх чекають недовго, а якщо половина війська не змогла вийти, похід скасовується. Туди ж приходять рідні попрощатися, і дехто дає солдатові оберіг. З оберегом він боїться менше. Якщо солдат загине, оберіг повернеться рідним, і горювати їм буде трохи легше.</p>
            <p>Коли всі в строю, командир каже слово, і військо йде на штурм сміливішим. Якщо на когось не дочекалися, слова не буде. Потім сурмить ріг, і всі рушають.</p>

            <h2 id="banner">Прапор загону</h2>
            <p>Прапор роблять у панелі «Військо» ({Amounts(m.Banner.Cost)}). Хто його бачить, б'є сильніше на {P(m.Banner.Strike - 1)} і менше боїться. Коли прапороносець гине, прапор підхоплює той, хто поруч. Якщо підхопити нікому, прапор втрачено, і весь загін занепадає духом.</p>

            <h2 id="duel">Поєдинок із отаманом</h2>
            <p>Отаман ватаги, у якій від {N(m.Duel.BandFrom)} людей, інколи кличе вашого командира на поєдинок. Відповісти треба за {N(m.Duel.AnswerSeconds)} секунд. Гра підкаже, хто на око сильніший, але напевно цього не знає ніхто.</p>
            <p>Поки двоє б'ються, решта стоїть. Б'ються не до смерті: програє той, у кого лишилося менше ніж {P(m.Duel.YieldsBelow)} здоров'я. Програв отаман — він тікає або здається в полон, а ватага дуже лякається. Буває ({P(m.Duel.Withdraws)}), що без отамана вона одразу повертає додому, без бою. Програв ваш — злякається загін. Відмова теж трохи знижує дух.</p>

            <h2 id="captives">Полонені</h2>
            <p>Бандит чи воїн, який тікає, може здатися, якщо поруч ваш солдат, а сам він поранений або оточений. Звірі, троль і злодії не здаються. Полоненого треба відвести в {LinkBuilding("stockade")}: там {N(_d.Building("stockade").Cells)} місць. Без острогу його можна лише відпустити, а якщо довго чекати, він піде сам.</p>
            <p>Полонений їсть, як усі. Вартовий носить йому їжу й пильнує двері. Щоночі хтось може втекти: утричі легше без вартового, удвічі легше голодному й тому, хто тяжко працює. Нічна сторожа теж допомагає. Втікача спіймає солдат, що стоїть ближче ніж за {N(m.Captives.Catch)} м.</p>
            {Table("Що зробити з полоненим", ["Рішення", "Що дає", "Ціна"], (IReadOnlyList<IReadOnlyList<string>>)[
                ["Викуп", $"{N(m.Captives.Ransom)} монет, за отамана {N(m.Captives.ChiefRansom)}", "Гінець ходить кілька днів, а бідна фракція не заплатить"],
                ["Обмін", $"Ваші полонені вертаються додому; отаман іде за {N(m.Captives.ChiefWorth)}", "Віддаєте їхніх"],
                ["Відпустити", "Добра слава, фракція прихильніша", "Він знову воюватиме за своїх"],
                ["Важка робота", $"Близько {N(m.Captives.LabourPerDay)} каменю на день", "Погана слава, утекти легше, лишитися вже не попросить"],
                ["Прийняти до села", $"Новий мешканець: дехто проситься через {Days(m.Captives.AsksAfterDays)}", "Не для отаманів і не для тих, хто голодував або тяжко працював"]])}
            <p>Якщо полонений помре з голоду, про це довго говоритимуть усі сусіди.</p>
            <p>Після невдалого штурму частина ваших людей теж потрапляє в полон. Їх можна викупити або обміняти у вікні «Дипломатія», на сторінці «Посольство», а після миру вони повернуться самі. Мир відпускає додому і їхніх полонених, тож викуп беріть раніше. Там же повертають крадену худобу: у мирі за монети, а будь-коли за полоненого. Якщо взяти місто штурмом, худоба вертається задарма.</p>

            <h2 id="trophies">Ворожі прапори</h2>
            <p>Військо фракції, у якому від {N(m.Trophies.BandFrom)} людей, несе прапор. Убийте або полоніть отамана, і прапор ваш. Він висить біля казарми, і кожен зменшує страх солдатів на {P(m.Trophies.Holds)}, але рахуються щонайбільше {N(m.Trophies.Most)}. У мирі прапор можна повернути фракції: ставлення зросте на {N(m.Trophies.Returned)}, зате ваші солдати втратять трофей.</p>

            <h2 id="heads">Голови чудовиськ</h2>
            <p>Якщо чудовисько здолали, а серед тих, хто бився, живий {string.Join(" або ", m.Units.Where(u => u.TakesHeads).Select(u => u.Name.ToLowerInvariant()))}, він принесе додому трофей: {string.Join(", ", _d.Threats.Enemies.Where(e => e.Head.Length > 0).Select(e => T(e.Head)))}. Трофей висить на казармі, і настрій у селі кращий на {P(m.Trophies.HeadMood)}. Рахуються щонайбільше {N(m.Trophies.HeadsMost)}.</p>

            <h2 id="crafts">Вироби з трофеїв</h2>
            <p>Трофей можна не вішати на стіну, а віддати майстрові (вікно «Військо»). Обидва разом не вийде: що пішло в роботу, те вже не висить. Поки річ не готова, замовлення можна скасувати.</p>
            {Table("Вироби", ["", "З чого", "Де роблять", "Що дає"], m.Crafts.Select(x => (IReadOnlyList<string>)
                [T(x.Name), $"{T(_d.Enemy(x.From).Head)}, {Amounts(x.Cost)}", LinkBuilding(x.Building), T(x.About)]))}

            <h2 id="omens">Прикмети</h2>
            {List([
                $"Вороння над тілом і виття псів: мрець лежить уже {Days(_d.Threats.Risen.WarnDays)}. З {N(_d.Threats.Risen.AfterDays)} дня без могили він може встати вночі. Діти не встають ніколи. Хворих і слабких упир не чіпає, а після нього {Days(_d.Threats.Risen.EveryDays)} спокою.",
                "Упиря відганяє смолоскип нічної сторожі, спиняє мур, а якщо сторожа вчасно розбудить село, він нікого не зачепить.",
                "Вогники над болотом: за день там оселиться болотяник. Не посилайте туди людей поодинці, і він піде сам.",
            ])}

            <h2 id="pay">Плата і здобич</h2>
            <p>У перший день кожного сезону солдатам платять: {string.Join(", ", m.Units.Where(u => u.Pay > 0).Select(u => $"{u.Name.ToLowerInvariant()} {N(u.Pay)}"))} (монет). Ополченці й селяни зі списами служать задарма.</p>
            <p>Без монет дух солдата нижчий на {P(m.Pay.Unpaid)} за кожен неоплачений сезон, щонайбільше на {P(m.Pay.UnpaidMost)}. Борг віддають самі, щойно з'являться монети. Хто не бачив плати понад {N(m.Pay.LeavesAfter)} сезони, складе зброю.</p>
            <p>З походу військо приносить монети. У панелі «Військо» вирішують, чи ділити їх. Якщо ділити, {P(m.Spoils.Share)} дістається тим, хто ходив. Борг їм забуто, і {Days(m.Spoils.Days)} вони веселіші й менше бояться.</p>

            <h2 id="weariness">Втома від війни</h2>
            <p>Коли гине багато своїх, село втомлюється від війни. Настрій падає в усіх (найбільше на {P(m.Weariness.Mood)}), а солдати виходять у бій із меншим духом. Одна смерть у малому селі важить більше, ніж у великому. Довгі походи й полонені теж утомлюють.</p>
            <p>Втома минає з часом. Мир і перемога знімають частину одразу. {LinkBuilding("memorial_stone")} пришвидшує це в {N(m.Weariness.Stone)} раза: на ньому імена всіх полеглих, навіть тих, хто не повернувся з походу. У день пам'яті село збирається біля нього або на цвинтарі.</p>

            <h2 id="veterans">Ветерани й іменна зброя</h2>
            <p>Солдат, який пережив {N(m.Veterans.Battles)} бої, стає ветераном і б'є на {P(m.Veterans.Strike - 1)} сильніше. Кого навчають, поки в селі живе ветеран, той від початку менше боїться. Ветеран учить і тоді, коли сам уже не служить.</p>
            <p>За великий подвиг (перемога в поєдинку, взяте місто, вбитий троль) зброя дістає ім'я. Вона б'є на {P(m.Named.Strike - 1)} сильніше й зношується вдвічі повільніше. Після смерті власника її бере найстарший син чи донька, і з батьківською зброєю в руках не так страшно. Якщо власник потрапить у полон, зброя пропаде. Здалеку така зброя золотава, а зблизька видно позолоту й блиск на вістрі.</p>

            <h2 id="storm">Похід і штурм</h2>
            <p>На штурм ідуть із тим духом, який є. Страх минає в дорозі, а от борг перед солдатами, втома від війни, голод і рани лишаються. Загін зовсім без духу був би слабший на {P(_d.Diplomacy.Campaign.Heartless)}. Кожен штурм сточує зброю й обладунки, тяжкий більше, легкий менше. Після одного сила ще та сама, а після двох чи трьох без майстерні військо помітно слабше. Вікно походу показує дух і спорядження загону.</p>
            <p>Сила бійця на штурмі залежить від того, хто боронить місто. Проти стрільців зі стін рятують щитоносці: один великий щит прикриває ще {N(_d.Diplomacy.Campaign.ShieldCovers)} людей. Ваші лучники б'ють здалеку й отримують менше. Списники добрі проти вершників. Найміцніший обладунок під камінням зі стін помагає лише на {P(_d.Diplomacy.Campaign.ArmourCounts)}, а {P(m.MinShare)} кожного удару проходить крізь будь-яку броню. Вікно походу підкаже, хто найкращий проти цієї фракції.</p>
            <p>Місто тримають стіни, залога й самі мешканці, тому без переваги штурмувати не варто: перемога впритул коштує багатьох життів. Столицю боронить усе військо фракції, і часто його веде полководець. День облоги ослаблює захист на {P(_d.Diplomacy.Campaign.SiegeWeakens)}, але військо довше їсть у дорозі.</p>
            <p>Коли військо вирушає, рідні виходять до дороги, а солдати зупиняються попрощатися. Перед поверненням вони знову там і чекають. Не дочекається той, чий рідний поліг. Не посилайте загін, поки біля дороги ворог: солдати підходять по одному й вступають у бій розтягнутими, а важкопоранені лишаються вдома.</p>
            """);
    }

    private string Neighbours()
    {
        var p = _d.Diplomacy;
        var (deals, fame, camp) = (p.Deals, p.Fame, p.Campaign);
        string Deal(string id) => id switch
        {
            "fair" => $"ярмарок: ваш товар купують на {P(deals.FairPrice - 1)} дорожче",
            "loan" => $"позика до {Coins(deals.LoanMax)} на {Days(deals.LoanDays)}, віддати на {P(deals.LoanInterest)} більше",
            "marriage" => $"весілля ({Coins(deals.MarriagePrice)}, ставлення від {N(deals.MarriageFrom)})",
            "protection" => $"захист за {Coins(deals.ProtectionPay)} кожні {Days(deals.ProtectionEveryDays)}",
            "learn" => $"навчать вашу людину на травника за {Coins(deals.LearnPrice)}",
            "order" => "викують на замовлення інструменти, зброю чи обладунки",
            "atone" => $"пожертва {Coins(deals is null ? 0 : fame.AtonePrice)}: лиха слава важить удвічі менше",
            "truce" => $"відкуп {Coins(deals.TrucePrice)}: {Days(deals.TruceDays)} без крадіжок і набігів",
            "cub" => $"оркам продають цуценя лютововка за {Coins(_d.Worgs.CubPrice)}",
            _ => throw new InvalidDataException($"the wiki does not know the deal '{id}'"),
        };
        string? Trait(FactionDef f) =>
            f.Horde ? $"Беруть {deals.HordeBase} зерна і ще по {N(deals.HordePerSettler)} на кожного вашого, коли у вас від {deals.HordeMinPeople} людей. Можна відкупитися кіньми, зброєю чи монетами."
            : f.Brigands ? "Звідси приходять бандити й злодії. Розбите, братство на якийсь час затихає."
            : f.LovesForest ? "Рахують зрубані дерева. Садіть ліс, і вас полюблять."
            : f.DemandsTribute ? "Коли вас не любить і почувається сильнішим, вимагає данини." : null;
        var relations = p.Factions.ToDictionary(f => f.Id, f => (
            Friends: p.Factions.Where(o => Relation(f, o) >= 25).ToList(), Foes: p.Factions.Where(o => Relation(f, o) <= -30).ToList()));
        return Shell("neighbours", "Сусіди", $"У світі {p.Factions.Count} фракцій. Вони торгують, миряться й воюють між собою, а ще пам'ятають, що ви зробили.", $"""
            {string.Concat(p.Factions.Select(f => $"<article class=\"entry plain\" id=\"{f.Id}\" style=\"--flag: {T(f.Color)}\">\n<div>\n<h3 class=\"flag\">{T(f.Name)}</h3>\n<p>{$"{T(f.Description)} {Trait(f)}".TrimEnd()}</p>\n" + Rows(
                ("Столиця", T(f.Settlement)), ("Міста", T(string.Join(", ", f.Towns))),
                ("Раса", $"<a href=\"people.html#{f.Race}\">{T(_d.Races.First(r => r.Id == f.Race).Name)}</a>"),
                ("Людей", N(f.Population)), ("Ставлення спочатку", Signed(f.BaseAttitude)),
                ("Хоче", string.Join(", ", f.Wants.Select(LinkGoods))),
                ("Привозить", f.Trades && f.Goods.Count > 0 ? string.Join(", ", f.Goods.Keys.Select(LinkGoods)) : "не торгує"),
                ("Дружить", string.Join(", ", relations[f.Id].Friends.Select(LinkFaction))),
                ("Ворогує", string.Join(", ", relations[f.Id].Foes.Select(LinkFaction))),
                ("Угоди", string.Join("; ", f.Deals.Select(Deal))),
                ("Військо", (f.Troops is { } troops ? string.Join(", ", troops.Kinds.Select(k => T(_d.Enemy(k.Unit).Names.ToLowerInvariant()))) + (troops.Leader is { } leads ? $"; загін веде {T(leads.Name.ToLowerInvariant())}" + (leads.Warlord.Length > 0 ? $", велике військо — {T(leads.Warlord.ToLowerInvariant())}" : "") : "") : T(_d.Enemy(p.WarEnemy).Names.ToLowerInvariant()))),
                ("Майстер", f.Specialist is { } s ? $"{T(s.Name)}: {T(s.Does)}" : null)) + "\n</div>\n</article>\n").Select((html, i) => Listed(p.Factions[i], html)))}

            <h2 id="attitude">Як здобути прихильність</h2>
            <p>Ставлення буває від −100 до 100. Подарунок додає 1 за кожні {Coins(p.GiftValuePerPoint)} вартості, а бажаний товар рахується вдвічі, та за раз не більше {N(p.MaxGiftAttitude)}. Виконане прохання дає {Signed(p.RequestDoneAttitude)}, забуте {Signed(p.RequestExpiredAttitude)}. Кожен караван, що у вас побував, додає {Signed(p.TradeVisitAttitude)}.</p>
            {Table("Що можна за ставленням", ["", "Ставлення від"], new (string, double)[]
            {
                ("Торговий договір", p.TradeAgreementFrom), ("Запросити майстра", deals.InviteFrom), ("Майстер приходить сам", deals.GuestFrom), ("Весілля", deals.MarriageFrom),
                ("Допомога союзника", p.AidMinAttitude), ("Союз (спершу договір)", p.AllianceFrom),
            }.OrderBy(r => r.Item2).Select(r => (IReadOnlyList<string>)[r.Item1, N(r.Item2)]))}
            <p>Якщо ставлення впаде до {N(p.WarBelow).Replace("-", "−")}, войовничий сусід може оголосити війну. Але спершу зважить, чи подужає вас разом із вашими друзями.</p>

            <h2 id="embassy">Посольства</h2>
            <p>Дарунки, договори й мир возять люди: від одного до {p.Embassy.MaxPeople}. Дорога триває кілька днів, їжу беруть із собою, і вдома цих рук бракуватиме. Дайте їм списи: на озброєних нападають не рідше, але грабують лише в {P(p.Embassy.ArmedRobbery)} випадків. Хто вміє говорити, домовиться краще, і з кожною подорожжю вміє більше.</p>

            <h2 id="fame">Слава</h2>
            <p>Чутки про ваші вчинки доходять до всіх. Зламане слово коштує {Signed(fame.TreatyBroken)} слави, пограбоване місто {Signed(fame.Plundered)}, прийняті біженці дають {Signed(fame.RefugeesTaken)}, пощаджена столиця {Signed(fame.CapitalSpared)}. З доброю славою легше домовлятися, і людей приходить більше. З лихою купці правлять дорожче, зате вас бояться.</p>

            <h2 id="campaign">Похід на чуже місто</h2>
            <p>Спершу треба бути у війні. Солдати йдуть кілька днів, беруть їжу із собою, а бій вирішує сила: ваша проти гарнізону за мурами. Облога послаблює захист на {P(camp.SiegeWeakens)} за день, щонайбільше {Days(camp.MaxSiegeDays)}. Узяте місто можна пограбувати, обкласти даниною або пощадити. Коли падає столиця, фракції більше немає, а її родичі за {Days(camp.RevengeDays)} прийдуть мститися.</p>
            """);

        string Listed(FactionDef f, string html)
        {
            _entries.Add((f.Name, $"neighbours.html#{f.Id}", "сусід"));
            return html;
        }
    }

    private static double Relation(FactionDef a, FactionDef b) =>
        a == b ? 0 : a.Relations.TryGetValue(b.Id, out var r) ? r : b.Relations.GetValueOrDefault(a.Id);
}
