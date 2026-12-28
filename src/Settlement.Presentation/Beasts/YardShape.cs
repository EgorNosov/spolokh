using Settlement.Core.Geometry;
using Settlement.Presentation.Colour;
using Settlement.Presentation.Flora;
using Settlement.Presentation.Iso;
using Settlement.Presentation.People;

namespace Settlement.Presentation.Beasts;

/// <summary>Animals of the yards (stage С5, Х5). Dogs are drawn as <see cref="Quadruped"/>, with their tails up.</summary>
internal static partial class BeastShapes
{
    /// <summary>A pig: a long barrel low above the ground, no neck to speak of, a flat snout, hanging ears and a curl of a tail. A boar has bristles and tusks.</summary>
    /// <returns>Its eyes and their radius.</returns>
    public static (Vec3 Left, Vec3 Right, double Radius) Pig(FigureRaster r, BeastLook b, BeastPose p, int facing, bool male)
    {
        var (forward, up, right) = Axes(facing);
        Vec3 Sagittal(double degrees) => forward * Math.Cos(degrees * Math.PI / 180) + up * Math.Sin(degrees * Math.PI / 180);
        Vec3 Down(double degrees) => forward * Math.Sin(degrees * Math.PI / 180) - up * Math.Cos(degrees * Math.PI / 180);
        var (h, g) = (b.Height, b.Girth);
        var middle = up * (h * (0.62 + p.Bob));
        var shoulders = middle + forward * (b.Length * 0.5);
        var hips = middle - forward * (b.Length * 0.5) + up * (g * 0.08);
        r.Capsule(hips, middle - up * (g * 0.08), g * 0.96, g * 1.04, b.Fur);
        r.Capsule(middle - up * (g * 0.08), shoulders, g * 1.04, g * 0.94, b.Fur);
        r.Capsule(hips + up * (g * 0.4), shoulders + up * (g * 0.42), g * 0.62, g * 0.62, b.Back);
        r.Ellipsoid(middle - up * (g * 0.5), forward * (b.Length * 0.45), right * (g * 0.7), up * (g * 0.6), b.Belly);
        if (male) r.Capsule(hips + up * (g * 0.95), shoulders + up * (g * 0.98), g * 0.1, g * 0.15, b.Back.Lerp(b.Eyes, r.Fine ? 0.2 : 0.45));
        var root = hips - forward * (g * 0.95) + up * (g * 0.4);
        r.Capsule(root, root - forward * (g * 0.22) + right * (g * 0.2), g * 0.1, g * 0.08, b.Nose);
        r.Capsule(root - forward * (g * 0.22) + right * (g * 0.2), root - forward * (g * 0.2) + up * (g * 0.32), g * 0.08, g * 0.05, b.Nose);

        var s = h * 0.2;
        var skull = shoulders + forward * (g * 0.95) + up * (g * 0.15 + h * 0.004 * p.Head);
        var gaze = Sagittal(-24 + p.Head);
        var crown = Sagittal(66 + p.Head);
        r.Capsule(shoulders + forward * (g * 0.3), skull, g * 0.82, s * 1.05, b.Fur);
        r.Capsule(skull, skull + gaze * (s * 1.5), s, s * 0.6, b.Fur);
        r.Capsule(skull + gaze * (s * 1.7), skull + gaze * (s * 2.1), s * 0.5, s * 0.5, b.Nose);
        Vec3 Eye(int side) => skull + gaze * (s * 0.7) + right * (side * s * 0.72) + crown * (s * 0.42);
        foreach (var side in new[] { -1, 1 })
        {
            r.Sphere(Eye(side), s * 0.16, b.Eyes);
            var ear = skull + right * (side * s * 0.62) + crown * (s * 0.8);
            r.Capsule(ear, ear + gaze * (s * 0.75) + right * (side * s * 0.35) - crown * (s * 0.15), s * 0.42, s * 0.16, b.Back);
            if (male) r.Capsule(skull + gaze * (s * 1.5) + right * (side * s * 0.45) - crown * (s * 0.3), skull + gaze * (s * 1.6) + right * (side * s * 0.62) + crown * (s * 0.3), s * 0.13, s * 0.06, b.Mouth);
        }
        var leg = h * 0.62 - g * 0.5 - h * 0.03;
        for (var i = 0; i < 4; i++)
        {
            var top = (i < 2 ? shoulders : hips) + right * ((i % 2 == 0 ? -1 : 1) * g * 0.55) - up * (g * 0.5);
            var knee = top + Down(p.Legs[i]) * (leg * 0.5);
            var hoof = knee + Down(p.Legs[i] - p.Bend[i]) * (leg * 0.5);
            knee += up * Math.Max(0, h * 0.06 - knee.Z);
            hoof += up * Math.Max(0, h * 0.04 - hoof.Z);
            r.Capsule(top, knee, g * 0.42, g * 0.26, b.Fur);
            r.Capsule(knee, hoof, g * 0.26, g * 0.2, b.Back);
        }
        return (Eye(-1), Eye(1), s * 0.16);
    }

