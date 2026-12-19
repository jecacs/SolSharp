using System.Net;
using System.Text;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http.Resilience;
using NUnit.Framework;
using Polly.Timeout;
using SolSharp.Core.Primitives;

namespace SolSharp.Rpc.Tests;

public static class SolanaRpcClientTimeoutTests
{
    private static readonly TimeSpan ObservationLimit = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan ShortTimeout = TimeSpan.FromMilliseconds(150);

    private static HttpClient ClientFor(Stream stream, TimeSpan timeout)
        => new(new ResponseHandler(_ => Task.FromResult(stream)))
        {
            BaseAddress = new("https://unused.invalid"),
            Timeout = timeout
        };

    private static Func<HttpMessageHandler> HandlerFactoryFor(Stream stream)
        => () => new ResponseHandler(_ => Task.FromResult(stream));

    [TestFixture]
    public sealed class SingleRequest
    {
        [Test]
        public async Task HttpClientTimeout_ExpiresDuringBodyReadAndDisposesBody()
        {
            // Arrange
            using var stream = new StallingStream();
            using var http = ClientFor(stream, ShortTimeout);
            var client = new SolanaRpcClient(http);

            // Act
            var request = client.GetSlotAsync();
            await stream.Started.Task.WaitAsync(ObservationLimit);
            var act = async () => await request.WaitAsync(ObservationLimit);

            // Assert
            var exception = (await act.Should().ThrowAsync<OperationCanceledException>()).Which;
            exception.InnerException.Should().BeOfType<TimeoutException>();
            stream.IsDisposed.Should().BeTrue();
        }

        [Test]
        public async Task HttpClientTimeout_CoversSendAndReadWithoutRestartingAtHeaders()
        {
            // Arrange
            using var http = new HttpClient(new ResponseHandler(static async cancellationToken =>
            {
                await Task.Delay(TimeSpan.FromMilliseconds(250), cancellationToken);
                return new DelayedResponseStream(TimeSpan.FromMilliseconds(250));
            }));
            http.BaseAddress = new("https://unused.invalid");
            http.Timeout = TimeSpan.FromMilliseconds(400);
            var client = new SolanaRpcClient(http);

            // Act
            var act = async () => await client.GetSlotAsync().WaitAsync(ObservationLimit);

            // Assert
            (await act.Should().ThrowAsync<OperationCanceledException>()).Which.InnerException
                .Should().BeOfType<TimeoutException>();
        }

        [Test]
        public async Task CallerCancellation_PreservesCallerTokenAndDoesNotReportTimeout()
        {
            // Arrange
            using var stream = new StallingStream();
            using var http = ClientFor(stream, TimeSpan.FromSeconds(30));
            using var cancellation = new CancellationTokenSource();
            var client = new SolanaRpcClient(http);
            var request = client.GetSlotAsync(cancellationToken: cancellation.Token);
            await stream.Started.Task.WaitAsync(ObservationLimit);

            // Act
            await cancellation.CancelAsync();
            var act = async () => await request.WaitAsync(ObservationLimit);

            // Assert
            var exception = (await act.Should().ThrowAsync<OperationCanceledException>()).Which;
            exception.CancellationToken.Should().Be(cancellation.Token);
            exception.InnerException.Should().NotBeOfType<TimeoutException>();
            stream.IsDisposed.Should().BeTrue();
        }

        [Test]
        public async Task SuccessfulBodyRead_DisposesDeadlineWithoutCancellingRetainedToken()
        {
            // Arrange
            using var stream = new DelayedResponseStream(TimeSpan.Zero);
            using var http = ClientFor(stream, ShortTimeout);
            using var cancellation = new CancellationTokenSource();
            var client = new SolanaRpcClient(http);

            // Act
            var slot = await client.GetSlotAsync(cancellationToken: cancellation.Token);
            await cancellation.CancelAsync();
            await Task.Delay(ShortTimeout + ShortTimeout);

            // Assert
            slot.Should().Be(123);
            stream.LastReadToken.IsCancellationRequested.Should().BeFalse();
        }

        [Test]
        public async Task InfiniteHttpClientTimeout_AllowsCallerToBoundBodyRead()
        {
            // Arrange
            using var stream = new StallingStream();
            using var http = ClientFor(stream, Timeout.InfiniteTimeSpan);
            using var cancellation = new CancellationTokenSource();
            var client = new SolanaRpcClient(http);
            var request = client.GetSlotAsync(cancellationToken: cancellation.Token);
            await stream.Started.Task.WaitAsync(ObservationLimit);

            // Act
            await cancellation.CancelAsync();
            var act = async () => await request.WaitAsync(ObservationLimit);

            // Assert
            (await act.Should().ThrowAsync<OperationCanceledException>()).Which.CancellationToken
                .Should().Be(cancellation.Token);
        }
    }

