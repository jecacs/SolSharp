using SolSharp.Core.Primitives;

namespace SolSharp.Rpc.Models.Token2022;

/// <summary>The mint pause authority and current pause state.</summary>
public sealed record PausableConfig
{
    /// <summary>The exact serialized extension value length, in bytes (33).</summary>
    public const int Length = 33;

    /// <summary>The authority that can pause or resume the mint, or <c>null</c> when unset.</summary>
    public required PublicKey? Authority { get; init; }

    /// <summary>Whether minting, transferring and burning are paused.</summary>
    public required bool Paused { get; init; }

    internal static PausableConfig Decode(ReadOnlySpan<byte> data) => new()
    {
        Authority = Token2022Layout.ReadOptionalKey(data),
        Paused = data[32] != 0
    };
}
