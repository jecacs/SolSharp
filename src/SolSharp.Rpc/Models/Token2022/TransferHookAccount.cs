namespace SolSharp.Rpc.Models.Token2022;

/// <summary>The transfer-hook execution state of a token account.</summary>
public sealed record TransferHookAccount
{
    /// <summary>The exact serialized extension value length, in bytes (1).</summary>
    public const int Length = 1;

    /// <summary>Whether the account is currently inside a transfer.</summary>
    public required bool Transferring { get; init; }

    internal static TransferHookAccount Decode(ReadOnlySpan<byte> data) => new()
    {
        Transferring = data[0] != 0
    };
}
