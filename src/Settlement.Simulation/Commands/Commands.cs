using Settlement.Core.Events;
using Settlement.Core.Geometry;
using Settlement.Simulation.Buildings;
using Settlement.Simulation.Research;
using Settlement.Simulation.Trade;
using Settlement.Simulation.Roads;
using Settlement.Simulation.World;

namespace Settlement.Simulation.Commands;

/// <summary>
/// A player action. Commands are the only way the presentation layer changes the
/// simulation; they are plain data so they can later be saved, replayed or sent over network.
/// </summary>
public interface IGameCommand
{
    void Execute(CommandContext context);
}

public sealed record CommandContext(GameWorld World, EventBus Events, long Tick)
{
    public void Reject(IGameCommand command, PlacementError reason) =>
        Events.Publish(new CommandRejected(command, reason));
}

public sealed record CommandRejected(IGameCommand Command, PlacementError Reason) : IDomainEvent;

public sealed record PlaceBuildingCommand(string DefId, Vec2 Position, double Rotation) : IGameCommand
{
    public void Execute(CommandContext c)
    {
        var error = c.World.CheckBuildingPlacement(DefId, Position, Rotation);
        if (error != PlacementError.None) { c.Reject(this, error); return; }
        var creative = c.World.Creative.Enabled;
        var def = c.World.Defs.Building(DefId);
        if (c.World.CutRoads(def, c.World.BuildingFootprint(def, Position, Rotation))) c.Events.Publish(new RoadsCut());
        var b = c.World.AddBuilding(DefId, Position, Rotation, complete: creative);
        c.Events.Publish(new BuildingPlaced(b));
        if (creative) c.Events.Publish(new BuildingCompleted(b.Id)); // creative mode: free and finished at once
    }
}

public sealed record MoveBuildingCommand(BuildingId Id, Vec2 Position, double Rotation) : IGameCommand
{
    public void Execute(CommandContext c)
    {
        // Only construction sites can be moved; finished buildings must be demolished and rebuilt.
        var error = c.World.CheckMove(Id, Position, Rotation);
        if (error != PlacementError.None) { c.Reject(this, error); return; }
        var def = c.World.Defs.Building(c.World.GetBuilding(Id)!.DefId);
        if (c.World.CutRoads(def, c.World.BuildingFootprint(def, Position, Rotation))) c.Events.Publish(new RoadsCut());
        c.Events.Publish(new BuildingMoved(c.World.MoveBuilding(Id, Position, Rotation)));
    }
}

/// <summary>
/// Instant removal. A site returns all delivered materials; a finished building returns
/// part of its cost (population.json: demolishRefund). Goods inside a demolished storage are lost.
/// </summary>
public sealed record DemolishBuildingCommand(BuildingId Id) : IGameCommand
{
    public void Execute(CommandContext c)
    {
        if (!c.World.RemoveBuilding(Id)) { c.Reject(this, PlacementError.NotFound); return; }
        c.Events.Publish(new BuildingRemoved(Id));
    }
}

public sealed record PlaceRoadCommand(string DefId, Vec2 Start, Vec2 End) : IGameCommand
{
    public void Execute(CommandContext c)
    {
        var error = c.World.CheckRoadPlacement(DefId, Start, End);
        if (error != PlacementError.None) { c.Reject(this, error); return; }
        // Cobbles are brought and laid by people; in creative mode they lie at once.
        c.Events.Publish(new RoadPlaced(c.World.AddRoad(DefId, Start, End, complete: c.World.Creative.Enabled)));
    }
}

public sealed record DemolishRoadCommand(RoadId Id) : IGameCommand
{
    public void Execute(CommandContext c)
    {
        var w = c.World;
        var road = w.Roads.FirstOrDefault(r => r.Id == Id);
        var laid = w.GetRoadWork(Id)?.Laid;
        if (road is null || !w.RemoveRoad(Id)) { c.Reject(this, PlacementError.NotFound); return; }
        foreach (var (resource, amount) in GameWorld.RoadCost(w.Defs.Road(road.DefId), road.Start.DistanceTo(road.End)))
            w.AddToStorages(resource, (int)((laid ?? amount) * w.Defs.Population.DemolishRefund), road.Start);
        c.Events.Publish(new RoadRemoved(Id));
    }
}

