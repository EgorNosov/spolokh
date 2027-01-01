using Settlement.Core.Defs;
using Settlement.Core.Events;
using Settlement.Simulation.Buildings;
using Settlement.Simulation.Commands;
using Settlement.Simulation.Economy;
using Settlement.Simulation.Farming;
using Settlement.Simulation.Livestock;
using Settlement.Simulation.Military;
using Settlement.Simulation.Population;
using Settlement.Simulation.Research;
using Settlement.Simulation.Threats;
using Settlement.Simulation.Trade;
using Settlement.Simulation.Roads;
using Settlement.Simulation.World;

namespace Settlement.Simulation.Engine;

/// <summary>
/// Writes the settlement's history (stage R12d): turns domain events into lines of
/// <see cref="GameWorld.EventLog"/> with their places. Raids, random events and diplomacy are
/// written by their own systems. The events come at the end of each step, so the history does not
/// depend on who watches the game. Changes nothing but the history.
/// </summary>
public sealed class Chronicle
{
    private readonly GameWorld _w;
    private BuildingId? _struck;

    public Chronicle(GameWorld world, EventBus events)
    {
        _w = world;
        // Lightning is told by its event; the fire it lit is the same news.
        events.Subscribe<LightningStruck>(e => _struck = e.Id);
        events.Subscribe<FireStarted>(e =>
        {
            var told = _struck == e.Id;
            _struck = null;
            if (!told && _w.GetBuilding(e.Id) is { } b) Bad(FireEvent, $"Пожежа: {Name(b.DefId)}", At(e.Id));
        });
        events.Subscribe<BuildingDestroyed>(e => Bad(Destroyed, $"Знищено: {Name(e.DefId)} ({CauseName(_w, e.Cause)})", At(e.Id)));
        events.Subscribe<SettlerDied>(e => Bad("died", $"{(e.Age < _w.Defs.Population.Life.AdultAge ? "Не стало дитини:" : e.Sex switch { Sex.Male => "Помер", Sex.Female => "Померла", _ => "Помер(ла)" })} {e.Name}{(e.Age is { } age ? $", {AgeWords.Years(age)}" : "")}: {CauseName(_w, e.Cause)}", new EventPlace(e.Position)));
        events.Subscribe<SettlerFellSick>(e =>
        {
            if (_w.GetSettler(e.Id) is { } s) Bad("sick", $"Хворіє {s.Name}: {_w.Defs.Disease(e.Disease).Name.ToLowerInvariant()}{(SicknessRules.Origin(_w, s) is { } why ? $" ({why})" : "")}", At(s));
            // The healer lies ill as well (С6): is there anybody to stand in?
            if (_w.GetSettler(e.Id) is { Workplace: { } hut } healer && HealingRules.IsHut(_w, hut) && HealingRules.HealerAt(_w, hut) is null)
                Bad("healer_sick", HealingRules.StandIn(_w, hut) is { } other ? $"{healer.Name}: травниця сама захворіла. Її заступає {(SkillRules.IsPupil(_w, other) ? "учень" : "той, хто знає трави")}: {other.Name}" : $"{healer.Name}: травниця сама захворіла, і лікувати нікому. Її міг би заступити учень", At(healer));
        });
        events.Subscribe<OutbreakBegan>(e => _w.Log(Plague + e.Disease, $"Пошесть: {_w.Defs.Disease(e.Disease).Name.ToLowerInvariant()}, хворих {e.Sick}", null, bad: true, major: true));
        events.Subscribe<OutbreakOver>(e =>
        {
            var text = $"Пошесть минула. Перехворіло: {e.Sick}" + (e.Dead > 0 ? $", померло: {e.Dead}" : ", не помер ніхто");
            _w.Log(e.Dead >= QuarantineRules.Settings(_w).Deadly ? DeadlyPlague : "plague_over", text, null, major: true);
        });
        events.Subscribe<SquadRouted>(e =>
        {
            if (_w.Squads.GetValueOrDefault(e.Squad) is not { } squad) return;
            var at = squad.Members.Select(_w.GetSettler).OfType<Settler>().FirstOrDefault();
            _w.Log("rout", e.Running ? $"{squad.Name}: солдати злякались і тікають до казарми" : $"{squad.Name}: усі оговтались і знову слухають наказів", at is null ? null : At(at), bad: e.Running, major: e.Running);
        });
        events.Subscribe<GearGathered>(e => { if (_w.GetSettler(e.Settler) is { } s) Good("gear", $"{s.Name}: принесено спорядження з поля бою, речей: {e.Pieces}", At(s)); });
        events.Subscribe<BannerRaised>(e =>
        {
            if (_w.Squads.GetValueOrDefault(e.Squad) is { } squad && BannerRules.Bearer(_w, squad) is { } s) Good("banner", $"{squad.Name}: загін має прапор. Його несе {s.Name}", At(s));
        });
        events.Subscribe<LeaderAppointed>(e =>
        {
            if (_w.Squads.GetValueOrDefault(e.Squad) is { } squad && _w.GetSettler(e.Leader) is { } s) Good("leader", $"{squad.Name}: загін веде {ClanRules.KnownAs(_w, s)}", At(s));
        });
        events.Subscribe<WarlordWanted>(e => _w.Log("warlord", "Військо просить полководця: виберіть його в панелі «Військо»", major: true));
        events.Subscribe<WarlordChosen>(e =>
        {
            if (_w.GetSettler(e.Settler) is { } s && _w.Warlord is { } x) _w.Log("warlord", $"Військо має полководця: {x.Name} ({WarlordRules.Temper(_w, x.Temper).Name.ToLowerInvariant()}){(_w.Famine ? "" : ". Село святкує")}", At(s), major: true);
        });
        events.Subscribe<WarlordGone>(e => _w.Log("warlord", e.Dead ? $"Загинув полководець: {e.Name}. Усе військо занепало духом" : e.Captured ? $"Полководець у полоні: {e.Name}. Викупіть його, а військо чекатиме нового" : $"Полководець склав зброю: {e.Name}", bad: true, major: true));
        events.Subscribe<HeadTaken>(e =>
        {
            if (_w.GetSettler(e.Hunter) is { } s) Good("head", $"{s.Name} приносить трофей: {_w.Defs.Enemy(e.Kind).Head}. Він висітиме на казармі, і людям спокійніше", At(s));
        });
        events.Subscribe<BodyRestless>(e =>
        {
            if (_w.GetBody(e.Id) is { } b) _w.Log("restless", $"Над тілом кружляє вороння, а пси виють: {b.Name} лежить без могили. Поховайте, поки ніч не підняла", new EventPlace(e.Position), bad: true, major: true);
        });
        events.Subscribe<TrophyWorked>(e =>
        {
            if (CraftRules.Def(_w, e.Craft) is { } x) Good("craft", $"Майстер зробив із трофея: {x.Name}. {x.About}", At(e.Workshop));
        });
        events.Subscribe<LeaderGearMade>(e => Good("leader_armour", $"{_w.Squads.GetValueOrDefault(e.Squad)?.Name ?? "Загін"}: {GearRules.NameOf(_w, e.Gear).ToLowerInvariant()} — готово", _w.AccessPoint(e.Shop) is { } door ? new EventPlace(door) : null));
        events.Subscribe<CharmGiven>(e =>
        {
            if (_w.GetSettler(e.From) is { } from && _w.GetSettler(e.To) is { } to) Good("charm", $"{from.Name} дає в дорогу оберіг: {ClanRules.KnownAs(_w, to)}", At(to));
        });
        events.Subscribe<BannerPassed>(e =>
        {
            if (_w.Squads.GetValueOrDefault(e.Squad) is { } squad && _w.GetSettler(e.Bearer) is { } s) Good("banner", $"{squad.Name}: прапор підхоплює {s.Name}", At(s));
        });
        events.Subscribe<BannerLost>(e => _w.Log("banner_lost", $"{_w.Squads.GetValueOrDefault(e.Squad)?.Name ?? "Загін"}: прапор втрачено", new EventPlace(e.Position), bad: true, major: true));
        events.Subscribe<DuelOffered>(e =>
        {
            if (_w.GetSettler(e.Champion) is { } s) _w.Log("duel", $"Отаман кличе на поєдинок: {s.Name}", At(s), bad: true, major: true);
        });
        events.Subscribe<DuelOver>(e =>
        {
            var s = _w.GetSettler(e.Champion);
            var who = s?.Name ?? "Командир";
            _w.Log("duel", e.Outcome switch
            {
                DuelPhase.Won when e.Withdrew => $"Поєдинок виграно! {who} перемагає отамана, і його ватага повертає додому без бою",
                DuelPhase.Won => $"Поєдинок виграно! {who} перемагає отамана, і його ватага злякалась",
                DuelPhase.Lost => $"Поєдинок програно: {who} не може битися далі, і загін злякався",
                DuelPhase.Drawn => $"Поєдинок скінчився нічиєю: {who} і отаман розходяться",
                _ => "На виклик отамана ніхто не вийшов",
            }, s is null ? null : At(s), bad: e.Outcome is DuelPhase.Lost or DuelPhase.Refused, major: e.Outcome is DuelPhase.Won or DuelPhase.Lost);
        });
        events.Subscribe<ArrowsGathered>(e => { if (e.Goods > 0) Good("arrows", $"Діти повитягали стріли зі стін: {_w.Defs.Resource(ArrowRules.Settings(_w).Gives).Name.ToLowerInvariant()} +{e.Goods}", At(e.From)); });
        events.Subscribe<WaterReady>(e => Good("water_ready", "Побачили палія: люди набирають воду біля колодязя", At(e.Well)));
        events.Subscribe<EnemyYielded>(e =>
        {
            if (CaptiveRules.Find(_w, e.Captive) is not { } x) return;
            var where = new EventPlace(x.Position);
            _w.Log("yielded", x.Chief ? $"Отаман здається в полон: {x.Name}" : $"Ворог здається в полон: {x.Name}", where, major: x.Chief);
            if (!_w.Buildings.Any(b => CaptiveRules.Room(_w, b.Id) > 0)) Bad("no_stockade", "Полонених нікуди вести: потрібен острог. Без нього їх можна лише відпустити", where);
        });
        events.Subscribe<CaptiveLocked>(e => { if (CaptiveRules.Find(_w, e.Captive) is { } x) Good("captive_held", $"{x.Name}: полоненого замкнено в острозі", At(e.Prison)); });
        events.Subscribe<CaptiveGone>(e =>
        {
            var (text, bad) = e.How switch
            {
                CaptiveEnd.Freed => ($"{e.Name}: полоненого відпущено додому. Про це говоритимуть добре", false),
                CaptiveEnd.Untaken => ($"{e.Name}: полоненого ніхто не забрав, і він пішов геть", true),
                CaptiveEnd.Ransomed => ($"{e.Name}: за полоненого заплатили викуп, він іде додому", false),
                CaptiveEnd.Exchanged => ($"{e.Name}: полоненого віддано за обміном", false),
                CaptiveEnd.Escaped => ($"{e.Name}: полонений утік", true),
                CaptiveEnd.Starved => ($"{e.Name}: полонений помер з голоду. Сусіди цього не забудуть", true),
                _ => ($"{e.Name}: колишній полонений тепер живе з вами", false),
            };
            _w.Log("captive_gone", text, null, bad, major: e.How is CaptiveEnd.Ransomed or CaptiveEnd.Settled or CaptiveEnd.Starved);
        });
        events.Subscribe<CaptiveBrokeOut>(e => _w.Log("captive_out", $"{e.Name}: полонений вирвався з острогу й тікає", new EventPlace(e.Position), bad: true, major: true));
        events.Subscribe<CaptiveCaught>(e => Good("captive_caught", $"{e.Name}: втікача спіймали солдати", new EventPlace(e.Position)));
        events.Subscribe<CaptiveAsksToStay>(e => { if (CaptiveRules.Find(_w, e.Captive) is { } x) _w.Log("captive_asks", $"{x.Name}: полонений просить лишитися й жити з вами", x.Prison is { } p ? At(p) : null, major: true); });
        events.Subscribe<SoldiersPaid>(e =>
        {
            if (e.Unpaid > 0) _w.Log("pay", $"Солдатам нічим платити: без грошей лишилося {e.Unpaid}. Дух у них падає", null, bad: true, major: true);
            else if (e.Coins > 0) Good("pay", $"Солдатам виплачено {e.Coins} монет", null);
        });
        events.Subscribe<SoldierQuit>(e => { if (_w.GetSettler(e.Settler) is { } s) _w.Log("quit", $"{ClanRules.KnownAs(_w, s)}: служби без плати досить, зброю складено", new EventPlace(s.Position), bad: true, major: true); });
        events.Subscribe<WearinessChanged>(e => _w.Log("weary", e.Weary ? "Село втомилося від війни: забагато своїх полягло. Настрій падає" : "Втома від війни минула", null, bad: e.Weary, major: true));
        events.Subscribe<TrophyTaken>(e => _w.Log("trophy", $"Ворожий прапор ваш ({DiplomacyRules.Name(_w, e.Faction)})! Він висітиме в казармі", new EventPlace(e.Position), major: true));
        events.Subscribe<SettlementClosed>(e => _w.Log("closed", e.Closed ? "Нікого не впускати: переселенців, торговців і посланців завертають з дороги" : "Поселення знову приймає чужих людей", null, major: true));
        events.Subscribe<CaravanTurnedBack>(e => Good("turned_back", $"Торговців завернули{(e.Faction is { } f ? $" ({DiplomacyRules.Name(_w, f)})" : "")}: нікого не впускаємо", null));
        events.Subscribe<SettlerWounded>(e => { if (_w.GetSettler(e.Id) is { } s) Bad("wounded", $"Поранено: {s.Name} ({CauseName(_w, e.Cause)})", At(s)); });
        events.Subscribe<SettlerDied>(e => WarnOfNoBell(e.Cause));
        events.Subscribe<WoundedCarried>(e =>
        {
            if (_w.GetSettler(e.Id) is { } s && _w.GetSettler(e.Bearer) is { } b) Good("carried", $"{b.Name} доносить до травниці: {s.Name}", At(s));
        });
        events.Subscribe<WoundFestered>(e => { if (_w.GetSettler(e.Id) is { } s) Bad("festered", $"Рана загноїлась: {s.Name}. Потрібна травниця", At(s)); });
        events.Subscribe<WoundHealed>(e =>
        {
            if (_w.GetSettler(e.Id) is { } s) Good("healed", $"Рана загоїлась: {s.Name}" + (e.Lame ? " (кульгатиме до кінця життя)" : e.Scar ? " (лишився шрам)" : ""), At(s));
        });
        events.Subscribe<SettlerBuried>(e => Good("buried", e.Empty ? $"Могила без тіла: {e.Name}. Додому не вернувся ніхто, але є де згадати" : $"Поховано: {e.Name}", At(e.Cemetery)));
        events.Subscribe<BodyDecayed>(e => Bad("unburied", $"Тіло зотліло без поховання: {e.Name}", new EventPlace(e.Position)));
        events.Subscribe<FamineChanged>(e => { if (e.Famine) Bad("famine", "Голод! Їжі не вистачає", null); });
        events.Subscribe<DayEnded>(e => { WarnOfHunger(); WarnOfNoRoom(); WarnOfSeed(); TellSpoiled(e.Record); WarnOfNoGraves(); TellMemorial(); WarnOfAgeing(); WarnOfSleepless(); WarnOfHungryHerd(); WarnOfHay(); });
        events.Subscribe<BuildingPlaced>(e => WarnOfLastWood(e.Building));
        events.Subscribe<SettlerArrived>(e => Good("arrived", $"Новий мешканець: {e.Settler.Name}", At(e.Settler)));
        events.Subscribe<CouplePromised>(e =>
        {
            if (_w.GetSettler(e.Bride) is { } a && _w.GetSettler(e.Groom) is { } b) Good("promised", $"Заручилися {b.Name} і {a.Name}", At(a));
        });
        events.Subscribe<WeddingHeld>(e =>
        {
            if (_w.GetSettler(e.Bride) is not { } a || _w.GetSettler(e.Groom) is not { } b) return;
            if (e.Feast) _w.Log(WeddingFeast, $"Усе село гуляє на весіллі: {b.Name} і {a.Name}", new EventPlace(e.Place), major: true);
            else Good("wedding", $"Весілля: {b.Name} і {a.Name}", new EventPlace(e.Place));
        });
        events.Subscribe<ChildBorn>(e =>
        {
            if (_w.GetSettler(e.Child) is { } s) Good("born", $"{(s.Sex == Sex.Male ? "Народився" : "Народилася")} {s.Name}" + (s.Namesake is not null ? ", на честь похованої людини" : ""), At(s));
        });
        events.Subscribe<OrphanTakenIn>(e =>
        {
            if (_w.GetSettler(e.Child) is not { } s || _w.GetSettler(e.Guardian) is not { } g) return;
            var both = DealRules.Married(_w, g) && _w.GetSettler(new SettlerId(g.Spouse!.Value)) is { } other ? $"{g.Name} і {other.Name} взяли" : g.Sex == Sex.Male ? $"{g.Name} узяв" : $"{g.Name} узяла";
            Good("taken_in", $"{both} сироту до себе: {s.Name}", At(s));
        });
        // These name people and families, so each keeps its own line.
        events.Subscribe<SkillRaised>(e =>
        {
            if (e.Level == SkillLevel.Master && _w.GetSettler(e.Id) is { } s && _w.Defs.Skill(e.Skill) is { } skill)
                _w.Log("master", $"Майстер своєї справи: {ClanRules.FullName(_w, s)}, {skill.Title(s.Sex)}", At(s));
        });
        events.Subscribe<PupilTaken>(e =>
        {
            if (_w.GetSettler(e.Child) is { } s && _w.GetSettler(e.Master) is { } m && _w.Defs.Skill(e.Skill) is { } skill)
                _w.Log("pupil", $"{m.Name}, {skill.Title(m.Sex)}, вчить ремесла: {s.Name}", At(s));
        });
        events.Subscribe<ClanNamed>(e =>
        {
            if ((_w.GetSettler(e.Member) ?? _w.GetAway(e.Member)) is { } s)
                _w.Log("clan", e.Deed is { } id && _w.Defs.Deed(id) is { } deed
                    ? (e.Before is null ? $"Нове прізвище в поселенні: {e.Family}" : $"Рід {e.Before} тепер звуть {e.Family}") + $", {deed.For} ({s.Name})"
                    : e.Before is null ? $"Нове прізвище в поселенні: {e.Family} ({s.Name})" : $"Рід {e.Before} тепер живе з іншого ремесла, і звуть їх {e.Family}", At(s));
        });
        events.Subscribe<SecretFound>(e =>
        {
            if (_w.GetSettler(e.Member) is { } s && _w.Clans.GetValueOrDefault(e.Clan) is { } clan && _w.Defs.Skill(clan.Skill) is { } skill)
                _w.Log("secret", $"Рід {ClanRules.Family(_w, clan)} знає таємницю ремесла: уже {_w.Defs.Skills.SecretGenerations} покоління майстрів ({s.Name}, {skill.Title(s.Sex)})", At(s));
        });
        events.Subscribe<SkilledNewcomer>(e =>
        {
            if (_w.GetSettler(e.Id) is { } s && _w.Defs.Skill(e.Skill) is { } skill) _w.Log("skilled", $"Серед новачків є підмайстер: {s.Name}, {skill.Title(s.Sex)}", At(s));
        });
        events.Subscribe<ElderFades>(e =>
        {
            if (_w.GetSettler(e.Id) is not { } s) return;
            var days = Math.Max(1, (int)Math.Round(_w.Defs.Population.OldAge.FadingDays));
            _w.Log("fading", $"{ClanRules.KnownAs(_w, s)}, {AgeWords.Years(_w.AgeOf(s))}, доживає останні дні (≈{days} дн.)"
                + (e.LostSkill is { } id && _w.Defs.Skill(id) is { } skill ? $". Ремесло передати нікому: {skill.Title(s.Sex)}" : ""), At(s), bad: true);
        });
        events.Subscribe<ElderRetired>(e =>
        {
            if (_w.GetSettler(e.Id) is { } s) _w.Log("retired", $"{ClanRules.FullName(_w, s)}: {AgeWords.Years(_w.AgeOf(s))}, служба позаду, зброя на складі", At(s));
        });
        events.Subscribe<FamilyArrived>(e =>
        {
            var people = e.Members.Select(_w.GetSettler).OfType<Settler>().ToList();
            if (people.Count < 2) return;
            var children = string.Join(", ", people.Skip(2).Select(s => $"{s.Name} ({_w.AgeOf(s)})"));
            _w.Log("family_came", $"Оселилася родина: {people[0].Name} і {people[1].Name}" + (children.Length > 0 ? $", діти: {children}" : ""), At(people[0]));
        });
        events.Subscribe<HeirloomLeft>(e =>
        {
            if (_w.GetSettler(e.Heir) is { Heirloom: { } left } s) _w.Log("heirloom", $"У спадок від {left.From}: {_w.Defs.Resource(left.Resource).Name.ToLowerInvariant()}. Тепер у вжитку: {s.Name}", At(s));
        });
        events.Subscribe<CouncilChanged>(e =>
        {
            var elders = e.Elders.Select(_w.GetSettler).OfType<Settler>().ToList();
            if (elders.Count > 0) _w.Log("council", $"Рада старійшин: {string.Join(", ", elders.Take(4).Select(s => s.Name))}. До них дослухається все село", At(elders[0]));
            else _w.Log("council", "Ради старійшин більше немає: поважних старих лишилося замало", null, bad: true);
        });
        events.Subscribe<NicknameGiven>(e =>
        {
            if (_w.GetSettler(e.Id) is { } s && NicknameRules.Of(_w, s) is { } def) _w.Log("nickname", $"Прізвисько від сусідів: {ClanRules.FullName(_w, s)} — {NicknameRules.Text(_w, s)}, {def.For}", At(s));
        });
        events.Subscribe<ForestRunsOut>(e => _w.Log(ForestEnds, $"Ліс довкола лісорубів закінчується: дерева лишилось на {e.Days} дн. Позначте «Гай» або ввімкніть лісорубам «Садити ліс»", null, bad: true));
        events.Subscribe<StoneRunsOut>(e => _w.Log(StoneEnds, (e.Days > 0 ? $"Камінь довкола каменоломень закінчується: лишилось на {e.Days} дн." : "Камінь довкола каменоломень скінчився.") + " Поставте нову каменоломню біля скель: без каменю не полагодити будівель", null, bad: true, major: true));
        events.Subscribe<MasterGone>(e =>
        {
            if (_w.Defs.Skill(e.Master.Skill) is not { } skill) return;
            var who = $"{e.Master.Name}, {skill.Title(e.Master.Sex)}";
            if (e.Heir is { } id && (_w.GetSettler(id) ?? _w.GetAway(id)) is { } heir) _w.Log("heir", $"Не стало майстра: {who}. Справу продовжить {heir.Name}", null);
            else _w.Log("craft_lost", $"Не стало майстра, і учня немає: {who}. Вміння втрачено", null, bad: true);
        });
        events.Subscribe<BlessingGiven>(e =>
        {
            if (_w.GetSettler(e.Id) is { } s) Good("blessing", $"Подарунок від батьків на весілля: {s.Name}, {_w.Defs.Resource(e.Resource).Name.ToLowerInvariant()}", At(s));
        });
        events.Subscribe<ChildLost>(e => { if (_w.GetSettler(e.Mother) is { } s) Bad("child_lost", $"Дитина не вижила під час пологів. Мати: {s.Name}", At(s)); });
        events.Subscribe<SoldierTrained>(e =>
        {
            if (_w.GetSettler(e.Settler) is { } s) Good("trained", $"Навчено: {s.Name} ({_w.Defs.Unit(e.Unit).Name.ToLowerInvariant()})", At(s));
        });
        // In the creative game everything stands at once: no news.
        events.Subscribe<BuildingCompleted>(e =>
        {
            if (!_w.Creative.Enabled && _w.GetBuilding(e.Id) is { } b)
                Good(Built + b.DefId, _w.GetState(e.Id)?.DugBy is not null ? $"Викопано: {WaterRules.NameOf(_w, e.Id)}" : $"Збудовано: {Name(b.DefId)}", At(e.Id));
        });
        events.Subscribe<WellFouled>(e =>
        {
            var why = WaterRules.Silt(_w, e.Id) >= _w.Defs.Threats.Sickness.Silt.Foul / 2 ? "злива нанесла мулу"
                : WaterRules.Taints(_w, e.Id) is { Count: > 0 } near ? $"поруч {Name(near[0].By.DefId).ToLowerInvariant()}" : "у ній мул";
            Bad("water_foul", e.By is { } id && _w.GetSettler(id) is { } s ? $"«Вода тхне, {why}», — каже {s.Name}: {WaterRules.NameOf(_w, e.Id)}" : $"Вода тхне, {why}: {WaterRules.NameOf(_w, e.Id)}", At(e.Id));
        });
        events.Subscribe<WellCleaned>(e =>
        {
            if (e.Good && _w.GetSettler(e.By) is { } s) Good("water_clean", $"Вода знову чиста: {WaterRules.NameOf(_w, e.Id)}. Мул вибирає {s.Name}", At(e.Id));
        });
        events.Subscribe<BuildingUpgraded>(e =>
        {
            if (!_w.Creative.Enabled && _w.GetBuilding(e.Id) is { } b) Good(Upgraded + b.DefId, $"Покращено до рівня {e.Level}: {Name(b.DefId)}", At(e.Id));
        });
        events.Subscribe<CropRipe>(e => Good("ripe:" + e.Crop, $"Дозріло: {_w.Defs.Crop(e.Crop).Name}", At(e.Field)));
        events.Subscribe<CropLost>(e => Bad("lost:" + e.Crop, $"Урожай загинув: {_w.Defs.Crop(e.Crop).Name}", At(e.Field)));
        events.Subscribe<TechResearched>(e => { if (!_w.Creative.Enabled) Good(Tech + e.Tech, $"Досліджено: {_w.Defs.Tech(e.Tech).Name}", null); });
        events.Subscribe<DroverArrived>(e => _w.Log(DroverHere, "Прийшов мандрівний пастух: продає худобу, птицю й цуценят"
            + (_w.Buildings.Any(b => _w.Defs.Building(b.DefId).Herding is not null) ? "" : ". Щоб купити, потрібен загін"), new EventPlace(e.Place), major: true));
        events.Subscribe<DroverLeft>(_ => Good("drover_left", "Мандрівний пастух пішов далі", null));
        events.Subscribe<AnimalBorn>(e =>
        {
            if (_w.Livestock.Animals.GetValueOrDefault(e.Id) is not { } a) return;
            var mother = _w.Livestock.Animals.GetValueOrDefault(e.Mother)?.Name;
            Good("animal_born:" + a.Kind, $"Приплід: {HerdRules.Def(_w, a).Young.ToLowerInvariant()}" + (mother is null ? "" : $", мати {mother}"), new EventPlace(a.Position, a.Pen));
        });
        events.Subscribe<AnimalLost>(e =>
        {
            var a = e.Animal;
            var what = (a.Sex == Sex.Male ? HerdRules.Def(_w, a).Male : HerdRules.Def(_w, a).Name) + (a.Name is null ? "" : " " + a.Name);
            Bad("animal_lost:" + e.Cause, e.Cause switch
            {
                AnimalLost.Hunger => $"Худоба гине з голоду: {what}",
                AnimalLost.Cold => $"Худоба замерзла без хліва: {what}",
                AnimalLost.Age when HerdRules.IsNurse(_w, a) => $"Не стало годувальниці: {what}. У хаті пастуха сумують",
                AnimalLost.Age => $"Віджила свій вік: {what}",
                AnimalLost.Worg => $"Голодний лютововк із псарні загриз худобу: {what}. Йому бракує м'яса",
                AnimalLost.Beasts => $"Вовки задерли худобу: {what}",
                AnimalLost.Stolen => $"Грабіжники погнали худобу: {what}",
                AnimalLost.Murrain => $"Мор забрав худобу: {what}",
                AnimalLost.Fox => $"Лис украв із двору: {what}. Собака не підпустив би",
                _ => $"Загубилась без {(YardRules.IsYard(_w, a) ? "двору" : "загону")}: {what}",
            }, new EventPlace(a.Position, a.Pen));
        });
        events.Subscribe<MurrainBroke>(e => _w.Log("murrain", "У загоні мор: худоба хворіє. " + (e.Crowded && e.Dirty ? "Там тісно й брудно. " : e.Crowded ? "Там затісно. " : e.Dirty ? "Там брудно. " : "") + "Хворих можна лишити або забивати, доки не заразились інші", At(e.Pen), bad: true, major: true));
        events.Subscribe<BeastsTreated>(e => { if (_w.GetSettler(e.By) is { } s) Good("beasts_treated", $"{s.Name} лікує худобу травами, голів: {e.Count}", At(e.Pen)); });
        events.Subscribe<FoxTrapped>(e => Good("fox_trapped", "Лис потрапив у пастку" + (e.HatFor is { } id && _w.GetSettler(id) is { } s ? $". З хутра вийшла тепла шапка, її носитиме {s.Name}" : ""), At(e.Trap)));
        events.Subscribe<FoxScared>(e => Good("fox_scared", e.Dog is { } id && _w.Livestock.Animals.GetValueOrDefault(id) is { } dog ? $"{(dog.Sex == Sex.Male ? HerdRules.Def(_w, dog).Male : HerdRules.Def(_w, dog).Name)}{(dog.Name is null ? "" : " " + dog.Name)}: уночі від двору прогнано лиса" : "Уночі люди сполохали лиса біля хат", new EventPlace(e.Place)));
        events.Subscribe<FieldRooted>(e => Bad("field_rooted", $"Голодна свиня риє поле. Їй бракує решток: зменшіть свиней або дайте зерна", At(e.Field)));
        events.Subscribe<PupGiven>(e =>
        {
            if (_w.Livestock.Animals.GetValueOrDefault(e.Animal) is not { } pup || _w.GetSettler(new SettlerId(e.Child)) is not { } child) return;
            Good("pup_given", (e.Faction is { } f ? $"{DiplomacyRules.Name(_w, f)} дарує цуценя: " : "Дитина має цуценя: ") + $"{child.Name} і {pup.Name ?? "песик"} ростимуть разом", new EventPlace(pup.Position, pup.Pen));
        });
        events.Subscribe<OxTrained>(e =>
        {
            if (_w.Livestock.Animals.GetValueOrDefault(e.Id) is not { } a) return;
            var mate = OxRules.MateOf(_w, a);
            Good("ox_trained", $"Віл {a.Name} привчений до ярма. " + (mate is null ? "Тепер йому потрібна пара" : $"Його пара — {mate.Name}: разом вони звикатимуть одне до одного"), new EventPlace(a.Position, a.Pen));
        });
        events.Subscribe<OxRetired>(e =>
        {
            if (_w.Livestock.Animals.GetValueOrDefault(e.Id) is { } a) Good("ox_retired", $"Старий віл {a.Name} відробив своє. Більше не працює, і ніхто його не заріже", new EventPlace(a.Position, a.Pen));
        });
        events.Subscribe<RoadPaved>(e =>
        {
            if (e.Finished && _w.GetRoad(e.Id) is { } road) Good("road_paved", $"{_w.Defs.Road(road.DefId).Name} готова", new EventPlace((road.Start + road.End) * 0.5));
        });
        events.Subscribe<CalfGiven>(e =>
        {
            if (_w.Livestock.Animals.GetValueOrDefault(e.Animal) is { } a && _w.GetSettler(new SettlerId(e.Bride)) is { } bride)
                Good("calf_given", $"Громада дарує молодим теля{(a.Name is null ? "" : " " + a.Name)}: {bride.Name}{(_w.GetSettler(new SettlerId(bride.Spouse ?? 0)) is { } groom ? " і " + groom.Name : "")} починають своє господарство", new EventPlace(a.Position, a.Pen));
        });
        events.Subscribe<AnimalSlaughtered>(e => Good("slaughtered", $"Зарізано: {(e.Animal.Sex == Sex.Male ? HerdRules.Def(_w, e.Animal).Male : HerdRules.Def(_w, e.Animal).Name)}{(e.Animal.Name is null ? "" : " " + e.Animal.Name)}. "
            + $"{_w.Defs.Resource(_w.Defs.Livestock.Slaughter.Meat).Name} {e.Meat}, {_w.Defs.Resource(_w.Defs.Livestock.Slaughter.Hides).Name.ToLowerInvariant()} {e.Hides}" + (e.Tallow > 0 ? $", {_w.Defs.Resource(_w.Defs.Livestock.Slaughter.Tallow).Name.ToLowerInvariant()} {e.Tallow}" : ""), At(e.Animal.Pen ?? default)));
        events.Subscribe<HorseLost>(_ => Bad("horse_lost", "Кінь загинув з голоду: немає ні сіна, ні зерна", null));
        events.Subscribe<TolokaCalled>(e => _w.Log("toloka", "Толока: сьогодні все село виходить косити сіно, а ввечері збереться біля вогнища", new EventPlace(e.Place, e.Barn), major: true));
        events.Subscribe<HaySpoilt>(e => Bad("hay_spoilt", $"Дощ зіпсував сіно в копицях: {e.Amount}", null));
        events.Subscribe<Roads.RoadOvergrown>(e => _w.Log("overgrown", "Ґрунтова дорога заросла травою: нею ніхто не ходив", new EventPlace(e.Place), join: true));
        events.Subscribe<SpringOuting>(e => _w.Log("outing", "Перший вигін цієї весни: усе село проводжає стадо на пашу", new EventPlace(e.Place, e.Pen), major: true));
        events.Subscribe<CaravanSpawned>(e => Good("caravan", "Іде торговий караван" + (SicknessRules.IsSick(_w, e.Caravan) ? ". Хтось із купців хворий: тримайтеся від них далі" : ""), new EventPlace(e.Caravan.Position, e.Caravan.Post)));
    }

