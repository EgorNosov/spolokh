using Godot;
using Settlement.Core.Geometry;
using Settlement.Game.Bridge;
using Settlement.Presentation.Beasts;
using Settlement.Presentation.People;

namespace Settlement.Game.View;

/// <summary>How a mount stands: its animation, frame and way (eighths of a circle).</summary>
public readonly record struct MountPose(int Anim, int Frame, int Facing);

/// <summary>
/// People in the saddle (stage Д6): the beast first, then the rider over it, who goes up and down with
/// its back. What of the rider the beast hides is left out of the rider's own picture.
/// </summary>
public static class MountSprites
{
    /// <summary>Beasts turn by eighths of a circle, people by quarters.</summary>
    public static int FacingOf(Facing rider) => (int)rider * 2;

    /// <summary>The beast's pose: it walks and runs by the way covered, strikes when its rider does.</summary>
    public static MountPose Pose(BeastFigure mount, string action, bool moving, double walked, double time, int strikeFrame, Facing facing)
    {
        var index = Math.Max(0, mount.Look.AnimationIndex(action));
        var steps = mount.Look.Animations[index];
        var frame = action == "strike" ? Math.Min(strikeFrame, steps.Frames.Count - 1) : PersonAnimator.Frame(steps.Frames.Count, steps.Stride, steps.Fps, moving, walked, time, mount.Phase);
        return new(index, frame, FacingOf(facing));
    }

    /// <summary>Where the rider's picture is put: the foot of both, moved with the beast's back.</summary>
    public static Vector2 RiderAt(Vector2 foot, BeastFigure mount, MountPose pose, Facing facing)
    {
        var (forward, up) = BeastLooks.Saddle(mount.Look, mount.Look.Animations[pose.Anim].Frames[pose.Frame]);
        var scale = BeastSprites.ScaleOf(mount);
        var yaw = (int)facing * Math.PI / 2;
        return foot + Units.ToScreen(new Vec2(Math.Cos(yaw), Math.Sin(yaw)) * (forward * scale), up * scale);
    }

    /// <summary>Two full sacks tied together over the beast's back, behind the saddle.</summary>
    public static void DrawLoot(CanvasItem item, BeastFigure mount, MountPose pose, Facing facing)
    {
        var look = mount.Look;
        var (forward, up) = BeastLooks.Saddle(look, look.Animations[pose.Anim].Frames[pose.Frame]);
        var scale = BeastSprites.ScaleOf(mount);
        var yaw = (int)facing * Math.PI / 2;
        var (along, across) = (new Vec2(Math.Cos(yaw), Math.Sin(yaw)), new Vec2(-Math.Sin(yaw), Math.Cos(yaw)));
        Vector2 At(double ahead, double side, double height) => Units.ToScreen(along * ((forward + ahead) * scale) + across * (side * scale), (up + height) * scale);
        var (back, girth) = (look.Height * 0.93, look.Girth);
        var m = Units.ToPixels(scale);
        // The far one first.
        var near = At(0, 1, 0).Y > At(0, -1, 0).Y ? 1 : -1;
        foreach (var side in new[] { -near, near })
        {
            var at = At(-look.Length * 0.36, side * girth * 0.95, back - 0.22);
            var tie = At(-look.Length * 0.36, side * girth * 0.3, back + 0.06);
            item.DrawLine(tie, at, new Color(0.35f, 0.26f, 0.16f), m * 0.05f);
            foreach (var (size, colour, lift) in new[] { (1.12f, new Color(0.33f, 0.25f, 0.15f), 0f), (1f, new Color(0.66f, 0.53f, 0.34f), 0f), (0.72f, new Color(0.76f, 0.63f, 0.43f), 0.05f), (0.4f, new Color(0.85f, 0.74f, 0.55f), 0.09f) })
            {
                item.DrawSetTransform(at + new Vector2(-lift * 0.6f, -lift) * m, 0, new Vector2(0.8f, 1));
                item.DrawCircle(Vector2.Zero, m * 0.24f * size, colour, true, -1, true);
            }
            item.DrawSetTransform(Vector2.Zero, 0, Vector2.One);
        }
    }

    /// <summary>Height of beast and rider together, against that of the rider on foot.</summary>
    public const float Taller = 1.32f;
}
