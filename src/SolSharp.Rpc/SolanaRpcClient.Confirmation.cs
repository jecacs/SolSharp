using System.Text.Json;
using SolSharp.Core.Primitives;
using SolSharp.Rpc.Models;
using SolSharp.Rpc.Protocol;

namespace SolSharp.Rpc;

public partial class SolanaRpcClient
{
    private static readonly TimeSpan DefaultConfirmationTimeout = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan ConfirmationPollInterval = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan MaximumTimerDelay = TimeSpan.FromMilliseconds(uint.MaxValue - 1d);

    /// <summary>
    /// Returns the processing status of each signature, in order; an entry is <c>null</c> if the cluster has
    /// no record of that signature. The node uses its processed bank. See
    /// <see href="https://solana.com/docs/rpc/http/getsignaturestatuses">getSignatureStatuses</see>.
    /// </summary>
    /// <param name="signatures">The transaction signatures (base58) to look up.</param>
    /// <param name="searchTransactionHistory">When <c>true</c>, also searches the node's long-term transaction history.</param>
    /// <param name="cancellationToken">A token to cancel the request.</param>
    /// <returns>One status per requested signature, in order; an entry is <c>null</c> when the signature is unknown.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="signatures"/> is <c>null</c>.</exception>
    /// <exception cref="JsonException">The node returned malformed statuses or a status count different from the number of signatures sent.</exception>
    /// <exception cref="RpcException">The node returned a JSON-RPC error.</exception>
    /// <exception cref="HttpRequestException">The request failed at the transport level or returned a non-success status.</exception>
    /// <exception cref="OperationCanceledException">The caller cancelled the request or an HTTP request deadline elapsed.</exception>
    public async Task<IReadOnlyList<SignatureStatus?>> GetSignatureStatusesAsync(
        IReadOnlyList<string> signatures,
        bool searchTransactionHistory = false,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(signatures);

        return await GetSignatureStatusesCoreAsync(
            RpcRequests.GetSignatureStatuses(signatures, searchTransactionHistory), cancellationToken);
    }

    /// <summary>
    /// Returns each signature's processing status using explicit history-search, commitment, and
    /// minimum-context-slot options. Commitment and minimum context slot require node support.
    /// An omitted commitment preserves the node's historical processed-bank behavior.
    /// </summary>
    /// <param name="signatures">The transaction signatures (base58) to look up.</param>
    /// <param name="options">The signature-status configuration sent to the node.</param>
    /// <param name="cancellationToken">A token to cancel the request.</param>
    /// <returns>One status per requested signature, in order; an entry is <c>null</c> when the signature is unknown.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="signatures"/> or <paramref name="options"/> is <c>null</c>.</exception>
    /// <exception cref="JsonException">The node returned malformed statuses or a status count different from the number of signatures sent.</exception>
    /// <exception cref="RpcException">The node returned a JSON-RPC error, including when the minimum context slot has not been reached.</exception>
    /// <exception cref="HttpRequestException">The request failed at the transport level or returned a non-success status.</exception>
    /// <exception cref="OperationCanceledException">The caller cancelled the request or an HTTP request deadline elapsed.</exception>
    public async Task<IReadOnlyList<SignatureStatus?>> GetSignatureStatusesWithOptionsAsync(
        IReadOnlyList<string> signatures,
        GetSignatureStatusesOptions options,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(signatures);
        ArgumentNullException.ThrowIfNull(options);

        return await GetSignatureStatusesCoreAsync(
            RpcRequests.GetSignatureStatuses(
                signatures, options.SearchTransactionHistory, options.Commitment, options.MinContextSlot),
            cancellationToken);
    }

    /// <summary>
    /// Polls <c>getSignatureStatuses</c> until the transaction reaches <paramref name="commitment"/> (or higher),
    /// or the timeout elapses. A confirmed-but-failed transaction is returned, not thrown - inspect
    /// <see cref="SignatureStatus.IsError"/>.
    /// </summary>
    /// <param name="signature">The transaction signature (base58) to confirm.</param>
    /// <param name="commitment">The commitment level to wait for.</param>
    /// <param name="timeout">How long to wait before giving up; defaults to 60 seconds. Use <see cref="Timeout.InfiniteTimeSpan"/> to disable the timeout.</param>
    /// <param name="cancellationToken">A token to cancel the wait.</param>
    /// <returns>The signature's status once it reaches <paramref name="commitment"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="signature"/> is <c>null</c>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="commitment"/> is invalid, or <paramref name="timeout"/> is negative and not infinite.</exception>
    /// <exception cref="JsonException">The node returned malformed statuses or an unexpected status count.</exception>
    /// <exception cref="TimeoutException">The transaction did not reach <paramref name="commitment"/> in time.</exception>
    /// <exception cref="RpcException">The node returned a JSON-RPC error.</exception>
    /// <exception cref="HttpRequestException">The request failed at the transport level or returned a non-success status.</exception>
    /// <exception cref="OperationCanceledException">The caller cancelled the request or an HTTP request deadline elapsed.</exception>
    public async Task<SignatureStatus> ConfirmTransactionAsync(
        string signature,
        Commitment commitment = Commitment.Confirmed,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(signature);

        var confirmationTimeout = ValidateConfirmation(commitment, timeout, cancellationToken);
        return await ConfirmTransactionCoreAsync(signature, commitment, confirmationTimeout, null, cancellationToken);
    }

