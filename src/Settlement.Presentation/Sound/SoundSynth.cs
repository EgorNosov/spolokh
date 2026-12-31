namespace Settlement.Presentation.Sound;

/// <summary>
/// The sounds the game makes itself (stage Z1): wind and rain from filtered noise, a bell from the
/// partials a cast bell has, a quiet pluck for news, a cock from a rough voice through a beak. Always the same samples: the
/// dice start from a fixed number. Lasting sounds end where they begin, so they loop without a click.
/// </summary>
public static class SoundSynth
{
    public const int Rate = 22050;
    public static readonly IReadOnlyList<string> Names = ["wind", "rain", "bell", "chime", "rooster", "cowbell", "song", "creak", "bark", "splash", "cough", "sneeze", "horn", "bubbles", "knock", "howl"];

    /// <summary>Mono samples −1..1.</summary>
    public static float[] Make(string name) => name switch
    {
        "wind" => Wind(),
        "rain" => Rain(),
        "bell" => Bell(),
        "chime" => Chime(),
        "horn" => Horn(),
        "rooster" => Rooster(),
        "cowbell" => Cowbell(),
        "song" => Song(),
        "creak" => Creak(),
        "bark" => Bark(),
        "splash" => Splash(),
        "cough" => Cough(),
        "sneeze" => Sneeze(),
        "bubbles" => Bubbles(),
        "knock" => Knock(),
        "howl" => Howl(),
        _ => throw new ArgumentOutOfRangeException(nameof(name), name, "no such synth"),
    };

    /// <summary>16-bit little-endian samples, as the player takes them.</summary>
    public static byte[] ToPcm(float[] samples)
    {
        var bytes = new byte[samples.Length * 2];
        for (var i = 0; i < samples.Length; i++)
        {
            var v = (short)Math.Round(Math.Clamp(samples[i], -1f, 1f) * short.MaxValue);
            bytes[2 * i] = (byte)v;
            bytes[2 * i + 1] = (byte)(v >> 8);
        }
        return bytes;
    }

    private static float[] Wind()
    {
        const double seconds = 12;
        return Loop(seconds, (n, extra) =>
        {
            var dice = new Dice(11);
            var x = new double[n + extra];
            var (body, howl) = (new Resonator(), new Resonator());
            var low = 0.0;
            for (var i = 0; i < x.Length; i++)
            {
                var turn = Math.Tau * i / n; // whole turns in the loop
                var gust = 0.62 + 0.24 * Math.Sin(turn + 0.6) + 0.14 * Math.Sin(3 * turn + 2);
                var noise = dice.Next();
                low += 0.035 * (noise - low);
                x[i] = 2.2 * low * (0.6 + 0.4 * gust)
                    + 0.55 * gust * body.Pass(noise, 300 + 130 * Math.Sin(2 * turn + 1), 1.4)
                    + 0.16 * gust * gust * howl.Pass(noise, 640 + 170 * Math.Sin(turn) + 60 * Math.Sin(5 * turn), 7);
            }
            return x;
        }, 0.5);
    }

    private static float[] Rain()
    {
        const double seconds = 7;
        return Loop(seconds, (n, extra) =>
        {
            var dice = new Dice(23);
            var x = new double[n + extra];
            double low = 0, soft = 0;
            for (var i = 0; i < x.Length; i++)
            {
                var noise = dice.Next();
                low += 0.12 * (noise - low);         // what is below the hiss goes
                soft += 0.55 * (noise - low - soft); // and the sharpest of it
                x[i] = 0.32 * soft;
            }
            // Single drops near by: short falling pips.
            for (var d = 0; d < seconds * 38; d++)
            {
                var at = (int)(dice.Unit() * n);
                var pitch = 900 + 2600 * dice.Unit();
                var loud = 0.05 + 0.2 * Math.Pow(dice.Unit(), 3);
                var length = (int)(Rate * (0.008 + 0.02 * dice.Unit()));
                for (var i = 0; i < length && at + i < x.Length; i++)
                    x[at + i] += loud * Math.Sin(Math.Tau * pitch * (1 - 0.3 * i / length) * i / Rate) * Math.Exp(-5.0 * i / length);
            }
            return x;
        }, 0.5);
    }