    /// <summary>A hen: a round body with a tail cocked up, a small head on a short neck, two thin legs. A cock stands taller, with sickle feathers and a big comb.</summary>
    public static (Vec3 Left, Vec3 Right, double Radius) Hen(FigureRaster r, BeastLook b, BeastPose p, int facing, bool male)
    {
        var (forward, up, right) = Axes(facing);
        Vec3 Sagittal(double degrees) => forward * Math.Cos(degrees * Math.PI / 180) + up * Math.Sin(degrees * Math.PI / 180);
        Vec3 Down(double degrees) => forward * Math.Sin(degrees * Math.PI / 180) - up * Math.Cos(degrees * Math.PI / 180);
        var (h, g, l) = (b.Height, b.Girth, b.Length);
        var axis = Sagittal(p.Pitch + (male ? 16 : 6));
        var over = Sagittal(p.Pitch + (male ? 106 : 96));
        var middle = up * (h * (0.5 + p.Bob + (male ? 0.05 : 0)));
        r.Ellipsoid(middle, axis * (l * 0.62), right * (g * 0.92), over * g, b.Fur);
        r.Ellipsoid(middle + axis * (l * 0.22) - over * (g * 0.2), axis * (l * 0.36), right * (g * 0.74), over * (g * 0.8), b.Belly);
        foreach (var side in new[] { -1, 1 }) r.Ellipsoid(middle - axis * (l * 0.08) + right * (side * g * 0.72) + over * (g * 0.12), axis * (l * 0.42), right * (g * 0.24), over * (g * 0.56), b.Back);
        var rump = middle - axis * (l * 0.45) + over * (g * 0.3);
        for (var i = -1; i <= 1; i++)
        {
            var tip = rump - axis * (l * 0.34) + over * (g * (male ? 1.5 : 0.85)) + right * (i * g * 0.3);
            r.Capsule(rump, tip, g * 0.36, g * 0.16, b.Back);
            if (male) r.Capsule(tip, tip - axis * (l * 0.3) - over * (g * 0.7), g * 0.15, g * 0.05, b.Eyes);
        }
        var neck = middle + axis * (l * 0.42) + over * (g * 0.35);
        var head = neck + Sagittal(68 + p.Head) * (h * (male ? 0.33 : 0.27)) + forward * (h * p.Reach);
        r.Capsule(neck, head, g * 0.5, g * 0.34, male ? b.Belly : b.Fur);
        var s = g * 0.4;
        var gaze = Sagittal(p.Head * 0.75);
        var crown = Sagittal(90 + p.Head * 0.75);
        r.Sphere(head, s, b.Fur);
        r.Capsule(head + gaze * (s * 0.8), head + gaze * (s * 1.9) - crown * (s * 0.15), s * 0.4, s * 0.1, b.Mouth);
        r.Capsule(head + crown * (s * 0.95) + gaze * (s * 0.5), head + crown * (s * (male ? 1.35 : 1.05)) - gaze * (s * 0.6), s * (male ? 0.5 : 0.26), s * (male ? 0.34 : 0.16), b.Nose);
        r.Sphere(head + gaze * (s * 0.85) - crown * (s * 0.75), s * (male ? 0.42 : 0.26), b.Nose);
        Vec3 Eye(int side) => head + gaze * (s * 0.45) + right * (side * s * 0.8) + crown * (s * 0.25);
        foreach (var side in new[] { -1, 1 }) r.Sphere(Eye(side), s * 0.22, b.Eyes);
        var leg = h * 0.5 - g * 0.8;
        for (var i = 0; i < 2; i++)
        {
            var top = middle + right * ((i == 0 ? -1 : 1) * g * 0.42) - up * (g * 0.7);
            var knee = top + Down(p.Legs[i]) * (leg * 0.5);
            var foot = knee + Down(p.Legs[i] - p.Bend[i]) * (leg * 0.5);
            knee += up * Math.Max(0, h * 0.04 - knee.Z);
            foot += up * Math.Max(0, h * 0.03 - foot.Z);
            r.Capsule(top, knee, g * 0.26, g * 0.12, b.Fur);
            r.Capsule(knee, foot, g * 0.11, g * 0.1, b.Mouth);
            r.Capsule(foot - forward * (g * 0.1), foot + forward * (g * 0.4), g * 0.09, g * 0.07, b.Mouth);
        }
        return (Eye(-1), Eye(1), s * 0.22);
    }

    private static (Vec3 Forward, Vec3 Up, Vec3 Right) Axes(int facing)
    {
        var yaw = facing * Math.PI / 4;
        var forward = new Vec3(Math.Cos(yaw), Math.Sin(yaw), 0);
        var up = new Vec3(0, 0, 1);
        return (forward, up, Vec3.Cross(forward, up).Normalized());
    }
}
