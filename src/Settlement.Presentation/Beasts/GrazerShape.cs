using Settlement.Core.Geometry;
using Settlement.Presentation.Colour;
using Settlement.Presentation.Flora;
using Settlement.Presentation.Iso;
using Settlement.Presentation.People;

namespace Settlement.Presentation.Beasts;

internal static partial class BeastShapes
{
    /// <summary>A cow or a sheep: a barrel of a trunk on short legs. A cow has patches, horns, an udder and a tufted tail; a sheep a fleece, a dark face and, if a ram, curled horns.</summary>
    /// <returns>Its eyes and their radius.</returns>
    public static (Vec3 Left, Vec3 Right, double Radius) Grazer(FigureRaster r, BeastLook b, BeastPose p, int facing, bool male)
    {
        static double Rad(double degrees) => degrees * Math.PI / 180;
        var yaw = facing * Math.PI / 4;
        var forward = new Vec3(Math.Cos(yaw), Math.Sin(yaw), 0);
        var up = new Vec3(0, 0, 1);
        var right = Vec3.Cross(forward, up).Normalized();
        Vec3 Sagittal(double degrees) => forward * Math.Cos(Rad(degrees)) + up * Math.Sin(Rad(degrees));
        Vec3 Down(double degrees) => forward * Math.Sin(Rad(degrees)) - up * Math.Cos(Rad(degrees));

        var sheep = b.Shape == BeastShape.Sheep;
        var h = b.Height;
        var g = b.Girth;
        var middle = up * (h * (0.74 + p.Bob));
        var shoulders = middle + forward * (b.Length * 0.5) + up * (male ? g * 0.12 : 0);
        var hips = middle - forward * (b.Length * 0.5) + up * (g * 0.06);

        if (sheep)
        {
            // Fleece: lumps along the trunk.
            r.Capsule(hips, shoulders, g * 0.95, g * 0.95, b.Fur);
            for (var i = 0; i < 4; i++)
            {
                var at = hips + (shoulders - hips) * (i / 3.0);
                r.Sphere(at + up * (g * 0.42), g * 0.68, b.Back);
                foreach (var side in new[] { -1, 1 }) r.Sphere(at + right * (side * g * 0.48) + up * (g * (i % 2 == 0 ? 0.05 : -0.12)), g * 0.62, i % 2 == 0 ? b.Fur : b.Back);
            }
            r.Sphere(hips - forward * (g * 0.85) - up * (g * 0.1), g * 0.24, b.Fur);
        }
        else
        {
            // Trunk: square hips, a hanging belly, a straight back; big pale patches.
            r.Capsule(hips, middle - up * (g * 0.1), g * 0.92, g * 1.02, b.Fur);
            r.Capsule(middle - up * (g * 0.1), shoulders, g * 1.02, g * 0.92, b.Fur);
            r.Capsule(hips + up * (g * 0.42), shoulders + up * (g * 0.42), g * 0.6, g * 0.6, b.Back);
            r.Ellipsoid(middle - up * (g * 0.45), forward * (b.Length * 0.42), right * (g * 0.72), up * (g * 0.68), b.Belly);
            if (!r.Fine) // from close by the patches are in the hide itself (FineRaster.Patches)
            foreach (var side in new[] { -1, 1 })
                r.Ellipsoid(middle + forward * (side * b.Length * 0.17) + right * (side * g * 0.5) + up * (g * 0.1), forward * (g * 0.62), right * (g * 0.56), up * (g * 0.6), b.Belly);
            if (!male)
            {
                r.Ellipsoid(hips + forward * (g * 0.45) - up * (g * 0.95), forward * (g * 0.42), right * (g * 0.4), up * (g * 0.34), b.Nose);
            }
            // Tail with a tuft.
            var root = hips - forward * (g * 0.88) + up * (g * 0.35);
            var swing = (forward * -Math.Sin(Rad(6 + Math.Abs(p.Tail) * 0.4)) - up + right * Math.Sin(Rad(p.Tail))).Normalized();
            r.Capsule(root, root + swing * (h * 0.36), g * 0.12, g * 0.08, b.Back);
            r.Capsule(root + swing * (h * 0.36), root + swing * (h * 0.46), g * 0.14, g * 0.1, b.Eyes);
        }

        // Neck and head: "head" turns the neck about the shoulders, the face hangs from it.
        var lift = (sheep ? 42 : 12) + p.Head;
        var skull = shoulders + forward * (g * 0.55) + up * (g * 0.2) + Sagittal(lift) * (h * (sheep ? 0.32 : 0.4));
        r.Capsule(shoulders + up * (g * 0.1), skull, g * (male ? 0.92 : 0.8), g * (sheep ? 0.46 : 0.42), sheep ? b.Fur : male ? b.Back : b.Fur);
        var s = h * (sheep ? 0.155 : 0.145);
        var look = Math.Max(-78, -28 + p.Head * 0.55);
        var gaze = Sagittal(look);
        var crown = Sagittal(look + 90);
        var face = sheep ? b.Belly : b.Fur;
        r.Capsule(skull, skull + gaze * (s * 1.9), s * 0.95, s * 0.6, face);
        if (sheep) r.Sphere(skull + crown * (s * 0.55) - gaze * (s * 0.2), s * 0.8, b.Back);
        r.Lift = 0.02;
        if (!sheep) r.Capsule(skull + crown * (s * 0.62) + gaze * (s * 0.2), skull + gaze * (s * 1.7) + crown * (s * 0.35), s * 0.36, s * 0.34, b.Belly);
        r.Lift = 0;
        r.Ellipsoid(skull + gaze * (s * 2.25), gaze * (s * 0.45), right * (s * 0.62), crown * (s * 0.55), b.Nose);
        Vec3 Eye(int side) => skull + gaze * (s * 0.55) + right * (side * s * 0.84) + crown * (s * 0.3);
        foreach (var side in new[] { -1, 1 })
        {
            r.Sphere(Eye(side), s * 0.2, b.Eyes);
            var ear = skull + right * (side * s * 0.8) - gaze * (s * 0.15) + crown * (s * 0.1);
            r.Capsule(ear, ear + right * (side * s * 0.95) - crown * (s * 0.15), s * 0.3, s * 0.18, face);
            var horn = skull + right * (side * s * 0.5) + crown * (s * 0.75) - gaze * (s * 0.2);
            if (!sheep)
            {
                var bow = horn + right * (side * s * (male ? 1.2 : 0.85)) + crown * (s * 0.35);
                r.Capsule(horn, bow, s * (male ? 0.32 : 0.22), s * (male ? 0.24 : 0.17), b.Mouth);
                r.Capsule(bow, bow + crown * (s * (male ? 0.95 : 0.7)) + gaze * (s * 0.25), s * (male ? 0.24 : 0.17), s * 0.07, b.Mouth);
            }
            else if (male)
            {
                // A curl: back, down and forward again beside the cheek.
                var back = horn + right * (side * s * 0.55) - gaze * (s * 0.8);
                var under = back + right * (side * s * 0.25) - crown * (s * 1.1) + gaze * (s * 0.35);
                r.Capsule(horn, back, s * 0.38, s * 0.36, b.Mouth);
                r.Capsule(back, under, s * 0.36, s * 0.26, b.Mouth);
                r.Capsule(under, under + gaze * (s * 0.95) + right * (side * s * 0.15), s * 0.26, s * 0.1, b.Mouth);
            }
        }

        // Legs: angles from straight down, forward positive; the lower part folds back.
        var leg = h * 0.74 - g * 0.45 - h * 0.03;
        for (var i = 0; i < 4; i++)
        {
            var top = (i < 2 ? shoulders : hips) + right * ((i % 2 == 0 ? -1 : 1) * g * 0.55) - up * (g * 0.45);
            var knee = top + Down(p.Legs[i]) * (leg * 0.5);
            var hoof = knee + Down(p.Legs[i] - p.Bend[i]) * (leg * 0.5);
            // Lying down nothing goes into the ground.
            knee += up * Math.Max(0, h * 0.05 - knee.Z);
            hoof += up * Math.Max(0, h * 0.03 - hoof.Z);
            var skin = sheep ? b.Belly : b.Fur;
            r.Capsule(top, knee, g * (i < 2 ? 0.36 : 0.42), g * 0.22, skin);
            r.Capsule(knee, hoof, g * 0.22, g * 0.18, b.Belly);
            r.Capsule(hoof - up * (h * 0.01), hoof + forward * (h * 0.02), g * 0.22, g * 0.2, b.Eyes);
        }
        return (Eye(-1), Eye(1), s * 0.2);
    }
}