// ----- Labour settings of a workplace (applied by the labour system on its next pass) -----

/// <summary>Raised after a player changed a building's labour settings.</summary>
public sealed record BuildingSettingsChanged(BuildingId Id) : IDomainEvent;

/// <summary>Sets how important a workplace is (1…5); workers fill higher priorities first.</summary>
public sealed record SetBuildingPriorityCommand(BuildingId Id, int Priority) : IGameCommand
{
    public void Execute(CommandContext c)
    {
        if (c.World.GetState(Id) is not { } state) { c.Reject(this, PlacementError.NotFound); return; }
        state.Priority = Math.Clamp(Priority, BuildingState.MinPriority, BuildingState.MaxPriority);
        c.Events.Publish(new BuildingSettingsChanged(Id));
    }
}

/// <summary>
/// How a building is repaired (stage R9c). "Off" closes an open repair site: settlers drop the job
/// and the materials already delivered return to storage; the building wears on and may decay.
/// Any other priority lets ConditionSystem open a site when the building needs one.
/// </summary>
public sealed record SetRepairPriorityCommand(BuildingId Id, RepairPriority Priority) : IGameCommand
{
    public void Execute(CommandContext c)
    {
        if (c.World.GetState(Id) is not { } state || !Enum.IsDefined(Priority)) { c.Reject(this, PlacementError.NotFound); return; }
        state.RepairPriority = Priority;
        if (Priority == RepairPriority.Off) c.World.CancelRepair(Id);
        c.Events.Publish(new BuildingSettingsChanged(Id));
    }
}

/// <summary>
/// Clears a ruin (stage R9d): builders work on it, then it is gone and a share of the building's cost
/// goes to storage. <paramref name="Clear"/> false stops the clearing (work done is lost).
/// In creative mode the ruin is cleared at once.
/// </summary>
public sealed record ClearRuinCommand(BuildingId Id, bool Clear = true) : IGameCommand
{
    public void Execute(CommandContext c)
    {
        var w = c.World;
        if (w.GetRuin(Id) is not { } ruin) { c.Reject(this, PlacementError.NotFound); return; }
        if (!Clear)
        {
            w.CancelClearing(Id);
            c.Events.Publish(new RuinSettingsChanged(Id));
            return;
        }
        w.StartClearing(Id);
        if (w.Creative.Enabled)
        {
            ruin.Clearing!.AddWork(ruin.Clearing.WorkRequired);
            w.CompleteClearing(Id);
            c.Events.Publish(new RuinCleared(Id));
            c.Events.Publish(new RuinRemoved(Id));
            return;
        }
        c.Events.Publish(new RuinSettingsChanged(Id));
    }
}

/// <summary>
/// Restores the building of a ruin (stage R9d): it becomes a construction site of the same building —
/// same id, place, rotation, level and look — that needs a share of its cost (condition.json).
/// In creative mode the building is finished at once.
/// </summary>
public sealed record RestoreRuinCommand(BuildingId Id) : IGameCommand
{
    public void Execute(CommandContext c)
    {
        var w = c.World;
        if (w.GetRuin(Id) is null) { c.Reject(this, PlacementError.NotFound); return; }
        var b = w.RestoreRuin(Id)!;
        c.Events.Publish(new RuinRestoring(Id));
        c.Events.Publish(new RuinRemoved(Id));
        c.Events.Publish(new BuildingPlaced(b));
        if (w.Creative.Enabled)
        {
            var site = w.GetState(Id)!.Site!;
            foreach (var (res, n) in site.Required) site.Deliver(res, n);
            site.AddWork(site.WorkRequired);
            w.CompleteConstruction(Id);
            c.Events.Publish(new BuildingCompleted(Id));
        }
    }
}

/// <summary>The player changed what happens to a ruin (clearing started or stopped).</summary>
public sealed record RuinSettingsChanged(BuildingId Id) : IDomainEvent;

/// <summary>Limits how many of the building's job slots are used (0…workers).</summary>
public sealed record SetWorkerLimitCommand(BuildingId Id, int Limit) : IGameCommand
{
    public void Execute(CommandContext c)
    {
        if (c.World.GetBuilding(Id) is not { } b || c.World.GetState(Id) is not { } state) { c.Reject(this, PlacementError.NotFound); return; }
        state.WorkerLimit = Math.Clamp(Limit, 0, c.World.WorkersOf(b.Id));
        c.Events.Publish(new BuildingSettingsChanged(Id));
    }
}