    [TestFixture]
    public sealed class BatchRequest
    {
        [Test]
        public async Task HttpClientTimeout_ExpiresDuringBodyReadAndSettlesEveryCall()
        {
            // Arrange
            using var stream = new StallingStream();
            using var http = ClientFor(stream, ShortTimeout);
            var batch = new SolanaRpcClient(http).CreateBatch();
            var slot = batch.GetSlotAsync();
            var balance = batch.GetBalanceAsync(new(new byte[PublicKey.Length]));

            // Act
            var execution = batch.ExecuteAsync();
            await stream.Started.Task.WaitAsync(ObservationLimit);
            var execute = async () => await execution.WaitAsync(ObservationLimit);
            var readSlot = async () => await slot.WaitAsync(ObservationLimit);
            var readBalance = async () => await balance.WaitAsync(ObservationLimit);

            // Assert
            (await execute.Should().ThrowAsync<OperationCanceledException>()).Which.InnerException
                .Should().BeOfType<TimeoutException>();
            (await readSlot.Should().ThrowAsync<OperationCanceledException>()).Which.InnerException
                .Should().BeOfType<TimeoutException>();
            (await readBalance.Should().ThrowAsync<OperationCanceledException>()).Which.InnerException
                .Should().BeOfType<TimeoutException>();
            stream.IsDisposed.Should().BeTrue();
        }
    }

    [TestFixture]
    public sealed class DependencyInjection
    {
        [TestCase(false)]
        [TestCase(true)]
        public async Task ConfiguredTotalTimeout_ExpiresDuringSingleOrBatchBodyRead(bool batchRequest)
        {
            // Arrange
            using var stream = new StallingStream();
            var configured = 0;
            var services = new ServiceCollection();
            services.AddSolanaRpc(
                    options =>
                    {
                        configured++;
                        options.Endpoint = "https://unused.invalid";
                    },
                    static resilience =>
                    {
                        resilience.AttemptTimeout.Timeout = TimeSpan.FromMilliseconds(50);
                        resilience.TotalRequestTimeout.Timeout = ShortTimeout;
                    })
                .ConfigureHttpClient(static http => http.Timeout = Timeout.InfiniteTimeSpan)
                .ConfigurePrimaryHttpMessageHandler(HandlerFactoryFor(stream));
            using var provider = services.BuildServiceProvider();
            var client = provider.GetRequiredService<SolanaRpcClient>();
            Task request;
            Task<ulong>? queued = null;
            if (batchRequest)
            {
                var batch = client.CreateBatch();
                queued = batch.GetSlotAsync();
                request = batch.ExecuteAsync();
            }
            else
            {
                request = client.GetSlotAsync();
            }

            // Act
            await stream.Started.Task.WaitAsync(ObservationLimit);
            var act = async () => await request.WaitAsync(ObservationLimit);

            // Assert
            (await act.Should().ThrowAsync<OperationCanceledException>()).Which.InnerException
                .Should().BeOfType<TimeoutException>();
            if (queued is not null)
            {
                var readQueued = async () => await queued.WaitAsync(ObservationLimit);
                await readQueued.Should().ThrowAsync<OperationCanceledException>();
            }

            configured.Should().Be(1);
            stream.IsDisposed.Should().BeTrue();
        }

        [Test]
        public async Task ConfiguredTotalTimeout_CoversSendAndReadWithoutRestartingAtHeaders()
        {
            // Arrange
            var services = new ServiceCollection();
            services.AddSolanaRpc(
                    static options => options.Endpoint = "https://unused.invalid",
                    static resilience =>
                    {
                        resilience.AttemptTimeout.Timeout = TimeSpan.FromMilliseconds(400);
                        resilience.TotalRequestTimeout.Timeout = TimeSpan.FromMilliseconds(500);
                    })
                .ConfigureHttpClient(static http => http.Timeout = Timeout.InfiniteTimeSpan)
                .ConfigurePrimaryHttpMessageHandler(static () => new ResponseHandler(static async cancellationToken =>
                {
                    await Task.Delay(TimeSpan.FromMilliseconds(300), cancellationToken);
                    return new DelayedResponseStream(TimeSpan.FromMilliseconds(300));
                }));
            using var provider = services.BuildServiceProvider();
            var client = provider.GetRequiredService<SolanaRpcClient>();

            // Act
            var act = async () => await client.GetSlotAsync().WaitAsync(ObservationLimit);

            // Assert
            (await act.Should().ThrowAsync<OperationCanceledException>()).Which.InnerException
                .Should().BeOfType<TimeoutException>();
        }