    /// <summary>EventIds of the warnings: too little food until next year's harvest, no room for the coming one, too little left for a workshop.</summary>
    /// <summary>Beginning of the id of an outbreak, the disease follows; and of one that took lives (С6, Б4).</summary>
    public const string Plague = "plague:", DeadlyPlague = "plague_dead";
    public const string DroverHere = "drover", HungryHerd = "hungry_herd", HayShort = "hay_short";
    public const string FoodShort = "food_short", NoRoom = "no_room", LastOf = "last_of";
    /// <summary>EventIds of stage С1: too little seed for the spring, food that went bad.</summary>
    public const string SeedShort = "seed_short", SpoiledFood = "spoiled";

    /// <summary>
    /// On the morning when it is nearly too late to sow and on the first of every season in which
    /// nothing can be sown any more: tells how much food is missing until next year's harvest.
    /// </summary>
    private void WarnOfHunger()
    {
        if (_w.Creative.Enabled || _w.SettlerCount == 0) return;
        var defs = _w.Defs;
        var lastCall = FoodOutlookRules.MainCrop(defs) is { } crop && FoodOutlookRules.SowDaysLeft(_w, crop) is var left && left == defs.NeedSettings.Outlook.SowWarningDays;
        var newSeason = defs.SeasonIndexOfDay(_w.Day) != defs.SeasonIndexOfDay(_w.Day - 1);
        if (!lastCall && !newSeason) return;
        var o = FoodOutlookRules.Of(_w);
        if (o.Missing <= 0) return;
        if (lastCall)
            Bad(FoodShort, $"Сіяти ще {o.SowDaysLeft} дн., а до нового врожаю бракує {o.MissingGrain} зерна", null);
        else if (o.SowDaysLeft == 0)
            Bad(FoodShort, $"До нового врожаю бракує {o.MissingGrain} зерна: їжі на {o.RunsOutIn} дн.", null);
    }

