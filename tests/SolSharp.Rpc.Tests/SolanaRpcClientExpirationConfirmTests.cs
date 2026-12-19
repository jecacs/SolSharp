using System.Globalization;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using NUnit.Framework;
using SolSharp.Core.Primitives;
using SolSharp.Rpc.Protocol;

namespace SolSharp.Rpc.Tests;

public static class SolanaRpcClientExpirationConfirmTests
{
    private const string Missing = """{"context":{"slot":1},"value":[null]}""";
    private const string Confirmed = """{"context":{"slot":1},"value":[{"slot":10,"confirmations":5,"status":{"Ok":null},"err":null,"confirmationStatus":"confirmed"}]}""";
    private const string Processed = """{"context":{"slot":1},"value":[{"slot":10,"confirmations":0,"status":{"Ok":null},"err":null,"confirmationStatus":"processed"}]}""";
    private const string Finalized = """{"context":{"slot":1},"value":[{"slot":10,"confirmations":null,"status":{"Ok":null},"err":null,"confirmationStatus":"finalized"}]}""";
    private const string Failed = """{"context":{"slot":1},"value":[{"slot":10,"confirmations":5,"status":{"Err":"AccountNotFound"},"err":"AccountNotFound","confirmationStatus":"confirmed"}]}""";

    private static (SolanaRpcClient Client, RecordingHandler Handler) Make(params string[] results)
    {
        var queue = new Queue<string>(results);
        var handler = new RecordingHandler((_, _) => Task.FromResult(queue.Dequeue()));
        return (new(new(handler) { BaseAddress = new("http://localhost") }), handler);
    }

    private static string Method(string request)
    {
        using var document = JsonDocument.Parse(request);
        return document.RootElement.GetProperty("method").GetString()!;
    }

    [TestFixture]
    public sealed class ConfirmTransactionUntilExpiredAsync
    {
        [TestCase(Commitment.Processed)]
        [TestCase(Commitment.Confirmed)]
        [TestCase(Commitment.Finalized)]
        public async Task ReachedCommitment_ReturnsStatusWithoutCheckingHeight(Commitment commitment)
        {
            // Arrange
            var result = commitment switch
            {
                Commitment.Processed => Processed,
                Commitment.Finalized => Finalized,
                _ => Confirmed
            };
            var (client, handler) = Make(result);

            // Act
            var status = await client.ConfirmTransactionUntilExpiredAsync("Sig111", 10, commitment);

            // Assert
            status.IsError.Should().BeFalse();
            handler.Requests.Should().ContainSingle();
            Method(handler.Requests[0]).Should().Be("getSignatureStatuses");
        }

        [Test]
        public async Task ProcessedThenConfirmed_HistoryDisabled_UsesOnlyRecentCache()
        {
            // Arrange
            var responses = new Queue<string>([Processed, Confirmed]);
            var handler = new RecordingHandler((_, _) => Task.FromResult(responses.Dequeue())) { HistoryDisabled = true };
            var client = new SolanaRpcClient(new(handler) { BaseAddress = new("http://localhost") });

            // Act
            var status = await client.ConfirmTransactionUntilExpiredAsync("Sig111", 10);

            // Assert
            status.ConfirmationStatus.Should().Be("confirmed");
            handler.Requests.Should().HaveCount(2).And.OnlyContain(static request =>
                request.Contains("\"searchTransactionHistory\":false", StringComparison.Ordinal));
        }

        [TestCase(false)]
        [TestCase(true)]
        public async Task RequiredHistoryUnavailable_PropagatesRpcErrorWithoutClaimingExpiry(bool previouslyLanded)
        {
            // Arrange
            var responses = new Queue<string>(previouslyLanded ? [Processed, Missing, "11"] : [Missing, "11"]);
            var handler = new RecordingHandler((_, _) => Task.FromResult(responses.Dequeue())) { HistoryDisabled = true };
            var client = new SolanaRpcClient(new(handler) { BaseAddress = new("http://localhost") });

            // Act
            var act = () => client.ConfirmTransactionUntilExpiredAsync("Sig111", 10);

            // Assert
            var exception = (await act.Should().ThrowAsync<RpcException>()).Which;
            exception.Code.Should().Be(-32011);
            handler.Requests.Should().HaveCount(previouslyLanded ? 4 : 3);
            handler.Requests[^1].Should().Contain("\"searchTransactionHistory\":true");
        }

