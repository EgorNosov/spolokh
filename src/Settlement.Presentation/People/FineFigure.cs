using Settlement.Presentation.Colour;
using Settlement.Presentation.Iso;

namespace Settlement.Presentation.People;

/// <summary>
/// A person seen from close by: the same skeleton, wardrobe and tools as the small figures
/// (<see cref="FigureShapes"/>), with a face, hands, folds, belts, cuffs and hems, painted whole
/// in the person's own colours.
/// </summary>
internal static class FineFigure
{
    private static readonly Rgb Grey = new(0.96, 0.96, 0.96);
    private static readonly Rgb Brass = Rgb.Parse("#c9a24a");
    private static readonly Rgb EyeWhite = Rgb.Parse("#dcd4c8");

    /// <param name="mount">Depth of the beast it sits on: what is behind that is not painted.</param>
    public static void Paint(FineRaster r, FigureRig g, PersonLook person, PropLook? tool, PropLook? cargo, float[]? mount = null)
    {
        r.Clear();
        if (mount is not null) r.ClipBy(mount, 0);
        r.Materials = null;
        Body(r, g, person);
        foreach (var p in person.Parts)
        {
            r.Tint = person.Tint(p.Tint);
            var c = p.Tint == TintKey.None ? p.Colour : Grey;
            r.Surface = SurfaceOf(p);
            r.Lift = p.Slot switch { PersonSlot.Headwear or PersonSlot.Ornament => 0.03, PersonSlot.Over => 0.045, _ => 0 };
            switch (p.Slot)
            {
                case PersonSlot.Body: Garment(r, g, p, c, person.Tint(TintKey.Leather), belted: person.Worn(PersonSlot.Over)?.Kind != "tabard"); break;
                case PersonSlot.Over: Over(r, g, p, c, person.Tint(TintKey.Leather)); break;
                case PersonSlot.Legs: Legs(r, g, p, c); break;
                case PersonSlot.Feet:
                    FigureShapes.Part(r, g, p);
                    Soles(r, g, p, c);
                    break;
                default: FigureShapes.Part(r, g, p); break;
            }
        }
        r.Lift = 0;
        // The same choice as in PersonDrawList: the task's tool, else a soldier's weapon and shield.
        var weapon = tool ?? (cargo is null ? person.Weapon : null);
        var shield = cargo is null && tool is null ? person.Shield : null;
        foreach (var prop in new[] { weapon, shield, cargo })
        {
            if (prop is null) continue;
            var own = PropSurface(prop.Kind);
            r.Materials = c => c.B > c.R * 1.02 && c.R > 0.4 ? Surface.Metal : c == FigureShapes.Wood || c == FigureShapes.DarkWood ? Surface.Wood : own;
            r.Tint = Rgb.White;
            FigureShapes.Prop(r, g, prop, false);
            if (prop.Tint == TintKey.None) continue;
            r.Tint = person.Tint(prop.Tint);
            r.Materials = _ => own;
            FigureShapes.Prop(r, g, prop, true);
        }
        r.Materials = null;
        r.Tint = Rgb.White;
    }

    private static Surface SurfaceOf(PartLook p) => p.Slot switch
    {
        PersonSlot.Hair or PersonSlot.Beard => Surface.Hair,
        PersonSlot.Feet => Surface.Leather,
        PersonSlot.Headwear when p.Kind == "helmet" => Surface.Metal,
        PersonSlot.Headwear when p.Kind == "hat" => Surface.Straw,
        PersonSlot.Headwear when p.Kind == "wreath" => Surface.Plain,
        PersonSlot.Headwear when p.Kind == "fur" => Surface.Fur,
        PersonSlot.Headwear when p.Kind == "plume" => Surface.Hair,
        PersonSlot.Over when p.Kind == "cuirass" => Surface.Metal,
        PersonSlot.Ornament => p.Kind == "twigs" ? Surface.Wood : p.Kind == "leaves" ? Surface.Plain : Surface.Eye,
        PersonSlot.Body when p.Kind == "mail" => Surface.Mail,
        _ when p.Tint == TintKey.Metal => p.Slot is PersonSlot.Body or PersonSlot.Over ? Surface.Mail : Surface.Metal,
        _ => p.Tint == TintKey.Leather ? Surface.Leather : Surface.Cloth,
    };

