using NAudio.Wave;
using YapOMatic.Core;

namespace YapOMatic;

/// <summary>
/// Captures 16 kHz mono 16-bit audio and raises fixed 512-sample float frames (Silero's
/// frame size). Windows does the resampling. Frames arrive on a capture thread.
/// </summary>
sealed class MicRecorder : IDisposable
{
    WaveIn? _wave;
    readonly float[] _frame = new float[SileroVad.FrameSamples];
    int _filled;

    public event Action<float[]>? Frame;
    public event Action<Exception>? Failed;

    public static IReadOnlyList<string> DeviceNames() =>
        Enumerable.Range(0, WaveIn.DeviceCount)
            .Select(i => WaveIn.GetCapabilities(i).ProductName)
            .ToList();

    /// <summary>Device index for a name (prefix match, since Windows truncates names to 31 chars); -1 = default.</summary>
    public static int FindDevice(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return -1;
        var names = DeviceNames();
        for (var i = 0; i < names.Count; i++)
            if (name.StartsWith(names[i], StringComparison.OrdinalIgnoreCase)
                || names[i].StartsWith(name, StringComparison.OrdinalIgnoreCase))
                return i;
        return -1;
    }

    public void Start(int deviceNumber)
    {
        Stop();
        _filled = 0;
        _wave = new WaveIn
        {
            DeviceNumber = deviceNumber,
            WaveFormat = new WaveFormat(SileroVad.SampleRate, 16, 1),
            BufferMilliseconds = 32,
            NumberOfBuffers = 4,
        };
        _wave.DataAvailable += OnData;
        _wave.RecordingStopped += (_, e) => { if (e.Exception != null) Failed?.Invoke(e.Exception); };
        _wave.StartRecording();
    }

    void OnData(object? sender, WaveInEventArgs e)
    {
        for (var i = 0; i + 1 < e.BytesRecorded; i += 2)
        {
            _frame[_filled++] = BitConverter.ToInt16(e.Buffer, i) / 32768f;
            if (_filled == _frame.Length)
            {
                Frame?.Invoke(_frame);
                _filled = 0;
            }
        }
    }

    public void Stop()
    {
        if (_wave is null) return;
        _wave.DataAvailable -= OnData;
        try { _wave.StopRecording(); } catch { /* device may already be gone */ }
        _wave.Dispose();
        _wave = null;
    }

    public void Dispose() => Stop();
}
