using System.Text.Json;
using FluentAssertions;
using NUnit.Framework;
using SolSharp.Core.Primitives;
using SolSharp.Rpc.Streaming;

namespace SolSharp.Rpc.Tests.Streaming;

public static class SolanaWsClientEstablishmentTests
{
    private static readonly TimeSpan TestTimeout = TimeSpan.FromSeconds(3);

    private static TaskCompletionSource Signal() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    private static int RequestId(string request)
    {
        using var document = JsonDocument.Parse(request);
        return document.RootElement.GetProperty("id").GetInt32();
    }

    private static string Ack(string request, ulong serverId)
        => $$"""{"jsonrpc":"2.0","id":{{RequestId(request)}},"result":{{serverId}}}""";

    private static string Logs(ulong serverId)
        => """{"jsonrpc":"2.0","method":"logsNotification","params":{"subscription":__ID__,"result":{"context":{"slot":1},"value":{"signature":"healthy","err":null,"logs":[]}}}}"""
            .Replace("__ID__", serverId.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);

    private static string Account(ulong serverId, bool malformed = false)
        => (malformed
                ? """{"jsonrpc":"2.0","method":"accountNotification","params":{"subscription":__ID__,"result":{"context":{"slot":1},"value":null}}}"""
                : """{"jsonrpc":"2.0","method":"accountNotification","params":{"subscription":__ID__,"result":{"context":{"slot":1},"value":{"owner":"11111111111111111111111111111111","lamports":1,"data":["AA==","base64"],"executable":false,"rentEpoch":0,"space":1}}}}""")
            .Replace("__ID__", serverId.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);

    private static async Task WaitUntil(Func<bool> condition)
    {
        using var timeout = new CancellationTokenSource(TestTimeout);
        while (!condition())
            await Task.Delay(1, timeout.Token);
    }

    [TestFixture]
    public sealed class SubscribeLogsWithFilter
    {
        [TestCase(false)]
        [TestCase(true)]
        public async Task SharedServerId_FansOutAndUnsubscribesOnlyAfterLastCancellation(bool reverse)
        {
            // Arrange: the wire filters remain distinct until the server confirms the alias.
            var fake = new FakeWebSocketConnection();
            await using var client = new SolanaWsClient(fake);
            await client.ConnectAsync(new("wss://localhost"));
            using var firstCancellation = new CancellationTokenSource();
            using var secondCancellation = new CancellationTokenSource();
            var firstFilter = reverse ? LogsSubscriptionFilter.AllWithVotes : LogsSubscriptionFilter.All;
            var secondFilter = reverse ? LogsSubscriptionFilter.All : LogsSubscriptionFilter.AllWithVotes;
            var first = client.SubscribeLogsWithFilterAsync(firstFilter, cancellationToken: firstCancellation.Token);
            var second = client.SubscribeLogsWithFilterAsync(secondFilter, cancellationToken: secondCancellation.Token);
            await WaitUntil(() => fake.SentCount == 2);
            fake.SentSnapshot().Should().Contain(static request => request.Contains("\"all\""));
            fake.SentSnapshot().Should().Contain(static request => request.Contains("\"allWithVotes\""));

            // Act
            foreach (var request in fake.SentSnapshot())
                fake.PushFromServer(Ack(request, 10));
            var readers = await Task.WhenAll(first, second).WaitAsync(TestTimeout);
            fake.PushFromServer(Logs(10));

            // Assert
            foreach (var reader in readers)
                (await reader.ReadAsync().AsTask().WaitAsync(TestTimeout)).Value!.Signature.Should().Be("healthy");
            await firstCancellation.CancelAsync();
            fake.SentSnapshot().Should().NotContain(static request => request.Contains("logsUnsubscribe"));
            fake.PushFromServer(Logs(10));
            (await readers[1].ReadAsync().AsTask().WaitAsync(TestTimeout)).Value!.Signature.Should().Be("healthy");
            await secondCancellation.CancelAsync();
            await WaitUntil(() => client.RetainedSendOperationCount == 0);
            fake.SentSnapshot().Count(static request => request.Contains("logsUnsubscribe")).Should().Be(1);
            fake.DisposeCount.Should().Be(0);
            client.RetainedServerRouteCount.Should().Be(0);
        }

