using Settlement.Core.Defs;

namespace Settlement.Pictures;

/// <summary>The page about livestock (stage С5).</summary>
public sealed partial class Wiki
{
    private string Herd()
    {
        var l = _d.Livestock;
        var (pen, drover, year) = (Building("pen"), l.Drover, _d.Calendar.DaysPerYear);
        var herding = pen.Herding!;
        var (hay, barn, roof) = (l.Hay, Building("haybarn"), pen.Levels[0]);
        var mow = barn.Harvest!;
        var idle = _d.Seasons.Where(s => s.BlockedHarvest.Contains(hay.Resource)).Select(s => Low(s.Name));
        var winter = _d.Seasons.First(s => s.Growth <= 0);
        double Winter(AnimalDef k, double cold) => Math.Round(k.Eats * hay.PerGrass * cold * winter.Days);
        SeasonDef Of(string id) => _d.Seasons.First(s => s.Id == id);
        // The day of the year counted from the season's first.
        var (day, season) = (drover.Days[0], 0);
        while (day >= _d.Seasons[season].Days) day -= _d.Seasons[season++].Days;
        return Shell("herd", "Худоба", "Корови й вівці живуть по одній: у кожної свій вік, ситість і здоров'я. Їм потрібні загін, пастух і лука, а на зиму сіно.", $"""
            <h2 id="start">Як завести стадо</h2>
            <p>Поставте {InText("pen")} біля широкої луки, подалі від скель і густого лісу. Під час розміщення видно, скільки корів прогодує паша довкола. У загоні {Count(herding.Places, "місце", "місця", "місць", "місця")}, пастух водить стадо не далі ніж на {N(herding.Radius)} м.</p>
            <p>Тварин продає мандрівний пастух. Він приходить раз на рік, {When(_d.Seasons[season])}, від {day + 1}-го дня пори, стоїть біля складу {Days(drover.StayDays)} і бере монети або {Low(Goods(drover.Barter).Name)}. Торговий пункт для цього не потрібен. Якщо довкола вороги, він зачекає або не прийде зовсім.</p>
            {Table("Ціни", ["", "Монети", T(Goods(drover.Barter).Name)], drover.Offers.Select(o => (IReadOnlyList<string>)[AnimalName(o), o.Coins.ToString(Uk), o.Grain.ToString(Uk)]))}
            <p>Хочете приплоду — беріть і самця.</p>

            <h2 id="kinds">Тварини</h2>
            {string.Concat(l.Kinds.Select(k => Entry("herd", k.Id, k.Name, Picture($"people/animal_{k.Id}", "folk-pic"), Rows(
                ("Місць у загоні", N(k.Room)),
                ("Доросла", "за " + Days(k.AdultDays)),
                ("Живе", "близько " + Years(Math.Round(k.LifeDays / year * 2) / 2).Replace("роки", "років")),
                ("Парування", When(Of(k.BreedSeason))),
                ("Приплід", $"за {Days(k.Gestation)}, {T(Low(k.Young))}" + (k.Twins >= 0.1 ? $"; двійня у {P(k.Twins)} випадків" : "")),
                ("Без паші виголодніє", "за " + Days(k.HungerDays))), "тварина")))}

            <h2 id="grass">Паша</h2>
            <p>Уранці пастух жене стадо туди, де трава найгустіша, а коли її об'їдять, веде далі. Витоптана лука видна на землі й відростає повільно: улітку швидше, взимку ніяк. Де стадо завелике, трава не встигає, і тварини худнуть.</p>
            <p>Увечері, у бурю й тоді, коли випав глибокий сніг, стадо стоїть у загоні. Без пастуха воно не виходить узагалі. Зовсім голодна тварина гине за {Days(l.StarveDays)}.</p>
            <p>Якщо знести загін, худоба блукатиме {Days(l.StrayDays)}, а тоді загубиться. Новий загін із вільним місцем прийме її назад.</p>

            <h2 id="hay">Сіно</h2>
            <p>Узимку трава не росте, а під глибоким снігом її не дістати, тож до весни стадо живе на сіні. Косять його люди {InText("haybarn")}: у межах {N(mow.Radius)} м, по {N(mow.AmountPerTrip)} за раз. Не косять у такі пори: {string.Join(", ", idle)}. На мокрій луці теж чекають, бо сіно не висохне. Косарі й стадо беруть ту саму траву, тому сінник краще ставити біля іншої луки.</p>
            {Table("Скільки сіна треба на зиму дорослій тварині", ["", "У хліві", "Без хліва"], l.Kinds.Select(k => (IReadOnlyList<string>)[T(k.Name), N(Winter(k, 1)), N(Winter(k, l.Cold.Eats))]))}
            <p>Сіно громіздке: воно лежить лише в сіннику, {N(barn.StorageCapacity)} на кожен. Коли є худоба чи коні, угорі екрана видно, скільки сіна є й скільки треба до весни. Косарі самі рахують, скільки накосити, і беруть із запасом {P(hay.Reserve - 1)}.</p>
            <p>До ясел у загоні сіно носить пастух. Коли сіна немає зовсім, стадо худне й гине.</p>

            <h2 id="barn">Хлів</h2>
            <p>Покращений загін має хлів. Коштує він {Amounts(roof.Cost)}, місць стає {N(roof.Places ?? herding.Places)}. Уночі, в негоду й у мороз тварини стоять під дахом. Без хліва взимку вони їдять на {P(l.Cold.Eats - 1)} більше, а в мороз і завірюху втрачають здоров'я.</p>

            <h2 id="horses">Коні</h2>
            <p>Коли паші немає, коні теж їдять сіно: {N(l.Horses.Hay)} на день кожен, і ті, що під вершниками. Без сіна вони візьмуться за {Low(Goods(l.Horses.Feed).Name)}, але насіння не зачеплять. Якщо немає ні того, ні того, за {Days(l.Horses.StarveDays)} гине один кінь зі складу.</p>

            <h2 id="children">Діти й годувальниця</h2>
            <p>Діти від {N(_d.Population.Childhood.HelpAge)} років самі ходять до стада, якщо воно пасеться недалеко від дому. Поки дитина там, стадо тримається купи й не вертається додому, коли пастух іде поїсти.</p>
            <p>Корову з кличкою, яка приводила телят, у хаті пастуха люблять. Коли її не стане, там сумуватимуть {Days(l.Nurse.GriefDays)}.</p>

            <h2 id="outing">Перший вигін</h2>
            <p>Коли {When(Of(l.Outing.Season))} стадо (від {Count(l.Outing.Heads, "голови", "голів", "голів")}) уперше виходить на пашу, його проводжає все село, і настрій у людей кращає.</p>

            <h2 id="gives">Що дає худоба</h2>
            {Table("З однієї дорослої тварини", ["", "Молока на день", "Вовни за стрижку", "М'яса", "Шкур"], l.Kinds.Select(k => (IReadOnlyList<string>)[T(k.Name), k.Milk > 0 ? N(k.Milk) : "немає", k.Wool > 0 ? N(k.Wool) : "немає", N(k.Meat), N(k.Hides)]))}
            <p>Корова дійна {Days(l.Milk.Days)} після отелення, куплена в пастуха — {Days(l.Milk.BoughtDays)}. Доять у загоні, уранці й увечері. Молоко швидко кисне, тож його п'ють одразу або варять із нього сир: {InText("dairy")}.</p>
            <p>Вівцю стрижуть {string.Join(" і ", l.Wool.Seasons.Select(s => When(Of(s))))}, вовна відростає за {Days(l.Wool.Days)}. {LinkBuilding("tailor")} шиє з вовни чи шкур теплий одяг. Хто в ньому, той удвічі повільніше його зношує й менше мерзне взимку.</p>

            <h2 id="keep">Скільки голів лишити</h2>
            <p>У загоні виберіть, скільки корів і овець лишити. Зайвих {string.Join(" і ", l.Slaughter.Seasons.Select(s => When(Of(s))))} заріжуть на м'ясо й шкури: спершу зайвих самців, далі старих. Найкращого самця й дійних бережуть до останнього. Зайві голови в розрахунок сіна не входять. Тварина, що здохла сама, лишає тільки шкуру.</p>

            <h2 id="cocks">Копиці й толока</h2>
            <p>Скошена трава сохне в копицях {Days(hay.DryDays)}, а тоді її везуть у сінник. У дощ копиця не сохне, а гниє: за день пропадає {P(hay.Rot)}. Тому косіть заздалегідь, не в останні дні осені.</p>
            <p>Раз на літо, коли сіна ще бракує (від {N(l.Toloka.Hay)}) і надворі сухо, село збирається на толоку: усі, хто може лишити свою роботу, цілий день косять. Потрібні принаймні {People(l.Toloka.People)}. Увечері палять вогнище й співають, і в людей легше на душі.</p>

            <h2 id="loan">Сіно в борг</h2>
            <p>Коли зима близько або вже надворі, а сіна бракує, його може позичити дружня фракція, до {N(_d.Diplomacy.Deals.HayMax)}. Кнопка є у вікні «Фракції». Вози їдуть кілька днів. Віддати треба до кінця осені й на {P(_d.Diplomacy.Deals.HayInterest)} більше. Хто не віддасть, того запам'ятають: каравани звідти перестануть ходити.</p>
            """);
    }

    private string AnimalName(DroverOfferDef o)
    {
        var kind = _d.Livestock.Kinds.First(k => k.Id == o.Kind);
        return $"<a href=\"#{T(kind.Id)}\">{T(o.Sex == "male" ? kind.Male : kind.Name)}</a>, {Days(o.AgeDays)}";
    }
}