    /// <summary>On the first of a season without sowing: what the fields will need after it, if it is not there (stage С1).</summary>
    private void WarnOfSeed()
    {
        var defs = _w.Defs;
        if (_w.Creative.Enabled || defs.SeasonIndexOfDay(_w.Day) == defs.SeasonIndexOfDay(_w.Day - 1)) return;
        foreach (var crop in defs.Crops)
        {
            if (crop.SowSeasons.Contains(_w.Season.Id)) continue;
            var need = SoilRules.SeedNeeded(_w, crop.Resource);
            var have = _w.StockTotal(crop.Resource);
            if (have < need) Bad(SeedShort, $"На насіння треба {need} ({defs.Resource(crop.Resource).Name.ToLowerInvariant()}), є {have}: навесні поля засіють абияк", null);
        }
    }

    /// <summary>On the first of a season: there is not hay enough for the winter to come, or for the rest of it (С5).</summary>
    private void WarnOfHay()
    {
        if (_w.Creative.Enabled || _w.Defs.SeasonIndexOfDay(_w.Day) == _w.Defs.SeasonIndexOfDay(_w.Day - 1)) return;
        var o = HayRules.Of(_w);
        if (o.Missing <= 0 || _w.Season.Growth >= 1) return; // in spring and summer there is time
        Bad(HayShort, $"Сіна на зиму треба {o.Need}, є {o.Have}. " + (o.DaysToWinter == 0 ? "Косити вже пізно" : _w.Buildings.Any(b => _w.Defs.Building(b.DefId).Harvest is { Mowing: true }) ? "Ще можна накосити" : "Потрібен сінник"), null);
    }