    private static float[] Bell()
    {
        // Hum, prime, tierce, quint, nominal and the ones above: (share of the nominal, loudness, seconds of ringing).
        (double Ratio, double Loud, double Ring)[] partials =
            [(0.25, 0.5, 2.6), (0.5, 0.7, 1.9), (0.6, 0.75, 1.5), (0.75, 0.35, 1.1), (1, 1, 1.0), (1.26, 0.35, 0.6), (1.5, 0.5, 0.55), (2, 0.45, 0.4), (2.67, 0.3, 0.25), (3.4, 0.2, 0.15)];
        const double nominal = 1180;
        var x = new double[(int)(Rate * 4.0)];
        foreach (var (ratio, loud, ring) in partials)
            for (var i = 0; i < x.Length; i++)
            {
                var t = (double)i / Rate;
                // Two close tones beat, as no bell is perfectly round.
                x[i] += loud * Math.Exp(-t / ring) * (Math.Sin(Math.Tau * nominal * ratio * t) + 0.5 * Math.Sin(Math.Tau * (nominal * ratio + 0.9 + ratio) * t));
            }
        var dice = new Dice(5);
        for (var i = 0; i < Rate / 60; i++) x[i] += 1.2 * dice.Next() * Math.Exp(-i / (Rate * 0.004)); // the clapper
        return Finish(x, 0.85);
    }

    /// <summary>A war horn of an ox: two notes, the second a fifth higher and long, brighter the harder it is blown.</summary>
    private static float[] Horn()
    {
        var x = new double[(int)(Rate * 3.4)];
        var dice = new Dice(53);
        var (phase, breath) = (0.0, 0.0);
        foreach (var (from, length, tone, loud) in new[] { (0.0, 0.75, 146.8, 0.8), (0.8, 2.3, 220.0, 1.0) })
            for (var i = 0; i < (int)(length * Rate); i++)
            {
                var t = (double)i / Rate;
                var blow = Math.Min(1, t / 0.09) * Math.Min(1, (length - t) / (length > 1 ? 0.7 : 0.12)); // the lips catch, the breath runs out
                // The note is caught from below and trembles as it is held.
                var hertz = tone * (1 - 0.06 * Math.Exp(-t / 0.05)) * (1 + 0.005 * Math.Min(1, t) * Math.Sin(Math.Tau * 5.1 * t));
                phase += hertz / Rate;
                var sum = 0.0;
                for (var k = 1; k <= 9; k++) sum += Math.Sin(Math.Tau * k * phase) * Math.Pow(blow, 0.6 * k) / (k * (k > 3 ? 1.5 : 1));
                breath += 0.25 * (dice.Next() - breath);
                x[(int)(from * Rate) + i] += loud * (blow * sum * 0.7 + 0.12 * blow * breath);
            }
        return Finish(x, 0.85);
    }

    /// <summary>A bell of beaten sheet iron: two dull strokes, soon gone.</summary>
    private static float[] Cowbell()
    {
        (double Tone, double Loud, double Ring)[] partials = [(612, 1, 0.16), (871, 0.7, 0.12), (1430, 0.35, 0.07), (2050, 0.2, 0.04), (305, 0.35, 0.1)];
        var x = new double[(int)(Rate * 0.75)];
        var dice = new Dice(41);
        foreach (var (at, hit) in new[] { (0.0, 1.0), (0.21, 0.6) })
        {
            var start = (int)(at * Rate);
            for (var i = 0; start + i < x.Length; i++)
            {
                var t = (double)i / Rate;
                foreach (var (tone, loud, ring) in partials) x[start + i] += hit * loud * Math.Exp(-t / ring) * Math.Sin(Math.Tau * tone * t);
                if (i < Rate / 120) x[start + i] += 0.5 * hit * dice.Next() * Math.Exp(-i / (Rate * 0.002));
            }
        }
        return Finish(x, 0.6);
    }

