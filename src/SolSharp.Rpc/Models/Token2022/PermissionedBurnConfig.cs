using SolSharp.Core.Primitives;

namespace SolSharp.Rpc.Models.Token2022;

/// <summary>The mint authority required to approve token burns.</summary>
public sealed record PermissionedBurnConfig
{
    /// <summary>The exact serialized extension value length, in bytes (32).</summary>
    public const int Length = 32;

    /// <summary>The required burn authority, or <c>null</c> when unset.</summary>
    public required PublicKey? Authority { get; init; }

    internal static PermissionedBurnConfig Decode(ReadOnlySpan<byte> data) => new()
    {
        Authority = Token2022Layout.ReadOptionalKey(data)
    };
}