    /// <summary>Animals waste away: there is no herder, or no grass (С5).</summary>
    private void WarnOfHungryHerd()
    {
        foreach (var b in _w.Buildings.Where(b => _w.Defs.Building(b.DefId).Herding is not null))
        {
            var hungry = HerdRules.HerdOf(_w, b.Id).Count(a => a.Satiety <= 0.05);
            if (hungry == 0) continue;
            Bad(HungryHerd, $"Голодної худоби: {hungry}. " + (_w.GetState(b.Id)!.Workers.Count == 0 ? "Загону потрібен пастух" : HayRules.IsFeedingTime(_w) ? "Немає сіна" : "Паші довкола не вистачає"), At(b.Id));
        }
    }

    /// <summary>Somebody lies unburied and there is nowhere to carry them (stage С2).</summary>
    private void WarnOfNoGraves()
    {
        if (BurialRules.Unburied(_w) == 0 || BurialRules.HasRoom(_w) || _w.Defs.Buildings.FirstOrDefault(b => b.Graves > 0) is not { } cemetery) return;
        Bad(NoGraves, _w.Buildings.Any(b => b.DefId == cemetery.Id && _w.IsComplete(b.Id)) ? "На цвинтарі не лишилося місця: потрібен ще один" : $"Померлих ніде ховати: потрібен {cemetery.Name.ToLowerInvariant()}", null);
    }

