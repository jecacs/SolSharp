namespace SolSharp.Rpc.Models.Token2022;

/// <summary>The confidential fees withheld on an account, as opaque POD bytes.</summary>
public sealed record ConfidentialTransferFeeAmount
{
    /// <summary>The exact serialized extension value length, in bytes (64).</summary>
    public const int Length = 64;

    /// <summary>The 64-byte encrypted withheld-fee amount.</summary>
    public required byte[] WithheldAmount { get; init; }

    internal static ConfidentialTransferFeeAmount Decode(ReadOnlySpan<byte> data) => new()
    {
        WithheldAmount = data.ToArray()
    };
}
