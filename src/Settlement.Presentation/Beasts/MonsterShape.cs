using Settlement.Core.Geometry;
using Settlement.Presentation.Colour;
using Settlement.Presentation.Iso;
using Settlement.Presentation.People;

namespace Settlement.Presentation.Beasts;

/// <summary>Monsters on two legs that must not be taken for a man or a troll, even from afar (after Д5).</summary>
internal static partial class BeastShapes
{
    /// <summary>One of the unburied dead: gaunt and bent, arms with claws hanging to the shins, long white hair, a torn shroud trailing behind.</summary>
    /// <returns>Its eyes and their radius.</returns>
    public static (Vec3 Left, Vec3 Right, double Radius) Ghoul(FigureRaster r, BeastLook b, BeastPose p, int facing)
    {
        var (forward, up, right) = Axes(facing);
        Vec3 Down(double degrees) => forward * Math.Sin(degrees * Math.PI / 180) - up * Math.Cos(degrees * Math.PI / 180);
        var (h, g) = (b.Height, b.Girth);
        var wide = b.Length * 0.5;
        var stoop = 34 - p.Pitch;
        var spine = Down(180 - stoop);
        var front = Down(90 - stoop);
        var hips = up * (h * (0.47 + p.Bob)) + forward * (h * p.Reach);
        var chest = hips + spine * (h * 0.26);

        // A hollow belly, bare ribs, the knots of the spine.
        r.Capsule(hips, hips + spine * (h * 0.12), g * 0.5, g * 0.42, b.Fur);
        r.Ellipsoid(chest, right * (wide * 0.82), front * (g * 0.72), spine * (h * 0.12), b.Fur);
        for (var i = 0; i < 3; i++)
        {
            var rib = chest + spine * (h * (0.05 - 0.05 * i)) + front * (g * (0.62 - 0.08 * i));
            r.Capsule(rib - right * (wide * 0.5), rib + right * (wide * 0.5), g * 0.09, g * 0.09, b.Belly);
        }
        for (var i = 0; i < 4; i++) r.Sphere(hips + spine * (h * (0.08 + 0.075 * i)) - front * (g * (0.42 + 0.09 * i)), g * 0.13, b.Belly);

        // The shroud: over one shoulder and round the hips, torn into strips of every length, two of them dragged behind.
        r.Capsule(chest + right * (wide * 0.7) + spine * (h * 0.09), hips - right * (wide * 0.35), g * 0.46, g * 0.5, b.Back);
        r.Ellipsoid(hips, right * (wide * 0.72), forward * (g * 0.72), up * (h * 0.06), b.Back);
        for (var i = 0; i < 9; i++)
        {
            var turn = i * Math.Tau / 9;
            var round = right * (Math.Sin(turn) * wide * 0.66) + forward * (Math.Cos(turn) * g * 0.62);
            var length = h * (0.2 + 0.09 * ((i * 5) % 4) / 3.0);
            var sway = forward * (h * 0.0012 * (i % 2 == 0 ? p.Legs[2] : p.Legs[3])) - forward * (h * 0.03);
            r.Capsule(hips + round, hips + round * 1.18 + sway - up * length, g * 0.27, g * 0.1, i % 3 == 0 ? b.Back.Lerp(Rgb.White, 0.18) : b.Back);
        }
        foreach (var side in new[] { -1, 1 })
        {
            var from = hips - forward * (g * 0.6) + right * (side * wide * 0.3) - up * (h * 0.12);
            var end = from * 1 - forward * (h * (0.22 + 0.06 * side));
            r.Capsule(from, end - up * (end.Z - h * 0.03), g * 0.24, g * 0.09, b.Back.Lerp(Rgb.White, 0.1));
        }

        // The head thrust out before the shoulders; long hair falls from the crown.
        var s = h * 0.078;
        var head = chest + spine * (h * 0.13) + forward * (h * 0.085);
        var gaze = Down(80 + p.Head);
        var crown = Down(170 + p.Head);
        r.Capsule(chest + spine * (h * 0.08), head, g * 0.26, g * 0.22, b.Fur);
        r.Ellipsoid(head, gaze * (s * 1.05), right * (s * 0.86), crown * (s * 1.12), b.Fur);
        r.Capsule(head + gaze * (s * 0.35) - crown * (s * 0.7), head + gaze * (s * 0.5) - crown * (s * (1.0 + p.Jaw * 0.45)), s * 0.5, s * 0.36, b.Fur);
        r.Ellipsoid(head + gaze * (s * 0.82) - crown * (s * (0.62 + p.Jaw * 0.15)), gaze * (s * 0.3), right * (s * 0.42), crown * (s * (0.16 + p.Jaw * 0.34)), b.Mouth);
        Vec3 Eye(int side) => head + gaze * (s * 0.94) + right * (side * s * 0.38) + crown * (s * 0.18);
        foreach (var side in new[] { -1, 1 })
        {
            r.Sphere(head + gaze * (s * 0.8) + right * (side * s * 0.38) + crown * (s * 0.18), s * 0.32, b.Mouth);
            r.Sphere(Eye(side), s * 0.21, b.Eyes);
            var fang = head + gaze * (s * 1.06) + right * (side * s * 0.24) - crown * (s * 0.45);
            r.Capsule(fang, fang - crown * (s * 0.5), s * 0.12, s * 0.04, Rgb.White);
        }
        for (var i = 0; i < 5; i++)
        {
            var across = right * ((i - 2) * s * 0.42);
            var top = head + crown * (s * (0.95 - 0.1 * Math.Abs(i - 2))) + across - gaze * (s * 0.3);
            var nape = head - gaze * (s * 1.0) + across * 1.15 - crown * (s * 0.3);
            r.Capsule(top, nape, s * 0.3, s * 0.32, b.Nose);
            r.Capsule(nape, nape - up * (h * (0.13 + 0.03 * (i % 2))) - forward * (h * 0.02), s * 0.32, s * 0.08, b.Nose);
        }

        // Thin shanks, bare feet.
        var leg = h * 0.45;
        for (var i = 0; i < 2; i++)
        {
            var top = hips + right * ((i == 0 ? -1 : 1) * wide * 0.36);
            var knee = top + Down(p.Legs[2 + i] + 14) * (leg * 0.5);
            var foot = knee + Down(p.Legs[2 + i] - 14 - p.Bend[2 + i]) * (leg * 0.5);
            r.Capsule(top, knee, g * 0.27, g * 0.2, b.Fur);
            r.Capsule(knee, foot, g * 0.2, g * 0.14, b.Fur);
            r.Capsule(foot, foot + forward * (h * 0.075), g * 0.14, g * 0.12, b.Fur);
        }

        // Arms as long as the legs, fingers spread into claws.
        var arm = h * 0.5;
        for (var i = 0; i < 2; i++)
        {
            var side = i == 0 ? -1 : 1;
            var top = chest + right * (side * wide * 0.86) + spine * (h * 0.06);
            var elbow = top + (Down(p.Legs[i]) + right * (side * 0.26)).Normalized() * (arm * 0.5);
            var way = Down(p.Legs[i] + p.Bend[i]);
            var hand = elbow + way * (arm * 0.5);
            r.Capsule(top, elbow, g * 0.22, g * 0.16, b.Fur);
            r.Capsule(elbow, hand, g * 0.17, g * 0.14, b.Fur);
            for (var k = -1; k <= 1; k++)
                r.Capsule(hand, hand + (way + right * (k * 0.42) + forward * 0.2).Normalized() * (h * 0.085), g * 0.1, g * 0.035, b.Belly.Lerp(b.Mouth, 0.35));
        }
        return (Eye(-1), Eye(1), s * 0.21);
    }

