using System.Buffers.Binary;

namespace SolSharp.Rpc.Models.Token2022;

/// <summary>Confidential-transfer account state with opaque encryption POD bytes and credit counters.</summary>
public sealed record ConfidentialTransferAccount
{
    /// <summary>The exact serialized extension value length, in bytes (295).</summary>
    public const int Length = 295;

    /// <summary>The raw approval byte; nonzero means approved and bits 1–7 encode the fee-key epoch.</summary>
    public required byte Approval { get; init; }

    /// <summary>Whether the account is approved, including legacy nonzero approval encodings.</summary>
    public bool Approved => Approval != 0;

    /// <summary>The withheld-fee encryption key epoch encoded in bits 1–7 of <see cref="Approval"/>.</summary>
    public byte FeeKeyEpoch => (byte)(Approval >> 1);

    /// <summary>The 32-byte account ElGamal public key.</summary>
    public required byte[] ElGamalPublicKey { get; init; }

    /// <summary>The 64-byte ciphertext of the low 16 pending-balance bits.</summary>
    public required byte[] PendingBalanceLow { get; init; }

    /// <summary>The 64-byte ciphertext of the high 32 pending-balance bits.</summary>
    public required byte[] PendingBalanceHigh { get; init; }

    /// <summary>The 64-byte encrypted available balance.</summary>
    public required byte[] AvailableBalance { get; init; }

    /// <summary>The 36-byte encrypted available-balance cache, which the program does not verify against the balance.</summary>
    public required byte[] DecryptableAvailableBalance { get; init; }

    /// <summary>Whether incoming confidential transfers are allowed.</summary>
    public required bool AllowConfidentialCredits { get; init; }

    /// <summary>Whether incoming non-confidential transfers are allowed.</summary>
    public required bool AllowNonConfidentialCredits { get; init; }

    /// <summary>The pending credits received since the last pending-balance application.</summary>
    public required ulong PendingBalanceCreditCounter { get; init; }

    /// <summary>The maximum pending credits allowed before the balance must be applied.</summary>
    public required ulong MaximumPendingBalanceCreditCounter { get; init; }

    /// <summary>The client-supplied credit count recorded by the last pending-balance application.</summary>
    public required ulong ExpectedPendingBalanceCreditCounter { get; init; }

    /// <summary>The program-observed credit count recorded by the last pending-balance application.</summary>
    public required ulong ActualPendingBalanceCreditCounter { get; init; }

    internal static ConfidentialTransferAccount Decode(ReadOnlySpan<byte> data) => new()
    {
        Approval = data[0],
        ElGamalPublicKey = data.Slice(1, 32).ToArray(),
        PendingBalanceLow = data.Slice(33, 64).ToArray(),
        PendingBalanceHigh = data.Slice(97, 64).ToArray(),
        AvailableBalance = data.Slice(161, 64).ToArray(),
        DecryptableAvailableBalance = data.Slice(225, 36).ToArray(),
        AllowConfidentialCredits = data[261] != 0,
        AllowNonConfidentialCredits = data[262] != 0,
        PendingBalanceCreditCounter = BinaryPrimitives.ReadUInt64LittleEndian(data[263..]),
        MaximumPendingBalanceCreditCounter = BinaryPrimitives.ReadUInt64LittleEndian(data[271..]),
        ExpectedPendingBalanceCreditCounter = BinaryPrimitives.ReadUInt64LittleEndian(data[279..]),
        ActualPendingBalanceCreditCounter = BinaryPrimitives.ReadUInt64LittleEndian(data[287..])
    };
}
