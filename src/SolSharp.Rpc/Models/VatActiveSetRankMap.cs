using System.Text.Json;
using System.Text.Json.Serialization;
using SolSharp.Core.Encoding;
using SolSharp.Core.Primitives;

namespace SolSharp.Rpc.Models;

/// <summary>The Alpenglow validator active-set rank map for one epoch.</summary>
public sealed record VatActiveSetRankMap
{
    /// <summary>The epoch in which this rank map is effective.</summary>
    [JsonPropertyName("epoch")]
    [JsonRequired]
    public ulong Epoch { get; init; }

    /// <summary>The nonzero total stake in the full rank map, in lamports, regardless of an identity filter.</summary>
    [JsonPropertyName("totalStake")]
    [JsonRequired]
    public ulong TotalStake
    {
        get;
        init => field = value != 0 ? value : throw new JsonException("A VAT rank map must carry nonzero total stake.");
    }

    /// <summary>Validators ordered by Alpenglow rank, or an empty list when no validator matched the identity filter.</summary>
    [JsonPropertyName("validators")]
    [JsonRequired]
    public IReadOnlyList<VatActiveSetRankMapEntry> Validators
    {
        get =>
            field!;
        init
        {
            if (value is null || value.Any(static validator => validator is null))
                throw new JsonException("A VAT rank map must carry only non-null validator entries.");

            field = value;
        }
    }
}

/// <summary>One validator's rank, addresses, compressed BLS key, and stake in an Alpenglow active set.</summary>
public sealed record VatActiveSetRankMapEntry
{
    /// <summary>The zero-based rank used in Alpenglow certificate bitmaps.</summary>
    [JsonPropertyName("rank")]
    [JsonRequired]
    public ushort Rank { get; init; }

    /// <summary>The validator's vote-account address.</summary>
    [JsonPropertyName("votePubkey")]
    [JsonRequired]
    public PublicKey VotePublicKey { get; init; }

    /// <summary>The validator's node identity.</summary>
    [JsonPropertyName("nodePubkey")]
    [JsonRequired]
    public PublicKey NodePublicKey { get; init; }

    /// <summary>The base58-encoded 48-byte compressed BLS public key. Encoding and length are validated; no cryptographic validation is performed.</summary>
    [JsonPropertyName("blsPubkeyCompressed")]
    [JsonRequired]
    public string BlsPublicKeyCompressed
    {
        get =>
            field!;
        init
        {
            if (!Base58.TryDecode(value, 66, out var bytes) || bytes.Length != 48)
                throw new JsonException("A VAT validator must carry a base58-encoded 48-byte compressed BLS public key.");

            field = value;
        }
    }

    /// <summary>The nonzero stake assigned to this rank, in lamports.</summary>
    [JsonPropertyName("stake")]
    [JsonRequired]
    public ulong Stake
    {
        get;
        init => field = value != 0 ? value : throw new JsonException("A VAT validator must carry nonzero stake.");
    }
}
