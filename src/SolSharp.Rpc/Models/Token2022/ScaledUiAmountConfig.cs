using System.Buffers.Binary;
using SolSharp.Core.Primitives;

namespace SolSharp.Rpc.Models.Token2022;

/// <summary>The mint's scheduled floating-point UI multiplier, independent of its underlying token supply.</summary>
public sealed record ScaledUiAmountConfig
{
    /// <summary>The exact serialized extension value length, in bytes (56).</summary>
    public const int Length = 56;

    /// <summary>The authority that can change the multiplier, or <c>null</c> when immutable.</summary>
    public required PublicKey? Authority { get; init; }

    /// <summary>The multiplier used before <see cref="NewMultiplierEffectiveTimestamp"/>.</summary>
    public required double Multiplier { get; init; }

    /// <summary>The Unix timestamp, in seconds, at which <see cref="NewMultiplier"/> takes effect.</summary>
    public required long NewMultiplierEffectiveTimestamp { get; init; }

    /// <summary>The multiplier used at and after <see cref="NewMultiplierEffectiveTimestamp"/>.</summary>
    public required double NewMultiplier { get; init; }

    /// <summary>Converts a raw amount to a UI string, truncating the multiplied raw amount before applying decimals.</summary>
    /// <param name="amount">The raw token amount.</param>
    /// <param name="decimals">The mint's decimal precision.</param>
    /// <param name="unixTimestamp">The Unix timestamp, in seconds, selecting the active multiplier.</param>
    /// <returns>The invariant fixed-point string with trailing fractional zeroes removed, or an upstream non-finite spelling.</returns>
    public string AmountToUiAmount(ulong amount, byte decimals, long unixTimestamp)
        => TokenUiAmount.Format(Math.Truncate(amount * CurrentMultiplier(unixTimestamp)) / TokenUiAmount.DecimalScale(decimals), decimals);

    /// <summary>Parses and unscales a UI amount, truncating towards zero using the upstream floating-point rules.</summary>
    /// <param name="uiAmount">The invariant floating-point UI string, including scientific notation; null and invalid strings fail.</param>
    /// <param name="decimals">The mint's decimal precision.</param>
    /// <param name="unixTimestamp">The Unix timestamp, in seconds, selecting the active multiplier.</param>
    /// <param name="amount">The raw amount on success, or zero on failure.</param>
    /// <returns>Whether parsing and conversion succeeded within the upstream unsigned 64-bit floating-point bounds.</returns>
    /// <remarks>The accepted floating-point upper boundary saturates to <see cref="ulong.MaxValue"/>.</remarks>
    public bool TryUiAmountToAmount(string? uiAmount, byte decimals, long unixTimestamp, out ulong amount)
    {
        amount = 0;
        return TokenUiAmount.TryParse(uiAmount, out var value) &&
               TokenUiAmount.TryToAmount(value / (CurrentMultiplier(unixTimestamp) / TokenUiAmount.DecimalScale(decimals)), round: false, out amount);
    }

    internal static ScaledUiAmountConfig Decode(ReadOnlySpan<byte> data) => new()
    {
        Authority = Token2022Layout.ReadOptionalKey(data),
        Multiplier = BinaryPrimitives.ReadDoubleLittleEndian(data[32..]),
        NewMultiplierEffectiveTimestamp = BinaryPrimitives.ReadInt64LittleEndian(data[40..]),
        NewMultiplier = BinaryPrimitives.ReadDoubleLittleEndian(data[48..])
    };

    private double CurrentMultiplier(long unixTimestamp)
        => unixTimestamp >= NewMultiplierEffectiveTimestamp ? NewMultiplier : Multiplier;
}
