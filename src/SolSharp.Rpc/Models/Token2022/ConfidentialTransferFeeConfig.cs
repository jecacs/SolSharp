using SolSharp.Core.Primitives;

namespace SolSharp.Rpc.Models.Token2022;

/// <summary>Confidential transfer fee settings with opaque encryption POD bytes.</summary>
public sealed record ConfidentialTransferFeeConfig
{
    /// <summary>The exact serialized extension value length, in bytes (129).</summary>
    public const int Length = 129;

    /// <summary>The authority that can change the withheld-fee encryption key, or <c>null</c> when unset.</summary>
    public required PublicKey? Authority { get; init; }

    /// <summary>The 32-byte ElGamal public key encrypting withheld fees.</summary>
    public required byte[] WithdrawWithheldAuthorityElGamalPublicKey { get; init; }

    /// <summary>Whether withheld fees can be harvested into the mint.</summary>
    public required bool HarvestToMintEnabled { get; init; }

    /// <summary>The 64-byte encrypted withheld-fee amount.</summary>
    public required byte[] WithheldAmount { get; init; }

    internal static ConfidentialTransferFeeConfig Decode(ReadOnlySpan<byte> data) => new()
    {
        Authority = Token2022Layout.ReadOptionalKey(data),
        WithdrawWithheldAuthorityElGamalPublicKey = data.Slice(32, 32).ToArray(),
        HarvestToMintEnabled = data[64] != 0,
        WithheldAmount = data.Slice(65, 64).ToArray()
    };
}
