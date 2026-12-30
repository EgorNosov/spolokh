using Settlement.Core.Geometry;
using Settlement.Presentation.Iso;

namespace Settlement.Presentation.People;

/// <summary>A weapon with a name gleams now and then (stage С7, К5): where on the figure and how brightly.</summary>
public static class WeaponGleam
{
    /// <summary>Game seconds between two gleams and how long one lasts.</summary>
    public const double Every = 3.2, Lasts = 0.55;

    /// <summary>The tip of the weapon in projected pixels from the foot, at life size; null while it is not in the hand.</summary>
    public static Vec2? At(PeopleLook look, PersonLook person, PersonAction action, int frame, Facing facing, IsoProjection iso)
    {
        if (person.Weapon is not { Gilt: true } weapon || action.Tool is not null || action.Cargo is not null || action.Anim < 0) return null;
        var name = look.AnimationNames[action.Anim];
        if (!PeopleAtlas.GearAnimations(look).Contains(name)) return null;
        var frames = look.Animation(person.Race, name).Frames;
        return iso.Project(FigureShapes.TipOf(new FigureRig(person.Race.Build(person.Appearance), frames[frame % frames.Count], facing), weapon));
    }

    /// <summary>0..1; everybody at a moment of their own.</summary>
    public static double Brightness(double gameSeconds, long key)
    {
        var t = (gameSeconds + key * 0.77) % Every / Lasts;
        return t >= 1 ? 0 : Math.Sin(t * Math.PI);
    }
}