        [TestCase(false, false)]
        [TestCase(false, true)]
        [TestCase(true, false)]
        [TestCase(true, true)]
        public async Task WrongStatusCount_ThrowsProtocolErrorBeforeConfirmationOrExpiry(bool finalLookup, bool extraStatus)
        {
            // Arrange
            var malformed = extraStatus ? Confirmed[..^2] + ",null]}" : "{\"context\":{\"slot\":1},\"value\":[]}";
            var (client, handler) = finalLookup ? Make(Missing, "11", malformed) : Make(malformed);

            // Act
            var act = () => client.ConfirmTransactionUntilExpiredAsync("Sig111", 10);

            // Assert
            await act.Should().ThrowAsync<JsonException>();
            handler.Requests.Should().HaveCount(finalLookup ? 3 : 1);
        }

        [Test]
        public async Task ConfirmedFailure_ReturnsFailedStatus()
        {
            // Arrange
            var (client, _) = Make(Failed);

            // Act
            var status = await client.ConfirmTransactionUntilExpiredAsync("Sig111", 10);

            // Assert
            status.IsError.Should().BeTrue();
            status.Err!.Value.GetString().Should().Be("AccountNotFound");
        }

        [Test]
        public async Task MissingAfterHeightBoundaryAndHistoryLookup_ThrowsExpiration()
        {
            // Arrange
            var (client, handler) = Make(Missing, "11", Missing);

            // Act
            var act = () => client.ConfirmTransactionUntilExpiredAsync("Sig111", 10, Commitment.Finalized);

            // Assert
            var exception = (await act.Should().ThrowAsync<TransactionExpiredException>()).Which;
            exception.Signature.Should().Be("Sig111");
            exception.LastValidBlockHeight.Should().Be(10);
            exception.Message.Should().Contain("Sig111").And.Contain("10");
            handler.Requests.Select(Method).Should().Equal("getSignatureStatuses", "getBlockHeight", "getSignatureStatuses");
            handler.Requests[1].Should().Contain("\"commitment\":\"finalized\"");
            handler.Requests[0].Should().Contain("\"searchTransactionHistory\":false");
            handler.Requests[2].Should().Contain("\"searchTransactionHistory\":true");
        }

        [Test]
        public async Task HeightEqualsLastValidBlockHeight_KeepsPolling()
        {
            // Arrange
            var (client, handler) = Make(Missing, "10", Confirmed);

            // Act
            var status = await client.ConfirmTransactionUntilExpiredAsync("Sig111", 10);

            // Assert
            status.ConfirmationStatus.Should().Be("confirmed");
            handler.Requests.Select(Method).Should().Equal("getSignatureStatuses", "getBlockHeight", "getSignatureStatuses");
            handler.Requests[1].Should().Contain("\"commitment\":\"confirmed\"");
        }

        [Test]
        public async Task TransactionLandsDuringHeightCheck_HistoryLookupReturnsSuccess()
        {
            // Arrange
            var (client, handler) = Make(Missing, "11", Confirmed);

            // Act
            var status = await client.ConfirmTransactionUntilExpiredAsync("Sig111", 10);

            // Assert
            status.ConfirmationStatus.Should().Be("confirmed");
            handler.Requests[2].Should().Contain("\"searchTransactionHistory\":true");
        }

        [Test]
        public async Task HistoryFindsLowerCommitment_WaitsForFinalizationWithoutExpiration()
        {
            // Arrange
            var (client, handler) = Make(Missing, "11", Processed, Finalized);

            // Act
            var status = await client.ConfirmTransactionUntilExpiredAsync("Sig111", 10, Commitment.Finalized);

            // Assert
            status.ConfirmationStatus.Should().Be("finalized");
            handler.Requests.Select(Method).Should().Equal(
                "getSignatureStatuses", "getBlockHeight", "getSignatureStatuses", "getSignatureStatuses");
            handler.Requests[3].Should().Contain("\"searchTransactionHistory\":false");
        }

        [Test]
        public async Task PreviouslyLandedStatusDisappears_ValidHeightKeepsWaiting()
        {
            // Arrange
            var (client, handler) = Make(Processed, Missing, "10", Finalized);

            // Act
            var status = await client.ConfirmTransactionUntilExpiredAsync("Sig111", 10, Commitment.Finalized);

            // Assert
            status.ConfirmationStatus.Should().Be("finalized");
            handler.Requests.Select(Method).Should().Equal(
                "getSignatureStatuses", "getSignatureStatuses", "getBlockHeight", "getSignatureStatuses");
            handler.Requests[1].Should().Contain("\"searchTransactionHistory\":false");
            handler.Requests[3].Should().Contain("\"searchTransactionHistory\":false");
        }