    /// <summary>A wooden axle in dry hubs: at every turn of the wheels it sticks and slips, a groan that climbs and a shorter answer, over the rumble of the rims.</summary>
    private static float[] Creak()
    {
        const double turn = 2.1;
        const int turns = 3;
        return Loop(turn * turns, (n, extra) =>
        {
            var dice = new Dice(53);
            var x = new double[n + extra];
            var (wood, box, rim) = (new Resonator(), new Resonator(), new Resonator());
            var phase = 0.0;
            for (var i = 0; i < x.Length; i++)
            {
                var t = (double)(i % n) / Rate;
                var k = (int)(t / turn);
                var u = t / turn - k;
                // Each turn a little different: when it groans and how high.
                var (tone, loud) = Groan(u, 0.06 + 0.03 * k, 0.42, 58 + 7 * (k * 2 % 3), 1) is { Loud: > 0 } first ? first : Groan(u, 0.6 - 0.03 * k, 0.24, 84 - 6 * k, 0.6);
                phase += tone / Rate;
                // Stick and slip: a train of sharp jerks, never quite even.
                var jerk = loud <= 0 ? 0 : loud * (Math.Pow(1 - phase % 1, 6) - 0.14) * (1 + 0.3 * dice.Next());
                var ground = dice.Next();
                x[i] = 0.9 * wood.Pass(jerk, 760 + 5 * tone, 7) + 0.7 * box.Pass(jerk, 1480, 6) + 0.10 * rim.Pass(ground, 150, 1.5) * (0.7 + 0.3 * Math.Sin(Math.Tau * 4 * u));
            }
            return x;
        }, 0.5);

        static (double Tone, double Loud) Groan(double u, double from, double length, double tone, double loud)
        {
            var s = (u - from) / length;
            return s is <= 0 or >= 1 ? (tone, 0) : (tone * (1 + 0.55 * Math.Sin(s * Math.PI * 0.6)), loud * Math.Pow(Math.Sin(s * Math.PI), 0.7));
        }
    }

    /// <summary>«Гав, гав-гав»: short hoarse shouts from a deep chest.</summary>
    private static float[] Bark()
    {
        var x = new double[(int)(Rate * 1.25)];
        var dice = new Dice(67);
        var (chest, muzzle) = (new Resonator(), new Resonator());
        var (phase, rough) = (0.0, 0.0);
        foreach (var (at, length, tone, loud) in new[] { (0.02, 0.17, 330.0, 1.0), (0.46, 0.13, 360.0, 0.85), (0.68, 0.18, 320.0, 1.0) })
        {
            var n = (int)(length * Rate);
            for (var i = 0; i < n; i++)
            {
                var u = (double)i / n;
                rough += 0.2 * (dice.Next() - rough);
                var pitch = tone * (0.75 + 0.6 * Math.Sin(Math.PI * Math.Pow(u, 0.6))) * (1 + 0.25 * rough);
                phase += pitch / Rate;
                double voice = 0;
                for (var h = 1; h <= 10; h++) voice += Math.Sin(Math.Tau * h * phase) / Math.Pow(h, 0.6);
                voice += 0.9 * dice.Next();
                var swell = Math.Min(1, u / 0.06) * Math.Pow(1 - u, 0.8);
                x[(int)(at * Rate) + i] += loud * swell * (0.3 * voice + 0.7 * chest.Pass(voice, 620, 2.5) + 0.5 * muzzle.Pass(voice, 1350, 3));
            }
        }
        return Finish(x, 0.75);
    }

    /// <summary>Water poured from a dipper and drops falling back into the tub.</summary>
    private static float[] Splash()
    {
        const double seconds = 6;
        return Loop(seconds, (n, extra) =>
        {
            var dice = new Dice(71);
            var x = new double[n + extra];
            var (body, top) = (new Resonator(), new Resonator());
            for (var i = 0; i < x.Length; i++)
            {
                var t = (double)(i % n) / Rate;
                var pour = 0.0;
                foreach (var (at, length) in new[] { (0.3, 0.9), (2.4, 0.6), (3.9, 1.1) })
                    if ((t - at) / length is > 0 and < 1 and var u) pour = Math.Pow(Math.Sin(Math.PI * Math.Sqrt(u)), 1.5);
                var noise = dice.Next();
                x[i] = pour * (0.5 * body.Pass(noise, 650 + 250 * Math.Sin(t * 9), 1.6) + 0.28 * top.Pass(noise, 1900, 1.2));
            }
            // Drops: a bubble closes over each, its tone climbs.
            for (var d = 0; d < 46; d++)
            {
                var at = (int)(dice.Unit() * n);
                var tone = 480 + 900 * dice.Unit();
                var loud = 0.06 + 0.2 * Math.Pow(dice.Unit(), 2);
                var length = (int)(Rate * (0.03 + 0.05 * dice.Unit()));
                for (var i = 0; i < length && at + i < x.Length; i++)
                    x[at + i] += loud * Math.Sin(Math.Tau * tone * (1 + 0.5 * i / length) * i / Rate) * Math.Exp(-4.0 * i / length);
            }
            return x;
        }, 0.5);
    }

