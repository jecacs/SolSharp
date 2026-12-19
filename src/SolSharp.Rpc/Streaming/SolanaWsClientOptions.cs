namespace SolSharp.Rpc.Streaming;

/// <summary>Tunables for <see cref="SolanaWsClient"/>, most notably the automatic-reconnection policy.</summary>
public sealed record SolanaWsClientOptions
{
    /// <summary>
    /// When <c>true</c> (the default), a dropped connection is re-established and every active
    /// subscription is replayed, so consumers keep reading across the gap. When <c>false</c>, a drop
    /// completes each subscription with an error.
    /// </summary>
    public bool AutoReconnect { get; init; } = true;

    /// <summary>
    /// The delay before the first reconnect attempt; it doubles after each failed attempt, up to
    /// <see cref="ReconnectMaxDelay"/>. When zero and the maximum is positive, subsequent delays start at 1 ms.
    /// </summary>
    public TimeSpan ReconnectInitialDelay { get; init; } = TimeSpan.FromSeconds(1);

    /// <summary>The ceiling for the exponential reconnect backoff.</summary>
    public TimeSpan ReconnectMaxDelay { get; init; } = TimeSpan.FromSeconds(30);

    /// <summary>The maximum number of reconnect attempts before giving up; <c>0</c> (the default) retries forever.</summary>
    public int MaxReconnectAttempts { get; init; }

    /// <summary>
    /// The maximum total time to establish a subscription, including the send queue, physical send and
    /// acknowledgement. The default is 30 seconds. Each outbound send, including unsubscribe cleanup,
    /// also has this finite deadline; a stalled physical send ends the connection. Cleanup waits for
    /// already-sent compatible subscription replies before unsubscribing a potentially shared ID, and
    /// ends the connection if those replies do not arrive within this deadline. Caller cancellation
    /// stops only that subscriber's wait, leaving a shared send owned by the connection. A missing
    /// acknowledgement cannot block reconnect replay for every subscription behind it.
    /// </summary>
    public TimeSpan SubscriptionAckTimeout { get; init; } = TimeSpan.FromSeconds(30);

    /// <summary>
    /// The maximum number of subscription requests whose acknowledgements may be outstanding on one
    /// connection. This includes compact records retained after a local timeout or cancellation so a
    /// late successful acknowledgement can still be unsubscribed. This also bounds outstanding
    /// unsubscribe cleanup operations; exceeding that cleanup bound ends the connection. The default is 1,024.
    /// </summary>
    public int MaxPendingSubscriptionRequests { get; init; } = 1024;

    /// <summary>
    /// The maximum encoded size of one incoming WebSocket message, in bytes. The default is 64 MiB.
    /// Messages over the limit close the connection with <c>MessageTooBig</c>.
    /// </summary>
    public int MaxMessageSizeBytes { get; init; } = 64 * 1024 * 1024;

    /// <summary>
    /// The maximum number of unread notifications buffered per subscription. The default is 1,024.
    /// Exceeding the capacity faults and unsubscribes that subscription instead of growing memory without bound.
    /// </summary>
    public int SubscriptionBufferCapacity { get; init; } = 1024;

    /// <summary>
    /// The maximum combined encoded size, in bytes, of unread notifications buffered by one
    /// subscription. The full JSON-RPC WebSocket message size is charged for each notification.
    /// The default is 64 MiB. Exceeding the limit faults and unsubscribes only that subscription.
    /// </summary>
    public long MaxBufferedNotificationBytesPerSubscription { get; init; } = 64L * 1024 * 1024;

    /// <summary>
    /// The maximum combined encoded size, in bytes, of unread notifications across all subscriptions
    /// owned by this client. The default is 256 MiB. Exceeding the limit faults and unsubscribes the
    /// subscription whose notification could not be buffered; other subscriptions remain active.
    /// </summary>
    public long MaxBufferedNotificationBytesTotal { get; init; } = 256L * 1024 * 1024;

    /// <summary>
    /// The maximum time to receive the next complete WebSocket message before the connection is treated
    /// as dropped, letting auto-reconnect replace a silently half-open socket. Disabled by default
    /// (<see cref="Timeout.InfiniteTimeSpan"/>): only data messages surfaced to the receive loop reset the
    /// timer, not protocol ping/pong frames, so on a connection whose subscriptions are legitimately quiet - an
    /// account that rarely changes, a pending signature - a timeout would force a reconnect cycle, and a
    /// notification gap, at every interval. Enable it only when the subscribed traffic is guaranteed to be
    /// frequent (slot subscriptions, busy programs) and stuck-connection recovery outweighs idle churn.
    /// </summary>
    public TimeSpan ReceiveTimeout { get; init; } = Timeout.InfiniteTimeSpan;
}
