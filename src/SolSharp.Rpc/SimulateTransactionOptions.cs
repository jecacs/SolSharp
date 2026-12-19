using SolSharp.Core.Primitives;

namespace SolSharp.Rpc;

/// <summary>Options for <see cref="SolanaRpcClient.SimulateTransactionAsync"/>.</summary>
public sealed record SimulateTransactionOptions
{
    /// <summary>Verifies the transaction's signatures during simulation. Default <c>false</c>; cannot be combined with <see cref="ReplaceRecentBlockhash"/>.</summary>
    public bool SigVerify { get; init; }

    /// <summary>Replaces the transaction's recent blockhash with the latest one before simulating. Default <c>false</c>.</summary>
    public bool ReplaceRecentBlockhash { get; init; }

    /// <summary>
    /// The commitment the simulation runs at. Defaults to <see cref="Core.Primitives.Commitment.Confirmed"/>
    /// to match <see cref="SolanaRpcClient.GetLatestBlockhashAsync(Core.Primitives.Commitment,CancellationToken)"/>: at the node default of
    /// <c>finalized</c> a blockhash fetched at <c>confirmed</c> may not exist yet, failing the simulation
    /// with <c>BlockhashNotFound</c>. Set to <c>null</c> for the node default.
    /// </summary>
    public Commitment? Commitment { get; init; } = Core.Primitives.Commitment.Confirmed;

    /// <summary>The minimum slot at which the request may be evaluated.</summary>
    public ulong? MinContextSlot { get; init; }

    /// <summary>
    /// Accounts whose post-simulation state the node should return. The node limits the number of requested
    /// addresses to the transaction's account count; no states are requested when <c>null</c>.
    /// </summary>
    public IReadOnlyList<PublicKey>? Accounts { get; init; }

    /// <summary>
    /// Encoding for requested post-simulation accounts. Agave supports <see cref="RpcAccountEncoding.Base64"/>,
    /// <see cref="RpcAccountEncoding.JsonParsed"/>, and <see cref="RpcAccountEncoding.Base64Zstd"/> on this path.
    /// Defaults to base64.
    /// </summary>
    public RpcAccountEncoding AccountsEncoding { get; init; } = RpcAccountEncoding.Base64;

    /// <summary>Requests inner instructions from the simulation. Default <c>false</c>.</summary>
    public bool InnerInstructions { get; init; }

    /// <summary>
    /// Encoding for inner instructions: <see cref="RpcTransactionEncoding.Json"/> returns compiled account
    /// indices and <see cref="RpcTransactionEncoding.JsonParsed"/> returns parsed or partially decoded instructions.
    /// The node defaults to <c>jsonParsed</c> when <c>null</c>. Other encodings are rejected, even when
    /// <see cref="InnerInstructions"/> is <c>false</c>.
    /// </summary>
    public RpcTransactionEncoding? InnerInstructionsEncoding { get; init; }
}