/// <summary>Marks bare ground between two corners to be forest (Ф5), or takes the mark off: woodcutters nearby plant trees there.</summary>
public sealed record MarkGroveCommand(Vec2 From, Vec2 To, bool On) : IGameCommand
{
    public void Execute(CommandContext c)
    {
        if (c.World.MarkGrove(From, To, On) == 0) c.Reject(this, PlacementError.NotAvailable);
        else c.Events.Publish(new GroveChanged());
    }
}

/// <summary>Cells were marked to be forest, or not any more.</summary>
public sealed record GroveChanged : Settlement.Core.Events.IDomainEvent;

/// <summary>Whether woodcutters plant new trees where they felled the last ones (Ф4).</summary>
public sealed record SetReplantCommand(BuildingId Id, bool Replant) : IGameCommand
{
    public void Execute(CommandContext c)
    {
        var w = c.World;
        if (w.GetBuilding(Id) is not { } b || w.GetState(Id) is not { } state) { c.Reject(this, PlacementError.NotFound); return; }
        if (w.Defs.Building(b.DefId).Harvest is not { } harvest || w.Regrowth(harvest.Resource) is null) { c.Reject(this, PlacementError.NotAvailable); return; }
        state.Replant = Replant;
        c.Events.Publish(new BuildingSettingsChanged(Id));
    }
}

/// <summary>Sets up or dissolves the night shift of a workshop (С4).</summary>
public sealed record SetNightShiftCommand(BuildingId Id, bool On) : IGameCommand
{
    public void Execute(CommandContext c)
    {
        var w = c.World;
        if (w.GetBuilding(Id) is not { } b || w.GetState(Id) is not { } state) { c.Reject(this, PlacementError.NotFound); return; }
        if (!NightWorkRules.Allows(w, w.Defs.Building(b.DefId))) { c.Reject(this, PlacementError.NotAvailable); return; }
        state.NightShift = On;
        if (!On && state.Status == WorkStatus.NoLight) state.Status = WorkStatus.Ok;
        c.Events.Publish(new BuildingSettingsChanged(Id));
    }
}

/// <summary>Hunters of a lodge take a free great wolf along, or go alone again (Д8).</summary>
public sealed record SetWolfHuntCommand(BuildingId Id, bool On) : IGameCommand
{
    public void Execute(CommandContext c)
    {
        var w = c.World;
        if (w.GetBuilding(Id) is not { } b || w.GetState(Id) is not { } state) { c.Reject(this, PlacementError.NotFound); return; }
        if (!WorgRules.MayHunt(w, w.Defs.Building(b.DefId))) { c.Reject(this, PlacementError.NotAvailable); return; }
        state.WolfHunt = On;
        c.Events.Publish(new BuildingSettingsChanged(Id));
    }
}

/// <summary>The player's word over the accused (С8, Л2); it is said aloud when the community has gathered.</summary>
public sealed record JudgeCommand(Law.Verdict Verdict) : IGameCommand
{
    public void Execute(CommandContext c)
    {
        if (!Enum.IsDefined(Verdict) || c.World.Law.Court is not { } trial || !CourtRules.May(c.World, trial, Verdict)) { c.Reject(this, PlacementError.NotAvailable); return; }
        trial.Said = Verdict;
    }
}

/// <summary>So much of the common food is left for those who cannot wait (С8); 0 = there is no larder for the poor.</summary>
public sealed record SetLarderCommand(int Amount) : IGameCommand
{
    public void Execute(CommandContext c)
    {
        var rules = LawRules.Settings(c.World);
        if (rules.FromDay <= 0) { c.Reject(this, PlacementError.NotAvailable); return; }
        c.World.Law.Larder = Math.Clamp(Amount, 0, rules.Larder.Most);
        foreach (var (b, _) in c.World.Storages()) { c.Events.Publish(new BuildingSettingsChanged(b.Id)); break; }
    }
}

