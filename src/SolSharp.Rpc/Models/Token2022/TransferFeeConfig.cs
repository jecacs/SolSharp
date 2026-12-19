using System.Buffers.Binary;
using SolSharp.Core.Primitives;

namespace SolSharp.Rpc.Models.Token2022;

/// <summary>One transfer-fee schedule entry: the epoch it takes effect, the fee cap, and the rate.</summary>
public sealed record TransferFee
{
    // The 18-byte spl_token_2022 TransferFee pod: epoch u64, maximum_fee u64, basis points u16.
    internal const int Length = 18;

    /// <summary>The first epoch the fee takes effect.</summary>
    public required ulong Epoch { get; init; }

    /// <summary>The maximum fee per transfer, in the token's base units.</summary>
    public required ulong MaximumFee { get; init; }

    /// <summary>The fee rate in basis points of the transfer amount (100 = 1%).</summary>
    public required ushort BasisPoints { get; init; }

    /// <summary>Calculates the fee, rounded up to a base unit and capped at <see cref="MaximumFee"/>.</summary>
    /// <param name="preFeeAmount">The transfer amount before deducting fees.</param>
    /// <returns>The fee, or <c>null</c> if the uncapped fee overflows a <see cref="ulong"/>.</returns>
    public ulong? CalculateFee(ulong preFeeAmount)
    {
        if (BasisPoints == 0 || preFeeAmount == 0)
            return 0;

        var rawFee = checked((((UInt128)preFeeAmount * BasisPoints) + 9_999) / 10_000);
        return rawFee > ulong.MaxValue ? null : Math.Min((ulong)rawFee, MaximumFee);
    }

    /// <summary>Calculates the amount received after deducting the transfer fee.</summary>
    /// <param name="preFeeAmount">The transfer amount before deducting fees.</param>
    /// <returns>The net amount, or <c>null</c> if fee calculation fails or the fee exceeds the input.</returns>
    public ulong? CalculatePostFeeAmount(ulong preFeeAmount)
        => CalculateFee(preFeeAmount) is { } fee && fee <= preFeeAmount ? checked(preFeeAmount - fee) : null;

    /// <summary>Calculates the smallest gross amount that produces the specified net amount.</summary>
    /// <param name="postFeeAmount">The required amount after deducting fees.</param>
    /// <returns>The gross amount, or <c>null</c> if the rate is invalid or the result overflows.</returns>
    public ulong? CalculatePreFeeAmount(ulong postFeeAmount)
    {
        if (BasisPoints == 0 || postFeeAmount == 0)
            return postFeeAmount;

        if (BasisPoints > 10_000)
            return null;

        if (BasisPoints == 10_000)
            return MaximumFee <= ulong.MaxValue - postFeeAmount ? checked(postFeeAmount + MaximumFee) : null;

        var denominator = (UInt128)(10_000 - BasisPoints);
        var rawAmount = checked((((UInt128)postFeeAmount * 10_000) + denominator - 1) / denominator);
        if (checked(rawAmount - postFeeAmount) >= MaximumFee)
            return MaximumFee <= ulong.MaxValue - postFeeAmount ? checked(postFeeAmount + MaximumFee) : null;

        return rawAmount <= ulong.MaxValue ? (ulong)rawAmount : null;
    }

    /// <summary>Calculates the fee for the smallest gross amount producing the specified net amount.</summary>
    /// <param name="postFeeAmount">The required amount after deducting fees.</param>
    /// <returns>The fee, or <c>null</c> if the gross amount or fee cannot be calculated.</returns>
    /// <remarks>Rounding means this need not equal the fee charged for a larger input with the same net amount.</remarks>
    public ulong? CalculateInverseFee(ulong postFeeAmount)
        => CalculatePreFeeAmount(postFeeAmount) is { } preFeeAmount ? CalculateFee(preFeeAmount) : null;

    internal static TransferFee Decode(ReadOnlySpan<byte> data) => new()
    {
        Epoch = BinaryPrimitives.ReadUInt64LittleEndian(data),
        MaximumFee = BinaryPrimitives.ReadUInt64LittleEndian(data[8..]),
        BasisPoints = BinaryPrimitives.ReadUInt16LittleEndian(data[16..])
    };
}

/// <summary>
/// The mint's <see cref="ExtensionType.TransferFeeConfig"/> extension: the fee schedule (an older and a
/// newer entry, switched on <see cref="TransferFee.Epoch"/>) and the authorities that manage it.
/// </summary>
public sealed record TransferFeeConfig
{
    /// <summary>The serialized size of the extension value, in bytes (108).</summary>
    public const int Length = 32 + 32 + 8 + TransferFee.Length + TransferFee.Length;

    /// <summary>The authority allowed to change the fee, or <c>null</c> if the fee is immutable.</summary>
    public required PublicKey? TransferFeeConfigAuthority { get; init; }

    /// <summary>The authority allowed to withdraw withheld fees, or <c>null</c> if none.</summary>
    public required PublicKey? WithdrawWithheldAuthority { get; init; }

    /// <summary>Withheld fees moved to the mint and awaiting withdrawal, in base units.</summary>
    public required ulong WithheldAmount { get; init; }

    /// <summary>The fee used while the current epoch is below <see cref="NewerTransferFee"/>'s epoch.</summary>
    public required TransferFee OlderTransferFee { get; init; }

    /// <summary>The fee used once the current epoch reaches its <see cref="TransferFee.Epoch"/>.</summary>
    public required TransferFee NewerTransferFee { get; init; }

    /// <summary>Returns the fee entry in effect at <paramref name="epoch"/>.</summary>
    /// <param name="epoch">The epoch to evaluate the schedule at (e.g. from <c>getEpochInfo</c>).</param>
    /// <returns><see cref="NewerTransferFee"/> once its epoch is reached; <see cref="OlderTransferFee"/> before that.</returns>
    public TransferFee GetEpochFee(ulong epoch)
        => epoch >= NewerTransferFee.Epoch ? NewerTransferFee : OlderTransferFee;

    /// <summary>Calculates the transfer fee using the schedule active at the specified epoch.</summary>
    /// <param name="epoch">The epoch at which to select the fee schedule.</param>
    /// <param name="preFeeAmount">The transfer amount before deducting fees.</param>
    /// <returns>The fee, or <c>null</c> if it cannot be represented.</returns>
    public ulong? CalculateEpochFee(ulong epoch, ulong preFeeAmount) => GetEpochFee(epoch).CalculateFee(preFeeAmount);

    /// <summary>Calculates the inverse fee using the schedule active at the specified epoch.</summary>
    /// <param name="epoch">The epoch at which to select the fee schedule.</param>
    /// <param name="postFeeAmount">The required amount after deducting fees.</param>
    /// <returns>The fee on the smallest suitable gross amount, or <c>null</c> if calculation fails.</returns>
    public ulong? CalculateInverseEpochFee(ulong epoch, ulong postFeeAmount) => GetEpochFee(epoch).CalculateInverseFee(postFeeAmount);

    internal static TransferFeeConfig Decode(ReadOnlySpan<byte> data) => new()
    {
        TransferFeeConfigAuthority = Token2022Layout.ReadOptionalKey(data),
        WithdrawWithheldAuthority = Token2022Layout.ReadOptionalKey(data[32..]),
        WithheldAmount = BinaryPrimitives.ReadUInt64LittleEndian(data[64..]),
        OlderTransferFee = TransferFee.Decode(data[72..]),
        NewerTransferFee = TransferFee.Decode(data[(72 + TransferFee.Length)..])
    };
}