        [TestCase(false)]
        [TestCase(true)]
        public async Task Reconnect_RenegotiatesAliasesAndPreservesDistinctIdsOnOlderNodes(bool sharedInitially)
        {
            // Arrange
            var first = new FakeWebSocketConnection();
            var second = new FakeWebSocketConnection();
            var index = -1;
            var connections = new[] { first, second };
            await using var client = new SolanaWsClient(
                () => connections[Interlocked.Increment(ref index)],
                new() { ReconnectInitialDelay = TimeSpan.Zero, ReconnectMaxDelay = TimeSpan.Zero });
            await client.ConnectAsync(new("wss://localhost"));
            using var allCancellation = new CancellationTokenSource();
            using var votesCancellation = new CancellationTokenSource();
            var all = client.SubscribeLogsWithFilterAsync(LogsSubscriptionFilter.All, cancellationToken: allCancellation.Token);
            var votes = client.SubscribeLogsWithFilterAsync(LogsSubscriptionFilter.AllWithVotes, cancellationToken: votesCancellation.Token);
            await WaitUntil(() => first.SentCount == 2);
            var initial = first.SentSnapshot();
            first.PushFromServer(Ack(initial[0], 10));
            first.PushFromServer(Ack(initial[1], sharedInitially ? 10UL : 11UL));
            var readers = await Task.WhenAll(all, votes).WaitAsync(TestTimeout);

            // Act: replay is sequential, and both distinct wire filters must be sent again.
            first.Drop();
            await WaitUntil(() => second.SentCount == 1);
            second.PushFromServer(Ack(second.SentSnapshot()[0], 20));
            await WaitUntil(() => second.SentCount == 2);
            second.PushFromServer(Ack(second.SentSnapshot()[1], sharedInitially ? 21UL : 20UL));
            await WaitUntil(() => client.RetainedPendingSubscriptionReferenceCount == 0);
            second.PushFromServer(Logs(20));
            if (sharedInitially)
                second.PushFromServer(Logs(21));

            // Assert
            foreach (var reader in readers)
                (await reader.ReadAsync().AsTask().WaitAsync(TestTimeout)).Value!.Signature.Should().Be("healthy");
            await allCancellation.CancelAsync();
            await votesCancellation.CancelAsync();
            await WaitUntil(() => client.RetainedSendOperationCount == 0);
            second.SentSnapshot().Count(static request => request.Contains("logsUnsubscribe"))
                .Should().Be(sharedInitially ? 2 : 1);
            second.DisposeCount.Should().Be(0);
        }

        [TestCase(true, false)]
        [TestCase(false, false)]
        [TestCase(true, true)]
        [TestCase(false, true)]
        public async Task LastCancellationWhileAliasAckIsOutstanding_DefersCleanupUntilActualResponse(bool shared, bool abandonAlias)
        {
            // Arrange
            var fake = new FakeWebSocketConnection();
            await using var client = new SolanaWsClient(fake);
            await client.ConnectAsync(new("wss://localhost"));
            using var allCancellation = new CancellationTokenSource();
            using var votesCancellation = new CancellationTokenSource();
            var all = client.SubscribeLogsWithFilterAsync(LogsSubscriptionFilter.All, cancellationToken: allCancellation.Token);
            await WaitUntil(() => fake.SentCount == 1);
            fake.PushFromServer(Ack(fake.SentSnapshot()[0], 10));
            _ = await all;
            var votes = client.SubscribeLogsWithFilterAsync(LogsSubscriptionFilter.AllWithVotes, cancellationToken: votesCancellation.Token);
            await WaitUntil(() => fake.SentCount == 2);
            var votesRequest = fake.SentSnapshot()[1];
            if (abandonAlias)
            {
                await votesCancellation.CancelAsync();
                var cancelled = async () => await votes;
                await cancelled.Should().ThrowAsync<OperationCanceledException>();
            }

            // Act: no unsubscribe is safe until the already-sent alias request resolves.
            await allCancellation.CancelAsync();
            fake.SentSnapshot().Should().NotContain(static json => json.Contains("logsUnsubscribe"));
            var sibling = client.SubscribeAccountAsync(PublicKey.Parse("11111111111111111111111111111111"));
            await WaitUntil(() => fake.SentCount == 3);
            fake.PushFromServer(Ack(fake.SentSnapshot()[2], 30));
            var siblingReader = await sibling.WaitAsync(TestTimeout);
            fake.PushFromServer(Account(30));
            (await siblingReader.ReadAsync().AsTask().WaitAsync(TestTimeout)).Value!.Lamports.Should().Be(1);
            fake.PushFromServer(Ack(votesRequest, shared ? 10UL : 20UL));

            // Assert: matching IDs reactivate the route; older nodes' distinct ID frees the first ID.
            if (!abandonAlias)
            {
                var reader = await votes.WaitAsync(TestTimeout);
                fake.PushFromServer(Logs(shared ? 10UL : 20UL));
                (await reader.ReadAsync().AsTask().WaitAsync(TestTimeout)).Value!.Signature.Should().Be("healthy");
                await votesCancellation.CancelAsync();
            }

            await WaitUntil(() => client.RetainedSendOperationCount == 0);
            fake.SentSnapshot().Count(static json => json.Contains("logsUnsubscribe")).Should().Be(shared ? 1 : 2);
            client.RetainedAcknowledgementTombstoneCount.Should().Be(0);
            fake.DisposeCount.Should().Be(0);
        }