    private static Surface PropSurface(string kind) => kind switch
    {
        "sword" or "knife" or "sickle" or "scythe" or "pickaxe" or "hammer" or "axe" or "coins" => Surface.Metal,
        "stone" or "ore" => Surface.Stone,
        "log" or "firewood" or "crate" or "bucket" or "club" or "bow" or "shield" or "ladle" or "staff" => Surface.Wood,
        "basket" or "bundle" => Surface.Straw,
        "sack" or "banner" or "seedbag" => Surface.Cloth,
        "book" => Surface.Leather,
        _ => Surface.Plain,
    };

    // ----- Body -----

    private static void Body(FineRaster r, FigureRig g, PersonLook person)
    {
        var race = person.Race;
        r.Surface = Surface.Skin;
        r.Tint = person.Tint(TintKey.Skin);
        FigureShapes.Body(r, g, race, head: false, trunk: false);
        if (person.Worn(PersonSlot.Body) is null) Trunk(r, g, 1, 0, Grey);
        Hand(r, g, g.HandL, g.ForearmL, -1);
        Hand(r, g, g.HandR, g.ForearmR, 1);
        Head(r, g, person);
    }

    /// <summary>Half the width of the waist: inside the hanging arms, so a belt does not go round them.</summary>
    private static double WaistSide(FigureRig g) => Math.Min(g.HipSide * 0.96, g.Build.Shoulders * 0.5 - g.UpperArmRadius * 0.75);
    private static double WaistFront(FigureRig g) => g.HipFront * (1 + g.Build.Belly * 0.42);
    private static Vec3 BeltAt(FigureRig g) => g.Waist + g.TorsoUp * (g.HipUp * 0.3);

    /// <summary>Chest, waist and hips in one line, with what of a belly there is.</summary>
    private static void Trunk(FineRaster r, FigureRig g, double inflate, double add, Rgb c)
    {
        r.Ellipsoid(g.Chest, g.Right * (g.ChestSide * inflate + add), g.Forward * (g.ChestFront * inflate + add), g.TorsoUp * (g.ChestUp * 1.02 + add), c);
        var belt = BeltAt(g);
        var down = belt - g.Chest;
        r.Drape(g.Chest, down, down.Length, g.Right, g.Forward, g.ChestSide * 0.985 * inflate + add, WaistSide(g) * inflate + add,
            g.ChestFront * 0.985 * inflate + add, g.HipFront * inflate + add, c, 0);
        r.Ellipsoid(g.Waist - g.TorsoUp * (g.HipUp * 0.2), g.Right * (g.HipSide * inflate + add), g.Forward * (g.HipFront * inflate + add), g.TorsoUp * (g.HipUp * 0.8 + add), c);
        if (g.Build.Belly > 0)
            r.Ellipsoid(g.Waist + g.TorsoUp * (g.TorsoLength * 0.18) + g.Forward * (g.HipFront * 0.25), g.Right * (WaistSide(g) * inflate + add),
                g.Forward * (g.HipFront * (1 + g.Build.Belly * 0.5) * inflate + add), g.TorsoUp * (g.HipUp * 1.1), c);
    }

    /// <summary>A palm along the forearm with a thumb in front and fingers bent round what is held.</summary>
    private static void Hand(FineRaster r, FigureRig g, Vec3 at, Vec3 along, double side)
    {
        var s = g.HandRadius;
        var inward = g.Right * -side;
        r.Capsule(at + along * (s * 0.5), at + along * (s * 1.25) + g.Forward * (s * 0.35), s * 0.72, s * 0.5, Grey);
        r.Capsule(at + g.Forward * (s * 0.55) + inward * (s * 0.2), at + along * (s * 0.8) + g.Forward * (s * 1.0) + inward * (s * 0.3), s * 0.36, s * 0.26, Grey * 0.97);
    }