    /// <summary>Two short coughs, the second weaker.</summary>
    private static float[] Cough()
    {
        var x = new double[(int)(Rate * 0.75)];
        var dice = new Dice(83);
        var (chest, mouth) = (new Resonator(), new Resonator());
        var phase = 0.0;
        foreach (var (at, length, loud) in new[] { (0.0, 0.2, 1.0), (0.34, 0.24, 0.75) })
        {
            var n = (int)(length * Rate);
            for (var i = 0; i < n; i++)
            {
                var u = (double)i / n;
                phase += (170 - 60 * u) / Rate;
                var noise = dice.Next();
                // A burst of breath as the throat opens, then a little of the voice.
                var voice = 0.8 * noise + 0.7 * (1 - 2 * (phase % 1)) * Math.Min(1, u / 0.2);
                x[(int)(at * Rate) + i] += loud * Math.Min(1, u / 0.015) * Math.Pow(1 - u, 2.2) * (chest.Pass(voice, 520, 1.8) + 0.8 * mouth.Pass(voice, 1250, 2) + 0.12 * noise);
            }
        }
        return Finish(x, 0.6);
    }

    /// <summary>«А-пчхи»: a breath drawn in, and out it bursts.</summary>
    private static float[] Sneeze()
    {
        var x = new double[(int)(Rate * 0.95)];
        var dice = new Dice(97);
        var (throat, teeth, vowel) = (new Resonator(), new Resonator(), new Resonator());
        var phase = 0.0;
        for (var i = 0; i < x.Length; i++)
        {
            var t = (double)i / Rate;
            var noise = dice.Next();
            var breath = t < 0.36 ? Math.Pow(t / 0.36, 1.5) : 0;
            var burst = t is > 0.4 and < 0.72 ? Math.Pow(1 - (t - 0.4) / 0.32, 1.4) : 0;
            var tail = t is > 0.46 and < 0.9 ? Math.Sin(Math.PI * (t - 0.46) / 0.44) : 0;
            phase += (t < 0.4 ? 210 + 160 * t : 330 - 220 * (t - 0.4)) / Rate;
            var voice = 1 - 2 * (phase % 1);
            x[i] = 0.35 * breath * throat.Pass(0.4 * noise + 0.8 * voice, 900, 2.5)
                + 0.9 * burst * teeth.Pass(noise, 3300, 1.1) + 0.45 * tail * vowel.Pass(voice, 480, 3);
        }
        return Finish(x, 0.6);
    }