        [Test]
        public async Task UnansweredAlias_EndsDeferredCleanupWithinDeadline()
        {
            // Arrange
            var fake = new FakeWebSocketConnection();
            await using var client = new SolanaWsClient(
                () => fake, new() { AutoReconnect = false, SubscriptionAckTimeout = TimeSpan.FromMilliseconds(100) });
            await client.ConnectAsync(new("wss://localhost"));
            using var cancellation = new CancellationTokenSource();
            var first = client.SubscribeLogsWithFilterAsync(LogsSubscriptionFilter.All, cancellationToken: cancellation.Token);
            await WaitUntil(() => fake.SentCount == 1);
            fake.PushFromServer(Ack(fake.SentSnapshot()[0], 10));
            _ = await first;
            var unacknowledged = client.SubscribeLogsWithFilterAsync(LogsSubscriptionFilter.AllWithVotes);
            await WaitUntil(() => fake.SentCount == 2);

            // Act
            await cancellation.CancelAsync();
            var failure = async () => await unacknowledged.WaitAsync(TestTimeout);
            await failure.Should().ThrowAsync<TimeoutException>();

            // Assert
            await fake.DisposeStarted.Task.WaitAsync(TestTimeout);
            await WaitUntil(() => client.RetainedSendOperationCount == 0);
            client.RetainedServerRouteCount.Should().Be(0);
            client.RetainedAcknowledgementTombstoneCount.Should().Be(0);
        }

        [Test]
        public async Task SameServerIdWithDifferentCommitment_RejectsGeneration()
        {
            // Arrange
            var fake = new FakeWebSocketConnection();
            await using var client = new SolanaWsClient(fake);
            await client.ConnectAsync(new("wss://localhost"));
            var first = client.SubscribeLogsWithFilterAsync(LogsSubscriptionFilter.All);
            await WaitUntil(() => fake.SentCount == 1);
            fake.PushFromServer(Ack(fake.SentSnapshot()[0], 10));
            var reader = await first;
            var second = client.SubscribeLogsWithFilterAsync(LogsSubscriptionFilter.AllWithVotes, Commitment.Finalized);
            await WaitUntil(() => fake.SentCount == 2);

            // Act
            fake.PushFromServer(Ack(fake.SentSnapshot()[1], 10));

            // Assert
            var subscribeFailure = async () => await second.WaitAsync(TestTimeout);
            await subscribeFailure.Should().ThrowAsync<InvalidOperationException>();
            var readerFailure = async () => await reader.Completion.WaitAsync(TestTimeout);
            await readerFailure.Should().ThrowAsync<InvalidDataException>();
            await WaitUntil(() => fake.DisposeCount == 1);
        }

        [Test]
        public async Task LateAckForCancelledAlias_DoesNotUnsubscribeLiveSharedId()
        {
            // Arrange
            var fake = new FakeWebSocketConnection();
            await using var client = new SolanaWsClient(fake);
            await client.ConnectAsync(new("wss://localhost"));
            using var cancellation = new CancellationTokenSource();
            var abandoned = client.SubscribeLogsWithFilterAsync(LogsSubscriptionFilter.AllWithVotes, cancellationToken: cancellation.Token);
            await WaitUntil(() => fake.SentCount == 1);
            var abandonedRequest = fake.SentSnapshot()[0];
            await cancellation.CancelAsync();
            var cancelled = async () => await abandoned;
            await cancelled.Should().ThrowAsync<OperationCanceledException>();
            var live = client.SubscribeLogsWithFilterAsync(LogsSubscriptionFilter.All);
            await WaitUntil(() => fake.SentCount == 2);
            fake.PushFromServer(Ack(fake.SentSnapshot()[1], 10));
            var reader = await live;

            // Act
            fake.PushFromServer(Ack(abandonedRequest, 10));
            await WaitUntil(() => client.RetainedAcknowledgementTombstoneCount == 0);
            fake.PushFromServer(Logs(10));

            // Assert
            (await reader.ReadAsync().AsTask().WaitAsync(TestTimeout)).Value!.Signature.Should().Be("healthy");
            fake.SentSnapshot().Should().NotContain(static request => request.Contains("logsUnsubscribe"));
            fake.DisposeCount.Should().Be(0);
        }
    }