    /// <summary>
    /// Submits a signed transaction and waits until it reaches <paramref name="commitment"/>. Returns the
    /// signature on success; throws <see cref="TransactionFailedException"/> if the transaction lands but fails
    /// on-chain, so a returned signature always means success.
    /// </summary>
    /// <param name="transaction">The signed transaction's serialized wire bytes.</param>
    /// <param name="options">Send options; client defaults are used when <c>null</c>.</param>
    /// <param name="commitment">The commitment level to wait for.</param>
    /// <param name="timeout">How long to wait for confirmation before giving up; defaults to 60 seconds.</param>
    /// <param name="cancellationToken">A token to cancel the send or wait.</param>
    /// <returns>The confirmed transaction's signature (base58).</returns>
    /// <exception cref="ArgumentNullException"><paramref name="transaction"/> is <c>null</c>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="commitment"/> is invalid, or <paramref name="timeout"/> is negative and not infinite. Both are validated before submission.</exception>
    /// <exception cref="JsonException">The node returned malformed statuses or an unexpected status count.</exception>
    /// <exception cref="TransactionFailedException">The transaction was confirmed but failed on-chain.</exception>
    /// <exception cref="TimeoutException">The transaction was not confirmed in time.</exception>
    /// <exception cref="RpcException">The node rejected the transaction or returned a JSON-RPC error.</exception>
    /// <exception cref="HttpRequestException">The request failed at the transport level or returned a non-success status.</exception>
    /// <exception cref="OperationCanceledException">The caller cancelled the request or an HTTP request deadline elapsed.</exception>
    public async Task<string> SendAndConfirmTransactionAsync(
        byte[] transaction,
        SendTransactionOptions? options = null,
        Commitment commitment = Commitment.Confirmed,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(transaction);
        _ = ValidateConfirmation(commitment, timeout, cancellationToken);
        var signature = await SendTransactionAsync(transaction, options, cancellationToken);
        var status = await ConfirmTransactionAsync(signature, commitment, timeout, cancellationToken);

        if (status.IsError)
            throw new TransactionFailedException(signature, status.Err);

        return signature;
    }

    /// <summary>
    /// Polls until a recent-blockhash transaction reaches the requested commitment, or its lifetime ends.
    /// Pass <see cref="LatestBlockhash.LastValidBlockHeight"/> from the blockhash used to sign the transaction,
    /// fetched at the same <paramref name="commitment"/>. Expiration uses <c>getBlockHeight</c> at that
    /// commitment and a final history lookup only when its recent status is missing after the height limit.
    /// Visible statuses are polled in the recent cache, including on nodes with transaction history disabled.
    /// While its landed status remains available, the transaction
    /// is allowed to reach higher commitment even after its blockhash expires. A failed status is returned, as with
    /// <see cref="ConfirmTransactionAsync"/>. This method never resubmits and does not support durable-nonce
    /// transactions, whose lifetime is controlled by nonce-account state instead of block height.
    /// </summary>
    /// <param name="signature">The transaction signature (base58) to confirm.</param>
    /// <param name="lastValidBlockHeight">The last valid block height for the transaction's exact recent blockhash.</param>
    /// <param name="commitment">The commitment to wait for and to use for the block-height check.</param>
    /// <param name="timeout">How long to wait; defaults to 60 seconds. Use <see cref="Timeout.InfiniteTimeSpan"/> to disable the timeout.</param>
    /// <param name="cancellationToken">A token to cancel the wait.</param>
    /// <returns>The signature's status at the requested commitment, including any on-chain error.</returns>
    /// <exception cref="ArgumentException"><paramref name="signature"/> is empty or whitespace.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="signature"/> is <c>null</c>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="commitment"/> is invalid, or <paramref name="timeout"/> is negative and not infinite.</exception>
    /// <exception cref="JsonException">The node returned malformed statuses or an unexpected status count.</exception>
    /// <exception cref="TransactionExpiredException">The last valid block height was exceeded without a status in the final history lookup.</exception>
    /// <exception cref="TimeoutException">The transaction did not reach the requested commitment in time.</exception>
    /// <exception cref="RpcException">The node returned a JSON-RPC error, including when a required final history lookup is unavailable.</exception>
    /// <exception cref="HttpRequestException">The request failed at the transport level or returned a non-success status.</exception>
    /// <exception cref="OperationCanceledException">The caller cancelled the request or an HTTP request deadline elapsed.</exception>
    public async Task<SignatureStatus> ConfirmTransactionUntilExpiredAsync(
        string signature,
        ulong lastValidBlockHeight,
        Commitment commitment = Commitment.Confirmed,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(signature);
        var confirmationTimeout = ValidateConfirmation(commitment, timeout, cancellationToken);
        return await ConfirmTransactionCoreAsync(
            signature, commitment, confirmationTimeout, lastValidBlockHeight, cancellationToken);
    }