    /// <summary>A slow song without words, hummed by the fire: women lead, men join on the second line, an octave and a third below.</summary>
    private static float[] Song()
    {
        // (steps of the natural minor above A3, beats); two lines of eight bars in all, the last note runs into the first.
        (int Step, double Beats)[] tune =
        [
            (0, 1), (2, 1), (4, 2), (4, 1), (5, 1), (4, 2), (3, 1), (4, 1), (2, 1), (1, 1), (0, 3), (-9, 1),
            (4, 1), (4, 1), (7, 2), (6, 1), (5, 1), (4, 2), (3, 1), (2, 1), (1, 1), (2, 0.5), (1, 0.5), (0, 3), (-9, 1),
        ];
        const double beat = 0.62;
        double Pitch(int step) => 220 * Math.Pow(2, (new[] { 0, 2, 3, 5, 7, 8, 10 }[(step % 7 + 7) % 7] + 12 * (int)Math.Floor(step / 7.0)) / 12.0);
        // Each voice: how much lower it sings, its loudness, how it drifts and trembles, when it comes in (notes).
        (int Down, double Octave, double Loud, double Drift, double Late, int From)[] voices =
            [(0, 1, 1, 1.0, 0, 0), (0, 1, 0.6, 1.006, 0.03, 0), (2, 1, 0.55, 0.997, 0.05, 12), (0, 0.5, 0.8, 0.995, 0.04, 12), (0, 0.5, 0.5, 1.004, 0.07, 4)];
        return Loop(tune.Sum(t => t.Beats) * beat, (n, extra) =>
        {
            var x = new double[n + extra];
            var voice = 0;
            foreach (var (down, octave, loud, drift, late, from) in voices)
            {
                voice++;
                var start = late;
                var phase = 0.0;
                var (oh, open) = (new Resonator(), new Resonator());
                for (var k = 0; k < tune.Length; k++)
                {
                    var (step, beats) = tune[k];
                    var length = beats * beat;
                    var hertz = Pitch(step - down) * octave * drift;
                    for (var i = 0; i < (int)(length * Rate); i++)
                    {
                        var at = (int)(start * Rate) + i;
                        if (at >= x.Length) break;
                        var t = (double)i / Rate;
                        phase += hertz * (1 + 0.006 * Math.Sin(Math.Tau * (4.6 + 0.3 * voice) * t) * Math.Min(1, t * 2)) / Rate;
                        // A throat gives many overtones; the mouth, an "o", keeps the low ones.
                        double tone = 0;
                        for (var h = 1; h <= 6; h++) tone += Math.Sin(Math.Tau * h * phase) / (h * h * 0.7);
                        var swell = Math.Min(1, t / 0.09) * Math.Min(1, (length - t) / 0.12) * (0.8 + 0.2 * Math.Sin(Math.PI * t / length));
                        var sung = step == -9 || k < from ? 0 : tone * swell * loud;
                        x[at] += 0.6 * sung + 0.5 * oh.Pass(sung, 430, 3) + 0.25 * open.Pass(sung, 880, 4);
                    }
                    start += length;
                }
            }
            return x;
        }, 0.5);
    }

    /// <summary>A marsh that laughs: slow bubbles rising through mud, and a low throat under the water that chuckles after them.</summary>
    private static float[] Bubbles()
    {
        var x = new double[(int)(Rate * 3.6)];
        var dice = new Dice(101);
        for (var d = 0; d < 26; d++)
        {
            var at = (int)((0.05 + 3.0 * d / 26 + 0.12 * dice.Unit()) * Rate);
            var tone = 110 + 240 * dice.Unit();
            var loud = 0.3 + 0.5 * dice.Unit();
            var length = (int)(Rate * (0.05 + 0.09 * dice.Unit()));
            for (var i = 0; i < length && at + i < x.Length; i++)
            {
                var u = (double)i / length;
                x[at + i] += loud * Math.Sin(Math.Tau * tone * (1 + 0.7 * u * u) * i / Rate) * Math.Min(1, u / 0.08) * Math.Exp(-3.2 * u);
            }
        }
        var (throat, water) = (new Resonator(), new Resonator());
        var phase = 0.0;
        foreach (var (at, length, tone, loud) in new[] { (1.15, 0.17, 92.0, 0.7), (1.42, 0.16, 88.0, 0.85), (1.68, 0.16, 82.0, 0.9), (1.95, 0.19, 75.0, 0.8), (2.28, 0.42, 66.0, 0.65) })
        {
            var n = (int)(length * Rate);
            for (var i = 0; i < n; i++)
            {
                var u = (double)i / n;
                phase += tone * (1.12 - 0.25 * u) / Rate;
                var voice = (1 - 2 * (phase % 1)) * (0.7 + 0.5 * Math.Sin(Math.Tau * 23 * i / Rate)) + 0.25 * dice.Next();
                x[(int)(at * Rate) + i] += 1.5 * loud * Math.Sin(Math.PI * Math.Pow(u, 0.7)) * (throat.Pass(voice, 330, 3) + 0.4 * water.Pass(voice, 720, 4));
            }
        }
        return Finish(x, 0.7);
    }