    /// <summary>
    /// What lies in a marsh: a hump of mud and weed on bent legs, wider than high, no neck, a frog's mouth across the whole
    /// face with the eyes on top of it, knuckles on the ground; bulrushes grow on its back, weeds hang from its arms.
    /// </summary>
    /// <returns>Its eyes and their radius.</returns>
    public static (Vec3 Left, Vec3 Right, double Radius) Lurker(FigureRaster r, BeastLook b, BeastPose p, int facing)
    {
        var (forward, up, right) = Axes(facing);
        Vec3 Down(double degrees) => forward * Math.Sin(degrees * Math.PI / 180) - up * Math.Cos(degrees * Math.PI / 180);
        var (h, g) = (b.Height, b.Girth);
        var wide = b.Length * 0.5;
        var tilt = 52 - p.Pitch;
        var spine = Down(180 - tilt);
        var front = Down(90 - tilt);
        var hips = up * (h * (0.36 + p.Bob)) + forward * (h * p.Reach) - forward * (h * 0.14);
        var chest = hips + spine * (h * 0.3);

        r.Ellipsoid(hips, right * (wide * 0.7), forward * (g * 0.95), up * (h * 0.16), b.Fur);
        r.Ellipsoid(hips + spine * (h * 0.16) + front * (g * 0.3), right * (wide * 0.74), front * (g * 0.85), spine * (h * 0.2), b.Belly);
        r.Ellipsoid(chest, right * wide, front * (g * 1.0), spine * (h * 0.17), b.Fur);
        // The hump: the highest of it, overgrown.
        var hump = chest - front * (g * 0.62) - spine * (h * 0.03);
        r.Ellipsoid(hump, right * (wide * 0.8), front * (g * 0.85), spine * (h * 0.19), b.Back);
        r.Sphere(hump + right * (wide * 0.42) + up * (g * 0.3), g * 0.5, b.Back.Lerp(b.Fur, 0.4));
        r.Sphere(hump - right * (wide * 0.38) + up * (g * 0.42), g * 0.44, b.Back);
        for (var i = 0; i < 5; i++)
        {
            var at = hump + right * (wide * (-0.5 + 0.25 * i)) + up * (g * 0.45) - forward * (g * 0.3 * (i % 2));
            var tip = at + (up + right * (0.12 * (i - 2)) - forward * 0.16).Normalized() * (h * (0.2 + 0.07 * ((i * 2) % 3)));
            r.Capsule(at, tip, h * 0.011, h * 0.008, Reed);
            if (i % 2 == 0) r.Capsule(tip - up * (h * 0.055), tip, h * 0.02, h * 0.02, Bark);
        }

        // The head: a wide flat mouth set right into the chest.
        var s = h * 0.13;
        var head = chest + spine * (h * 0.1) + forward * (g * 0.72);
        var gaze = Down(84 + p.Head);
        var crown = Down(174 + p.Head);
        r.Ellipsoid(head, gaze * (s * 1.05), right * (s * 1.5), crown * (s * 0.72), b.Fur);
        r.Ellipsoid(head - crown * (s * (0.4 + p.Jaw * 0.5)) + gaze * (s * 0.1), gaze * (s * 1.0), right * (s * 1.42), crown * (s * 0.44), b.Belly);
        r.Ellipsoid(head + gaze * (s * 0.55) - crown * (s * (0.2 + p.Jaw * 0.2)), gaze * (s * 0.55), right * (s * 1.22), crown * (s * (0.09 + p.Jaw * 0.38)), b.Mouth);
        Vec3 Eye(int side) => head + gaze * (s * 0.72) + right * (side * s * 0.8) + crown * (s * 0.86);
        foreach (var side in new[] { -1, 1 })
        {
            r.Sphere(head + gaze * (s * 0.4) + right * (side * s * 0.8) + crown * (s * 0.72), s * 0.42, b.Fur);
            r.Sphere(Eye(side), s * 0.27, b.Eyes);
            // Whiskers of weed at the corners of the mouth.
            var corner = head + gaze * (s * 0.6) + right * (side * s * 1.2) - crown * (s * 0.3);
            r.Capsule(corner, corner - up * (h * 0.13) + right * (side * h * 0.02), s * 0.17, s * 0.05, Weed);
        }

        // Legs of a frog: the knees out to the sides.
        var leg = h * 0.36;
        for (var i = 0; i < 2; i++)
        {
            var side = i == 0 ? -1 : 1;
            var top = hips + right * (side * wide * 0.5);
            var knee = top + (Down(p.Legs[2 + i] + 30) + right * (side * 0.5)).Normalized() * (leg * 0.52);
            var foot = knee + (Down(p.Legs[2 + i] - 26 - p.Bend[2 + i]) - right * (side * 0.12)).Normalized() * (leg * 0.5);
            foot += up * Math.Max(0, h * 0.03 - foot.Z);
            r.Capsule(top, knee, g * 0.44, g * 0.3, b.Fur);
            r.Capsule(knee, foot, g * 0.3, g * 0.2, b.Fur);
            foreach (var toe in new[] { -0.6, 0, 0.6 }) r.Capsule(foot, foot + (forward + right * toe).Normalized() * (h * 0.09), g * 0.17, g * 0.1, b.Belly);
        }

        // Arms longer than the body, dragging weeds.
        var arm = h * 0.66;
        for (var i = 0; i < 2; i++)
        {
            var side = i == 0 ? -1 : 1;
            var top = chest + right * (side * wide * 0.92) + spine * (h * 0.02);
            var elbow = top + (Down(p.Legs[i]) + right * (side * 0.42)).Normalized() * (arm * 0.48);
            var way = Down(p.Legs[i] + p.Bend[i]);
            var hand = elbow + way * (arm * 0.5);
            hand += up * Math.Max(0, h * 0.04 - hand.Z);
            r.Sphere(top, g * 0.4, b.Back);
            r.Capsule(top, elbow, g * 0.32, g * 0.22, b.Fur);
            r.Capsule(elbow, hand, g * 0.22, g * 0.27, b.Fur);
            r.Sphere(hand, g * 0.3, b.Fur);
            foreach (var k in new[] { -0.55, 0, 0.55 }) r.Capsule(hand, hand + (way * 0.4 + forward * 0.7 + right * k).Normalized() * (h * 0.1), g * 0.15, g * 0.08, b.Belly);
            for (var k = 0; k < 3; k++)
            {
                var from = top + (elbow - top) * (0.35 + 0.3 * k);
                r.Capsule(from, from - up * (Math.Min(from.Z - h * 0.02, h * (0.15 + 0.03 * (k % 2)))), g * 0.13, g * 0.04, Weed);
            }
        }
        return (Eye(-1), Eye(1), s * 0.27);
    }

    private static readonly Rgb Weed = Rgb.Parse("#4f6a2a"), Reed = Rgb.Parse("#7d8a42");
}