    [TestFixture]
    public sealed class SubscribeEstablishmentDeadline
    {
        [Test]
        public async Task SinglePendingSlot_LateAcknowledgementReleasesAbandonedRequestBudget()
        {
            // Arrange
            var fake = new FakeWebSocketConnection();
            await using var client = new SolanaWsClient(
                () => fake, new() { AutoReconnect = false, MaxPendingSubscriptionRequests = 1 });
            await client.ConnectAsync(new("wss://localhost"));
            using var abandonedCancellation = new CancellationTokenSource();
            var abandoned = client.SubscribeLogsWithFilterAsync(LogsSubscriptionFilter.All, cancellationToken: abandonedCancellation.Token);
            await WaitUntil(() => fake.SentCount == 1);
            var request = fake.SentSnapshot()[0];
            await abandonedCancellation.CancelAsync();
            var cancelled = async () => await abandoned;
            await cancelled.Should().ThrowAsync<OperationCanceledException>();
            client.RetainedAcknowledgementTombstoneCount.Should().Be(1);
            var pendingLimitRequest = client.SubscribeLogsWithFilterAsync(LogsSubscriptionFilter.AllWithVotes);
            var rejected = async () => await pendingLimitRequest;
            await rejected.Should().ThrowAsync<InvalidOperationException>();

            // Act
            fake.PushFromServer(Ack(request, 10));
            await WaitUntil(() => fake.SentCount == 2 && client.RetainedSendOperationCount == 0);
            using var liveCancellation = new CancellationTokenSource();
            var subscribe = client.SubscribeLogsWithFilterAsync(LogsSubscriptionFilter.AllWithVotes, cancellationToken: liveCancellation.Token);
            await WaitUntil(() => fake.SentCount == 3);
            fake.PushFromServer(Ack(fake.SentSnapshot()[2], 20));
            var reader = await subscribe.WaitAsync(TestTimeout);
            fake.PushFromServer(Logs(20));

            // Assert
            (await reader.ReadAsync().AsTask().WaitAsync(TestTimeout)).Value!.Signature.Should().Be("healthy");
            await liveCancellation.CancelAsync();
            await WaitUntil(() => client.RetainedSendOperationCount == 0);
            fake.SentSnapshot().Count(static json => json.Contains("logsUnsubscribe")).Should().Be(2);
            client.RetainedAcknowledgementTombstoneCount.Should().Be(0);
            client.RetainedPendingSubscriptionReferenceCount.Should().Be(0);
            fake.DisposeCount.Should().Be(0);
        }

        [TestCase(false)]
        [TestCase(true)]
        public async Task StalledPhysicalSend_FailsBeforeGateReleaseAndDrainsTransport(bool ignoresCancellation)
        {
            // Arrange
            var entered = Signal();
            var release = Signal();
            var fake = new FakeWebSocketConnection
            {
                SendBehavior = async (_, token) =>
                {
                    entered.TrySetResult();
                    if (ignoresCancellation)
                        await release.Task;
                    else
                        await release.Task.WaitAsync(token);
                },
                DisposeBehavior = () =>
                {
                    release.TrySetResult();
                    return ValueTask.CompletedTask;
                }
            };
            await using var client = new SolanaWsClient(
                () => fake, new() { AutoReconnect = false, SubscriptionAckTimeout = TimeSpan.FromMilliseconds(100) });
            await client.ConnectAsync(new("wss://localhost"));

            // Act
            var subscribe = client.SubscribeLogsWithFilterAsync(LogsSubscriptionFilter.All);
            await entered.Task.WaitAsync(TestTimeout);

            // Assert: only client-owned timeout/disposal can release this transport.
            var failure = async () => await subscribe.WaitAsync(TestTimeout);
            await failure.Should().ThrowAsync<TimeoutException>();
            await WaitUntil(() => fake.DisposeCount == 1 && client.RetainedSendOperationCount == 0);
            client.RetainedPendingSubscriptionReferenceCount.Should().Be(0);
            client.RetainedAcknowledgementTombstoneCount.Should().Be(0);
        }

