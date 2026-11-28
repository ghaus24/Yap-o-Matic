using NAudio.Wave;

namespace YapOMatic;

public enum Cue { Start, Stop, Error }

/// <summary>Short synthesized feedback tones (no sound files to ship).</summary>
sealed class Beeper
{
    const int Rate = 44100;
    readonly Dictionary<Cue, byte[]> _tones = new()
    {
        [Cue.Start] = Tones((660, 70), (880, 90)),
        [Cue.Stop] = Tones((880, 70), (660, 90)),
        [Cue.Error] = Tones((330, 110), (0, 50), (330, 110)),
    };

    public bool Enabled { get; set; } = true;

    /// <summary>
    /// Plays a few ms of silence so the audio device is initialized before the first real cue.
    /// The first WaveOut in a process can take seconds on a cold device, which would delay the start beep.
    /// </summary>
    public void WarmUp() => PlayBytes(new byte[Rate / 100 * 2], "warm-up");

    public void Play(Cue cue)
    {
        if (Enabled) PlayBytes(_tones[cue], cue.ToString());
    }

    static void PlayBytes(byte[] pcm, string what)
    {
        RawSourceWaveStream? stream = null;
        WaveOut? output = null;
        try
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            stream = new RawSourceWaveStream(new MemoryStream(pcm), new WaveFormat(Rate, 16, 1));
            output = new WaveOut();
            output.PlaybackStopped += (_, _) => { output.Dispose(); stream.Dispose(); };
            output.Init(stream);
            output.Play();
            if (sw.ElapsedMilliseconds > 100)
                Log.Info($"Sound {what} took {sw.ElapsedMilliseconds} ms to start");
        }
        catch (Exception ex)
        {
            Log.Error("Could not play sound", ex);
            // It never started (no sound device, say), so PlaybackStopped won't come to clean up.
            output?.Dispose();
            stream?.Dispose();
        }
    }

    /// <summary>Concatenated sine tones (frequency Hz, duration ms); 0 Hz = gap. Short fades avoid clicks.</summary>
    static byte[] Tones(params (int Hz, int Ms)[] notes)
    {
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        foreach (var (hz, dur) in notes)
        {
            var n = Rate * dur / 1000;
            var fade = Rate * 8 / 1000;
            for (var i = 0; i < n; i++)
            {
                var env = Math.Min(1.0, Math.Min(i, n - 1 - i) / (double)fade);
                var v = hz == 0 ? 0 : Math.Sin(2 * Math.PI * hz * i / Rate) * env * 0.25;
                w.Write((short)(v * short.MaxValue));
            }
        }
        return ms.ToArray();
    }
}