    private static void Head(FineRaster r, FigureRig g, PersonLook person)
    {
        var race = person.Race;
        var h = g.HeadCentre;
        double hs = g.HeadRadiusSide, hf = g.HeadRadiusFront, hu = g.HeadRadiusUp;
        Vec3 At(double side, double front, double up) => h + g.Right * (side * hs) + g.Forward * (front * hf) + g.Up * (up * hu);
        // The sick are pale, with a red nose and heavy lids.
        var face = person.Face;
        var skin = face == Face.Sick ? new Rgb(0.98, 1.0, 0.93) : Grey;
        if (face == Face.Sick) r.Tint = r.Tint * 0.6 + new Rgb(0.8, 0.82, 0.72) * 0.4;

        r.Ellipsoid(At(0, -0.06, 0.12), g.Right * hs, g.Forward * (hf * 0.98), g.Up * (hu * 0.9), skin);
        // The face narrows to the chin.
        r.Ellipsoid(At(0, 0.14, -0.3), g.Right * (hs * 0.82), g.Forward * (hf * 0.78), g.Up * (hu * 0.66), skin);
        r.Ellipsoid(At(0, 0.5, -0.8), g.Right * (hs * 0.34), g.Forward * (hf * 0.34), g.Up * (hu * 0.2), skin);
        foreach (var side in new[] { -1.0, 1.0 })
            r.Ellipsoid(At(side * 0.46, 0.56, -0.24), g.Right * (hs * 0.32), g.Forward * (hf * 0.32), g.Up * (hu * 0.26), face switch { Face.Sick => skin * 0.94, Face.Glad => new Rgb(1, 0.82, 0.79), _ => new Rgb(0.98, 0.88, 0.86) });

        var nose = race.Nose;
        r.Capsule(At(0, 0.88, 0.14), At(0, 0.98 + 0.08 * nose, -0.16), hs * 0.1 * nose, hs * 0.17 * nose, face == Face.Sick ? new Rgb(1, 0.76, 0.7) : skin);
        // Mouth: a darker line, its corners up or down, and a lower lip.
        r.Surface = Surface.Plain;
        var corner = face switch { Face.Glad => 0.13, Face.Sad => -0.11, Face.Sick => -0.07, _ => 0 };
        var lips = new Rgb(0.5, 0.3, 0.28);
        if (corner == 0) r.Ellipsoid(At(0, 0.86, -0.45), g.Right * (hs * 0.3), g.Forward * (hf * 0.09), g.Up * (hu * 0.045), lips);
        else
            foreach (var side in new[] { -1.0, 1.0 })
            {
                var middle = At(side * 0.13, 0.9, -0.45 - corner * 0.2);
                r.Capsule(At(0, 0.91, -0.45 - corner * 0.3), middle, hs * 0.05, hs * 0.05, lips);
                r.Capsule(middle, At(side * 0.36, 0.8, -0.45 + corner), hs * 0.05, hs * 0.035, lips);
            }
        r.Surface = Surface.Skin;
        r.Ellipsoid(At(0, 0.84, -0.54), g.Right * (hs * 0.22), g.Forward * (hf * 0.1), g.Up * (hu * 0.06), new Rgb(0.92, 0.68, 0.64));

        if (race.Tusks > 0)
        {
            var own = r.Tint;
            r.Tint = Rgb.White;
            FigureShapes.Tusks(r, g, race);
            r.Tint = own;
        }

        foreach (var side in new[] { -1.0, 1.0 })
        {
            // The white, the iris, a lid over them.
            var tint = r.Tint;
            r.Tint = Rgb.White;
            r.Surface = Surface.Eye;
            r.Ellipsoid(At(side * 0.4, 0.8, 0.06), g.Right * (hs * 0.23), g.Forward * (hf * 0.14), g.Up * (hu * 0.13), EyeWhite);
            r.Ellipsoid(At(side * 0.38, 0.9, 0.05), g.Right * (hs * 0.135), g.Forward * (hf * 0.08), g.Up * (hu * 0.125), Iris(person));
            r.Surface = Surface.Skin;
            r.Tint = tint;
            var lid = face == Face.Sick ? 0.05 : face == Face.Sad ? 0.03 : 0;
            r.Capsule(At(side * 0.2, 0.9, 0.17 - lid), At(side * 0.62, 0.72, 0.15 - lid * 1.4), hs * (0.075 + lid), hs * (0.07 + lid), skin * 0.8);
            if (face == Face.Sick) r.Capsule(At(side * 0.24, 0.86, -0.08), At(side * 0.56, 0.74, -0.09), hs * 0.05, hs * 0.045, skin * 0.72);
            // The brow has the colour of the hair.
            r.Surface = Surface.Hair;
            r.Tint = person.Tint(TintKey.Hair) * 0.85;
            var heavy = 0.075 + 0.06 * race.Brow;
            // Grief lifts the inner ends of the brows.
            var (inner, outer) = face switch { Face.Sad => (0.47, 0.25), Face.Sick => (0.43, 0.27), Face.Glad => (0.4, 0.35), _ => (0.37, 0.31) };
            r.Capsule(At(side * 0.18, 0.92, inner), At(side * 0.64, 0.7, outer), hs * heavy, hs * heavy * 0.8, Grey);
            r.Surface = Surface.Skin;
            r.Tint = tint;

            var ear = At(side * 0.96, -0.08, 0);
            switch (race.Ears)
            {
                case "pointed":
                    var dir = (g.Right * (side * 0.55) + g.Up * 0.65 - g.Forward * 0.5).Normalized();
                    r.Capsule(ear, ear + dir * (hu * 0.85), hu * 0.17, hu * 0.03, skin);
                    r.Capsule(ear + g.Forward * (hf * 0.08) + g.Right * (side * hs * 0.06), ear + dir * (hu * 0.5) + g.Forward * (hf * 0.05), hu * 0.08, hu * 0.02, new Rgb(0.8, 0.6, 0.56));
                    break;
                default:
                    var big = race.Ears == "large" ? 1.35 : 1;
                    r.Ellipsoid(ear, g.Right * (hs * 0.12 * big), g.Forward * (hf * 0.18 * big), g.Up * (hu * 0.23 * big), skin);
                    r.Ellipsoid(ear + g.Right * (side * hs * 0.08) + g.Forward * (hf * 0.03), g.Right * (hs * 0.07 * big), g.Forward * (hf * 0.09 * big), g.Up * (hu * 0.13 * big), new Rgb(0.8, 0.6, 0.56));
                    break;
            }
        }
    }

