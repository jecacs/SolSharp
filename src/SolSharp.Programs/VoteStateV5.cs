using System.Buffers.Binary;
using SolSharp.Core.Primitives;

namespace SolSharp.Programs;

/// <summary>One fixed-layout V5 entry of accumulated validator rewards.</summary>
/// <param name="Epoch">The reward epoch; all fields equal to ulong.MaxValue identify the migration marker.</param>
/// <param name="Lamports">The cumulative reward lamports.</param>
/// <param name="PreviousLamports">The cumulative lamports before this entry.</param>
public readonly record struct VoteAccumulatedLamports(ulong Epoch, ulong Lamports, ulong PreviousLamports);

/// <summary>A bounded, owned decoding of the development vote-interface V5 fixed-offset account layout.</summary>
/// <remarks>V5 is a development interface and does not imply activation on any cluster. It replaces the legacy tower and credit history, so it is decoded separately from VoteStateVersions.</remarks>
public sealed record VoteStateV5
{
    /// <summary>The exact account allocation, including reserved tail bytes.</summary>
    public const int DataLength = 951;

    /// <summary>The little-endian V5 discriminant at account offset zero.</summary>
    public const uint Discriminant = 4;

    /// <summary>The fixed number of accumulated-lamport slots in the layout.</summary>
    public const int MaximumAccumulatedLamports = 5;

    private VoteStateV5()
    {
    }

    /// <summary>The validator identity.</summary>
    public PublicKey Node { get; private init; }

    /// <summary>The withdrawal authority.</summary>
    public PublicKey AuthorizedWithdrawer { get; private init; }

    /// <summary>The collector of inflation rewards.</summary>
    public PublicKey InflationRewardsCollector { get; private init; }

    /// <summary>The collector of block revenue.</summary>
    public PublicKey BlockRevenueCollector { get; private init; }

    /// <summary>The twelve bytes reserved for future location support.</summary>
    public ReadOnlyMemory<byte> Location { get; private init; }

    /// <summary>The rewards pending distribution to stake delegators.</summary>
    public ulong PendingDelegatorRewards { get; private init; }

    /// <summary>The 48-byte compressed BLS public key, decoded without cryptographic validation.</summary>
    public ReadOnlyMemory<byte> BlsPublicKey { get; private init; }

    /// <summary>The latest voted slot; ulong.MaxValue on the wire represents absence.</summary>
    public ulong? LatestVote { get; private init; }

    /// <summary>The latest observed root; ulong.MaxValue on the wire represents absence.</summary>
    public ulong? RootSlot { get; private init; }

    /// <summary>The last submitted timestamp.</summary>
    public VoteStateTimestamp LastTimestamp { get; private init; }

    /// <summary>The single epoch-keyed authorized voter retained by V5.</summary>
    public AuthorizedVoteVoter AuthorizedVoter { get; private init; }

    /// <summary>The raw inflation-reward commission in basis points, which may exceed 10,000.</summary>
    public ushort InflationRewardsCommissionBasisPoints { get; private init; }

    /// <summary>The raw block-revenue commission in basis points, which may exceed 10,000.</summary>
    public ushort BlockRevenueCommissionBasisPoints { get; private init; }

    /// <summary>The active accumulated-lamport entries, in wire order.</summary>
    public IReadOnlyList<VoteAccumulatedLamports> AccumulatedLamports { get; private init; } = [];

    /// <summary>Checks only the exact allocation length and V5 discriminant, matching upstream recognition.</summary>
    /// <param name="data">The complete account allocation.</param>
    /// <returns>Whether the account has the exact V5 allocation and tag.</returns>
    public static bool IsCorrectSizeAndInitialized(ReadOnlySpan<byte> data)
        => data.Length == DataLength && BinaryPrimitives.ReadUInt32LittleEndian(data) == Discriminant;

    /// <summary>Decodes the V5 fixed-offset layout without alignment or host-endianness assumptions.</summary>
    /// <param name="data">The complete 951-byte V5 account allocation.</param>
    /// <returns>The owned decoded state.</returns>
    /// <exception cref="ArgumentException">The length, discriminant, accumulated-lamport count, or unused entries are invalid.</exception>
    /// <remarks>Reserved location and tail bytes are accepted, as in upstream reads. Commissions remain unclamped. No legacy tower or epoch-credit history is synthesized.</remarks>
    public static VoteStateV5 Parse(ReadOnlySpan<byte> data)
    {
        if (!IsCorrectSizeAndInitialized(data))
            throw new ArgumentException("Expected the exact V5 allocation and discriminant.", nameof(data));

        var count = BinaryPrimitives.ReadUInt32LittleEndian(data[276..]);
        if (count > MaximumAccumulatedLamports)
            throw new ArgumentException("The V5 accumulated-lamport count exceeds five.", nameof(data));

        var entries = new VoteAccumulatedLamports[(int)count];
        for (var i = 0; i < MaximumAccumulatedLamports; i++)
        {
            var offset = 280 + (i * 24);
            var entry = new VoteAccumulatedLamports(
                ReadUInt64(data, offset), ReadUInt64(data, offset + 8), ReadUInt64(data, offset + 16));
            if (i < entries.Length)
                entries[i] = entry;
            else if (entry != default)
                throw new ArgumentException("Unused V5 accumulated-lamport entries must be zero.", nameof(data));
        }

        return new()
        {
            Node = new(data.Slice(4, PublicKey.Length)),
            AuthorizedWithdrawer = new(data.Slice(36, PublicKey.Length)),
            InflationRewardsCollector = new(data.Slice(68, PublicKey.Length)),
            BlockRevenueCollector = new(data.Slice(100, PublicKey.Length)),
            Location = data.Slice(132, 12).ToArray(),
            PendingDelegatorRewards = ReadUInt64(data, 144),
            BlsPublicKey = data.Slice(152, VoteStateVersions.BlsPublicKeyLength).ToArray(),
            LatestVote = ReadNullableSlot(data, 200),
            RootSlot = ReadNullableSlot(data, 208),
            LastTimestamp = new(ReadUInt64(data, 216), BinaryPrimitives.ReadInt64LittleEndian(data[224..])),
            AuthorizedVoter = new(ReadUInt64(data, 232), new(data.Slice(240, PublicKey.Length))),
            InflationRewardsCommissionBasisPoints = BinaryPrimitives.ReadUInt16LittleEndian(data[272..]),
            BlockRevenueCommissionBasisPoints = BinaryPrimitives.ReadUInt16LittleEndian(data[274..]),
            AccumulatedLamports = entries
        };
    }

    private static ulong ReadUInt64(ReadOnlySpan<byte> data, int offset)
        => BinaryPrimitives.ReadUInt64LittleEndian(data[offset..]);

    private static ulong? ReadNullableSlot(ReadOnlySpan<byte> data, int offset)
    {
        var slot = ReadUInt64(data, offset);
        return slot == ulong.MaxValue ? null : slot;
    }
}
