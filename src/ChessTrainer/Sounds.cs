using System.IO;
using System.Media;
using ChessTrainer.Core.Chess;

namespace ChessTrainer;

public enum Sfx { Move, Capture, Check, Correct, Wrong, Solved }

/// <summary>Short sounds made at start-up (no sound files): wooden clicks for moves, tones for right and wrong.</summary>
public static class Sounds
{
    private const int Rate = 44100;
    private static readonly Dictionary<Sfx, SoundPlayer> Players = new()
    {
        [Sfx.Move] = Player(Click(190, 0.016, 0.09, 0.55)),
        [Sfx.Capture] = Player(Mix(Click(150, 0.03, 0.14, 0.75), Click(320, 0.012, 0.06, 0.35, 0.025))),
        [Sfx.Check] = Player(Mix(Click(190, 0.016, 0.09, 0.5), Tones((880, 0.02, 0.12)))),
        [Sfx.Correct] = Player(Tones((660, 0, 0.09), (990, 0.08, 0.14))),
        [Sfx.Wrong] = Player(Tones((220, 0, 0.12), (165, 0.1, 0.22))),
        [Sfx.Solved] = Player(Tones((523, 0, 0.3), (659, 0.07, 0.3), (784, 0.14, 0.32), (1047, 0.21, 0.4)))
    };

    public static bool Enabled { get; set; } = true;

    public static void Play(Sfx sound)
    {
        if (!Enabled) return;
        try { Players[sound].Play(); }
        catch (InvalidOperationException) { }
    }

    /// <summary>The sound for a move: check, capture or a plain move.</summary>
    public static void PlayMove(Position before, Move move, Position after) =>
        Play(after.IsCheck ? Sfx.Check : before.IsCapture(move) ? Sfx.Capture : Sfx.Move);

    #region Synthesis

    /// <summary>A knock: a low sine and a little noise, dying away fast.</summary>
    private static float[] Click(double freq, double decay, double length, double volume, double delay = 0)
    {
        var random = new Random(7);
        int offset = (int)(delay * Rate);
        var samples = new float[offset + (int)(length * Rate)];
        for (int i = 0; i < samples.Length - offset; i++)
        {
            double t = (double)i / Rate;
            double env = Math.Exp(-t / decay) * Math.Min(1, t / 0.001);
            double noise = random.NextDouble() * 2 - 1;
            samples[offset + i] = (float)(volume * env * (0.7 * Math.Sin(2 * Math.PI * freq * t) + 0.3 * noise * Math.Exp(-t / 0.004)));
        }
        return samples;
    }

    /// <summary>Soft tones (frequency, start, length in seconds) with a few harmonics.</summary>
    private static float[] Tones(params (double Freq, double Start, double Length)[] tones)
    {
        double end = tones.Max(t => t.Start + t.Length);
        var samples = new float[(int)(end * Rate) + 1];
        foreach (var (freq, start, length) in tones)
        {
            int from = (int)(start * Rate), count = (int)(length * Rate);
            for (int i = 0; i < count && from + i < samples.Length; i++)
            {
                double t = (double)i / Rate;
                double env = Math.Min(1, t / 0.006) * Math.Exp(-t / (length * 0.35));
                double wave = Math.Sin(2 * Math.PI * freq * t) + 0.25 * Math.Sin(4 * Math.PI * freq * t) + 0.1 * Math.Sin(6 * Math.PI * freq * t);
                samples[from + i] += (float)(0.28 * env * wave);
            }
        }
        return samples;
    }

    private static float[] Mix(float[] a, float[] b)
    {
        var result = new float[Math.Max(a.Length, b.Length)];
        for (int i = 0; i < result.Length; i++)
            result[i] = (i < a.Length ? a[i] : 0) + (i < b.Length ? b[i] : 0);
        return result;
    }

    private static SoundPlayer Player(float[] samples)
    {
        var stream = new MemoryStream();
        using (var w = new BinaryWriter(stream, System.Text.Encoding.ASCII, leaveOpen: true))
        {
            int bytes = samples.Length * 2;
            w.Write("RIFF"u8);
            w.Write(36 + bytes);
            w.Write("WAVEfmt "u8);
            w.Write(16);
            w.Write((short)1);
            w.Write((short)1);
            w.Write(Rate);
            w.Write(Rate * 2);
            w.Write((short)2);
            w.Write((short)16);
            w.Write("data"u8);
            w.Write(bytes);
            foreach (float s in samples) w.Write((short)(Math.Clamp(s, -1f, 1f) * short.MaxValue));
        }
        stream.Position = 0;
        var player = new SoundPlayer(stream);
        player.Load();
        return player;
    }

    #endregion
}