    /// <summary>EventIds of an enemy that came unnoticed and of the day of memory.</summary>
    public const string WeddingFeast = "wedding_feast";
    public const string NoBell = "no_bell", Memorial = "memorial";

    /// <summary>Somebody was killed and there was no bell to warn them: told once in a while.</summary>
    private void WarnOfNoBell(string cause)
    {
        if (_w.Defs.Threats.Enemies.All(x => x.Id != cause) || _w.Defs.Buildings.FirstOrDefault(b => b.Alarm is not null) is not { } bell) return;
        if (_w.Buildings.Any(b => b.DefId == bell.Id) || _w.EventLog.Any(x => x.EventId == NoBell && _w.Day - x.Day < NoBellDays)) return;
        Bad(NoBell, $"Ворога помітили запізно: {bell.Name.ToLowerInvariant()} попередить усіх завчасу", null);
    }

    private const int NoBellDays = 12;

    private void TellMemorial()
    {
        if (MemorialRules.IsDay(_w) && MemorialRules.Graveyards(_w).FirstOrDefault() is { } yard) Good(Memorial, _w.GetState(yard.Id)!.Graves.Count > 0 ? "День пам'яті: село збирається на цвинтарі" : "День пам'яті: село збирається біля каменя з іменами", At(yard.Id));
    }

