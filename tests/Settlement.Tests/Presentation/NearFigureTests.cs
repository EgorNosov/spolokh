using Settlement.Core.Defs;
using Settlement.Presentation.Beasts;
using Settlement.Presentation.Iso;
using Settlement.Presentation.People;

namespace Settlement.Tests.Presentation;

/// <summary>The large pictures of people and beasts for the near view.</summary>
public class NearFigureTests
{
    private const int Scale = 6; // small: the tests are about shapes, not about grain
    private static readonly PeopleLook People = PeopleLook.LoadFromFile(Path.Combine(TestData.RepoRoot, "data", "visuals", PeopleLook.FileName), TestData.Defs);
    private static readonly BeastLooks Beasts = BeastLooks.LoadFromFile(Path.Combine(TestData.RepoRoot, "data", "visuals", BeastLooks.FileName), TestData.Defs);
    private static readonly IsoProjection Iso = new();

    private static NearFigures Painter() => new(People, Beasts, Iso, Scale, supersample: 1);

    private static PersonLook Someone(string race, int key, Appearance a = Appearance.Masculine) => PersonLooks.For(People, race, a, 777, key);

    [Fact]
    public void EveryPoseOfEveryRaceIsPainted()
    {
        var near = Painter();
        var bad = (from race in People.Races
                   from anim in Enumerable.Range(0, People.AnimationNames.Count)
                   select (race, anim)).AsParallel().Where(p =>
        {
            var sheet = near.Person(Someone(p.race.Id, p.anim), p.anim, null, null, (Facing)(p.anim % 4));
            return sheet.Frames.Count != People.Animation(p.race, People.AnimationNames[p.anim]).FrameCount || sheet.Frames.Any(f => f.IsEmpty);
        }).Select(p => $"{p.race.Id} {People.AnimationNames[p.anim]}").ToList();
        Assert.Empty(bad);
    }

    [Fact]
    public void EveryBeastIsPaintedInEveryPose()
    {
        var near = Painter();
        foreach (var b in Beasts.Beasts)
            for (var a = 0; a < b.Animations.Count; a++)
            {
                var sheet = near.Beast(b, 0, a, a % BeastLooks.Facings);
                Assert.Equal(b.Animations[a].Frames.Count, sheet.Frames.Count);
                Assert.All(sheet.Frames, f => Assert.False(f.IsEmpty));
            }
    }

    [Fact]
    public void ANearFigureStandsWhereTheFarOneDoesAndIsAsTall()
    {
        // Else people would jump when the camera comes near.
        var atlas = PeopleAtlas.Paint(People, Iso, only: ("idle", [Facing.SouthEast]));
        var idle = People.AnimationIndex("idle");
        var layers = new PersonLayer[PersonDrawList.MaxLayers];
        foreach (var race in People.Races)
        {
            var person = Someone(race.Id, 5);
            var near = Painter().Person(person, idle, null, null, Facing.SouthEast).Frames[0];
            var n = PersonDrawList.Build(atlas, People, person, new PersonAction(idle, null, null, false), 0, Facing.SouthEast, layers);
            double farUp = layers[..n].Max(l => l.Rect.AnchorY - l.Offset.Y) / People.SpriteScale, farDown = layers[..n].Max(l => l.Rect.Height - l.Rect.AnchorY + l.Offset.Y) / People.SpriteScale;
            Assert.InRange(near.AnchorY / Scale, farUp * 0.9, farUp * 1.1);
            Assert.InRange((near.Height - near.AnchorY) / Scale, farDown - 0.8, farDown + 0.8);
        }
    }

    [Fact]
    public void TheSamePersonIsPaintedTheSameEachTime()
    {
        var near = Painter();
        var person = Someone("human", 12, Appearance.Feminine);
        var walk = People.AnimationIndex("walk");
        var first = near.Person(person, walk, null, null, Facing.SouthWest);
        near.Person(Someone("human", 13), walk, null, null, Facing.NorthEast); // the canvas is used again
        Assert.Equal(first.Rgba, near.Person(person, walk, null, null, Facing.SouthWest).Rgba);
    }

    [Fact]
    public void ClothesAndHairMakeAnotherPictureHeightDoesNot()
    {
        var person = Someone("human", 12);
        Assert.Equal(NearFigures.IdentityOf(person), NearFigures.IdentityOf(person with { HeightScale = 0.6 }));
        Assert.NotEqual(NearFigures.IdentityOf(person), NearFigures.IdentityOf(PersonLooks.InWinter(People, person)));
        Assert.NotEqual(NearFigures.IdentityOf(person), NearFigures.IdentityOf(PersonLooks.AtAge(People, person, 777, 12, 90)));
    }

    [Fact]
    public void AFaceShowsHowThePersonFeels()
    {
        var near = new NearFigures(People, Beasts, Iso, 12, supersample: 1);
        var person = Someone("human", 12, Appearance.Feminine);
        var idle = People.AnimationIndex("idle");
        var pictures = Enum.GetValues<Face>().Select(f => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(near.Person(person with { Face = f }, idle, null, null, Facing.SouthEast).Rgba))).ToList();
        Assert.Equal(pictures.Count, pictures.Distinct().Count());
        Assert.NotEqual(NearFigures.IdentityOf(person), NearFigures.IdentityOf(person with { Face = Face.Sick }));

        var s = new Settlement.Simulation.Population.Settler(new(1), "Х", "human", default) { Mood = 0.9 };
        Assert.Equal(Face.Glad, Faces.Of(s));
        s.Mood = 0.73;
        Assert.Equal((Face.Calm, Face.Glad), (Faces.Of(s), Faces.Of(s, Face.Glad))); // no flicker at the line
        s.Mood = 0.2;
        Assert.Equal(Face.Sad, Faces.Of(s));
        s.Disease = "chill";
        Assert.Equal(Face.Sick, Faces.Of(s));
    }
}
