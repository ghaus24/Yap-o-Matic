using YapOMatic.Core;

namespace YapOMatic.Core.Tests;

public class CancelTests
{
    /// <summary>Like Parakeet: ignores the token and finishes, while the cancel key is pressed during the run.</summary>
    sealed class Unstoppable(CancellationTokenSource pressedDuringRun) : ISpeechEngine
    {
        public string Name => "Fake";
        public string Backend => "Cpu";
        public string ModelPath => "";
        public Task SetVocabularyAsync(IReadOnlyList<string> words) => Task.CompletedTask;
        public Task<IReadOnlyList<string>> TranscribeAsync(float[] samples, CancellationToken ct = default)
        {
            pressedDuringRun.Cancel();
            return Task.FromResult<IReadOnlyList<string>>(["Guild, oops"]);
        }
        public void Dispose() { }
    }

    [Fact]
    public async Task Cancel_during_a_run_the_engine_finishes_anyway_gives_no_text()
    {
        using var cts = new CancellationTokenSource();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new Unstoppable(cts).TranscribeOrCancelAsync([], cts.Token));
    }

    [Fact]
    public async Task Without_cancel_the_text_comes_through()
    {
        using var other = new CancellationTokenSource(); // cancelled by the fake, but not the one passed in
        var (segments, _) = await new Unstoppable(other).TranscribeOrCancelAsync([], CancellationToken.None);
        Assert.Equal(["Guild, oops"], segments);
    }
}
