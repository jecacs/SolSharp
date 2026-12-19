using System.Buffers.Binary;
using SolSharp.Core.Primitives;

namespace SolSharp.Rpc.Models.Token2022;

/// <summary>The mint's continuously compounded interest rates and rate-change timestamps.</summary>
public sealed record InterestBearingConfig
{
    /// <summary>The exact serialized extension value length, in bytes (52).</summary>
    public const int Length = 52;

    private const double SecondsPerYear = 31_556_736;

    /// <summary>The authority that can change the rate, or <c>null</c> when immutable.</summary>
    public required PublicKey? RateAuthority { get; init; }

    /// <summary>The initialization Unix timestamp, in seconds, from which interest accrues.</summary>
    public required long InitializationTimestamp { get; init; }

    /// <summary>The average annual rate before the last update, in signed basis points.</summary>
    public required short PreUpdateAverageRate { get; init; }

    /// <summary>The last rate-update Unix timestamp, in seconds.</summary>
    public required long LastUpdateTimestamp { get; init; }

    /// <summary>The annual rate since the last update, in signed basis points.</summary>
    public required short CurrentRate { get; init; }

    /// <summary>Converts a raw amount to its interest-adjusted UI representation.</summary>
    /// <param name="amount">The raw token amount.</param>
    /// <param name="decimals">The mint's decimal precision.</param>
    /// <param name="unixTimestamp">The evaluation Unix timestamp, in seconds.</param>
    /// <returns>The invariant fixed-point string with trailing fractional zeroes removed, or <c>null</c> if a timestamp difference overflows.</returns>
    /// <remarks>Non-finite floating-point results retain the upstream spellings <c>inf</c>, <c>-inf</c> and <c>NaN</c>.</remarks>
    public string? AmountToUiAmount(ulong amount, byte decimals, long unixTimestamp)
        => TotalScale(decimals, unixTimestamp) is { } scale ? TokenUiAmount.Format(amount * scale, decimals) : null;

    /// <summary>Parses and removes interest from a UI amount, rounding the raw amount to nearest with midpoint ties away from zero.</summary>
    /// <param name="uiAmount">The invariant floating-point UI string, including scientific notation; null and invalid strings fail.</param>
    /// <param name="decimals">The mint's decimal precision.</param>
    /// <param name="unixTimestamp">The evaluation Unix timestamp, in seconds.</param>
    /// <param name="amount">The raw amount on success, or zero on failure.</param>
    /// <returns>Whether parsing, timestamp arithmetic and conversion succeeded within the upstream unsigned 64-bit floating-point bounds.</returns>
    /// <remarks>The accepted floating-point upper boundary saturates to <see cref="ulong.MaxValue"/>.</remarks>
    public bool TryUiAmountToAmount(string? uiAmount, byte decimals, long unixTimestamp, out ulong amount)
    {
        amount = 0;
        return TokenUiAmount.TryParse(uiAmount, out var value) &&
               TotalScale(decimals, unixTimestamp) is { } scale &&
               TokenUiAmount.TryToAmount(value / scale, round: true, out amount);
    }

    /// <summary>Calculates the signed basis-point rate averaged over elapsed time, truncating integer division towards zero.</summary>
    /// <param name="unixTimestamp">The evaluation Unix timestamp, in seconds.</param>
    /// <returns>The time-weighted average, or <c>null</c> if the result exceeds the signed 16-bit rate range.</returns>
    public short? TimeWeightedAverageRate(long unixTimestamp)
    {
        var preSpan = checked((Int128)LastUpdateTimestamp - InitializationTimestamp);
        var postSpan = checked((Int128)unixTimestamp - LastUpdateTimestamp);
        var total = checked(preSpan + postSpan);
        var rate = total == 0 ? CurrentRate : checked(((PreUpdateAverageRate * preSpan) + (CurrentRate * postSpan)) / total);
        return rate >= short.MinValue && rate <= short.MaxValue ? (short)rate : null;
    }

    internal static InterestBearingConfig Decode(ReadOnlySpan<byte> data) => new()
    {
        RateAuthority = Token2022Layout.ReadOptionalKey(data),
        InitializationTimestamp = BinaryPrimitives.ReadInt64LittleEndian(data[32..]),
        PreUpdateAverageRate = BinaryPrimitives.ReadInt16LittleEndian(data[40..]),
        LastUpdateTimestamp = BinaryPrimitives.ReadInt64LittleEndian(data[42..]),
        CurrentRate = BinaryPrimitives.ReadInt16LittleEndian(data[50..])
    };

    private double? TotalScale(byte decimals, long unixTimestamp)
    {
        var preSpan = (Int128)LastUpdateTimestamp - InitializationTimestamp;
        var postSpan = (Int128)unixTimestamp - LastUpdateTimestamp;
        if (preSpan < long.MinValue || preSpan > long.MaxValue || postSpan < long.MinValue || postSpan > long.MaxValue)
            return null;

        var preExponent = (double)checked(PreUpdateAverageRate * preSpan) / SecondsPerYear / 10_000;
        var postExponent = (double)checked(CurrentRate * postSpan) / SecondsPerYear / 10_000;
        return Math.Exp(preExponent) * Math.Exp(postExponent) / TokenUiAmount.DecimalScale(decimals);
    }
}
