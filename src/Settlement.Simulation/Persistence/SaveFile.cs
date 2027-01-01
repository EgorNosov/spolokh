using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Settlement.Core.Defs;
using Settlement.Simulation.Engine;
using Settlement.Simulation.World;

namespace Settlement.Simulation.Persistence;

public enum SaveError
{
    /// <summary>Not a save file, or the header cannot be read.</summary>
    NotASave,
    /// <summary>The body does not match its checksum: the file was damaged or edited.</summary>
    Corrupted,
    /// <summary>Saved by a newer version of the game.</summary>
    UnsupportedVersion,
    /// <summary>The save refers to game data (buildings, map, needs…) that changed since.</summary>
    DataMismatch,
    /// <summary>No file in this slot.</summary>
    Missing,
}

public sealed class SaveException(SaveError error, string message, Exception? inner = null) : Exception(message, inner)
{
    public SaveError Error { get; } = error;
}

/// <summary>
/// Save file layout (docs/ARCHITECTURE.md §7):
/// <code>
/// MSAVE\n
/// {header JSON}\n          ← version, seed, tick, day, population, mode, SHA-256 of the body
/// GZip(body JSON)          ← <see cref="SaveModel"/>
/// </code>
/// The header stays readable without unpacking, so the load menu lists slots quickly.
/// </summary>
public static class SaveFile
{
    public const int FormatVersion = 61;
    private static readonly byte[] Magic = "MSAVE\n"u8.ToArray();

    private static readonly string[] OrderBefore34 =
        ["wood", "stone", "berries", "dried_berries", "grain", "flour", "bread", "firewood", "flax", "clothes", "iron_ore", "iron", "tools", "weapons", "bows", "armor", "spears", "horses", "coins"];

    public static readonly JsonSerializerOptions Json = new()
    {
        Converters = { new JsonStringEnumConverter() },
        NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals,
    };

    public static byte[] Write(GameSimulation sim, string savedAt = "")
    {
        var model = Snapshot.Capture(sim);
        var body = Compress(JsonSerializer.SerializeToUtf8Bytes(model, Json));
        var header = new SaveHeader
        {
            Version = FormatVersion,
            Seed = model.Seed,
            Tick = model.Tick,
            Day = model.World.Day,
            Population = model.World.Settlers.Count,
            Creative = model.World.Creative.Enabled,
            Nickname = FameRules.Nickname(sim.World),
            SavedAt = savedAt,
            Checksum = Convert.ToHexStringLower(SHA256.HashData(body)),
        };
        using var ms = new MemoryStream();
        ms.Write(Magic);
        ms.Write(JsonSerializer.SerializeToUtf8Bytes(header, Json));
        ms.WriteByte((byte)'\n');
        ms.Write(body);
        return ms.ToArray();
    }

    public static SaveHeader ReadHeader(byte[] file) => Split(file).Header;

    /// <summary>Checks the file and unpacks its body. Throws <see cref="SaveException"/>.</summary>
    public static SaveModel ReadModel(byte[] file)
    {
        var (header, body) = Split(file);
        if (header.Version > FormatVersion)
            throw new SaveException(SaveError.UnsupportedVersion, $"Save format {header.Version} is newer than {FormatVersion}.");
        if (Convert.ToHexStringLower(SHA256.HashData(body)) != header.Checksum)
            throw new SaveException(SaveError.Corrupted, "The save file is damaged (checksum mismatch).");
        try
        {
            var json = Decompress(body);
            var root = JsonNode.Parse(json)?.AsObject() ?? throw new JsonException("empty body");
            // Older files are brought up to date one version at a time (v1 → v2 → …).
            for (var version = Math.Max(1, header.Version); version < FormatVersion; version++) Migrate(version, root);
            return root.Deserialize<SaveModel>(Json) ?? throw new JsonException("empty body");
        }
        catch (Exception ex) when (ex is JsonException or InvalidDataException or NotSupportedException)
        {
            throw new SaveException(SaveError.Corrupted, "The save body cannot be read: " + ex.Message, ex);
        }
    }