    /// <summary>
    /// Sends a signed recent-blockhash transaction once and confirms it with a block-height lifetime check.
    /// Pass the last valid block height for the transaction's exact blockhash, fetched at
    /// <paramref name="commitment"/>. Default send options use that commitment for preflight; explicit
    /// options must use the same commitment. A returned signature means successful execution at the
    /// requested commitment. Node forwarding retries follow <see cref="SendTransactionOptions.MaxRetries"/>;
    /// this helper never resends, rebuilds, or signs. Durable-nonce transactions are not supported.
    /// </summary>
    /// <param name="transaction">The signed transaction's serialized wire bytes.</param>
    /// <param name="lastValidBlockHeight">The last valid block height for the transaction's exact recent blockhash.</param>
    /// <param name="options">Send options; when <c>null</c>, preflight uses <paramref name="commitment"/>.</param>
    /// <param name="commitment">The commitment used to fetch the blockhash, check height, preflight, and confirm.</param>
    /// <param name="timeout">How long to wait after sending; defaults to 60 seconds, or infinite when explicitly requested.</param>
    /// <param name="cancellationToken">A token to cancel the send or wait.</param>
    /// <returns>The successfully confirmed transaction's signature (base58).</returns>
    /// <exception cref="ArgumentNullException"><paramref name="transaction"/> is <c>null</c>.</exception>
    /// <exception cref="ArgumentException">Explicit preflight commitment does not match <paramref name="commitment"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="commitment"/> is invalid, or <paramref name="timeout"/> is negative and not infinite.</exception>
    /// <exception cref="JsonException">The node returned malformed statuses or an unexpected status count.</exception>
    /// <exception cref="TransactionFailedException">The transaction reached the requested commitment but failed on-chain.</exception>
    /// <exception cref="TransactionExpiredException">The transaction had no status in the final history lookup after its block-height lifetime ended.</exception>
    /// <exception cref="TimeoutException">The transaction did not reach the requested commitment in time.</exception>
    /// <exception cref="RpcException">The node rejected the transaction or returned a JSON-RPC error, including when a required final history lookup is unavailable.</exception>
    /// <exception cref="HttpRequestException">The request failed at the transport level or returned a non-success status.</exception>
    /// <exception cref="OperationCanceledException">The caller cancelled the request or an HTTP request deadline elapsed.</exception>
    public async Task<string> SendAndConfirmTransactionUntilExpiredAsync(
        byte[] transaction,
        ulong lastValidBlockHeight,
        SendTransactionOptions? options = null,
        Commitment commitment = Commitment.Confirmed,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(transaction);
        _ = ValidateConfirmation(commitment, timeout, cancellationToken);
        options ??= new() { PreflightCommitment = commitment };
        if (options.PreflightCommitment != commitment)
            throw new ArgumentException("Preflight and confirmation commitments must match.", nameof(options));

        cancellationToken.ThrowIfCancellationRequested();
        var signature = await SendTransactionAsync(transaction, options, cancellationToken);
        var status = await ConfirmTransactionUntilExpiredAsync(
            signature, lastValidBlockHeight, commitment, timeout, cancellationToken);
        if (status.IsError)
            throw new TransactionFailedException(signature, status.Err);

        return signature;
    }

