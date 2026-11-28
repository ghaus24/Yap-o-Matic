namespace YapOMatic.Core;

public static class SpeechClip
{
    /// <summary>
    /// Cuts the recorded audio down to the detected speech plus some padding, so Whisper
    /// doesn't see long leading/trailing silence (a common cause of invented text).
    /// </summary>
    public static float[] Extract(
        IReadOnlyList<float> samples, int firstSpeechFrame, int lastSpeechFrame,
        int frameSamples, int sampleRate, int preRollMs = 300, int tailMs = 300)
    {
        if (samples.Count == 0) return [];
        if (firstSpeechFrame < 0 || lastSpeechFrame < firstSpeechFrame)
            return [.. samples];

        var start = Math.Max(0, firstSpeechFrame * frameSamples - preRollMs * sampleRate / 1000);
        var end = Math.Min(samples.Count, (lastSpeechFrame + 1) * frameSamples + tailMs * sampleRate / 1000);
        var clip = new float[end - start];
        for (var i = 0; i < clip.Length; i++) clip[i] = samples[start + i];
        return clip;
    }
}
