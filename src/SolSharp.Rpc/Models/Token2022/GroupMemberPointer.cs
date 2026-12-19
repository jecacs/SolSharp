using SolSharp.Core.Primitives;

namespace SolSharp.Rpc.Models.Token2022;

/// <summary>The mint extension pointing to token-group-member data.</summary>
public sealed record GroupMemberPointer
{
    /// <summary>The exact serialized extension value length, in bytes (64).</summary>
    public const int Length = 64;

    /// <summary>The authority that can change the pointer, or <c>null</c> when immutable.</summary>
    public required PublicKey? Authority { get; init; }

    /// <summary>The account holding the member, or <c>null</c> when unset.</summary>
    public required PublicKey? MemberAddress { get; init; }

    internal static GroupMemberPointer Decode(ReadOnlySpan<byte> data) => new()
    {
        Authority = Token2022Layout.ReadOptionalKey(data),
        MemberAddress = Token2022Layout.ReadOptionalKey(data[32..])
    };
}