/// <summary>Stops or resumes work in a building (its workers are released while paused).</summary>
public sealed record SetBuildingPausedCommand(BuildingId Id, bool Paused) : IGameCommand
{
    public void Execute(CommandContext c)
    {
        if (c.World.GetState(Id) is not { } state) { c.Reject(this, PlacementError.NotFound); return; }
        state.Paused = Paused;
        c.Events.Publish(new BuildingSettingsChanged(Id));
    }
}

/// <summary>
/// Workers stop when the settlement holds this much of the product (null = no limit).
/// <paramref name="Auto"/> gives a farm back its own reckoning (see <see cref="BuildingState.AutoLimit"/>).
/// </summary>
public sealed record SetStockLimitCommand(BuildingId Id, int? Limit, bool Auto = false) : IGameCommand
{
    public void Execute(CommandContext c)
    {
        if (c.World.GetState(Id) is not { } state) { c.Reject(this, PlacementError.NotFound); return; }
        state.StockLimit = Limit is { } l ? Math.Max(0, l) : null;
        state.AutoLimit = Auto && c.World.GetBuilding(Id) is { } b && c.World.Defs.Building(b.DefId).AutoLimit;
        c.Events.Publish(new BuildingSettingsChanged(Id));
    }
}

// ----- Stage 4: fields, research, upgrades, trade -----

/// <summary>Chooses the crop a field is sown with next time (the growing crop is not changed).</summary>
public sealed record SetFieldCropCommand(BuildingId Id, string CropId) : IGameCommand
{
    public void Execute(CommandContext c)
    {
        if (c.World.GetState(Id) is not { } state) { c.Reject(this, PlacementError.NotFound); return; }
        if (state.Field is not { } field || !c.World.Defs.TryGetCrop(CropId, out _)) { c.Reject(this, PlacementError.NotAvailable); return; }
        field.Crop = CropId;
        c.Events.Publish(new BuildingSettingsChanged(Id));
    }
}

/// <summary>Lets a field lie fallow: it is not sown and its soil recovers faster (stage С1). What grows on it is still reaped.</summary>
public sealed record SetFieldRestCommand(BuildingId Id, bool Rest) : IGameCommand
{
    public void Execute(CommandContext c)
    {
        if (c.World.GetState(Id) is not { } state) { c.Reject(this, PlacementError.NotFound); return; }
        if (state.Field is not { } field) { c.Reject(this, PlacementError.NotAvailable); return; }
        field.Resting = Rest;
        c.Events.Publish(new BuildingSettingsChanged(Id));
    }
}

/// <summary>Lets the workshops use up the grain kept for sowing, or keeps it again (stage С1).</summary>
public sealed record SetEatSeedCommand(bool Eat) : IGameCommand
{
    public void Execute(CommandContext c) => c.World.EatSeed = Eat;
}

/// <summary>Selects the technology schools work on (null = none). Progress of others is kept.</summary>
public sealed record SetResearchCommand(string? TechId) : IGameCommand
{
    public void Execute(CommandContext c)
    {
        if (TechId is not null && !c.World.CanResearch(TechId))
        {
            c.Reject(this, c.World.Defs.TryGetTech(TechId, out _) ? PlacementError.Locked : PlacementError.UnknownDefinition);
            return;
        }
        c.World.SetResearch(TechId);
        c.Events.Publish(new ResearchChanged(TechId));
    }
}

public sealed record ResearchChanged(string? TechId) : IDomainEvent;

/// <summary>Starts an upgrade to the next level: builders deliver its cost and work on it; the building keeps working.</summary>
public sealed record UpgradeBuildingCommand(BuildingId Id) : IGameCommand
{
    public void Execute(CommandContext c)
    {
        var error = c.World.CheckUpgrade(Id);
        if (error != UpgradeError.None)
        {
            c.Reject(this, error switch
            {
                UpgradeError.NotFound => PlacementError.NotFound,
                UpgradeError.Locked => PlacementError.Locked,
                _ => PlacementError.NotAvailable,
            });
            return;
        }
        c.World.StartUpgrade(Id);
        if (c.World.Creative.Enabled && c.World.FinishUpgradeNow(Id))
            c.Events.Publish(new BuildingUpgraded(Id, c.World.GetState(Id)!.Level));
        c.Events.Publish(new BuildingSettingsChanged(Id));
    }
}

