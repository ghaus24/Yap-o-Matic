using Microsoft.ML.OnnxRuntime;

namespace YapOMatic.Core;

/// <summary>
/// Streaming Silero VAD (v5 ONNX). Feed consecutive 512-sample frames of 16 kHz mono
/// audio; returns speech probability per frame. Not thread-safe.
/// </summary>
public sealed class SileroVad : IDisposable
{
    public const int SampleRate = 16000;
    public const int FrameSamples = 512; // 32 ms
    const int ContextSamples = 64;

    readonly InferenceSession _session;
    readonly RunOptions _runOptions = new();
    readonly float[] _input = new float[ContextSamples + FrameSamples];
    readonly float[] _state = new float[2 * 1 * 128];
    readonly long[] _sampleRate = [SampleRate];
    static readonly string[] InputNames = ["input", "state", "sr"];
    static readonly string[] OutputNames = ["output", "stateN"];

    public SileroVad(string modelPath)
    {
        var options = new SessionOptions { IntraOpNumThreads = 1, InterOpNumThreads = 1 };
        _session = new InferenceSession(modelPath, options);

        foreach (var name in InputNames)
            if (!_session.InputMetadata.ContainsKey(name))
                throw new InvalidDataException($"'{modelPath}' is not a Silero VAD v5 model (missing input '{name}').");
    }

    public void Reset()
    {
        Array.Clear(_state);
        Array.Clear(_input);
    }

    public float Process(ReadOnlySpan<float> frame)
    {
        if (frame.Length != FrameSamples)
            throw new ArgumentException($"Frame must be {FrameSamples} samples.", nameof(frame));

        // Input = last 64 samples of the previous frame + this frame (as in Silero's own wrapper).
        frame.CopyTo(_input.AsSpan(ContextSamples));

        using var input = OrtValue.CreateTensorValueFromMemory(_input, [1, _input.Length]);
        using var state = OrtValue.CreateTensorValueFromMemory(_state, [2, 1, 128]);
        using var sr = OrtValue.CreateTensorValueFromMemory(_sampleRate, []);
        using var outputs = _session.Run(_runOptions, InputNames, [input, state, sr], OutputNames);

        var probability = outputs[0].GetTensorDataAsSpan<float>()[0];
        outputs[1].GetTensorDataAsSpan<float>().CopyTo(_state);
        frame[^ContextSamples..].CopyTo(_input);
        return probability;
    }

    public void Dispose()
    {
        _runOptions.Dispose();
        _session.Dispose();
    }
}