    private static readonly Rgb[] Irises = [Rgb.Parse("#4a2f1c"), Rgb.Parse("#3c5a78"), Rgb.Parse("#4d6638"), Rgb.Parse("#5a4430"), Rgb.Parse("#5b6a72")];

    private static Rgb Iris(PersonLook person) => Irises[Math.Min(Irises.Length - 1, (int)(person.Phase * Irises.Length))];

    // ----- Clothes -----

    private static void Legs(FineRaster r, FigureRig g, PartLook p, Rgb c)
    {
        FigureShapes.Part(r, g, p);
        if (p.Kind != "trousers") return;
        // Leg wraps from the ankle up.
        foreach (var (knee, ankle) in new[] { (g.KneeL, g.AnkleL), (g.KneeR, g.AnkleR) })
            for (var i = 0; i < 4; i++)
            {
                var at = ankle + (knee - ankle) * (0.14 + 0.16 * i);
                var to = (knee - ankle).Normalized() * 0.022 + g.Forward * 0.01;
                r.Capsule(at - to, at + to, g.ShinRadius * (0.98 + 0.05 * i) + 0.008, g.ShinRadius * (1.0 + 0.05 * i) + 0.006, c * (i % 2 == 0 ? 0.86 : 0.78));
            }
    }

    private static void Soles(FineRaster r, FigureRig g, PartLook p, Rgb c)
    {
        var heavy = p.Param("heavy", 1);
        foreach (var (knee, ankle) in new[] { (g.KneeL, g.AnkleL), (g.KneeR, g.AnkleR) })
        {
            var len = g.FootLength * 0.56 * heavy;
            var at = new Vec3(ankle.X, ankle.Y, Math.Max(0.012, ankle.Z - 0.055)) + g.Forward * (len * 0.45);
            r.Ellipsoid(at, g.Forward * (len * 1.05), g.Right * (len * 0.45 * heavy), g.Up * 0.018, c * 0.45);
            if (p.Kind != "boots") { r.Capsule(ankle - g.Up * 0.005, ankle + g.Up * 0.03, g.ShinRadius * 0.95 + 0.012, g.ShinRadius * 0.95 + 0.014, c * 0.85); continue; }
            // The turned-down top.
            var up = ankle + (knee - ankle) * p.Param("height", 0.5);
            r.Drape(up + g.Up * 0.02, ankle - knee, 0.045, g.Right, g.Forward, g.ShinRadius * 1.12 * heavy + 0.014, g.ShinRadius * 1.12 * heavy + 0.017,
                g.ShinRadius * 1.12 * heavy + 0.014, g.ShinRadius * 1.12 * heavy + 0.017, c * 0.75, 0);
        }
    }