    /// <summary>Three slow knocks on a wooden door, and nails drawn down it.</summary>
    private static float[] Knock()
    {
        var x = new double[(int)(Rate * 3.9)];
        var dice = new Dice(103);
        foreach (var (at, loud) in new[] { (0.02, 0.8), (0.92, 0.9), (1.82, 1.0) })
            for (var i = 0; i < Rate * 0.4; i++)
            {
                var t = (double)i / Rate;
                x[(int)(at * Rate) + i] += loud * (Math.Sin(Math.Tau * 96 * t) * Math.Exp(-t / 0.07) + 0.6 * Math.Sin(Math.Tau * 213 * t) * Math.Exp(-t / 0.045)
                    + 0.35 * Math.Sin(Math.Tau * 407 * t) * Math.Exp(-t / 0.025) + 0.5 * dice.Next() * Math.Exp(-t / 0.004));
            }
        var (wood, nail) = (new Resonator(), new Resonator());
        var from = (int)(2.55 * Rate);
        for (var i = 0; from + i < x.Length; i++)
        {
            var u = (double)i / (x.Length - from);
            // Four nails catch on the grain, slower and slower.
            var grain = Math.Pow(0.5 + 0.5 * Math.Sin(Math.Tau * (70 * u - 22 * u * u)), 5);
            var noise = dice.Next() * grain * Math.Sin(Math.PI * Math.Pow(u, 0.6));
            x[from + i] += 0.5 * wood.Pass(noise, 900, 3) + 0.28 * nail.Pass(noise, 2500 - 700 * u, 6);
        }
        return Finish(x, 0.8);
    }

    /// <summary>A great wolf: a voice that climbs out of a growl, is held, and sinks; a second one takes it up.</summary>
    private static float[] Howl()
    {
        var x = new double[(int)(Rate * 4.2)];
        var dice = new Dice(107);
        foreach (var (at, length, tone, loud) in new[] { (0.0, 3.0, 205.0, 1.0), (1.15, 2.9, 172.0, 0.6) })
        {
            var (chest, muzzle) = (new Resonator(), new Resonator());
            var (phase, rough) = (0.0, 0.0);
            var n = (int)(length * Rate);
            for (var i = 0; i < n; i++)
            {
                var u = (double)i / n;
                rough += 0.1 * (dice.Next() - rough);
                var climb = u < 0.22 ? 0.5 + 0.9 * Math.Pow(u / 0.22, 1.4) : u < 0.7 ? 1.4 + 0.05 * Math.Sin(Math.Tau * 4.4 * u * length) : 1.4 - 0.75 * Math.Pow((u - 0.7) / 0.3, 1.5);
                phase += tone * climb * (1 + 0.04 * rough) / Rate;
                var growl = Math.Max(0, 1 - u / 0.2);
                double voice = 0;
                for (var h = 1; h <= 7; h++) voice += Math.Sin(Math.Tau * h * phase) / Math.Pow(h, 1.3 - 0.6 * growl);
                voice = voice * (1 + 0.7 * growl * Math.Sin(Math.Tau * 38 * i / Rate)) + (0.1 + 0.5 * growl) * dice.Next();
                var swell = Math.Min(1, u / 0.1) * Math.Min(1, (1 - u) / 0.25);
                x[(int)(at * Rate) + i] += loud * swell * (0.45 * voice + 0.6 * chest.Pass(voice, 480, 2.5) + 0.3 * muzzle.Pass(voice, 1050, 3));
            }
        }
        return Finish(x, 0.8);
    }

    /// <summary>Two plucked strings, a fifth apart.</summary>
    private static float[] Chime()
    {
        var x = new double[(int)(Rate * 1.6)];
        var dice = new Dice(7);
        foreach (var (from, tone, loud) in new[] { (0.0, 392.0, 1.0), (0.16, 587.33, 0.8) })
        {
            var line = new double[(int)(Rate / tone)];
            var soft = 0.0;
            for (var i = 0; i < line.Length; i++) line[i] = soft += 0.4 * (dice.Next() - soft);
            var middle = line.Average(); // a string swings about its rest
            for (var i = 0; i < line.Length; i++) line[i] -= middle;
            var start = (int)(from * Rate);
            for (var i = 0; start + i < x.Length; i++)
            {
                var k = i % line.Length;
                x[start + i] += loud * line[k];
                line[k] = 0.4975 * (line[k] + line[(k + 1) % line.Length]);
            }
        }
        for (var i = 0; i < Rate / 5; i++) x[^(i + 1)] *= i / (Rate / 5.0);
        return Finish(x, 0.7);
    }

