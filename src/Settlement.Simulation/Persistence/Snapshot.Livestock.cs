using Settlement.Simulation.Buildings;
using Settlement.Simulation.Livestock;
using Settlement.Simulation.World;

namespace Settlement.Simulation.Persistence;

public static partial class Snapshot
{
    private static LivestockData CaptureLivestock(LivestockState l) => new()
    {
        Animals = [.. l.Animals.Values.Select(CaptureAnimal)],
        NextId = l.NextId,
        Pastures = new(l.Pastures),
        Nibbled = new(l.Nibbled), HorsesAte = l.HorsesAte, HorsesHungry = l.HorsesHungry,
        Cocks = [.. l.Cocks.Values.Select(x => new CockData { Id = x.Id, Place = x.Place, Amount = x.Amount, Dry = x.Dry, Rotten = x.Rotten })],
        Teams = new(l.Teams.ToDictionary(kv => kv.Key, kv => new TeamData { Left = kv.Value.Left, Right = kv.Value.Right, Cart = kv.Value.Cart, Oxen = kv.Value.Oxen, PreviousOxen = kv.Value.PreviousOxen, Rig = kv.Value.Rig, PreviousRig = kv.Value.PreviousRig, Dung = kv.Value.Dung, Idle = kv.Value.Idle })),
        FoxDay = l.FoxDay, PupYear = l.PupYear,
        Fox = l.Fox is not { } f ? null : new FoxData { Position = f.Position, PreviousPosition = f.PreviousPosition, Exit = f.Exit, Prey = f.Prey, Leaving = f.Leaving, Carries = f.Carries, Timer = f.Timer, Path = f.Path?.ToList(), PathIndex = f.PathIndex },
        NextCock = l.NextCock, HayRotted = l.HayRotted, TolokaDay = l.TolokaDay,
        LastDroverYear = l.LastDroverYear, DroverCalled = l.DroverCalled, LastOutingYear = l.LastOutingYear,
        Columns = l.Columns, Grass = [.. l.Grass], Room = [.. l.Room], Day = l.Day,
        Drover = l.Drover is not { } d ? null : new DroverData
        {
            Position = d.Position, PreviousPosition = d.PreviousPosition, Exit = d.Exit, Phase = d.Phase, LeavesAt = d.LeavesAt,
            Path = d.Path?.ToList(), PathIndex = d.PathIndex,
            Offers = [.. d.Offers.Select(o => new OfferData { Animal = CaptureAnimal(o.Animal), Coins = o.Coins, Grain = o.Grain })],
        },
    };

    private static AnimalData CaptureAnimal(Animal a) => new()
    {
        Id = a.Id, Kind = a.Kind, Sex = a.Sex, Born = a.Born, Name = a.Name, Position = a.Position, PreviousPosition = a.PreviousPosition,
        Pen = a.Pen?.Value, StraysSince = a.StraysSince, Satiety = a.Satiety, Health = a.Health, Due = a.Due, Young = a.Young, MilkUntil = a.MilkUntil, Milk = a.Milk, Fleece = a.Fleece,
        Ox = a.Ox, Trained = a.Trained, LessonDay = a.LessonDay, Mate = a.Mate, Bond = a.Bond, Owner = a.Owner, Retired = a.Retired,
        Sick = a.Sick, CareLeft = a.CareLeft, ImmuneUntil = a.ImmuneUntil, DrivenBy = a.DrivenBy, Rooting = a.Rooting?.Value,
        Activity = a.Activity, Timer = a.Timer, Path = a.Path?.ToList(), PathIndex = a.PathIndex,
    };

    private static void RestoreLivestock(GameWorld w, LivestockData d)
    {
        var l = w.Livestock;
        if (d.Grass.Length != d.Room.Length || d.Columns < 0 || d.Columns > 0 && d.Grass.Length % d.Columns != 0) throw new InvalidDataException("Grass does not fit the map.");
        foreach (var a in d.Animals) l.Animals[a.Id] = RestoreAnimal(w, a);
        l.NextId = d.NextId;
        foreach (var (driver, t) in d.Teams)
            l.Teams[driver] = new OxTeam(t.Left, t.Right) { Cart = t.Cart, Oxen = t.Oxen, PreviousOxen = t.PreviousOxen, Rig = t.Rig, PreviousRig = t.PreviousRig, Dung = t.Dung, Idle = t.Idle };
        foreach (var (pen, pasture) in d.Pastures) l.Pastures[pen] = pasture;
        foreach (var (pen, part) in d.Nibbled) l.Nibbled[pen] = part;
        foreach (var hay in d.Cocks) l.Cocks[hay.Id] = new HayCock(hay.Id, hay.Place, hay.Amount) { Dry = hay.Dry, Rotten = hay.Rotten };
        (l.NextCock, l.HayRotted, l.TolokaDay) = (d.NextCock, d.HayRotted, d.TolokaDay);
        (l.HorsesAte, l.HorsesHungry) = (d.HorsesAte, d.HorsesHungry);
        (l.LastDroverYear, l.DroverCalled, l.LastOutingYear) = (d.LastDroverYear, d.DroverCalled, d.LastOutingYear);
        (l.Columns, l.Grass, l.Room, l.Day) = (d.Columns, [.. d.Grass], [.. d.Room], d.Day);
        (l.FoxDay, l.PupYear) = (d.FoxDay, d.PupYear);
        if (d.Fox is { } f) l.Fox = new Fox(f.Position, f.Prey) { PreviousPosition = f.PreviousPosition, Exit = f.Exit, Leaving = f.Leaving, Carries = f.Carries, Timer = f.Timer, Path = f.Path?.ToList(), PathIndex = f.PathIndex };
        if (d.Drover is not { } x) return;
        l.Drover = new Drover(x.Position, x.Exit) { PreviousPosition = x.PreviousPosition, Phase = x.Phase, LeavesAt = x.LeavesAt, Path = x.Path?.ToList(), PathIndex = x.PathIndex };
        l.Drover.Offers.AddRange(x.Offers.Select(o => new AnimalOffer(RestoreAnimal(w, o.Animal), o.Coins, o.Grain)));
    }

    private static Animal RestoreAnimal(GameWorld w, AnimalData a)
    {
        if (w.Defs.Livestock.Kinds.All(k => k.Id != a.Kind)) throw new InvalidDataException($"Unknown animal '{a.Kind}'.");
        return new Animal(a.Id, a.Kind, a.Sex, a.Born, a.Position)
        {
            Name = a.Name, PreviousPosition = a.PreviousPosition, Pen = a.Pen is { } pen ? new BuildingId(pen) : null, StraysSince = a.StraysSince,
            Satiety = a.Satiety, Health = a.Health, Due = a.Due, Young = a.Young, MilkUntil = a.MilkUntil, Milk = a.Milk, Fleece = a.Fleece, Ox = a.Ox, Trained = a.Trained, LessonDay = a.LessonDay, Mate = a.Mate, Bond = a.Bond, Owner = a.Owner, Retired = a.Retired, Sick = a.Sick, CareLeft = a.CareLeft, ImmuneUntil = a.ImmuneUntil, DrivenBy = a.DrivenBy, Rooting = a.Rooting is { } field ? new BuildingId(field) : null, Activity = a.Activity, Timer = a.Timer, Path = a.Path?.ToList(), PathIndex = a.PathIndex,
        };
    }
}