/// <summary>
/// Trade order for a resource. Sell: caravans buy what is above <paramref name="Amount"/>.
/// Buy: caravans sell until storage holds <paramref name="Amount"/>. None: no trade.
/// </summary>
public sealed record SetTradeOrderCommand(string Resource, TradeMode Mode, int Amount) : IGameCommand
{
    public void Execute(CommandContext c)
    {
        if (!c.World.Defs.TryGetResource(Resource, out var def) || def.Price <= 0) { c.Reject(this, PlacementError.NotAvailable); return; }
        if (Mode == TradeMode.None) c.World.TradeOrders.Remove(Resource);
        else c.World.TradeOrders[Resource] = new TradeOrder(Mode, Math.Max(0, Amount));
        c.Events.Publish(new TradeOrdersChanged(Resource));
    }
}

/// <summary>Lets no strangers in, or lets them in again (С6, Б4): newcomers, merchants, envoys, the wandering herder.</summary>
public sealed record SetClosedCommand(bool Closed) : IGameCommand
{
    public void Execute(CommandContext c)
    {
        if (QuarantineRules.IsClosed(c.World) == Closed) return;
        c.World.ClosedSince = Closed ? c.World.Day : null;
        c.Events.Publish(new Threats.SettlementClosed(Closed));
    }
}

public sealed record TradeOrdersChanged(string Resource) : IDomainEvent;

// ----- Stage 5: military and defence -----

/// <summary>
/// Makes a soldier of a unit type at a barracks: the nearest settler who is not a soldier (jobless
/// ones first, never the sick) takes the unit's equipment from storage and joins the barracks'
/// squad. Training is instant.
/// </summary>
public sealed record TrainSoldierCommand(BuildingId Barracks, string Unit) : IGameCommand
{
    public void Execute(CommandContext c)
    {
        var w = c.World;
        if (w.GetBuilding(Barracks) is not { } b) { c.Reject(this, PlacementError.NotFound); return; }
        if (w.Defs.Building(b.DefId).Barracks is not { } barracks || !w.IsComplete(Barracks) || !barracks.Units.Contains(Unit)
            || !w.Defs.TryGetUnit(Unit, out var unit))
        {
            c.Reject(this, PlacementError.NotAvailable);
            return;
        }
        if (!w.Research.IsDone(unit.RequiresTech)) { c.Reject(this, PlacementError.Locked); return; }
        // A rider needs a great wolf of his own.
        var wolf = unit.Mount ? WorgRules.Free(w) : null;
        if (unit.Mount && wolf is null) { c.Reject(this, WorgRules.Keeps(w) ? PlacementError.NoWolf : PlacementError.NotAvailable); return; }
        // Without anything in the stores there are still those with a weapon of their own.
        if (!GearRules.CanEquip(w, unit) && !w.Settlers.Any(s => s.Arms is not null && GearRules.CanEquip(w, unit, s)))
        {
            c.Reject(this, PlacementError.NotEnoughResources);
            return;
        }
        var recruit = w.Settlers
            .Where(s => (wolf is null || WorgRules.Rides(w, s)) && GearRules.CanEquip(w, unit, s) && s is { IsSoldier: false, Disease: null, Wound: null, HasCargo: false, Embassy: null } && FamilyRules.CanFight(w, s))
            .OrderBy(s => s.Workplace is null ? 0 : 1).ThenBy(s => s.Arms is { } own && unit.Equipment.ContainsKey(own.Item) ? 0 : 1).ThenBy(s => s.Position.DistanceTo(b.Position)).ThenBy(s => s.Id.Value)
            .FirstOrDefault();
        if (recruit is null) { c.Reject(this, PlacementError.NoOneAvailable); return; }

        var gear = GearRules.Take(w, unit, b.Position, recruit);
        var squad = w.SquadFor(Barracks);
        w.Enlist(recruit, Unit, squad, gear);
        if (wolf is not null) wolf.Rider = recruit.Id.Value;
        c.Events.Publish(new Military.SoldierTrained(recruit.Id, Unit, squad.Id));
    }
}