    /// <summary>EventId of the warning that the woodcutters will soon have nothing to fell.</summary>
    public const string ForestEnds = "forest";

    /// <summary>EventId of the warning that there are many old and hardly a child.</summary>
    public const string Ageing = "ageing";

    /// <summary>The settlement is ageing, and what keeps the young away: food, beds or gloom.</summary>
    private void WarnOfAgeing()
    {
        if (_w.Creative.Enabled || !ElderRules.IsAgeing(_w) || _w.EventLog.Any(e => e.EventId == Ageing && _w.Day - e.Day < _w.Defs.Population.OldAge.AgeingWarnDays)) return;
        var why = _w.Famine || !FoodOutlookRules.AllowsNewcomers(_w, 1 + _w.AwayCount) ? "Молодь не прийде, поки бракує їжі до врожаю"
            : NewcomerRules.Room(_w) < 2 ? "Збудуйте хати для молодих родин"
            : _w.Settlers.Average(s => s.Mood) < _w.Defs.NeedSettings.Immigration.MinMood ? "Молодь не йде туди, де поганий настрій"
            : "Місце для молодих родин є: бережіть запас їжі й добрий настрій";
        Bad(Ageing, $"Село старіє: старих {_w.Settlers.Count(s => AgeRules.IsOld(_w, s))} із {_w.SettlerCount}, дітей {_w.Settlers.Count(s => FamilyRules.IsChild(_w, s))}. {why}", null);
    }

