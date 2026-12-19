using SolSharp.Core.Primitives;

namespace SolSharp.Rpc.Models.Token2022;

/// <summary>Confidential-transfer mint configuration; encryption keys are opaque POD bytes.</summary>
public sealed record ConfidentialTransferMint
{
    /// <summary>The exact serialized extension value length, in bytes (65).</summary>
    public const int Length = 65;

    /// <summary>The configuration and account-approval authority, or <c>null</c> when unset.</summary>
    public required PublicKey? Authority { get; init; }

    /// <summary>Whether newly configured accounts are approved automatically.</summary>
    public required bool AutoApproveNewAccounts { get; init; }

    /// <summary>The 32-byte auditor ElGamal public key, or <c>null</c> when all bytes are zero.</summary>
    public required byte[]? AuditorElGamalPublicKey { get; init; }

    internal static ConfidentialTransferMint Decode(ReadOnlySpan<byte> data) => new()
    {
        Authority = Token2022Layout.ReadOptionalKey(data),
        AutoApproveNewAccounts = data[32] != 0,
        AuditorElGamalPublicKey = data.Slice(33, 32).IndexOfAnyExcept((byte)0) < 0 ? null : data.Slice(33, 32).ToArray()
    };
}