/// <summary>A soldier becomes a settler again; the equipment goes back to storage.</summary>
public sealed record DisbandSoldierCommand(Population.SettlerId Settler) : IGameCommand
{
    public void Execute(CommandContext c)
    {
        var w = c.World;
        if (w.GetSettler(Settler) is not { Soldier: not null } s) { c.Reject(this, PlacementError.NotFound); return; }
        w.Discharge(s);
        c.Events.Publish(new Military.SoldierDisbanded(s.Id));
    }
}

/// <summary>
/// "To arms!": every healthy settler who is not a soldier takes the levy unit's equipment (a spear)
/// from storage, as long as there is some, and joins a levy squad that gets orders like any other.
/// With <paramref name="Arm"/> false ("stand down") all levies lay the spears back in storage and
/// return to their work.
/// </summary>
public sealed record CallToArmsCommand(bool Arm) : IGameCommand
{
    public void Execute(CommandContext c)
    {
        var w = c.World;
        var levyUnit = w.Defs.Military.LevyUnit;
        if (levyUnit.Length == 0) { c.Reject(this, PlacementError.NotAvailable); return; }
        if (!Arm)
        {
            var levies = w.Settlers.Where(s => s.Soldier?.Unit == levyUnit).ToList();
            foreach (var s in levies) w.Discharge(s);
            c.Events.Publish(new Military.LevyChanged(0));
            return;
        }
        if (w.StoragesByDistance(w.Map.StartPosition).Select(x => x.Building).FirstOrDefault() is not { } home)
        {
            c.Reject(this, PlacementError.NotAvailable);
            return;
        }
        var unit = w.Defs.Unit(levyUnit);
        bool Equipped() => GearRules.CanEquip(w, unit);
        if (!Equipped()) { c.Reject(this, PlacementError.NotEnoughResources); return; }
        var recruits = w.Settlers
            .Where(s => s is { IsSoldier: false, Disease: null, Wound: null, HasCargo: false, Embassy: null } && FamilyRules.CanFight(w, s))
            .OrderBy(s => s.Id.Value)
            .ToList();
        if (recruits.Count == 0) { c.Reject(this, PlacementError.NoOneAvailable); return; }
        foreach (var s in recruits)
        {
            if (!Equipped()) break;
            var gear = GearRules.Take(w, unit, s.Position, s);
            var squad = w.LevySquad(home.Id);
            w.Enlist(s, levyUnit, squad, gear);
            c.Events.Publish(new Military.SoldierTrained(s.Id, levyUnit, squad.Id));
        }
        c.Events.Publish(new Military.LevyChanged(w.Settlers.Count(s => s.Soldier?.Unit == levyUnit)));
    }
}

/// <summary>Makes a banner for a squad (stage С7, К2): cloth and a pole from the stores.</summary>
public sealed record RaiseBannerCommand(int Squad) : IGameCommand
{
    public void Execute(CommandContext c)
    {
        var w = c.World;
        if (w.Squads.GetValueOrDefault(Squad) is not { } squad) { c.Reject(this, PlacementError.NotFound); return; }
        if (squad.Banner || squad.Levy || !BannerRules.Settings(w).Enabled || BannerRules.Choose(w, squad) is not { } bearer) { c.Reject(this, PlacementError.NotAvailable); return; }
        if (!BannerRules.CanMake(w, squad)) { c.Reject(this, PlacementError.NotEnoughResources); return; }
        foreach (var (res, n) in BannerRules.Settings(w).Cost.OrderBy(kv => kv.Key, StringComparer.Ordinal)) w.Stats.Consumed(res, w.TakeFromStorages(res, n, bearer.Position));
        (squad.Banner, squad.Bearer, squad.BannerAt) = (true, bearer.Id.Value, bearer.Position);
        c.Events.Publish(new Military.BannerRaised(squad.Id));
    }
}

/// <summary>Puts a member in command of a squad (Д1); null = the most seasoned leads, as they settle it themselves. Not while they fight.</summary>
public sealed record AppointLeaderCommand(int Squad, int? Settler) : IGameCommand
{
    public void Execute(CommandContext c)
    {
        var w = c.World;
        if (w.Squads.GetValueOrDefault(Squad) is not { } squad) { c.Reject(this, PlacementError.NotFound); return; }
        if (!LeaderRules.MayAppoint(w, squad) || Settler is { } id && (!squad.Members.Contains(new Population.SettlerId(id)) || w.Warlord?.Settler == id)) { c.Reject(this, PlacementError.NotAvailable); return; }
        squad.Leader = Settler;
        if (MoraleRules.Commander(w, squad) is { } leader) c.Events.Publish(new Military.LeaderAppointed(squad.Id, leader.Id));
    }
}