        [Test]
        public async Task PreviouslyLandedStatusDisappears_ExpiresAfterHeightAndFinalHistoryCheck()
        {
            // Arrange
            var (client, handler) = Make(Processed, Missing, "11", Missing);

            // Act
            var act = () => client.ConfirmTransactionUntilExpiredAsync("Sig111", 10, Commitment.Finalized);

            // Assert
            await act.Should().ThrowAsync<TransactionExpiredException>();
            handler.Requests.Select(Method).Should().Equal(
                "getSignatureStatuses", "getSignatureStatuses", "getBlockHeight", "getSignatureStatuses");
            handler.Requests[1].Should().Contain("\"searchTransactionHistory\":false");
            handler.Requests[3].Should().Contain("\"searchTransactionHistory\":true");
        }

        [TestCase(false)]
        [TestCase(true)]
        public async Task Timeout_RemainsDistinctFromExpiration(bool landed)
        {
            // Arrange
            var (client, handler) = landed ? Make(Processed) : Make(Missing, "10");

            // Act
            var act = () => client.ConfirmTransactionUntilExpiredAsync(
                "Sig111", 10, Commitment.Finalized, TimeSpan.FromMilliseconds(50));

            // Assert
            await act.Should().ThrowAsync<TimeoutException>();
            handler.Requests.Should().HaveCount(landed ? 1 : 2);
        }

        [TestCase(false)]
        [TestCase(true)]
        public async Task LargeOrInfiniteTimeout_IsAccepted(bool infinite)
        {
            // Arrange
            var (client, _) = Make(Confirmed);

            // Act
            var status = await client.ConfirmTransactionUntilExpiredAsync(
                "Sig111", 10, timeout: infinite ? Timeout.InfiniteTimeSpan : TimeSpan.FromDays(100));

            // Assert
            status.IsError.Should().BeFalse();
        }

        [Test]
        public async Task ZeroTimeout_ThrowsTimeoutBeforeRequest()
        {
            // Arrange
            var (client, handler) = Make();

            // Act
            var act = () => client.ConfirmTransactionUntilExpiredAsync("Sig111", 10, timeout: TimeSpan.Zero);

            // Assert
            await act.Should().ThrowAsync<TimeoutException>();
            handler.Requests.Should().BeEmpty();
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase(" ")]
        public async Task InvalidSignature_ThrowsBeforeRequest(string? signature)
        {
            // Arrange
            var (client, handler) = Make();

            // Act
            var act = () => client.ConfirmTransactionUntilExpiredAsync(signature!, 10);

            // Assert
            await act.Should().ThrowAsync<ArgumentException>();
            handler.Requests.Should().BeEmpty();
        }

        [TestCase(false)]
        [TestCase(true)]
        public async Task InvalidCommitmentOrTimeout_ThrowsBeforeRequest(bool invalidCommitment)
        {
            // Arrange
            var (client, handler) = Make();

            // Act
            var act = () => client.ConfirmTransactionUntilExpiredAsync(
                "Sig111",
                10,
                invalidCommitment ? (Commitment)99 : Commitment.Confirmed,
                invalidCommitment ? null : TimeSpan.FromSeconds(-2));

            // Assert
            await act.Should().ThrowAsync<ArgumentOutOfRangeException>();
            handler.Requests.Should().BeEmpty();
        }

        [Test]
        public async Task CancelledCaller_TakesPrecedenceOverZeroTimeout()
        {
            // Arrange
            var (client, handler) = Make();
            using var cancellation = new CancellationTokenSource();
            await cancellation.CancelAsync();
            var token = cancellation.Token;

            // Act
            var act = () => client.ConfirmTransactionUntilExpiredAsync(
                "Sig111", 10, timeout: TimeSpan.Zero, cancellationToken: token);

            // Assert
            await act.Should().ThrowAsync<OperationCanceledException>();
            handler.Requests.Should().BeEmpty();
        }

