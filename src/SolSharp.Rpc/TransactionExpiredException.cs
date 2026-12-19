namespace SolSharp.Rpc;

/// <summary>
/// A recent-blockhash transaction exceeded its last valid block height without a signature status,
/// including in the final transaction-history lookup. This is separate from timeout, cancellation,
/// and on-chain execution failure; it is an observation of the queried node, not proof across all forks.
/// </summary>
/// <param name="signature">The transaction signature (base58).</param>
/// <param name="lastValidBlockHeight">The final block height at which the transaction's blockhash was valid.</param>
public sealed class TransactionExpiredException(string signature, ulong lastValidBlockHeight)
    : Exception($"Transaction {signature} expired after block height {lastValidBlockHeight} without an observed signature status.")
{
    /// <summary>The signature of the transaction whose lifetime ended.</summary>
    public string Signature { get; } = signature;

    /// <summary>The last valid block height for the transaction's recent blockhash.</summary>
    public ulong LastValidBlockHeight { get; } = lastValidBlockHeight;
}
