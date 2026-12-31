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

    /// <summary>Height of beast and rider together, against that of the rider on foot.</summary>
    public const float Taller = 1.32f;
}