    private static TimeSpan ValidateConfirmation(
        Commitment commitment, TimeSpan? timeout, CancellationToken cancellationToken)
    {
        _ = CommitmentRank(commitment);

        var confirmationTimeout = timeout ?? DefaultConfirmationTimeout;
        if (confirmationTimeout < TimeSpan.Zero && confirmationTimeout != Timeout.InfiniteTimeSpan)
            throw new ArgumentOutOfRangeException(nameof(timeout), timeout, "The confirmation timeout must be non-negative or infinite.");

        cancellationToken.ThrowIfCancellationRequested();
        return confirmationTimeout;
    }

    // processed < confirmed < finalized; the Commitment enum is not declared in that order, so rank explicitly.
    private static int CommitmentRank(Commitment commitment) => commitment switch
    {
        Commitment.Processed => 0,
        Commitment.Confirmed => 1,
        Commitment.Finalized => 2,
        _ => throw new ArgumentOutOfRangeException(nameof(commitment), commitment, "The commitment must be processed, confirmed, or finalized.")
    };

    private static int StatusRank(SignatureStatus status)
    {
        if (status.ConfirmationStatus is not null)
        {
            return status.ConfirmationStatus switch
            {
                "processed" => 0,
                "confirmed" => 1,
                "finalized" => 2,
                _ => -1
            };
        }

        // Older nodes omitted confirmationStatus. Match the upstream confirmation loop exactly:
        // zero or one confirmation is still processed, more than one is confirmed, and null is rooted/finalized.
        return status.Confirmations switch
        {
            null => 2,
            > 1 => 1,
            _ => 0
        };
    }

    private static async Task CancelAfterAsync(CancellationTokenSource source, TimeSpan timeout)
    {
        try
        {
            while (timeout > MaximumTimerDelay)
            {
                await Task.Delay(MaximumTimerDelay, source.Token);
                timeout -= MaximumTimerDelay;
            }

            await Task.Delay(timeout, source.Token);
            await source.CancelAsync();
        }
        catch (OperationCanceledException) when (source.IsCancellationRequested)
        {
            // Confirmation finished or caller cancellation won; the timeout task only needs to stop.
        }
    }

    private async Task<IReadOnlyList<SignatureStatus?>> GetSignatureStatusesCoreAsync(
        RpcRequest request, CancellationToken cancellationToken)
    {
        // The request builder snapshots the caller's collection. Validate against that exact sent array,
        // since the caller may change its list while the response is pending.
        var signatureCount = ((string[])request.Params[0]).Length;
        var result = await SendAsync<RpcContextValue<SignatureStatus?[]>>(request, cancellationToken);
        var statuses = RequireContextValue(result);
        if (statuses.Length != signatureCount)
            throw new JsonException($"The node returned {statuses.Length} statuses for {signatureCount} signatures.");

        return statuses;
    }

    private async Task<SignatureStatus> ConfirmTransactionCoreAsync(
        string signature,
        Commitment commitment,
        TimeSpan confirmationTimeout,
        ulong? lastValidBlockHeight,
        CancellationToken cancellationToken)
    {
        using var timeoutCts = new CancellationTokenSource();
        var timeoutTask = confirmationTimeout == Timeout.InfiniteTimeSpan
            ? Task.CompletedTask
            : CancelAfterAsync(timeoutCts, confirmationTimeout);

        try
        {
            using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeoutCts.Token);
            var target = CommitmentRank(commitment);

            try
            {
                while (true)
                {
                    linkedCts.Token.ThrowIfCancellationRequested();
                    var statuses = await GetSignatureStatusesAsync(
                        [signature], searchTransactionHistory: false, linkedCts.Token);
                    var status = statuses[0];
                    if (status is not null && StatusRank(status) >= target)
                        return status;

                    if (status is null && lastValidBlockHeight is { } height &&
                        await GetBlockHeightAsync(commitment, linkedCts.Token) > height)
                    {
                        // The transaction may have landed between reads or left the recent cache.
                        // History can be disabled on the node: preserve that RPC error rather than declaring expiry.
                        statuses = await GetSignatureStatusesAsync([signature], searchTransactionHistory: true, linkedCts.Token);
                        status = statuses[0] ?? throw new TransactionExpiredException(signature, height);
                        if (StatusRank(status) >= target)
                            return status;
                    }

                    await Task.Delay(ConfirmationPollInterval, linkedCts.Token);
                }
            }
            catch (OperationCanceledException exception)
                when (timeoutCts.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
            {
                throw new TimeoutException(
                    $"Transaction {signature} was not confirmed at {commitment} within the timeout.", exception);
            }
        }
        finally
        {
            await timeoutCts.CancelAsync();
            await timeoutTask;
        }
    }
}
