using System.Text.Json.Serialization;

namespace SolSharp.Rpc.Models;

/// <summary>A staking reward paid to an address for an epoch, as returned by <c>getInflationReward</c>.</summary>
/// <seealso href="https://solana.com/docs/rpc/http/getinflationreward">getInflationReward</seealso>
public sealed record InflationReward
{
    /// <summary>The epoch the reward was paid for.</summary>
    [JsonPropertyName("epoch")]
    [JsonRequired]
    public ulong Epoch { get; init; }

    /// <summary>The slot at which the reward was credited.</summary>
    [JsonPropertyName("effectiveSlot")]
    [JsonRequired]
    public ulong EffectiveSlot { get; init; }

    /// <summary>The total reward amount, in lamports, including any <see cref="BlockRewardAmount"/>.</summary>
    [JsonPropertyName("amount")]
    [JsonRequired]
    public ulong Amount { get; init; }

    /// <summary>
    /// The block-revenue component of <see cref="Amount"/>, in lamports, when reported and activated for
    /// the rewarded epoch. Omitted or null values remain <c>null</c>; zero is a reported zero component.
    /// </summary>
    [JsonPropertyName("blockRewardAmount")]
    public ulong? BlockRewardAmount { get; init; }

    /// <summary>The account balance, in lamports, after the reward was applied.</summary>
    [JsonPropertyName("postBalance")]
    [JsonRequired]
    public ulong PostBalance { get; init; }

    /// <summary>The vote account commission applied to this reward, when it is a voting reward; otherwise <c>null</c>.</summary>
    [JsonPropertyName("commission")]
    public byte? Commission { get; init; }

    /// <summary>The reward commission in basis points, when reported by nodes supporting SIMD-0291.</summary>
    [JsonPropertyName("commissionBps")]
    public ushort? CommissionBps { get; init; }
}
