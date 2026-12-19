using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http.Resilience;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Polly;
using SolSharp.Rpc.Streaming;

namespace SolSharp.Rpc;

/// <summary>Dependency-injection registration for <see cref="SolanaRpcClient"/> and <see cref="SolanaWsClient"/>.</summary>
public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Registers <see cref="SolanaWsClient"/> as a singleton, wired to the container's
    /// <see cref="ILoggerFactory"/> when one is registered. The consumer still opens the connection with
    /// <see cref="SolanaWsClient.ConnectAsync"/>; the container disposes the client on shutdown.
    /// </summary>
    /// <param name="services">The service collection to add to.</param>
    /// <param name="options">Connection options (auto-reconnect policy); defaults are used when <c>null</c>.</param>
    /// <returns>The same service collection, so calls can be chained.</returns>
    public static IServiceCollection AddSolanaWs(this IServiceCollection services, SolanaWsClientOptions? options = null)
        => services.AddSingleton(provider =>
            new SolanaWsClient(options ?? new SolanaWsClientOptions(), provider.GetService<ILoggerFactory>()));

    /// <summary>
    /// Registers <see cref="SolanaRpcClient"/> as a typed <see cref="HttpClient"/> with a standard
    /// resilience pipeline (retry on transient failures and HTTP 429, with backoff and a request timeout).
    /// The HTTP client timeout and the pipeline's effective total timeout also cover the bounded response-body read;
    /// the earlier finite deadline wins. A generated nonpositive total timeout disables that pipeline limit.
    /// </summary>
    /// <param name="services">The service collection to add to.</param>
    /// <param name="configure">Configures the <see cref="SolanaRpcOptions"/>.</param>
    /// <param name="configureResilience">Optionally tunes the resilience pipeline (rate limiting, retries, timeouts, circuit breaker).</param>
    /// <returns>The <see cref="IHttpClientBuilder"/>, so the caller can keep configuring the client (headers, timeout, handlers).</returns>
    public static IHttpClientBuilder AddSolanaRpc(
        this IServiceCollection services,
        Action<SolanaRpcOptions> configure,
        Action<HttpStandardResilienceOptions>? configureResilience = null)
    {
        // Validated with an explicit predicate rather than ValidateDataAnnotations: the DataAnnotations
        // validator reflects over the options type (RequiresUnreferencedCode, not AOT-safe), so keep the
        // endpoint and response-limit checks as explicit predicates.
        services
            .AddOptions<SolanaRpcOptions>()
            .Configure(configure)
            .Validate(
                static options => Uri.TryCreate(options.Endpoint, UriKind.Absolute, out var uri)
                           && uri.Scheme is "http" or "https",
                "SolanaRpcOptions.Endpoint must be an absolute http(s) URL.")
            .Validate(
                static options => options.MaximumResponseContentLength > 0,
                "SolanaRpcOptions.MaximumResponseContentLength must be positive.")
            .ValidateOnStart();

        var builder = services.AddHttpClient<SolanaRpcClient>(static (provider, client) =>
        {
            var options = provider.GetRequiredService<IOptions<SolanaRpcOptions>>().Value;
            client.BaseAddress = new(options.Endpoint);
        });

        var resilience = builder.AddStandardResilienceHandler();

        // Configured before the caller's callback so an explicit configuration still wins.
        resilience.Configure(static options =>
        {
            options.AttemptTimeout.Timeout = TimeSpan.FromSeconds(30);
            options.TotalRequestTimeout.Timeout = TimeSpan.FromSeconds(100);
            options.CircuitBreaker.SamplingDuration = TimeSpan.FromSeconds(60);
        });

        if (configureResilience is not null)
            resilience.Configure(configureResilience);

        // Observe the final configured timeout without invoking a user callback a second time.
        services.PostConfigure<HttpStandardResilienceOptions>(resilience.PipelineName, static options =>
        {
            var totalTimeout = options.TotalRequestTimeout;
            var timeoutGenerator = totalTimeout.TimeoutGenerator;
            totalTimeout.TimeoutGenerator = async arguments =>
            {
                var timeout = timeoutGenerator is null
                    ? totalTimeout.Timeout
                    : await timeoutGenerator(arguments);
                if (arguments.Context.GetRequestMessage()?.Options.TryGetValue(HttpRequestDeadline.RequestKey, out var deadline) == true)
                    deadline.LimitTo(timeout);
                return timeout;
            };
        });

        resilience.Configure(static options =>
        {
            var shouldHandle = options.Retry.ShouldHandle;
            options.Retry.ShouldHandle = arguments =>
            {
                var request = arguments.Outcome.Result?.RequestMessage ?? arguments.Context.GetRequestMessage();
                return request?.Options.TryGetValue(SolanaRpcClient.DisableRetriesKey, out var disabled) == true && disabled
                    ? ValueTask.FromResult(false)
                    : shouldHandle(arguments);
            };
        });

        return builder;
    }

    /// <summary>
    /// Registers <see cref="SolanaRpcClient"/> as a typed <see cref="HttpClient"/> pointed at <paramref name="endpoint"/>.
    /// </summary>
    /// <param name="services">The service collection to add to.</param>
    /// <param name="endpoint">The JSON-RPC HTTP endpoint URL.</param>
    /// <returns>The <see cref="IHttpClientBuilder"/>, so the caller can keep configuring the client.</returns>
    public static IHttpClientBuilder AddSolanaRpc(this IServiceCollection services, string endpoint)
        => services.AddSolanaRpc(options => options.Endpoint = endpoint);
}
