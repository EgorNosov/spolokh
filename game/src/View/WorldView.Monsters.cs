using System.Collections.Generic;
using System.Linq;
using Godot;
using Settlement.Core.Geometry;
using Settlement.Game.Bridge;
using Settlement.Presentation.Light;
using Settlement.Simulation.World;

namespace Settlement.Game.View;

/// <summary>What is seen of monsters before they are seen themselves (stage "New troops", Д5).</summary>
public partial class WorldView
{
    private readonly Dictionary<string, SignView> _signs = [];

    /// <summary>Ravens over the unburied and lights over a marsh, by key.</summary>
    public IReadOnlyDictionary<string, SignView> Signs => _signs;

    private void SyncSigns(GameWorld world)
    {
        var wanted = new Dictionary<string, (SignKind Kind, Vec2 At)>();
        foreach (var b in world.Bodies)
            if (b is { Warned: true, Still: false, Carried: false }) wanted["body" + b.Id.Value] = (SignKind.Ravens, b.Position);
        if (world.Omen is { Place: { } omen }) wanted["omen"] = (SignKind.Lights, omen);
        foreach (var j in world.Diplomacy.Journeys)
            if (j.Tracks is { } trodden) wanted["tracks" + j.Faction] = (SignKind.Tracks, trodden);
        foreach (var raid in world.Raids)
            if (world.Defs.Enemy(raid.Enemy).Lair is not null) wanted["lair" + raid.Id] = (SignKind.Lights, raid.Exit);
        // The marsh is heard before anybody has seen what lies in it.
        if (world.Omen is { Place: { } marsh } warned && Sounds is { } heard && world.Defs.Threats.Events.FirstOrDefault(x => x.Id == warned.Event)?.Enemy is { } coming
            && heard.Look.Voice(coming, Settlement.Presentation.Sound.VoiceWhen.Lying) is { } voice)
            heard.Frame.Cues.Add(new Settlement.Presentation.Sound.SoundCue(voice, marsh, 3_000_000));
        if (wanted.Count == 0 && _signs.Count == 0) return;
        foreach (var id in _signs.Keys.Where(id => !wanted.ContainsKey(id)).ToList())
        {
            _signs.Remove(id, out var gone);
            gone!.QueueFree();
        }
        foreach (var (id, (kind, at)) in wanted)
        {
            if (!_signs.TryGetValue(id, out var view)) _enemyLayer.AddChild(_signs[id] = view = new SignView { Name = "Sign_" + id, Kind = kind });
            view.Position = Units.ToScreen(at);
            view.Advance(GameTime);
            if (kind == SignKind.Lights && TorchesEnabled && _atmosphere.Light.Glow > TorchGlow) _torches.Add((at, 6_000_011, LightKind.Watch));
        }
    }
}

public enum SignKind { Lights, Ravens, Tracks }

/// <summary>A few ravens circling over a body, pale lights wandering over a marsh, or the prints of great wolves. They stand still on pause.</summary>
public partial class SignView : Node2D
{
    public SignKind Kind { get; init; }
    private bool Ravens => Kind == SignKind.Ravens;
    private double _time = double.NaN;

    public void Advance(double time)
    {
        if (time == _time || Kind == SignKind.Tracks && !double.IsNaN(_time)) return;
        _time = time;
        QueueRedraw();
    }

    private void DrawPrint(Vector2 at, float m, Color ink)
    {
        // Lying on the ground: half as high as wide. The way they went: along the first axis, down to the right.
        DrawSetTransform(at, Mathf.Atan2(0.5f, 1), new Vector2(1, 0.6f));
        DrawCircle(Vector2.Zero, m * 0.15f, ink, true, -1, true);
        for (var toe = 0; toe < 4; toe++)
        {
            var side = (toe - 1.5f) * 0.55f;
            var tip = new Vector2(Mathf.Cos(side), Mathf.Sin(side)) * m;
            DrawCircle(tip * 0.27f, m * 0.065f, ink, true, -1, true);
            DrawLine(tip * 0.33f, tip * 0.42f, ink, m * 0.03f);
        }
        DrawSetTransform(Vector2.Zero, 0, Vector2.One);
    }

    public override void _Draw()
    {
        var m = Units.ToPixels(1);
        var t = (float)(_time % 10_000);
        if (Kind == SignKind.Tracks)
        {
            // Two of them walked side by side: prints of a pad and four toes with claws, each as long as a hand.
            var ink = new Color(0.16f, 0.12f, 0.08f, 0.78f);
            for (var i = 0; i < 18; i++)
            {
                var (row, step) = (i % 2, i / 2 - 4);
                var ground = new Vec2(step * 1.35 + row * 0.6, Math.Sin(step * 0.45) * 0.5 + row * 1.7 + (step % 2 == 0 ? 0.28 : -0.28));
                DrawPrint(Units.ToScreen(ground), m * 1.7f, ink);
            }
            return;
        }
        for (var i = 0; i < (Ravens ? 4 : 5); i++)
        {
            if (Ravens)
            {
                var turn = t * (0.7f + i * 0.09f) + i * 1.9f;
                var at = new Vector2(Mathf.Cos(turn) * (1.7f + i * 0.35f), Mathf.Sin(turn) * (0.8f + i * 0.15f) - 4.2f - i * 0.45f) * m;
                // The wings beat a while, then the bird glides.
                var wing = Mathf.Sin(t * 9 + i * 2) * (Mathf.Sin(t * 0.8f + i * 1.3f) > 0 ? 0.24f : 0.05f) * m;
                var ahead = (Mathf.Cos(turn + Mathf.Pi / 2) >= 0 ? 1 : -1) * m;
                var ink = new Color(0.08f, 0.08f, 0.1f);
                DrawColoredPolygon([at + new Vector2(-0.24f * ahead, 0.02f * m), at + new Vector2(0, -0.09f * m), at + new Vector2(0.24f * ahead, 0), at + new Vector2(0, 0.09f * m)], ink);
                foreach (var side in new[] { -1, 1 })
                    DrawColoredPolygon([at + new Vector2(-0.1f * ahead, 0), at + new Vector2(0.09f * ahead, 0), at + new Vector2(-0.06f * ahead + side * 0.1f * m, side * 0.42f * m * 0.45f - wing)], ink);
                continue;
            }
            var drift = new Vector2(Mathf.Sin(t * 0.31f + i * 2.4f) * 2.6f, Mathf.Sin(t * 0.23f + i * 1.7f) * 1.3f - 0.7f - 0.25f * Mathf.Sin(t * 1.1f + i)) * m;
            var glow = 0.55f + 0.45f * Mathf.Sin(t * 1.7f + i * 2.1f);
            for (var ring = 4; ring >= 1; ring--) DrawCircle(drift, m * 0.17f * ring, new Color(0.62f, 1f, 0.72f, 0.16f * glow), true, -1, true);
            DrawCircle(drift, m * 0.11f, new Color(0.93f, 1f, 0.9f, 0.5f + 0.5f * glow), true, -1, true);
        }
    }
}
