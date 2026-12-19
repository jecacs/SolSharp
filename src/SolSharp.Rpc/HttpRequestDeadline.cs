using System.Diagnostics;

namespace SolSharp.Rpc;

// HttpClient and resilience handlers stop timing at response headers when ResponseHeadersRead is used.
// This request-owned deadline stays alive until the client's bounded body read finishes.
internal sealed class HttpRequestDeadline : IDisposable
{
    internal static readonly HttpRequestOptionsKey<HttpRequestDeadline> RequestKey = new("SolSharp.HttpRequestDeadline");

    private readonly CancellationTokenSource _cancellation;
    private readonly long _started = Stopwatch.GetTimestamp();
    private TimeSpan _deadline = TimeSpan.MaxValue;

    internal HttpRequestDeadline(TimeSpan clientTimeout, CancellationToken cancellationToken)
    {
        _cancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        LimitTo(clientTimeout);
    }

    internal CancellationToken Token => _cancellation.Token;

    public void Dispose() => _cancellation.Dispose();

    internal void LimitTo(TimeSpan timeout)
    {
        // Polly's generated nonpositive values, including InfiniteTimeSpan, disable that limit.
        if (timeout <= TimeSpan.Zero)
            return;

        var elapsed = Stopwatch.GetElapsedTime(_started);
        var deadline = timeout > TimeSpan.MaxValue - elapsed ? TimeSpan.MaxValue : elapsed + timeout;
        if (deadline >= _deadline)
            return;

        _deadline = deadline;
        _cancellation.CancelAfter(timeout);
    }
}