        [TestCase(false)]
        [TestCase(true)]
        public async Task InFlightRequest_CancellationAndTimeoutStayDistinct(bool callerCancels)
        {
            // Arrange
            var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var handler = new RecordingHandler(async (_, token) =>
            {
                started.TrySetResult();
                await Task.Delay(Timeout.InfiniteTimeSpan, token);
                return Missing;
            });
            var client = new SolanaRpcClient(new(handler) { BaseAddress = new("http://localhost") });
            using var cancellation = new CancellationTokenSource();

            // Act
            var task = client.ConfirmTransactionUntilExpiredAsync(
                "Sig111",
                10,
                timeout: callerCancels ? Timeout.InfiniteTimeSpan : TimeSpan.FromMilliseconds(50),
                cancellationToken: cancellation.Token);
            await started.Task.WaitAsync(TimeSpan.FromSeconds(1));
            if (callerCancels)
                await cancellation.CancelAsync();

            // Assert
            var act = async () => await task;
            if (callerCancels)
                await act.Should().ThrowAsync<OperationCanceledException>();
            else
                await act.Should().ThrowAsync<TimeoutException>();
        }

        [Test]
        public async Task RpcError_PropagatesWithoutRetry()
        {
            // Arrange
            var handler = new RecordingHandler((_, _) => Task.FromResult("null")) { Error = true };
            var client = new SolanaRpcClient(new(handler) { BaseAddress = new("http://localhost") });

            // Act
            var act = () => client.ConfirmTransactionUntilExpiredAsync("Sig111", 10);

            // Assert
            await act.Should().ThrowAsync<RpcException>();
            handler.Requests.Should().ContainSingle();
        }
    }

    [TestFixture]
    public sealed class SendAndConfirmTransactionUntilExpiredAsync
    {
        [Test]
        public async Task DefaultSendOptions_MatchFinalizedCommitmentAndSendOnce()
        {
            // Arrange
            var (client, handler) = Make("\"Sig111\"", Finalized);

            // Act
            var signature = await client.SendAndConfirmTransactionUntilExpiredAsync([1, 2, 3], 10, commitment: Commitment.Finalized);

            // Assert
            signature.Should().Be("Sig111");
            handler.Requests.Select(Method).Should().Equal("sendTransaction", "getSignatureStatuses");
            handler.Requests[0].Should().Contain("\"preflightCommitment\":\"finalized\"").And.Contain("AQID");
        }

        [Test]
        public async Task ExplicitSendOptions_ArePreserved()
        {
            // Arrange
            var (client, handler) = Make("\"Sig111\"", Processed);
            var options = new SendTransactionOptions
            {
                PreflightCommitment = Commitment.Processed,
                SkipPreflight = true,
                MaxRetries = 0,
                MinContextSlot = 42
            };

            // Act
            var signature = await client.SendAndConfirmTransactionUntilExpiredAsync([1], 10, options, Commitment.Processed);

            // Assert
            signature.Should().Be("Sig111");
            handler.Requests[0].Should().Contain("\"skipPreflight\":true").And.Contain("\"maxRetries\":0")
                .And.Contain("\"minContextSlot\":42").And.Contain("\"preflightCommitment\":\"processed\"");
        }

        [Test]
        public async Task OnChainFailure_ThrowsTransactionFailedException()
        {
            // Arrange
            var (client, handler) = Make("\"Sig111\"", Failed);

            // Act
            var act = () => client.SendAndConfirmTransactionUntilExpiredAsync([1], 10);

            // Assert
            var exception = (await act.Should().ThrowAsync<TransactionFailedException>()).Which;
            exception.Signature.Should().Be("Sig111");
            exception.Error!.Value.GetString().Should().Be("AccountNotFound");
            handler.Requests.Count(static request => Method(request) == "sendTransaction").Should().Be(1);
        }

        [Test]
        public async Task Expiration_ThrowsWithoutResending()
        {
            // Arrange
            var (client, handler) = Make("\"Sig111\"", Missing, "11", Missing);

            // Act
            var act = () => client.SendAndConfirmTransactionUntilExpiredAsync([1], 10);

            // Assert
            await act.Should().ThrowAsync<TransactionExpiredException>();
            handler.Requests.Select(Method).Should().Equal("sendTransaction", "getSignatureStatuses", "getBlockHeight", "getSignatureStatuses");
        }