        [Test]
        public async Task GeneratedTotalTimeout_UsesEffectiveValueAndInvokesGeneratorOnce()
        {
            // Arrange
            using var stream = new StallingStream();
            var generated = 0;
            var services = new ServiceCollection();
            services.AddSolanaRpc(
                    static options => options.Endpoint = "https://unused.invalid",
                    resilience =>
                    {
                        resilience.TotalRequestTimeout.Timeout = TimeSpan.FromSeconds(30);
                        resilience.TotalRequestTimeout.TimeoutGenerator = _ =>
                        {
                            generated++;
                            return ValueTask.FromResult(ShortTimeout);
                        };
                    })
                .ConfigureHttpClient(static http => http.Timeout = Timeout.InfiniteTimeSpan)
                .ConfigurePrimaryHttpMessageHandler(HandlerFactoryFor(stream));
            using var provider = services.BuildServiceProvider();
            var client = provider.GetRequiredService<SolanaRpcClient>();

            // Act
            var request = client.GetSlotAsync();
            await stream.Started.Task.WaitAsync(ObservationLimit);
            var act = async () => await request.WaitAsync(ObservationLimit);

            // Assert
            (await act.Should().ThrowAsync<OperationCanceledException>()).Which.InnerException
                .Should().BeOfType<TimeoutException>();
            generated.Should().Be(1);
        }

        [Test]
        public async Task LaterNamedOptionsConfiguration_UsesEffectiveGeneratedTotalTimeout()
        {
            // Arrange
            using var stream = new StallingStream();
            var generated = 0;
            var services = new ServiceCollection();
            var builder = services.AddSolanaRpc(static options => options.Endpoint = "https://unused.invalid")
                .ConfigureHttpClient(static http => http.Timeout = Timeout.InfiniteTimeSpan)
                .ConfigurePrimaryHttpMessageHandler(HandlerFactoryFor(stream));
            services.Configure<HttpStandardResilienceOptions>($"{builder.Name}-standard", resilience =>
                resilience.TotalRequestTimeout.TimeoutGenerator = _ =>
                {
                    generated++;
                    return ValueTask.FromResult(ShortTimeout);
                });
            using var provider = services.BuildServiceProvider();
            var client = provider.GetRequiredService<SolanaRpcClient>();

            // Act
            var request = client.GetSlotAsync();
            await stream.Started.Task.WaitAsync(ObservationLimit);
            var act = async () => await request.WaitAsync(ObservationLimit);

            // Assert
            (await act.Should().ThrowAsync<OperationCanceledException>()).Which.InnerException
                .Should().BeOfType<TimeoutException>();
            generated.Should().Be(1);
        }

        [TestCase(-1)]
        [TestCase(0)]
        [TestCase(-2)]
        public async Task DisabledGeneratedTotalTimeout_DoesNotReplaceCallerCancellation(int milliseconds)
        {
            // Arrange
            using var stream = new StallingStream();
            var services = new ServiceCollection();
            services.AddSolanaRpc(
                    static options => options.Endpoint = "https://unused.invalid",
                    resilience => resilience.TotalRequestTimeout.TimeoutGenerator = _ =>
                        ValueTask.FromResult(TimeSpan.FromMilliseconds(milliseconds)))
                .ConfigureHttpClient(static http => http.Timeout = Timeout.InfiniteTimeSpan)
                .ConfigurePrimaryHttpMessageHandler(HandlerFactoryFor(stream));
            using var provider = services.BuildServiceProvider();
            using var cancellation = new CancellationTokenSource();
            var client = provider.GetRequiredService<SolanaRpcClient>();
            var request = client.GetSlotAsync(cancellationToken: cancellation.Token);
            await stream.Started.Task.WaitAsync(ObservationLimit);

            // Act
            await cancellation.CancelAsync();
            var act = async () => await request.WaitAsync(ObservationLimit);

            // Assert
            (await act.Should().ThrowAsync<OperationCanceledException>()).Which.CancellationToken
                .Should().Be(cancellation.Token);
        }

        [Test]
        public async Task FactoryHttpClientWithoutDeadlineMarker_PreservesTimeoutGenerator()
        {
            // Arrange
            var generated = 0;
            var services = new ServiceCollection();
            var builder = services.AddSolanaRpc(
                    static options => options.Endpoint = "https://unused.invalid",
                    resilience => resilience.TotalRequestTimeout.TimeoutGenerator = _ =>
                    {
                        generated++;
                        return ValueTask.FromResult(ShortTimeout);
                    })
                .ConfigurePrimaryHttpMessageHandler(static () => new FakeHttpMessageHandler("{}"));
            using var provider = services.BuildServiceProvider();
            using var http = provider.GetRequiredService<IHttpClientFactory>().CreateClient(builder.Name);

            // Act
            using var response = await http.GetAsync(string.Empty);

            // Assert
            response.IsSuccessStatusCode.Should().BeTrue();
            generated.Should().Be(1);
        }