    /// <summary>EventId of the warning that the quarries will soon have nothing to break.</summary>
    public const string StoneEnds = "stone";

    /// <summary>EventId of the warning that many sleep badly.</summary>
    public const string Sleepless = "sleepless";

    /// <summary>Many begin the day unrested, and what keeps them from sleep: no beds, cold houses or bad dreams.</summary>
    private void WarnOfSleepless()
    {
        var rules = SleepRules.Settings(_w);
        var tired = SleepRules.Sleepless(_w);
        if (_w.Creative.Enabled || tired.Count < 2 || tired.Count < rules.WarnShare * _w.SettlerCount || _w.EventLog.Any(e => e.EventId == Sleepless && _w.Day - e.Day < rules.WarnDays)) return;
        var rough = tired.Count(s => !SleepRules.HasBed(_w, s));
        var cold = tired.Count(s => SleepRules.IsCold(_w, s));
        var why = rough * 2 >= tired.Count ? $"без ліжка {rough}, збудуйте хати" : cold * 2 >= tired.Count ? "у хатах холодно, потрібні дрова" : "людей мучать кошмари й тривога";
        Bad(Sleepless, $"Село не висипається: {tired.Count} із {_w.SettlerCount}. Причина: {why}", null);
    }

    /// <summary>EventId of the dead with nowhere to bury them.</summary>
    public const string NoGraves = "no_graves";