    /// <summary>«Ку-ка-рі-ку»: four calls of a hoarse voice, the last one long and falling.</summary>
    private static float[] Rooster()
    {
        // From, seconds, tone at the beginning, middle and end, loudness.
        (double At, double Long, double From, double Middle, double To, double Loud)[] calls =
            [(0.02, 0.17, 430, 560, 540, 0.6), (0.23, 0.15, 620, 700, 660, 0.75), (0.41, 0.24, 700, 860, 820, 0.95), (0.67, 0.85, 800, 900, 520, 1)];
        var x = new double[(int)(Rate * 1.7)];
        var dice = new Dice(31);
        var (throat, beak) = (new Resonator(), new Resonator());
        var (phase, rough) = (0.0, 0.0);
        foreach (var (at, length, from, middle, to, loud) in calls)
        {
            var n = (int)(length * Rate);
            for (var i = 0; i < n; i++)
            {
                var u = (double)i / n;
                rough += 0.05 * (dice.Next() - rough); // the hoarseness wanders
                var tone = u < 0.35 ? from + (middle - from) * Math.Sin(u / 0.35 * Math.PI / 2) : middle + (to - middle) * Math.Pow((u - 0.35) / 0.65, 2);
                phase += tone * (1 + 0.05 * rough) / Rate;
                double voice = 0;
                for (var h = 1; h <= 9 && h * tone < Rate * 0.45; h++) voice += Math.Sin(Math.Tau * h * phase) / Math.Pow(h, 0.7);
                voice *= 1 + 0.35 * Math.Sin(Math.Tau * 62 * i / Rate) + 1.5 * rough;
                voice += 0.12 * dice.Next();
                var swell = Math.Min(1, u / 0.12) * Math.Min(1, (1 - u) / 0.3);
                x[(int)(at * Rate) + i] += loud * swell * (0.35 * voice + 0.5 * throat.Pass(voice, 1500, 4) + 0.35 * beak.Pass(voice, 2700, 5));
            }
        }
        return Finish(x, 0.7);
    }

    /// <summary>Makes a little more than asked and melts the surplus into the beginning.</summary>
    private static float[] Loop(double seconds, Func<int, int, double[]> make, double peak)
    {
        var n = (int)(seconds * Rate);
        var extra = Rate / 2;
        var x = make(n, extra);
        var y = new double[n];
        Array.Copy(x, y, n);
        for (var i = 0; i < extra; i++)
        {
            var t = (double)i / extra * Math.PI / 2;
            y[i] = x[i] * Math.Sin(t) + x[n + i] * Math.Cos(t);
        }
        return Finish(y, peak);
    }

    private static float[] Finish(double[] x, double peak)
    {
        var most = x.Max(Math.Abs);
        return [.. x.Select(v => (float)(v / most * peak))];
    }

    /// <summary>A band of tones around a frequency (state-variable filter).</summary>
    private struct Resonator
    {
        private double _low, _band;

        public double Pass(double x, double hertz, double sharpness)
        {
            var f = 2 * Math.Sin(Math.PI * hertz / Rate);
            _low += f * _band;
            _band += f * (x - _low - _band / sharpness);
            return _band;
        }
    }

    private struct Dice(ulong seed)
    {
        private ulong _s = seed * 0x9E3779B97F4A7C15UL + 1;

        /// <summary>0..1.</summary>
        public double Unit()
        {
            _s ^= _s << 13;
            _s ^= _s >> 7;
            _s ^= _s << 17;
            return (_s >> 11) / (double)(1UL << 53);
        }

        /// <summary>−1..1.</summary>
        public double Next() => 2 * Unit() - 1;
    }
}