        [Test]
        public async Task CallerCancellation_PrecedesConfiguredTotalTimeout()
        {
            // Arrange
            using var stream = new StallingStream();
            var services = new ServiceCollection();
            services.AddSolanaRpc(
                    static options => options.Endpoint = "https://unused.invalid",
                    static resilience => resilience.TotalRequestTimeout.Timeout = TimeSpan.FromSeconds(30))
                .ConfigureHttpClient(static http => http.Timeout = Timeout.InfiniteTimeSpan)
                .ConfigurePrimaryHttpMessageHandler(HandlerFactoryFor(stream));
            using var provider = services.BuildServiceProvider();
            using var cancellation = new CancellationTokenSource();
            var client = provider.GetRequiredService<SolanaRpcClient>();
            var request = client.GetSlotAsync(cancellationToken: cancellation.Token);
            await stream.Started.Task.WaitAsync(ObservationLimit);

            // Act
            await cancellation.CancelAsync();
            var act = async () => await request.WaitAsync(ObservationLimit);

            // Assert
            var exception = (await act.Should().ThrowAsync<OperationCanceledException>()).Which;
            exception.CancellationToken.Should().Be(cancellation.Token);
            exception.InnerException.Should().NotBeOfType<TimeoutException>();
        }

        [Test]
        public async Task TotalTimeoutBeforeHeaders_PreservesPollyExceptionAndTimeoutCallback()
        {
            // Arrange
            var timedOut = 0;
            var services = new ServiceCollection();
            services.AddSolanaRpc(
                    static options => options.Endpoint = "https://unused.invalid",
                    resilience =>
                    {
                        resilience.AttemptTimeout.Timeout = TimeSpan.FromMilliseconds(50);
                        resilience.AttemptTimeout.TimeoutGenerator = static _ => ValueTask.FromResult(Timeout.InfiniteTimeSpan);
                        resilience.TotalRequestTimeout.Timeout = ShortTimeout;
                        resilience.TotalRequestTimeout.OnTimeout = _ =>
                        {
                            timedOut++;
                            return default;
                        };
                    })
                .ConfigureHttpClient(static http => http.Timeout = Timeout.InfiniteTimeSpan)
                .ConfigurePrimaryHttpMessageHandler(static () => new ResponseHandler(static async cancellationToken =>
                {
                    await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
                    return new MemoryStream();
                }));
            using var provider = services.BuildServiceProvider();
            var client = provider.GetRequiredService<SolanaRpcClient>();

            // Act
            var act = async () => await client.GetSlotAsync().WaitAsync(ObservationLimit);

            // Assert
            await act.Should().ThrowAsync<TimeoutRejectedException>();
            timedOut.Should().Be(1);
        }

        [Test]
        public async Task EarlierHttpClientTimeout_WinsOverConfiguredTotalTimeout()
        {
            // Arrange
            using var stream = new StallingStream();
            var services = new ServiceCollection();
            services.AddSolanaRpc(
                    static options => options.Endpoint = "https://unused.invalid",
                    static resilience => resilience.TotalRequestTimeout.Timeout = TimeSpan.FromSeconds(30))
                .ConfigureHttpClient(static http => http.Timeout = ShortTimeout)
                .ConfigurePrimaryHttpMessageHandler(HandlerFactoryFor(stream));
            using var provider = services.BuildServiceProvider();
            var client = provider.GetRequiredService<SolanaRpcClient>();

            // Act
            var request = client.GetSlotAsync();
            await stream.Started.Task.WaitAsync(ObservationLimit);
            var act = async () => await request.WaitAsync(ObservationLimit);

            // Assert
            (await act.Should().ThrowAsync<OperationCanceledException>()).Which.InnerException
                .Should().BeOfType<TimeoutException>();
        }
    }

    private sealed class ResponseHandler(Func<CancellationToken, Task<Stream>> body) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => new(HttpStatusCode.OK) { Content = new StreamContent(await body(cancellationToken)) };
    }

    private sealed class DelayedResponseStream(TimeSpan delay) : MemoryStream(
        Encoding.UTF8.GetBytes("{\"jsonrpc\":\"2.0\",\"result\":123,\"id\":1}"), writable: false)
    {
        public CancellationToken LastReadToken { get; private set; }

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            LastReadToken = cancellationToken;
            if (Position == 0)
                await Task.Delay(delay, cancellationToken);
            return await base.ReadAsync(buffer, cancellationToken);
        }
    }

    private sealed class StallingStream : Stream
    {
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public bool IsDisposed { get; private set; }

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override void Flush() => throw new NotSupportedException();

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            Started.TrySetResult();
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            return 0;
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            IsDisposed = true;
            base.Dispose(disposing);
        }
    }
}