    /// <summary>Changes a format-<paramref name="from"/> body into format <paramref name="from"/> + 1.</summary>
    internal static void Migrate(int from, JsonObject root)
    {
        switch (from)
        {
            case 1:
                // v2 adds factions and diplomacy (stage 7). A v1 game gets the factions at their
                // starting values; caravans and raids of v1 belong to no faction.
                if (root["World"] is JsonObject world) world["Diplomacy"] = null;
                break;
            case 2:
                // v3 (stage 8) records the founders' race; before races there was one, the first settler's.
                if (root["World"] is JsonObject w3)
                {
                    var first = (w3["Settlers"] as JsonArray)?.FirstOrDefault()?["Race"]?.GetValue<string>();
                    if (first is not null) w3["PlayerRace"] = first; // none: the loader uses start.json's race
                }
                break;
            case 3:
                // v4 (redesign R6) stores each settler's visual appearance type. A v3 settler has
                // none; the loader derives it from the world seed and the settler id, which is the
                // value the settler would have got when born, so the body needs no change here.
                break;
            case 4:
                // v5 (redesign R7) keeps the snow cover and the ice. A v4 body has neither; the
                // loader replays the last year's climate (Snapshot.Restore), so nothing changes here.
                break;
            case 5:
                // v6 (redesign R8) keeps the creative time of day and each home's hearth. A v5 game
                // follows the clock and its hearths are cold until fuel is used again: no change here.
                break;
            case 6:
                // v7 (redesign R9) keeps each building's wear and soot. A v6 building is as good as
                // new and clean (0, the loader's default), so nothing changes here.
                break;
            case 7:
                // v8 (redesign R10) keeps weather fronts: the spells, the change under way and the
                // one planned. A v7 body has the day's weather only; the loader holds it at its
                // middle strength (ClimateSystem.OldSpell), so nothing changes here.
                break;
            case 8:
                // v9 (food balance) lets farms reckon their own limit. A v8 farm keeps the number it
                // had; the one every farm got when built (300) was nobody's choice and gives way.
                if (root["World"]?["Buildings"] is JsonArray buildings)
                    foreach (var b in buildings.OfType<JsonObject>())
                        if (b["Def"]?.GetValue<string>() == "farm" && b["StockLimit"]?.GetValue<int>() == 300)
                            b["AutoLimit"] = true;
                break;
            case 9:
                // v10 records the difficulty; games before the choice were of the default one (the loader sees to it).
                break;
            case 10:
                // v11 (factions Ф1) puts factions' towns on a world map. A v10 faction had only the number
                // of its people: it goes into one nameless town, and the loader spreads it over the real ones.
                if (root["World"]?["Diplomacy"]?["Factions"] is JsonArray factions)
                    foreach (var f in factions.OfType<JsonObject>())
                    {
                        f["Towns"] = new JsonArray(new JsonObject { ["Name"] = "", ["Population"] = f["Population"]?.GetValue<double>() ?? 0 });
                        f.Remove("Population");
                    }
                break;
            case 11:
                // v12 (factions Ф2) adds what factions remember and what is known of them; before that nothing was
                // recorded, so the attitude of an old game shows as "things long past". War bands now walk for days.
                break;
            case 12:
                // v13 (factions Ф3) adds embassies, the settlers away with them and caravans on the world map: none in older games.
                break;
            case 13:
                // v14 (factions Ф4) adds loans, protection, guests, planted forest and what settlers learnt: none in older games.
                break;
            case 14:
                // v15 (factions Ф5) adds the monastery, the horde and the brotherhood (the loader lets them in at their
                // starting values, on free ground of the world map), marriages, crafts learnt and groves: none in older games.
                break;
            case 15:
                // v16 (factions Ф6) adds campaigns, towns that pay tribute, fallen factions and reports of battles: none in older games.
                break;
            case 16:
                // v17 (factions Ф7) adds towns that keep watch, the revenge of the fallen and the feast after a victory. The fallen of older games stay quiet.
                break;
            case 17:
                // v18 (factions Ф8) adds the tales of the player's deeds: older games start with a clean name.
                break;
            case 18:
                // v19 (factions Ф9) adds songs, alms and the nickname: none in older games.
                break;
            case 19:
                // v20 (realism С1) adds spoilage, seed and tired soil: older fields are rested and fully sown.
                break;
            case 20:
                // v21 (realism С2) adds wounds, the dead, graves and mourning: none in older games.
                break;
            case 21:
                // v22 adds the wounded in somebody's arms and the day of memory: none in older games.
                break;
            case 22:
                // v23 (realism С3) adds the sex and the day of birth: Snapshot gives them to people of older games.
                break;
            case 23:
                // v24 (С3) adds families: nobody is promised, expecting or a child in older games.
                break;
            case 24:
                // v25 (С3) adds who took an orphan in and the next chore of a child: nobody and at once in older games.
                break;
            case 25:
                // v26 (С3) adds skill in the trades, teachers and families: everybody of an older game is a novice; lines are found by the first day.
                break;
            case 26:
                // v27 (С3) adds deeds, names after them, the secrets of trades and the forest warning: none in older games.
                break;
            case 27:
                // v28 (С3) adds old age, nicknames, the dead of the family trees and the stories of families: they begin with the first day here.
                break;
            case 28:
                // v29 (С3) adds farewells, what the old leave behind and the council of elders: none yet in older games.
                break;
            case 29:
                // v30 (С4) adds sleep: in older games everybody is well rested at first.
                break;
            case 30:
                // v31 (С4) adds evenings: nobody has spent one in company yet.
                break;
            case 31:
                // v32 (С4) adds the night watch: enemies and fires of an older game are known to all, and its belfries
                // (they had no workers, so their limit is 0) stay without a watch until the player appoints one.
                break;
            case 32:
                // v33 (С4) adds night shifts: no workshop of an older game has one.
                break;
            case 33:
                // v34 («Перші кроки») adds the tutorial and the game of the forests (reckoned anew by the loader), and names the
                // resources that the deposits count by number: until then these were the ones below, in this order.
                if (root["World"] is JsonObject body && body["ResourceOrder"] is null)
                    body["ResourceOrder"] = new JsonArray([.. OrderBefore34.Select(id => (JsonNode)id)]);
                break;
            case 34:
                // v35 (С5) adds livestock, the grass (reckoned by the first tick) and the wandering herder: none in older games.
                break;
            case 35:
                // v36 (С5, Х2) adds hay: what is nibbled of it, hungry horses, calves borne. Pens get their trough when they are restored.
                break;
            case 36:
                // v37 (С5, Х3) adds milk, wool, heads to keep, warm clothes, fish (reckoned by the first morning), haycocks and hay on loan.
                // The cows of older games are in milk and the sheep half grown over; pens get their larder when they are restored.
                if (root["World"] is JsonObject v36 && v36["Livestock"]?["Animals"] is JsonArray herd)
                    foreach (var animal in herd.OfType<JsonObject>())
                    {
                        if (animal["Sex"]?.GetValue<string>() == "Female") animal["MilkUntil"] = (v36["Day"]?.GetValue<long>() ?? 0) + 24.0;
                        animal["Fleece"] = 0.5;
                    }
                break;
            case 37:
                // v38 (С5, Х4) adds dung, oxen and their teams, calves given to couples. Older games have none of them.
                break;
            case 38:
                // v39 (С5, Х5) adds the animals of the yards, scraps, candles, retired oxen and roads that are still being cobbled.
                // Roads of older games are finished; there is nothing in the yards.
                break;
            case 39:
                // v40 (С5, Х6) adds sick and driven animals, foxes, pups and cocks that wake people. Older games have none of them.
                break;
            case 40:
                // v41 (С6, Б1) keeps what a sickness came of and the immunity to each disease apart. Before there was one, the fever.
                if (root["World"]?["Settlers"] is JsonArray people)
                    foreach (var p in people.OfType<JsonObject>())
                        if (p["ImmuneUntilDay"]?.GetValue<double>() is > 0 and var until) p["Immune"] = new JsonObject { ["fever"] = until };
                // Its wells may stand by a pen: they stay clean for some days, and the game warns (WaterRules.DaysOfGrace).
                if (root["World"] is JsonObject v40) v40["CleanWaterFrom"] = v40["Day"]?.GetValue<long>() ?? 0;
                break;
            case 41:
                // v42 (С6, Б2) adds the mud and the diggers of wells and who washed when. Older wells begin clean and nameless.
                break;
            case 42:
                // v43 (after С6, Б2) adds the paths people tread: none yet, and nothing to catch up on.
                if (root["World"] is JsonObject v42) v42["Trails"] = new JsonObject { ["Day"] = v42["Day"]?.GetValue<long>() ?? 0 };
                break;
            case 43:
                // v44 (С6, Б3) adds herbs, care that takes days, soup, fur hats, traps, the leader's bell and how much used dirt roads are.
                // Wounds dressed before that had whatever they needed.
                if (root["World"]?["Settlers"] is JsonArray hurt)
                    foreach (var p in hurt.OfType<JsonObject>())
                        if (p["Wound"] is JsonObject wound && wound["Treated"]?.GetValue<bool>() == true) wound["Herbs"] = true;
                break;
            case 44:
                // v45 (С6, Б4) adds beds in the house for the sick, who cared for them, the closed settlement and outbreaks: none yet.
                break;
            case 45:
                // v46 (С7, К1) adds the spirit of fighters: everybody in good heart.
                break;
            case 46:
                // v47 (С7, К2) adds worn weapons and armour, things on the field, banners and duels: everything as new, none of the rest yet.
                break;
            case 47:
                // v48 (С7, К3) adds captives, banners taken, and stolen cattle known to be with a faction: none yet.
                break;
            case 48:
                // v49 (С7, К4) adds wages, weariness, battles behind everybody, the names of the fallen and named weapons: nothing owed, none of the rest yet.
                break;
            case 49:
                // v50 (С7, К5) adds which army a family has seen off, and spirit and gear to the reports of battles: unknown.
                break;
            case 50:
                // v51 (Д1) adds appointed leaders, their armour, charms and the gathering of an army: none; an army that sets out already goes on without it.
                break;
            case 51:
                // v52 (Д2) adds orders of any thing of a leader's, a word to the ranks, kinds of fighters in parties and bands, and who has thrown a torch.
                if (root["World"]?["Squads"] is JsonArray squads)
                    foreach (var q in squads.OfType<JsonObject>()) if (q["ArmourOrdered"]?.GetValue<bool>() == true) q["Orders"] = new JsonArray("leader_armor");
                break;
            case 52:
                // v53 (Д3) adds arrows stuck in walls and buckets that stand ready by a well: none yet.
                break;
            case 53:
                // v54 (Д4) adds the warlord, those put forward, warlords of enemy bands and heads of monsters: none yet.
                break;
            case 54:
                // v55 (Д5) adds the walking dead, lurkers, omens, what is made of trophies, and the graves of warlords: none yet.
                break;
            case 55:
                // v56 (Д6) adds those who never came home: none yet.
                break;
            case 56:
                // v57 (Д6): the horde became orcs. In a game that has it already it stays what it was ("former" of diplomacy.json).
                if ((root["World"] as JsonObject)?["Diplomacy"] is JsonObject dip57)
                    dip57["Former"] = new JsonArray([.. new[] { "Factions", "Fallen" }.SelectMany(k => (dip57[k] as JsonArray)?.OfType<JsonObject>() ?? [])
                        .Select(f => f["Id"]?.GetValue<string>()).Where(id => id == "orda").Take(1).Select(id => (JsonNode)id!)]);
                break;
            case 57: // v58 (Д7): tracks of a band on the road; nobody has found any. Tamed great wolves: there were none.
                break;
            case 58: // v59 (Д8): wolves that hunt and mourn; none does yet.
                break;
            case 59: // v60 (С8): want, thefts and the larder; nobody has stolen yet.
                break;
            case 60: // v61 (С8, Л2): the court; nobody is judged yet.
                break;
            default:
                throw new SaveException(SaveError.UnsupportedVersion, $"No migration from save format {from}.");
        }
    }