/// <summary>Puts one of those the army puts forward over all of it (Д4), for as long as they live and serve.</summary>
public sealed record ChooseWarlordCommand(int Settler) : IGameCommand
{
    public void Execute(CommandContext c)
    {
        var w = c.World;
        if (!WarlordRules.MayChoose(w, Settler) || w.GetSettler(new Population.SettlerId(Settler)) is not { Soldier: { } soldier } s) { c.Reject(this, PlacementError.NotAvailable); return; }
        w.Warlord = new Military.Warlord(Settler, ClanRules.KnownAs(w, s), w.WarlordBids.First(b => b.Settler == Settler).Temper, w.Day);
        w.WarlordBids.Clear();
        if (w.Squads.GetValueOrDefault(soldier.Squad) is { } squad && squad.Leader == Settler) squad.Leader = null;
        c.Events.Publish(new Military.WarlordChosen(s.Id));
    }
}

/// <summary>Orders armour or a weapon for the leader of a squad from the workshop that makes it (Д1), or takes the order back.</summary>
public sealed record OrderLeaderGearCommand(int Squad, string Gear, bool Wanted) : IGameCommand
{
    public void Execute(CommandContext c)
    {
        var w = c.World;
        if (w.Squads.GetValueOrDefault(Squad) is not { } squad) { c.Reject(this, PlacementError.NotFound); return; }
        if (LeaderRules.Def(w, Gear) is not { } piece) { c.Reject(this, PlacementError.NotFound); return; }
        if (Wanted && LeaderRules.Refuses(w, squad, piece) is not PlacementError.None and var why) { c.Reject(this, why); return; }
        if (Wanted) squad.Orders.Add(Gear); else squad.Orders.Remove(Gear);
    }
}

/// <summary>Gives the trophy of a monster to a workshop to make something of it (Д5), or takes the order back: then it hangs on the wall again.</summary>
public sealed record OrderCraftCommand(string Craft, bool Wanted) : IGameCommand
{
    public void Execute(CommandContext c)
    {
        var w = c.World;
        if (CraftRules.Def(w, Craft) is not { } craft) { c.Reject(this, PlacementError.NotFound); return; }
        if (Wanted)
        {
            if (CraftRules.Refuses(w, craft) is not PlacementError.None and var why) { c.Reject(this, why); return; }
            var head = w.Heads.First(h => h.Kind == craft.From);
            w.Heads.Remove(head);
            w.CraftOrders.Add(new Military.CraftOrder(craft.Id, head));
            return;
        }
        if (w.CraftOrders.FirstOrDefault(o => o.Craft == Craft) is not { } order) { c.Reject(this, PlacementError.NotFound); return; }
        w.CraftOrders.Remove(order);
        w.Heads.Add(order.Head);
    }
}

/// <summary>Answers the leader of a band who calls the commander out (stage С7, К2).</summary>
public sealed record AnswerDuelCommand(int Raid, bool Accept) : IGameCommand
{
    public void Execute(CommandContext c)
    {
        var w = c.World;
        if (w.Raids.FirstOrDefault(r => r.Id == Raid) is not { Duel: { Phase: Military.DuelPhase.Offered } duel }) { c.Reject(this, PlacementError.NotAvailable); return; }
        // What follows from a refusal is settled by the duel system.
        if (!Accept) { duel.Left = 0; return; }
        (duel.Phase, duel.Left) = (Military.DuelPhase.Fighting, DuelRules.Settings(w).FightSeconds);
        c.Events.Publish(new Military.DuelAccepted(Raid, new Population.SettlerId(duel.Champion)));
    }
}

