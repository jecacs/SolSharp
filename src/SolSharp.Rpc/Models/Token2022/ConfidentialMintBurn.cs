namespace SolSharp.Rpc.Models.Token2022;

/// <summary>Confidential mint supply and pending burns, as opaque encryption POD bytes.</summary>
public sealed record ConfidentialMintBurn
{
    /// <summary>The exact serialized extension value length, in bytes (196).</summary>
    public const int Length = 196;

    /// <summary>The 64-byte encrypted confidential supply.</summary>
    public required byte[] ConfidentialSupply { get; init; }

    /// <summary>The 36-byte encrypted supply cache; the program does not verify it against the confidential supply.</summary>
    public required byte[] DecryptableSupply { get; init; }

    /// <summary>The 32-byte ElGamal public key encrypting the supply.</summary>
    public required byte[] SupplyElGamalPublicKey { get; init; }

    /// <summary>The 64-byte encrypted burns not yet applied to the supply.</summary>
    public required byte[] PendingBurn { get; init; }

    internal static ConfidentialMintBurn Decode(ReadOnlySpan<byte> data) => new()
    {
        ConfidentialSupply = data[..64].ToArray(),
        DecryptableSupply = data.Slice(64, 36).ToArray(),
        SupplyElGamalPublicKey = data.Slice(100, 32).ToArray(),
        PendingBurn = data.Slice(132, 64).ToArray()
    };
}