        [Test]
        public async Task QueuedSubscribe_EndsWithoutManuallyReleasingStalledWriter()
        {
            // Arrange: the server ACKs a request whose physical send is still outstanding.
            var entered = Signal();
            var release = Signal();
            string? request = null;
            var fake = new FakeWebSocketConnection
            {
                SendBehavior = async (json, _) =>
                {
                    request = json;
                    entered.TrySetResult();
                    await release.Task;
                },
                DisposeBehavior = () =>
                {
                    release.TrySetResult();
                    return ValueTask.CompletedTask;
                }
            };
            await using var client = new SolanaWsClient(
                () => fake, new() { AutoReconnect = false, SubscriptionAckTimeout = TimeSpan.FromMilliseconds(200) });
            await client.ConnectAsync(new("wss://localhost"));
            var first = client.SubscribeLogsWithFilterAsync(LogsSubscriptionFilter.All);
            await entered.Task.WaitAsync(TestTimeout);
            fake.PushFromServer(Ack(request!, 10));
            var reader = await first.WaitAsync(TestTimeout);

            // Act
            var queued = client.SubscribeLogsWithFilterAsync(LogsSubscriptionFilter.AllWithVotes);
            await WaitUntil(() => queued.IsCompleted);

            // Assert: the queued request cannot outlive the blocked writer's finite deadline.
            var failure = async () => await queued;
            await failure.Should().ThrowAsync<Exception>()
                .Where(static exception => exception is TimeoutException || exception is InvalidOperationException);
            await WaitUntil(() => fake.DisposeCount == 1 && client.RetainedSendOperationCount == 0);
            fake.SentCount.Should().Be(1, "the queued request never reached the physical transport");
            var channelFailure = async () => await reader.Completion.WaitAsync(TestTimeout);
            await channelFailure.Should().ThrowAsync<TimeoutException>();
        }

        [Test]
        public async Task StalledReplaySend_ReconnectsAndReplaysHealthySibling()
        {
            // Arrange
            var first = new FakeWebSocketConnection();
            var replayEntered = Signal();
            var stalled = new FakeWebSocketConnection
            {
                SendBehavior = async (_, token) =>
                {
                    replayEntered.TrySetResult();
                    await Task.Delay(Timeout.InfiniteTimeSpan, token);
                }
            };
            var recovered = new FakeWebSocketConnection();
            recovered.SendBehavior = (json, _) =>
            {
                recovered.PushFromServer(Ack(json, json.Contains("accountSubscribe", StringComparison.Ordinal) ? 20UL : 10UL));
                return ValueTask.CompletedTask;
            };
            var connections = new[] { first, stalled, recovered };
            var index = -1;
            await using var client = new SolanaWsClient(
                () => connections[Interlocked.Increment(ref index)],
                new()
                {
                    ReconnectInitialDelay = TimeSpan.Zero,
                    ReconnectMaxDelay = TimeSpan.Zero,
                    SubscriptionAckTimeout = TimeSpan.FromMilliseconds(200)
                });
            await client.ConnectAsync(new("wss://localhost"));
            var anchor = client.SubscribeLogsWithFilterAsync(LogsSubscriptionFilter.All);
            await WaitUntil(() => first.SentCount == 1);
            first.PushFromServer(Ack(first.SentSnapshot()[0], 10));
            _ = await anchor;
            var subscribe = client.SubscribeAccountAsync(PublicKey.Parse("11111111111111111111111111111111"));
            await WaitUntil(() => first.SentCount == 2);
            first.PushFromServer(Ack(first.SentSnapshot()[1], 20));
            var healthy = await subscribe;

            // Act
            first.Drop();
            await replayEntered.Task.WaitAsync(TestTimeout);
            await WaitUntil(() => recovered.SentSnapshot().Any(static json => json.Contains("accountSubscribe")));
            recovered.PushFromServer(Account(20));

            // Assert
            (await healthy.ReadAsync().AsTask().WaitAsync(TestTimeout)).Value!.Lamports.Should().Be(1);
            stalled.DisposeCount.Should().Be(1);
            recovered.DisposeCount.Should().Be(0);
            await WaitUntil(() => client.RetainedSendOperationCount == 0);
        }

