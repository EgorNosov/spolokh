using Settlement.Core.Defs;
using Settlement.Simulation.Diplomacy;
using Settlement.Simulation.Military;
using Settlement.Simulation.Population;
using Settlement.Simulation.Threats;
using Settlement.Simulation.World;

namespace Settlement.Simulation.Commands;

/// <summary>What the player may do with a captive (stage С7, К3).</summary>
public enum CaptiveChoice
{
    /// <summary>Lets him go: people speak well of it.</summary>
    Free,
    /// <summary>Sends to his people for coins.</summary>
    Ransom,
    /// <summary>Sets him to break stone, and takes him off it.</summary>
    Labour, Rest,
    /// <summary>One who asked to stay becomes a settler.</summary>
    Accept,
}

public sealed record CaptiveCommand(int Captive, CaptiveChoice Choice) : IGameCommand
{
    public void Execute(CommandContext c)
    {
        var w = c.World;
        if (CaptiveRules.Find(w, Captive) is not { State: not (CaptiveState.Leaving or CaptiveState.Fleeing) } x) { c.Reject(this, PlacementError.NotFound); return; }
        var rules = CaptiveRules.Settings(w);
        var held = x.State == CaptiveState.Held;
        switch (Choice)
        {
            case CaptiveChoice.Free:
                CaptiveRules.Release(w, x);
                CaptiveRules.Told(w, x, DeedKind.CaptiveFreed, TaleKind.CaptiveFreed, rules.Freed);
                c.Events.Publish(new CaptiveGone(x.Id, x.Name, CaptiveEnd.Freed));
                break;
            case CaptiveChoice.Ransom when CaptiveRules.MayRansom(w, x):
                var f = CaptiveRules.Of(w, x)!;
                x.AnswerDay = w.Day + CaptiveRules.AnswerDays(w, f);
                w.Log(LogEntry.Diplomacy, $"По викуп послано гінця: {x.Name}, {CaptiveRules.Ransom(w, x)} монет ({DiplomacyRules.Name(w, f.Id)}). Відповідь за {CaptiveRules.AnswerDays(w, f)} дн.");
                break;
            case CaptiveChoice.Labour when held && !x.Labour:
                (x.Labour, x.Asks) = (true, false);
                if (!x.Laboured) CaptiveRules.Told(w, x, DeedKind.CaptiveWorked, TaleKind.CaptiveWorked, rules.Worked);
                x.Laboured = true;
                break;
            case CaptiveChoice.Rest when held && x.Labour:
                x.Labour = false;
                break;
            case CaptiveChoice.Accept when held && x.Asks:
                w.Captives.Remove(x);
                var at = w.AccessPoint(x.Prison!.Value) ?? w.Map.StartPosition;
                var s = w.AddSettler(x.Race, at, x.Sex, name: x.Name);
                s.Health = x.Health;
                s.Needs[w.Defs.NeedIndex(w.Defs.NeedSettings.FoodNeed)] = x.Food;
                w.Stats.Arrived(1);
                c.Events.Publish(new SettlerSpawned(s));
                c.Events.Publish(new CaptiveGone(x.Id, x.Name, CaptiveEnd.Settled));
                break;
            default:
                c.Reject(this, PlacementError.NotAvailable);
                break;
        }
    }
}

/// <summary>Gives a faction as many of its men as it asks for all of ours whom it holds.</summary>
public sealed record ExchangeCaptivesCommand(string Faction) : IGameCommand
{
    public void Execute(CommandContext c)
    {
        if (DiplomacyGuard.Faction(c, this, Faction) is not { } f) return;
        var w = c.World;
        if (CaptiveRules.Price(w, Faction) is not { } given) { c.Reject(this, PlacementError.NotAvailable); return; }
        foreach (var e in CaptiveRules.Ours(w, Faction).ToList()) e.Phase = EmbassyPhase.TurningBack;
        foreach (var x in given)
        {
            CaptiveRules.Release(w, x);
            c.Events.Publish(new CaptiveGone(x.Id, x.Name, CaptiveEnd.Exchanged));
        }
        FactionLore.Remember(w, f, DeedKind.CaptivesExchanged, 0, amount: given.Count);
        w.Log(LogEntry.Diplomacy, $"Обмін полоненими: {DiplomacyRules.Name(w, f.Id)}. Ваші люди йдуть додому.", major: true);
        DiplomacyGuard.Changed(c);
    }
}

/// <summary>Gets one head of the cattle a faction stole back: for coins (in peace only) or for one of its men.</summary>
public sealed record ReclaimCattleCommand(string Faction, string Kind, int? ForCaptive = null) : IGameCommand
{
    public void Execute(CommandContext c)
    {
        if (DiplomacyGuard.Faction(c, this, Faction) is not { } f) return;
        var w = c.World;
        if (!CaptiveRules.HasCattle(f, Kind)) { c.Reject(this, PlacementError.NotAvailable); return; }
        if (ForCaptive is { } id)
        {
            if (CaptiveRules.Theirs(w, Faction).FirstOrDefault(x => x.Id == id) is not { } x) { c.Reject(this, PlacementError.NotFound); return; }
            CaptiveRules.Release(w, x);
            c.Events.Publish(new CaptiveGone(x.Id, x.Name, CaptiveEnd.Exchanged));
            // A leader is worth several heads.
            CaptiveRules.SendCattle(w, f, Kind, Math.Min(CaptiveRules.Worth(w, x), f.Cattle[Kind]), w.Day + WorldMapRules.DaysToPlayer(w, WorldMapRules.NearestToPlayer(w, f)));
        }
        else
        {
            if (f.Stance != Stance.Peace) { c.Reject(this, PlacementError.NotAvailable); return; }
            var price = CaptiveRules.CattlePrice(w, Kind);
            if (price > 0 && !DiplomacyGuard.Pay(c, this, w.Defs.Trade.Currency, price)) return;
            f.Wealth += price;
            CaptiveRules.SendCattle(w, f, Kind, 1, w.Day + WorldMapRules.DaysToPlayer(w, WorldMapRules.NearestToPlayer(w, f)));
        }
        w.Log(LogEntry.Diplomacy, $"{DiplomacyRules.Name(w, f.Id)} повертає крадену худобу: її вже женуть до вас.", DiplomacyRules.RoadPlace(w, f.Id));
        DiplomacyGuard.Changed(c);
    }
}

/// <summary>Gives a faction one of its banners back (stage С7, К4): in peace only.</summary>
public sealed record ReturnBannerCommand(string Faction) : IGameCommand
{
    public void Execute(CommandContext c)
    {
        if (DiplomacyGuard.Faction(c, this, Faction) is not { } f) return;
        var w = c.World;
        var i = w.Trophies.FindIndex(t => t.Faction == Faction);
        if (i < 0 || f.Stance != Stance.Peace) { c.Reject(this, PlacementError.NotAvailable); return; }
        w.Trophies.RemoveAt(i);
        FactionLore.Remember(w, f, DeedKind.BannerReturned, w.Defs.Military.Trophies.Returned);
        w.Log(LogEntry.Diplomacy, $"Прапор повернуто: {DiplomacyRules.Name(w, f.Id)} цього не забуде.", DiplomacyRules.RoadPlace(w, f.Id), major: true);
        DiplomacyGuard.Changed(c);
    }
}

/// <summary>Whether part of the coins of campaigns goes to those who went (stage С7, К4).</summary>
public sealed record ShareSpoilsCommand(bool Share) : IGameCommand
{
    public void Execute(CommandContext c) => c.World.SharesSpoils = Share;
}