/// <summary>An order for a squad (see <see cref="Military.OrderKind"/>).</summary>
public sealed record SquadOrderCommand(int Squad, Military.OrderKind Kind, Vec2 Point = default, int? Enemy = null, BuildingId? Building = null)
    : IGameCommand
{
    public void Execute(CommandContext c)
    {
        var w = c.World;
        if (w.Squads.GetValueOrDefault(Squad) is not { } squad) { c.Reject(this, PlacementError.NotFound); return; }
        var point = Point;
        switch (Kind)
        {
            case Military.OrderKind.Attack when Enemy is not { } e || w.GetEnemy(e) is null:
            case Military.OrderKind.Garrison when Building is not { } t || w.GetBuilding(t) is not { } tower
                                                  || w.Defs.Building(tower.DefId).Defense is null:
                c.Reject(this, PlacementError.NotAvailable);
                return;
            case Military.OrderKind.Hold:
            {
                // Hold where the squad stands.
                var members = squad.Members.Select(w.GetSettler).OfType<Population.Settler>().ToList();
                if (members.Count > 0) point = new Vec2(members.Average(s => s.Position.X), members.Average(s => s.Position.Y));
                break;
            }
            case Military.OrderKind.Move or Military.OrderKind.Guard when !w.Map.InWorldBounds(Point) || !w.Nav.IsGround(Point):
                c.Reject(this, PlacementError.BlockedTerrain);
                return;
        }
        squad.Order = new Military.SquadOrder(Kind) { Point = point, Enemy = Enemy, Building = Building };
        c.Events.Publish(new Military.SquadOrdered(squad.Id, Kind));
    }
}

/// <summary>
/// Debug tool (the events panel, like <see cref="TriggerEventCommand"/>): destroys a building as if
/// by enemies, so it leaves a ruin (stage R9d). Cause "debug".
/// </summary>
public sealed record DebugWreckBuildingCommand(BuildingId Id) : IGameCommand
{
    public const string Cause = "debug";

    public void Execute(CommandContext c)
    {
        var w = c.World;
        if (w.GetBuilding(Id) is not { } b) { c.Reject(this, PlacementError.NotFound); return; }
        var ruin = w.WreckBuilding(Id, Cause);
        c.Events.Publish(new Threats.BuildingDestroyed(Id, b.DefId, Cause));
        c.Events.Publish(new BuildingRemoved(Id));
        if (ruin is not null) c.Events.Publish(new RuinAppeared(Id));
    }
}

/// <summary>
/// Places wall segments (or a single gate) along a line, one per map cell. Cells where a segment
/// cannot stand are skipped; rejected only if none could be placed.
/// </summary>
/// <summary>
/// Debug/testing: starts an event from threats.json now, skipping chance, day, cooldown, season and
/// weather. It still needs something to act on (fields for hail, free beds for migrants…); if there
/// is nothing, it does not happen.
/// </summary>
public sealed record TriggerEventCommand(string EventId) : IGameCommand
{
    public void Execute(CommandContext c)
    {
        if (!c.World.Defs.Threats.Events.Any(e => e.Id == EventId))
        {
            c.Reject(this, PlacementError.UnknownDefinition);
            return;
        }
        c.World.ForcedEvents.Add(EventId);
    }
}

public sealed record PlaceWallCommand(string DefId, Vec2 Start, Vec2 End) : IGameCommand
{
    /// <summary>Longest wall placed at once, in segments.</summary>
    public const int MaxSegments = 120;

    public void Execute(CommandContext c)
    {
        var w = c.World;
        if (!w.Defs.TryGetBuilding(DefId, out var def) || !def.Wall) { c.Reject(this, PlacementError.NotAvailable); return; }
        if (!w.Research.IsDone(def.RequiresTech)) { c.Reject(this, PlacementError.Locked); return; }
        var placed = 0;
        PlacementError last = PlacementError.None;
        var cells = w.WallCells(Start, End).ToList();
        if (cells.Count > MaxSegments) { c.Reject(this, PlacementError.TooLong); return; }
        foreach (var p in cells)
        {
            var error = w.CheckBuildingPlacement(DefId, p, 0);
            if (error != PlacementError.None) { last = error; continue; }
            var b = w.AddBuilding(DefId, p, 0, complete: w.Creative.Enabled);
            c.Events.Publish(new BuildingPlaced(b));
            if (w.Creative.Enabled) c.Events.Publish(new BuildingCompleted(b.Id));
            placed++;
        }
        if (placed == 0) c.Reject(this, last == PlacementError.None ? PlacementError.TooShort : last);
    }
}