        [Test]
        public async Task EpochEndsBeforeReceiveLoopObservesDrop_QueuedSubscribeReportsConnectionFailure()
        {
            // Arrange: keep receive routing gated so send cancellation wins before EndGeneration.
            var fake = new FakeWebSocketConnection();
            await using var client = new SolanaWsClient(
                () => fake, new() { AutoReconnect = false, MaxPendingSubscriptionRequests = 1 });
            await client.ConnectAsync(new("wss://localhost"));
            using var logsCancellation = new CancellationTokenSource();
            using var accountCancellation = new CancellationTokenSource();
            using var queuedCancellation = new CancellationTokenSource();
            var logs = client.SubscribeLogsWithFilterAsync(LogsSubscriptionFilter.All, cancellationToken: logsCancellation.Token);
            await WaitUntil(() => fake.SentCount == 1);
            fake.PushFromServer(Ack(fake.SentSnapshot()[0], 10));
            _ = await logs;
            var account = client.SubscribeAccountAsync(PublicKey.Parse("11111111111111111111111111111111"), cancellationToken: accountCancellation.Token);
            await WaitUntil(() => fake.SentCount == 2);
            fake.PushFromServer(Ack(fake.SentSnapshot()[1], 20));
            _ = await account;
            var receiveEntered = Signal();
            var releaseReceive = Signal();
            var sendEntered = Signal();
            var releaseSend = Signal();
            fake.ReceiveMessageBehavior = async (_, _) =>
            {
                receiveEntered.TrySetResult();
                await releaseReceive.Task;
            };
            fake.SendBehavior = async (_, _) =>
            {
                sendEntered.TrySetResult();
                await releaseSend.Task;
            };
            fake.DisposeBehavior = () =>
            {
                releaseSend.TrySetResult();
                return ValueTask.CompletedTask;
            };
            fake.PushFromServer("""{"jsonrpc":"2.0"}""");
            await receiveEntered.Task.WaitAsync(TestTimeout);

            try
            {
                await logsCancellation.CancelAsync();
                await sendEntered.Task.WaitAsync(TestTimeout);
                var queued = client.SubscribeLogsWithFilterAsync(LogsSubscriptionFilter.AllWithVotes, cancellationToken: queuedCancellation.Token);
                client.RetainedPendingSubscriptionReferenceCount.Should().Be(1);

                // Act: exceeding the cleanup cap ends the epoch while receive is still gated.
                await accountCancellation.CancelAsync();
                await fake.DisposeStarted.Task.WaitAsync(TestTimeout);
                await WaitUntil(() => queued.IsCompleted);

                // Assert: the uncancelled caller receives a connection failure, never an epoch token.
                var failure = async () => await queued;
                await failure.Should().ThrowAsync<InvalidOperationException>();
                queuedCancellation.IsCancellationRequested.Should().BeFalse();
                releaseReceive.Task.IsCompleted.Should().BeFalse();
                await WaitUntil(() => client.RetainedSendOperationCount == 0);
                fake.SentSnapshot().Should().NotContain(static json => json.Contains("allWithVotes"));
            }
            finally
            {
                releaseReceive.TrySetResult();
                releaseSend.TrySetResult();
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public async Task ReceiveDropDuringReplay_DisposesBeforeJoiningCancellationInsensitiveSend(bool acknowledgeReplay)
        {
            // Arrange: only disposal can release this physical send; its deadline exceeds the watchdog.
            var first = new FakeWebSocketConnection();
            var entered = Signal();
            var release = Signal();
            string? replayRequest = null;
            var replay = new FakeWebSocketConnection
            {
                SendBehavior = async (json, _) =>
                {
                    replayRequest = json;
                    entered.TrySetResult();
                    await release.Task;
                },
                DisposeBehavior = () =>
                {
                    release.TrySetResult();
                    return ValueTask.CompletedTask;
                }
            };
            var recovered = new FakeWebSocketConnection();
            recovered.SendBehavior = (json, _) =>
            {
                recovered.PushFromServer(Ack(json, 20));
                return ValueTask.CompletedTask;
            };
            var connections = new[] { first, replay, recovered };
            var index = -1;
            await using var client = new SolanaWsClient(
                () => connections[Interlocked.Increment(ref index)],
                new() { ReconnectInitialDelay = TimeSpan.Zero, ReconnectMaxDelay = TimeSpan.Zero });
            await client.ConnectAsync(new("wss://localhost"));
            var subscribe = client.SubscribeLogsWithFilterAsync(LogsSubscriptionFilter.All);
            await WaitUntil(() => first.SentCount == 1);
            first.PushFromServer(Ack(first.SentSnapshot()[0], 10));
            var healthy = await subscribe;
            first.Drop();
            await entered.Task.WaitAsync(TestTimeout);
            if (acknowledgeReplay)
            {
                replay.PushFromServer(Ack(replayRequest!, 15));
                await WaitUntil(() => client.RetainedPendingSubscriptionReferenceCount == 0);
            }

            // Act
            replay.Drop();
            await replay.DisposeStarted.Task.WaitAsync(TestTimeout);
            await WaitUntil(() => recovered.SentCount == 1);
            recovered.PushFromServer(Logs(20));

            // Assert
            (await healthy.ReadAsync().AsTask().WaitAsync(TestTimeout)).Value!.Signature.Should().Be("healthy");
            await WaitUntil(() => client.RetainedSendOperationCount == 0);
            release.Task.IsCompletedSuccessfully.Should().BeTrue();
            replay.DisposeCount.Should().Be(1);
            client.RetainedPendingSubscriptionReferenceCount.Should().Be(0);
            recovered.DisposeCount.Should().Be(0);
        }

        [Test]
        public async Task PendingAliasCancellationThenReceiveDrop_DrainsDeferredCleanupAndReusesSingleSlot()
        {
            // Arrange
            var first = new FakeWebSocketConnection();
            var recovered = new FakeWebSocketConnection();
            var connections = new[] { first, recovered };
            var index = -1;
            await using var client = new SolanaWsClient(
                () => connections[Interlocked.Increment(ref index)],
                new()
                {
                    ReconnectInitialDelay = TimeSpan.Zero,
                    ReconnectMaxDelay = TimeSpan.Zero,
                    MaxPendingSubscriptionRequests = 1
                });
            await client.ConnectAsync(new("wss://localhost"));
            using var allCancellation = new CancellationTokenSource();
            using var votesCancellation = new CancellationTokenSource();
            var all = client.SubscribeLogsWithFilterAsync(LogsSubscriptionFilter.All, cancellationToken: allCancellation.Token);
            await WaitUntil(() => first.SentCount == 1);
            first.PushFromServer(Ack(first.SentSnapshot()[0], 10));
            _ = await all;
            var votes = client.SubscribeLogsWithFilterAsync(LogsSubscriptionFilter.AllWithVotes, cancellationToken: votesCancellation.Token);
            await WaitUntil(() => first.SentCount == 2);
            await allCancellation.CancelAsync();
            await votesCancellation.CancelAsync();
            var cancelled = async () => await votes;
            await cancelled.Should().ThrowAsync<OperationCanceledException>();
            client.RetainedSendOperationCount.Should().Be(1);

            // Act
            first.Drop();
            await WaitUntil(() => recovered.ConnectCount == 1 && client.RetainedSendOperationCount == 0);
            client.RetainedAcknowledgementTombstoneCount.Should().Be(0);
            client.RetainedServerRouteCount.Should().Be(0);
            client.RetainedCancellationRegistrationCount.Should().Be(0);
            var subscribe = client.SubscribeLogsWithFilterAsync(LogsSubscriptionFilter.AllWithVotes);
            await WaitUntil(() => recovered.SentCount == 1);
            recovered.PushFromServer(Ack(recovered.SentSnapshot()[0], 20));
            var reader = await subscribe.WaitAsync(TestTimeout);
            recovered.PushFromServer(Logs(20));

            // Assert
            (await reader.ReadAsync().AsTask().WaitAsync(TestTimeout)).Value!.Signature.Should().Be("healthy");
            client.RetainedPendingSubscriptionReferenceCount.Should().Be(0);
            recovered.DisposeCount.Should().Be(0);
        }

        [Test]
        public async Task CoalescedWaiterCancellation_DoesNotCancelSharedPhysicalSend()
        {
            // Arrange
            var entered = Signal();
            var release = Signal();
            string? request = null;
            var fake = new FakeWebSocketConnection
            {
                SendBehavior = async (json, token) =>
                {
                    request = json;
                    entered.TrySetResult();
                    await release.Task.WaitAsync(token);
                }
            };
            await using var client = new SolanaWsClient(
                () => fake, new() { AutoReconnect = false, SubscriptionAckTimeout = TimeSpan.FromSeconds(2) });
            await client.ConnectAsync(new("wss://localhost"));
            using var cancellation = new CancellationTokenSource();
            var first = client.SubscribeLogsWithFilterAsync(LogsSubscriptionFilter.All, cancellationToken: cancellation.Token);
            await entered.Task.WaitAsync(TestTimeout);
            var second = client.SubscribeLogsWithFilterAsync(LogsSubscriptionFilter.All);

            try
            {
                // Act
                await cancellation.CancelAsync();
                var cancelled = async () => await first.WaitAsync(TestTimeout);
                await cancelled.Should().ThrowAsync<OperationCanceledException>();
                fake.PushFromServer(Ack(request!, 10));
                var reader = await second.WaitAsync(TestTimeout);
                fake.PushFromServer(Logs(10));

                // Assert: an ACK can commit while the send task is still outstanding.
                (await reader.ReadAsync().AsTask().WaitAsync(TestTimeout)).Value!.Signature.Should().Be("healthy");
                fake.DisposeCount.Should().Be(0);
                release.Task.IsCompleted.Should().BeFalse();
            }
            finally
            {
                release.TrySetResult();
            }

            await WaitUntil(() => client.RetainedSendOperationCount == 0);
            fake.SentCount.Should().Be(1);
            client.RetainedPendingSubscriptionReferenceCount.Should().Be(0);
        }
    }

    [TestFixture]
    public sealed class RouteNotification
    {
        [TestCase("overflow")]
        [TestCase("malformed")]
        [TestCase("lateAck")]
        public async Task BlockedCleanup_DoesNotBlockHealthyNotification(string cause)
        {
            // Arrange
            var fake = new FakeWebSocketConnection();
            await using var client = new SolanaWsClient(
                () => fake,
                new() { AutoReconnect = false, SubscriptionBufferCapacity = 1, SubscriptionAckTimeout = TimeSpan.FromSeconds(2) });
            await client.ConnectAsync(new("wss://localhost"));
            var healthySubscribe = client.SubscribeLogsWithFilterAsync(LogsSubscriptionFilter.All);
            await WaitUntil(() => fake.SentCount == 1);
            fake.PushFromServer(Ack(fake.SentSnapshot()[0], 10));
            var healthy = await healthySubscribe;
            using var badCancellation = new CancellationTokenSource();
            var badSubscribe = client.SubscribeAccountAsync(PublicKey.Parse("11111111111111111111111111111111"), cancellationToken: badCancellation.Token);
            await WaitUntil(() => fake.SentCount == 2);
            var badRequest = fake.SentSnapshot()[1];
            if (cause == "lateAck")
            {
                await badCancellation.CancelAsync();
                var cancelled = async () => await badSubscribe;
                await cancelled.Should().ThrowAsync<OperationCanceledException>();
            }
            else
            {
                fake.PushFromServer(Ack(badRequest, 20));
                _ = await badSubscribe;
            }

            var cleanupEntered = Signal();
            var releaseCleanup = Signal();
            fake.SendBehavior = async (json, token) =>
            {
                if (!json.Contains("accountUnsubscribe", StringComparison.Ordinal))
                    return;
                cleanupEntered.TrySetResult();
                await releaseCleanup.Task.WaitAsync(token);
            };

            try
            {
                // Act
                if (cause == "lateAck")
                    fake.PushFromServer(Ack(badRequest, 20));
                else
                {
                    fake.PushFromServer(Account(20, malformed: cause == "malformed"));
                    if (cause == "overflow")
                        fake.PushFromServer(Account(20));
                }

                await cleanupEntered.Task.WaitAsync(TestTimeout);
                fake.PushFromServer(Logs(10));

                // Assert: this read must finish while cleanup's physical send is still gated.
                (await healthy.ReadAsync().AsTask().WaitAsync(TestTimeout)).Value!.Signature.Should().Be("healthy");
                releaseCleanup.Task.IsCompleted.Should().BeFalse();
                fake.DisposeCount.Should().Be(0);
            }
            finally
            {
                releaseCleanup.TrySetResult();
            }

            await WaitUntil(() => client.RetainedSendOperationCount == 0);
            fake.SentSnapshot().Count(static json => json.Contains("accountUnsubscribe")).Should().Be(1);
        }

        [Test]
        public async Task RepeatedOverflow_CapsCleanupAndDrainsOnDispose()
        {
            // Arrange
            var fake = new FakeWebSocketConnection();
            var client = new SolanaWsClient(
                () => fake,
                new()
                {
                    AutoReconnect = false,
                    MaxPendingSubscriptionRequests = 2,
                    SubscriptionBufferCapacity = 1,
                    SubscriptionAckTimeout = TimeSpan.FromSeconds(2)
                });
            try
            {
                await client.ConnectAsync(new("wss://localhost"));
                for (var index = 0; index < 3; index++)
                {
                    var keyBytes = new byte[32];
                    keyBytes[0] = (byte)(index + 1);
                    var subscribe = client.SubscribeAccountAsync(new(keyBytes));
                    await WaitUntil(() => fake.SentCount == index + 1);
                    fake.PushFromServer(Ack(fake.SentSnapshot()[index], (ulong)(20 + index)));
                    _ = await subscribe;
                }

                var cleanupEntered = Signal();
                fake.SendBehavior = async (_, token) =>
                {
                    cleanupEntered.TrySetResult();
                    await Task.Delay(Timeout.InfiniteTimeSpan, token);
                };

                // Act
                fake.PushFromServer(Account(20));
                fake.PushFromServer(Account(20));
                await cleanupEntered.Task.WaitAsync(TestTimeout);
                fake.PushFromServer(Account(21));
                fake.PushFromServer(Account(21));
                await WaitUntil(() => client.RetainedSendOperationCount == 2);
                fake.PushFromServer(Account(22));
                fake.PushFromServer(Account(22));
                await fake.DisposeStarted.Task.WaitAsync(TestTimeout);
            }
            finally
            {
                await client.DisposeAsync().AsTask().WaitAsync(TestTimeout);
            }

            // Assert: excess cleanup ends the epoch instead of retaining more pending sends.
            client.RetainedSendOperationCount.Should().Be(0);
            client.RetainedServerRouteCount.Should().Be(0);
            client.RetainedPendingSubscriptionReferenceCount.Should().Be(0);
            fake.DisposeCount.Should().Be(1);
        }
    }
}
