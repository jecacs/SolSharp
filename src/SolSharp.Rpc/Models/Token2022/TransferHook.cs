using SolSharp.Core.Primitives;

namespace SolSharp.Rpc.Models.Token2022;

/// <summary>The mint authority and program used to authorize transfers.</summary>
public sealed record TransferHook
{
    /// <summary>The exact serialized extension value length, in bytes (64).</summary>
    public const int Length = 64;

    /// <summary>The authority that can change the hook, or <c>null</c> when immutable.</summary>
    public required PublicKey? Authority { get; init; }

    /// <summary>The transfer hook program, or <c>null</c> when disabled.</summary>
    public required PublicKey? ProgramId { get; init; }

    internal static TransferHook Decode(ReadOnlySpan<byte> data) => new()
    {
        Authority = Token2022Layout.ReadOptionalKey(data),
        ProgramId = Token2022Layout.ReadOptionalKey(data[32..])
    };
}