    private static void Garment(FineRaster r, FigureRig g, PartLook p, Rgb c, Rgb leather, bool belted)
    {
        var grow = p.Param("loose", 1);
        var (length, flare, sleeves) = FigureShapes.CutOf(p);
        var add = 0.012 * grow;
        var inflate = 1.04 * grow;
        Trunk(r, g, inflate, add, c);
        FigureShapes.Sleeves(r, g, sleeves, c);
        // Shoulders run into the sleeves; cuffs end them.
        foreach (var (shoulder, elbow, hand) in new[] { (g.ShoulderL, g.ElbowL, g.HandL), (g.ShoulderR, g.ElbowR, g.HandR) })
        {
            r.Capsule(g.NeckBase - g.TorsoUp * (g.TorsoLength * 0.1), shoulder, g.UpperArmRadius * 1.25, g.UpperArmRadius * 1.36 + 0.008, c);
            if (sleeves <= 0) continue;
            var (from, end, radius) = sleeves >= 2
                ? (elbow, elbow + (hand - elbow) * 0.85, g.ForearmRadius * 1.1 + 0.014)
                : (shoulder, elbow, g.ForearmRadius * 1.25 + 0.012);
            var back = (from - end).Normalized();
            r.Capsule(end, end + back * 0.03, radius, radius + 0.003, c * 0.6);
        }
        // Collar.
        r.Drape(g.NeckBase + g.TorsoUp * 0.018, -g.TorsoUp, 0.045, g.Right, g.Forward, g.HeadRadiusSide * 0.62, g.HeadRadiusSide * 0.86, g.HeadRadiusSide * 0.62, g.HeadRadiusSide * 0.82, c * 0.62, 0);

        if (length > 0)
        {
            var top = BeltAt(g);
            var len = (top.Z - 0.02) * length;
            var s0 = WaistSide(g) * 1.04 * grow + add;
            var f0 = g.HipFront * 1.06 * grow + add;
            var stride = Math.Abs(Vec3.Dot(g.AnkleL - g.AnkleR, g.Forward));
            var mail = r.Surface == Surface.Mail;
            r.Drape(top, -g.Up, len, g.Right, g.Forward, s0, g.HipSide * 1.04 * grow * flare + add, f0, Math.Max(f0 * flare, stride * 0.5 * length + f0 * 0.6), c,
                mail ? 0.02 : 0.05 + 0.05 * Math.Min(1, length), trim: mail ? 0 : Math.Min(0.12, 0.035 / len));
        }
        if (belted && (p.Param("belt", 0) > 0 || p.Kind == "mail")) Belt(r, g, leather, inflate, add);
    }

    private static void Belt(FineRaster r, FigureRig g, Rgb leather, double inflate, double add)
    {
        var (tint, surface) = (r.Tint, r.Surface);
        r.Tint = leather * 0.8;
        r.Surface = Surface.Leather;
        var at = BeltAt(g);
        var side = WaistSide(g) * inflate + add + 0.012;
        var front = WaistFront(g) * inflate + add + 0.014;
        r.Drape(at + g.TorsoUp * 0.026, -g.TorsoUp, 0.052, g.Right, g.Forward, side, side, front, front, Grey, 0);
        // The loose end hangs from the buckle.
        r.Capsule(at + g.Forward * (front + 0.004) + g.Right * 0.045, at + g.Forward * (front + 0.012) + g.Right * 0.055 - g.Up * 0.14, 0.014, 0.012, Grey);
        r.Tint = Rgb.White;
        r.Surface = Surface.Metal;
        r.Box(at + g.Forward * (front + 0.004), g.Right, 0.028, g.TorsoUp, 0.03, g.Forward, 0.008, Brass);
        r.Tint = leather;
        r.Surface = Surface.Leather;
        // A pouch on the hip.
        r.Ellipsoid(at + g.Right * (side * 0.8) + g.Forward * (front * 0.62) - g.Up * 0.07, g.Right * 0.04, g.Forward * 0.035, g.Up * 0.055, Grey);
        (r.Tint, r.Surface) = (tint, surface);
    }