    /// <summary>Yesterday's loss, when it is worth a line, and what to do against it.</summary>
    private void TellSpoiled(DayRecord day)
    {
        var defs = _w.Defs;
        var need = defs.NeedSettings.FoodNeed;
        var eaten = _w.Settlers.Sum(s => _w.NeedFactor(s, need)) * defs.NeedPerDay(need);
        if (day.Spoiled.Sum(kv => kv.Value * defs.FoodWorth(kv.Key)) is not (> 0 and var lost) || lost < eaten * defs.Storing.TellShare) return;
        var goods = string.Join(", ", day.Spoiled.Where(kv => kv.Value > 0).OrderByDescending(kv => kv.Value).ThenBy(kv => kv.Key, StringComparer.Ordinal)
            .Select(kv => $"{defs.Resource(kv.Key).Name.ToLowerInvariant()} {kv.Value}"));
        var cellar = _w.Storages().Any(x => x.Storage.FoodOnly) ? null : defs.Buildings.FirstOrDefault(b => b.FoodOnly);
        Bad(SpoiledFood, $"Зіпсувалося за добу: {goods}" + (cellar is null ? "" : $". Допоможе {cellar.Name.ToLowerInvariant()}"), null);
    }

    /// <summary>A harvest is coming that the stores have no room for: there is still time to build one. Not told again for some days.</summary>
    private void WarnOfNoRoom()
    {
        if (_w.Creative.Enabled || FoodOutlookRules.HarvestWithoutRoom(_w) is not (> 0 and var units)) return;
        if (_w.EventLog.Any(e => e.EventId == NoRoom && _w.Day - e.Day < _w.Defs.NeedSettings.Outlook.RoomWarningDays)) return;
        Bad(NoRoom, $"Урожай не вміститься: бракує місця на {units} од. Потрібен склад", null);
    }

    /// <summary>
    /// A building that leaves too little for the first workshop bringing the very goods it is built of
    /// (wood for the woodcutter's hut) may be a dead end: say so while it can still be called off.
    /// </summary>
    private void WarnOfLastWood(Building placed)
    {
        if (_w.Creative.Enabled) return;
        foreach (var def in _w.Defs.Buildings)
        {
            if (def.Harvest is not { } harvest || !def.Cost.TryGetValue(harvest.Resource, out var cost) || placed.DefId == def.Id) continue;
            if (!_w.Defs.Building(placed.DefId).Cost.ContainsKey(harvest.Resource) || _w.Buildings.Any(b => b.DefId == def.Id)) continue;
            var promised = _w.ConstructionSites().Sum(x => x.Site.Required.GetValueOrDefault(harvest.Resource) - x.Site.DeliveredAmount(harvest.Resource));
            var left = _w.StockTotal(harvest.Resource) - promised;
            if (left < cost)
                Bad(LastOf + ":" + def.Id, $"{_w.Defs.Resource(harvest.Resource).Name}: лишається {Math.Max(0, left)}, а «{def.Name}» потребує {cost}", new EventPlace(placed.Position, placed.Id));
        }
    }

    /// <summary>EventId of a fire that lightning did not light.</summary>
    public const string FireEvent = "fire";

    /// <summary>Beginnings of the ids of lines about buildings and technologies; the definition follows.</summary>
    public const string Built = "built:", Upgraded = "upgraded:", Tech = "tech:";
    public const string Destroyed = "destroyed";

    /// <summary>Whether a line tells of a building put up, improved or lost.</summary>
    public static bool IsBuilding(string eventId) =>
        eventId == Destroyed || eventId.StartsWith(Built, StringComparison.Ordinal) || eventId.StartsWith(Upgraded, StringComparison.Ordinal);

    private void Good(string id, string text, EventPlace? place) => _w.Log(id, text, place, join: true);
    private void Bad(string id, string text, EventPlace? place) => _w.Log(id, text, place, bad: true, join: true);

    private string Name(string def) => _w.Defs.Building(def).Name;
    private static EventPlace At(Settler s) => new(s.Position, Settler: s.Id);
    private EventPlace? At(BuildingId id) =>
        _w.GetBuilding(id) is { } b ? new EventPlace(b.Position, id) : _w.GetRuin(id) is { } r ? new EventPlace(r.Position, id) : null;

    /// <summary>What killed a settler or destroyed a building, in words.</summary>
    public static string CauseName(GameWorld w, string cause)
    {
        var defs = w.Defs;
        if (cause == LurkerRules.Taken) return "затягнуто в болото";
        if (cause == BuildingDestroyed.Fire) return "пожежа";
        if (cause == BuildingDestroyed.Decay) return "занепад";
        if (cause == BuildingDestroyed.Storm) return "буря";
        if (cause == Systems.WoundSystem.FesterCause) return "загноєна рана";
        if (cause == AgeRules.Cause) return "старість";
        if (cause == FamilyRules.BirthCause) return "пологи";
        if (cause == Systems.NeedsSystem.WeaknessCause) return "виснаження";
        if (cause == DebugWreckBuildingCommand.Cause) return "налагодження";
        if (cause == ChangeConditionCommand.Cause) return "творчий інструмент";
        if (defs.Threats.Enemies.FirstOrDefault(e => e.Id == cause) is { } enemy) return enemy.Name.ToLowerInvariant();
        if (defs.Threats.Diseases.FirstOrDefault(d => d.Id == cause) is { } disease) return disease.Name.ToLowerInvariant();
        if (defs.TryGetNeedIndex(cause, out var need)) return "брак: " + defs.Needs[need].Name.ToLowerInvariant();
        return cause;
    }
}
