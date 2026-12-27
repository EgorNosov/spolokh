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
        SeasonDef Of(string id) => _d.Seasons.First(s => s.Id == id);
        // The day of the year counted from the season's first.
        var (day, season) = (drover.Days[0], 0);
        while (day >= _d.Seasons[season].Days) day -= _d.Seasons[season++].Days;
        return Shell("herd", "Худоба", "Корови й вівці живуть по одній: у кожної свій вік, ситість і здоров'я. Їм потрібні загін, пастух і лука.", $"""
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

            <h2 id="outing">Перший вигін</h2>
            <p>Коли {When(Of(l.Outing.Season))} стадо (від {Count(l.Outing.Heads, "голови", "голів", "голів")}) уперше виходить на пашу, його проводжає все село, і настрій у людей кращає.</p>

            <h2 id="later">Чого ще немає</h2>
            <p>Худоба поки що не дає ні молока, ні вовни, ні м'яса, а взимку їй вистачає того, що вона знайде: сіно косити ще не треба. Усе це з'явиться пізніше.</p>
            """);
    }

    private string AnimalName(DroverOfferDef o)
    {
        var kind = _d.Livestock.Kinds.First(k => k.Id == o.Kind);
        return $"<a href=\"#{T(kind.Id)}\">{T(o.Sex == "male" ? kind.Male : kind.Name)}</a>, {Days(o.AgeDays)}";
    }
}