    /// <summary>How wide the skirt of what is worn under is at this height below the waist.</summary>
    private static (double Side, double Front) SkirtAt(FigureRig g, double share)
    {
        var stride = Math.Abs(Vec3.Dot(g.AnkleL - g.AnkleR, g.Forward));
        return (g.HipSide * (1.12 + 0.42 * share) + 0.03, Math.Max(g.HipFront * (1.14 + 0.42 * share), stride * 0.5 * share) + 0.035);
    }

    private static void Over(FineRaster r, FigureRig g, PartLook p, Rgb c, Rgb leather)
    {
        switch (p.Kind)
        {
            case "apron":
            {
                var top = BeltAt(g);
                var share = p.Param("length", 0.7);
                var (s1, f1) = SkirtAt(g, share);
                var side = WaistSide(g) * 1.1 + 0.02;
                var front = WaistFront(g) * 1.1 + 0.03;
                r.Drape(top, -g.Up, top.Z * share, g.Right, g.Forward, side, s1, front, f1, c, 0.03, arc: 0.45, trim: 0.05);
                if (p.Param("bib", 1) > 0)
                {
                    var from = g.Chest + g.TorsoUp * (g.ChestUp * 0.45);
                    // Over the belly, where there is one.
                    var round = g.HipFront * (1.25 + g.Build.Belly * 0.5) * 1.04 + 0.03;
                    var middle = g.Build.Belly > 0.1 ? g.Waist + g.TorsoUp * (g.TorsoLength * 0.18) : from;
                    var chest = g.ChestFront * 1.1 + 0.03;
                    if (g.Build.Belly > 0.1)
                        r.Drape(from, middle - from, (middle - from).Length, g.Right, g.Forward, g.ChestSide * 1.07 + 0.03, side, chest, Math.Max(chest, round), c, 0, arc: 0.74);
                    r.Drape(middle, top - middle, (top - middle).Length, g.Right, g.Forward, g.Build.Belly > 0.1 ? side : g.ChestSide * 1.07 + 0.03, side,
                        g.Build.Belly > 0.1 ? Math.Max(chest, round) : chest, front, c, 0, arc: 0.74);
                    foreach (var k in new[] { -1.0, 1.0 })
                        r.Capsule(from + g.Forward * (g.ChestFront * 0.98 + 0.02) + g.Right * (k * g.ChestSide * 0.5), g.NeckBase + g.Right * (k * g.HeadRadiusSide * 0.8), 0.018, 0.018, c * 0.8);
                }
                r.Drape(top + g.TorsoUp * 0.018, -g.TorsoUp, 0.036, g.Right, g.Forward, side + 0.008, side + 0.008, front + 0.008, front + 0.008, c * 0.62, 0);
                break;
            }
            case "vest":
                Trunk(r, g, 1.1, 0.025, c);
                r.Capsule(g.Chest + g.Forward * (g.ChestFront * 1.1 + 0.018) + g.TorsoUp * (g.ChestUp * 0.5), g.Waist + g.Forward * (WaistFront(g) * 1.1 + 0.018), 0.012, 0.012, c * 0.45);
                break;
            case "cuirass":
                FigureShapes.Cuirass(r, g, 1.12, c);
                Belt(r, g, leather, 1.2, 0.035);
                break;
            case "tabard":
            {
                Trunk(r, g, 1.08, 0.02, c);
                var top = BeltAt(g);
                var share = p.Param("length", 0.62);
                var (s1, f1) = SkirtAt(g, share * 0.5); // close to the skirt, or the far flap shows as a ribbon
                var len = top.Z * share;
                foreach (var dir in new[] { 1.0, -1.0 })
                    r.Drape(top, -g.Up, len, g.Right, g.Forward * dir, WaistSide(g) * 1.1 + 0.02, s1, WaistFront(g) * 1.1 + 0.02, f1, c, 0.04, arc: 0.4, trim: 0.06);
                Belt(r, g, leather, 1.08, 0.02);
                break;
            }
            case "cloak":
            case "mantle":
            {
                var len = g.NeckBase.Z * p.Param("length", p.Kind == "mantle" ? 0.3 : 0.78);
                var top = g.NeckBase - g.TorsoUp * 0.02;
                var (s1, f1) = SkirtAt(g, p.Kind == "mantle" ? 0.2 : 0.75);
                // Open in front: it hangs round the back and the shoulders.
                var shoulders = g.ChestSide * 1.14 + g.UpperArmRadius * 0.7;
                r.Drape(top - g.TorsoUp * (g.ChestUp * 0.55), -g.Up, len - g.ChestUp * 0.55, g.Right, -g.Forward, shoulders, Math.Max(s1 * 1.12, shoulders * 1.1),
                    g.ChestFront * 1.22 + 0.04, f1 * 1.12, c, 0.09, arc: -0.12, trim: 0.03);
                r.Ellipsoid(top - g.TorsoUp * (g.ChestUp * 0.42), g.Right * shoulders, g.Forward * (g.ChestFront * 1.2 + 0.04), g.TorsoUp * (g.ChestUp * 0.62), c);
                Shoulders(r, g, c);
                if (p.Param("hood", 0) > 0)
                {
                    r.Ellipsoid(g.NeckBase - g.Forward * (g.ChestFront * 0.75 + 0.05) + g.TorsoUp * 0.03, g.Right * (g.HeadRadiusSide * 1.15), g.Forward * 0.09, g.TorsoUp * (g.HeadRadiusUp * 0.55), c);
                    r.Drape(g.NeckBase + g.TorsoUp * 0.05, -g.TorsoUp, 0.09, g.Right, g.Forward, g.HeadRadiusSide * 1.0, g.HeadRadiusSide * 1.35, g.HeadRadiusSide * 1.0, g.HeadRadiusSide * 1.25, c * 0.9, 0.05);
                }
                // A brooch at the throat.
                var (tint, surface) = (r.Tint, r.Surface);
                (r.Tint, r.Surface) = (Rgb.White, Surface.Metal);
                r.Sphere(top - g.TorsoUp * (g.ChestUp * 0.25) + g.Forward * (g.ChestFront * 1.12 + 0.035), 0.024, Brass);
                (r.Tint, r.Surface) = (tint, surface);
                break;
            }
            case "shawl":
                r.Ellipsoid(g.NeckBase - g.TorsoUp * (g.ChestUp * 0.45), g.Right * (g.ChestSide * 1.15 + 0.03), g.Forward * (g.ChestFront * 1.18 + 0.03),
                    g.TorsoUp * (g.ChestUp * 0.6), c);
                Shoulders(r, g, c);
                // Its ends crossed on the chest.
                foreach (var k in new[] { -1.0, 1.0 })
                    r.Capsule(g.NeckBase + g.Right * (k * g.HeadRadiusSide * 0.9) + g.Forward * (g.ChestFront * 0.5), g.Chest - g.TorsoUp * (g.ChestUp * 0.75) + g.Forward * (g.ChestFront * 1.12 + 0.02) - g.Right * (k * 0.05), 0.05, 0.03, c * (k > 0 ? 0.92 : 0.84));
                break;
            default:
                FigureShapes.Part(r, g, p);
                break;
        }
    }

    /// <summary>A cloak or a shawl lies over the shoulders and the tops of the arms.</summary>
    private static void Shoulders(FineRaster r, FigureRig g, Rgb c)
    {
        foreach (var (shoulder, elbow) in new[] { (g.ShoulderL, g.ElbowL), (g.ShoulderR, g.ElbowR) })
        {
            var radius = g.UpperArmRadius * 1.36 + 0.022;
            r.Capsule(g.NeckBase - g.TorsoUp * (g.TorsoLength * 0.1), shoulder, radius, radius, c);
            r.Capsule(shoulder, shoulder + (elbow - shoulder) * 0.4, radius, radius, c);
        }
    }
}