        [TestCase(false)]
        [TestCase(true)]
        public async Task ConfirmationCancellationAndTimeout_AreDistinctAndNeverResend(bool callerCancels)
        {
            // Arrange
            var confirming = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var handler = new RecordingHandler(async (request, token) =>
            {
                if (request.GetProperty("method").GetString() == "sendTransaction")
                    return "\"Sig111\"";

                confirming.TrySetResult();
                await Task.Delay(Timeout.InfiniteTimeSpan, token);
                return Missing;
            });
            var client = new SolanaRpcClient(new(handler) { BaseAddress = new("http://localhost") });
            using var cancellation = new CancellationTokenSource();

            // Act
            var task = client.SendAndConfirmTransactionUntilExpiredAsync(
                [1],
                10,
                timeout: callerCancels ? Timeout.InfiniteTimeSpan : TimeSpan.FromMilliseconds(50),
                cancellationToken: cancellation.Token);
            await confirming.Task.WaitAsync(TimeSpan.FromSeconds(1));
            if (callerCancels)
                await cancellation.CancelAsync();

            // Assert
            var act = async () => await task;
            if (callerCancels)
                await act.Should().ThrowAsync<OperationCanceledException>();
            else
                await act.Should().ThrowAsync<TimeoutException>();

            handler.Requests.Select(Method).Should().Equal("sendTransaction", "getSignatureStatuses");
        }

        [TestCase(null)]
        [TestCase(Commitment.Finalized)]
        public async Task MismatchedPreflightCommitment_ThrowsBeforeSend(Commitment? preflightCommitment)
        {
            // Arrange
            var (client, handler) = Make();

            // Act
            var act = () => client.SendAndConfirmTransactionUntilExpiredAsync(
                [1], 10, new() { PreflightCommitment = preflightCommitment });

            // Assert
            await act.Should().ThrowAsync<ArgumentException>();
            handler.Requests.Should().BeEmpty();
        }

        [TestCase(false)]
        [TestCase(true)]
        public async Task InvalidCommitmentOrTimeout_ThrowsBeforeSend(bool invalidCommitment)
        {
            // Arrange
            var (client, handler) = Make();

            // Act
            var act = () => client.SendAndConfirmTransactionUntilExpiredAsync(
                [1],
                10,
                commitment: invalidCommitment ? (Commitment)99 : Commitment.Confirmed,
                timeout: invalidCommitment ? null : TimeSpan.FromSeconds(-2));

            // Assert
            await act.Should().ThrowAsync<ArgumentOutOfRangeException>();
            handler.Requests.Should().BeEmpty();
        }

        [Test]
        public async Task NullTransaction_ThrowsBeforeSend()
        {
            // Arrange
            var (client, handler) = Make();

            // Act
            var act = () => client.SendAndConfirmTransactionUntilExpiredAsync(null!, 10);

            // Assert
            await act.Should().ThrowAsync<ArgumentNullException>();
            handler.Requests.Should().BeEmpty();
        }

        [Test]
        public async Task CancelledCaller_DoesNotSend()
        {
            // Arrange
            var (client, handler) = Make();
            using var cancellation = new CancellationTokenSource();
            await cancellation.CancelAsync();
            var token = cancellation.Token;

            // Act
            var act = () => client.SendAndConfirmTransactionUntilExpiredAsync([1], 10, cancellationToken: token);

            // Assert
            await act.Should().ThrowAsync<OperationCanceledException>();
            handler.Requests.Should().BeEmpty();
        }
    }

    private sealed class RecordingHandler(Func<JsonElement, CancellationToken, Task<string>> response) : HttpMessageHandler
    {
        public List<string> Requests { get; } = [];

        public bool Error { get; init; }

        public bool HistoryDisabled { get; init; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var body = await request.Content!.ReadAsStringAsync(cancellationToken);
            Requests.Add(body);
            using var document = JsonDocument.Parse(body);
            var historyUnavailable = HistoryDisabled &&
                document.RootElement.GetProperty("method").GetString() == "getSignatureStatuses" &&
                document.RootElement.GetProperty("params")[1].GetProperty("searchTransactionHistory").GetBoolean();
            var result = historyUnavailable ? "null" : await response(document.RootElement, cancellationToken);
            var id = document.RootElement.GetProperty("id").GetInt64().ToString(CultureInfo.InvariantCulture);
            var errorCode = historyUnavailable ? -32011 : -32602;
            var json = Error || historyUnavailable
                ? $$$"""{"jsonrpc":"2.0","id":{{{id}}},"error":{"code":{{{errorCode}}},"message":"RPC unavailable"}}"""
                : $$"""{"jsonrpc":"2.0","id":{{id}},"result":{{result}}}""";
            return new(System.Net.HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
        }
    }
}
