namespace SolSharp.Rpc.Models.Token2022;

/// <summary>Account CPI guard settings.</summary>
public sealed record CpiGuard
{
    /// <summary>The exact serialized extension value length, in bytes (1).</summary>
    public const int Length = 1;

    /// <summary>Whether privileged token operations are locked from CPI.</summary>
    public required bool LockCpi { get; init; }

    internal static CpiGuard Decode(ReadOnlySpan<byte> data) => new()
    {
        LockCpi = data[0] != 0
    };
}
