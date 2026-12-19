using System.Buffers.Binary;
using FluentAssertions;
using NUnit.Framework;
using SolSharp.Core.Primitives;

namespace SolSharp.Programs.Tests;

public static class VoteStateV5Tests
{
    private static byte[] UpstreamSample()
    {
        // vote-interface vote_state_v5.rs sample() and its compile-time offset assertions.
        var data = new byte[951];
        BinaryPrimitives.WriteUInt32LittleEndian(data, 4);
        data.AsSpan(4, 32).Fill(0x11);
        BinaryPrimitives.WriteUInt64LittleEndian(data.AsSpan(144), 999);
        BinaryPrimitives.WriteUInt64LittleEndian(data.AsSpan(232), 11);
        data.AsSpan(240, 32).Fill(0x22);
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(272), 1234);
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(274), 5678);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(276), 3);
        ulong[] entries = [5, 10, 0, 6, 20, 10, 7, 30, 20];
        for (var i = 0; i < entries.Length; i++)
            BinaryPrimitives.WriteUInt64LittleEndian(data.AsSpan(280 + (i * 8)), entries[i]);
        BinaryPrimitives.WriteUInt64LittleEndian(data.AsSpan(216), 4242);
        return data;
    }

    [TestFixture]
    public sealed class Parse
    {
        [Test]
        public void DecodesUpstreamFixedLayoutSample()
        {
            // Arrange
            var data = UpstreamSample();

            // Act
            var state = VoteStateV5.Parse(data);

            // Assert
            state.Node.Should().Be(new PublicKey([.. Enumerable.Repeat((byte)0x11, 32)]));
            state.PendingDelegatorRewards.Should().Be(999);
            state.AuthorizedVoter.Should().Be(new AuthorizedVoteVoter(11, new([.. Enumerable.Repeat((byte)0x22, 32)])));
            state.InflationRewardsCommissionBasisPoints.Should().Be(1234);
            state.BlockRevenueCommissionBasisPoints.Should().Be(5678);
            state.LastTimestamp.Should().Be(new VoteStateTimestamp(4242, 0));
            state.LatestVote.Should().Be(0);
            state.RootSlot.Should().Be(0);
            state.AccumulatedLamports.Should().Equal([new(5, 10, 0), new(6, 20, 10), new(7, 30, 20)]);
        }

        [Test]
        public void DecodesAllFieldsWithoutBincodeOptionsOrCommissionClamping()
        {
            // Arrange
            var data = UpstreamSample();
            data.AsSpan(36, 32).Fill(0x33);
            data.AsSpan(68, 32).Fill(0x44);
            data.AsSpan(100, 32).Fill(0x55);
            data.AsSpan(132, 12).Fill(0x66);
            data.AsSpan(152, 48).Fill(0xab);
            BinaryPrimitives.WriteUInt64LittleEndian(data.AsSpan(200), ulong.MaxValue);
            BinaryPrimitives.WriteUInt64LittleEndian(data.AsSpan(208), 17);
            BinaryPrimitives.WriteInt64LittleEndian(data.AsSpan(224), -42);
            BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(272), ushort.MaxValue);
            data.AsSpan(400).Fill(0xff);

            // Act
            var state = VoteStateV5.Parse(data);
            data.AsSpan().Clear();

            // Assert
            state.AuthorizedWithdrawer.ToBytes().Should().OnlyContain(static value => value == 0x33);
            state.InflationRewardsCollector.ToBytes().Should().OnlyContain(static value => value == 0x44);
            state.BlockRevenueCollector.ToBytes().Should().OnlyContain(static value => value == 0x55);
            state.Location.ToArray().Should().HaveCount(12).And.OnlyContain(static value => value == 0x66);
            state.BlsPublicKey.ToArray().Should().HaveCount(48).And.OnlyContain(static value => value == 0xab);
            state.LatestVote.Should().BeNull();
            state.RootSlot.Should().Be(17);
            state.LastTimestamp.UnixTimestamp.Should().Be(-42);
            state.InflationRewardsCommissionBasisPoints.Should().Be(ushort.MaxValue);
        }

        [TestCase(6U)]
        [TestCase(uint.MaxValue)]
        public void ExcessiveEntryCountsAreRejected(uint count)
        {
            // Arrange
            var data = UpstreamSample();
            BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(276), count);

            // Act
            Action act = () => VoteStateV5.Parse(data);

            // Assert
            act.Should().Throw<ArgumentException>();
        }

        [Test]
        public void NonzeroUnusedEntryIsRejected()
        {
            // Arrange
            var data = UpstreamSample();
            data[352] = 1;

            // Act
            Action act = () => VoteStateV5.Parse(data);

            // Assert
            act.Should().Throw<ArgumentException>();
        }

        [TestCase(0U)]
        [TestCase(5U)]
        public void BoundaryEntryCountsAreAccepted(uint count)
        {
            // Arrange
            var data = new byte[951];
            BinaryPrimitives.WriteUInt32LittleEndian(data, 4);
            BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(276), count);

            // Act & Assert
            VoteStateV5.Parse(data).AccumulatedLamports.Should().HaveCount((int)count);
        }

        [TestCase(0)]
        [TestCase(400)]
        [TestCase(950)]
        [TestCase(952)]
        public void WrongLengthIsRejected(int length)
        {
            // Arrange
            var data = new byte[length];
            if (length >= 4)
                data[0] = 4;

            // Act
            Action act = () => VoteStateV5.Parse(data);

            // Assert
            act.Should().Throw<ArgumentException>();
        }

        [TestCase(0U)]
        [TestCase(3U)]
        [TestCase(uint.MaxValue)]
        public void WrongTagIsRejected(uint tag)
        {
            // Arrange
            var data = UpstreamSample();
            BinaryPrimitives.WriteUInt32LittleEndian(data, tag);

            // Act
            Action act = () => VoteStateV5.Parse(data);

            // Assert
            act.Should().Throw<ArgumentException>();
        }
    }

    [TestFixture]
    public sealed class IsCorrectSizeAndInitialized
    {
        [Test]
        public void VersionedRecognitionUsesSeparateV5Parser()
        {
            // Arrange
            var data = UpstreamSample();

            // Act & Assert
            VoteStateV5.IsCorrectSizeAndInitialized(data).Should().BeTrue();
            VoteStateVersions.IsCorrectSizeAndInitialized(data).Should().BeTrue();
            VoteStateV5.DataLength.Should().Be(951);
            VoteStateV5.Discriminant.Should().Be(4);
            VoteStateV5.MaximumAccumulatedLamports.Should().Be(5);
            Action legacyParse = () => VoteStateVersions.Parse(data);
            legacyParse.Should().Throw<ArgumentException>();
        }

        [TestCase(950, 4)]
        [TestCase(952, 4)]
        [TestCase(951, 3)]
        [TestCase(0, 0)]
        public void WrongLengthOrTagIsNotRecognized(int length, byte tag)
        {
            // Arrange
            var data = new byte[length];
            if (length > 0)
                data[0] = tag;

            // Act & Assert
            VoteStateV5.IsCorrectSizeAndInitialized(data).Should().BeFalse();
        }
    }
}