    public static GameSimulation Load(DefDatabase defs, byte[] file) => Snapshot.Restore(defs, ReadModel(file));

    private static (SaveHeader Header, byte[] Body) Split(byte[] file)
    {
        if (file.Length < Magic.Length || !file.AsSpan(0, Magic.Length).SequenceEqual(Magic))
            throw new SaveException(SaveError.NotASave, "Not a save file.");
        var end = Array.IndexOf(file, (byte)'\n', Magic.Length);
        if (end < 0) throw new SaveException(SaveError.NotASave, "Save header is cut off.");
        SaveHeader? header;
        try
        {
            header = JsonSerializer.Deserialize<SaveHeader>(file.AsSpan(Magic.Length, end - Magic.Length), Json);
        }
        catch (JsonException ex)
        {
            throw new SaveException(SaveError.NotASave, "Save header cannot be read: " + ex.Message, ex);
        }
        if (header is null) throw new SaveException(SaveError.NotASave, "Empty save header.");
        return (header, file[(end + 1)..]);
    }

    private static byte[] Compress(byte[] data)
    {
        using var ms = new MemoryStream();
        using (var gz = new GZipStream(ms, CompressionLevel.Optimal, leaveOpen: true)) gz.Write(data);
        return ms.ToArray();
    }

    private static byte[] Decompress(byte[] data)
    {
        using var input = new MemoryStream(data);
        using var gz = new GZipStream(input, CompressionMode.Decompress);
        using var output = new MemoryStream();
        gz.CopyTo(output);
        return output.ToArray();
    }

    /// <summary>Body JSON as text, for tests and debugging.</summary>
    public static string ToJson(SaveModel model) => Encoding.UTF8.GetString(JsonSerializer.SerializeToUtf8Bytes(model, Json));
}
