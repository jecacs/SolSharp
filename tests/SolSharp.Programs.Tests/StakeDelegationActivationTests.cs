using System.Buffers.Binary;
using FluentAssertions;
using NUnit.Framework;
using SolSharp.Core.SysvarStates;

namespace SolSharp.Programs.Tests;

public static class StakeDelegationActivationTests
{
    private static StakeDelegation Delegation(ulong lamports = 1_000, ulong activation = 0, ulong deactivation = ulong.MaxValue)
        => new(default, lamports, activation, deactivation, 0);

    private static StakeHistorySysvarState History(params (ulong Epoch, ulong Effective, ulong Activating, ulong Deactivating)[] entries)
    {
        var data = new byte[8 + (32 * entries.Length)];
        BinaryPrimitives.WriteUInt64LittleEndian(data, checked((ulong)entries.Length));
        var offset = 8;
        foreach (var (epoch, effective, activating, deactivating) in entries.OrderByDescending(static entry => entry.Epoch))
        {
            BinaryPrimitives.WriteUInt64LittleEndian(data.AsSpan(offset), epoch);
            BinaryPrimitives.WriteUInt64LittleEndian(data.AsSpan(offset + 8), effective);
            BinaryPrimitives.WriteUInt64LittleEndian(data.AsSpan(offset + 16), activating);
            BinaryPrimitives.WriteUInt64LittleEndian(data.AsSpan(offset + 24), deactivating);
            offset += 32;
        }

        return StakeHistorySysvarState.Parse(data);
    }

    [TestFixture]
    public sealed class EpochBoundaries
    {
        [TestCase(0ul, 0ul, 1_000ul, 0ul)]
        [TestCase(1ul, 1_000ul, 0ul, 0ul)]
        [TestCase(4ul, 1_000ul, 0ul, 0ul)]
        [TestCase(5ul, 1_000ul, 0ul, 1_000ul)]
        [TestCase(6ul, 0ul, 0ul, 0ul)]
        public void MissingHistory_UsesUpstreamStepFunction(ulong epoch, ulong effective, ulong activating, ulong deactivating)
            => Delegation(deactivation: 5).GetActivationStatus(epoch, History()).Should().Be(new StakeHistoryEntry(effective, activating, deactivating));

        [TestCase(0ul)]
        [TestCase(4ul)]
        [TestCase(5ul)]
        [TestCase(6ul)]
        [TestCase(ulong.MaxValue)]
        public void EqualActivationAndDeactivationEpochs_HaveNoStake(ulong epoch)
            => Delegation(activation: 5, deactivation: 5).GetActivationStatus(epoch, History((5, 1_000, 1_000, 1_000))).Should().Be(default(StakeHistoryEntry));

        [TestCase(0ul)]
        [TestCase(9ul)]
        public void BeforeActivation_IsInactive(ulong epoch)
            => Delegation(activation: 10).GetActivationStatus(epoch, History()).Should().Be(default(StakeHistoryEntry));

        [Test]
        public void Bootstrap_PrecedesEqualEpochRuleAndIsImmediatelyEffective()
        {
            // Arrange
            var delegation = Delegation(activation: ulong.MaxValue);

            // Act & Assert
            delegation.GetActivationStatus(0, History()).Should().Be(new StakeHistoryEntry(1_000, 0, 0));
            delegation.GetActivationStatus(ulong.MaxValue - 1, History()).Should().Be(new StakeHistoryEntry(1_000, 0, 0));
            delegation.GetActivationStatus(ulong.MaxValue, History()).Should().Be(new StakeHistoryEntry(1_000, 0, 1_000));
            (delegation with { DeactivationEpoch = 5 }).GetActivationStatus(5, History()).Should().Be(new StakeHistoryEntry(1_000, 0, 1_000));
        }

        [Test]
        public void NullHistory_ThrowsWithParameterName()
        {
            // Act
            var action = static () => Delegation().GetActivationStatus(0, null!);

            // Assert
            action.Should().Throw<ArgumentNullException>().WithParameterName("history");
        }

        [TestCase(0ul)]
        [TestCase(1ul)]
        [TestCase(5ul)]
        [TestCase(6ul)]
        [TestCase(ulong.MaxValue)]
        public void ZeroLamports_RemainZeroThroughMinimumProgressBranches(ulong epoch)
            => Delegation(lamports: 0, deactivation: 5).GetActivationStatus(epoch, History((0, 1_000, 1_000, 0), (5, 1_000, 0, 1_000))).Should().Be(default(StakeHistoryEntry));
    }

    [TestFixture]
    public sealed class WarmupAndCooldown
    {
        [Test]
        public void Warmup_KnownRustVectorAndRateTransition()
        {
            // Arrange
            var history = History((0, 1_000, 1_000, 0), (1, 1_250, 750, 0));
            var delegation = Delegation(deactivation: 5);

            // Act & Assert
            delegation.GetActivationStatus(2, history).Should().Be(new StakeHistoryEntry(562, 438, 0));
            delegation.GetActivationStatus(2, history, newRateActivationEpoch: 2).Should().Be(new StakeHistoryEntry(362, 638, 0));
            delegation.GetActivationStatus(1, history, newRateActivationEpoch: 1).Should().Be(new StakeHistoryEntry(90, 910, 0));
            delegation.GetActivationStatus(1, history, newRateActivationEpoch: 0).Should().Be(new StakeHistoryEntry(90, 910, 0));
        }

        [Test]
        public void Cooldown_KnownRustVectorAndRateTransition()
        {
            // Arrange
            var history = History((5, 1_000, 0, 1_000), (6, 750, 0, 750));
            var delegation = Delegation(deactivation: 5);

            // Act & Assert
            delegation.GetActivationStatus(7, history).Should().Be(new StakeHistoryEntry(563, 0, 563));
            delegation.GetActivationStatus(7, history, newRateActivationEpoch: 7).Should().Be(new StakeHistoryEntry(683, 0, 683));
            delegation.GetActivationStatus(6, history, newRateActivationEpoch: 6).Should().Be(new StakeHistoryEntry(910, 0, 910));
        }

        [Test]
        public void DeactivationDuringWarmup_OnlyCoolsEffectiveStake()
        {
            // Arrange
            var history = History((0, 1_000, 1_000, 0), (1, 1_000, 0, 1_000));
            var delegation = Delegation(deactivation: 1);

            // Act & Assert
            delegation.GetActivationStatus(1, history).Should().Be(new StakeHistoryEntry(250, 0, 250));
            delegation.GetActivationStatus(2, history).Should().Be(new StakeHistoryEntry(188, 0, 188));
        }

        [Test]
        public void HistoryGap_RetainsLastCalculatedStateWithoutSkippingEpochs()
        {
            // Arrange
            var warmup = History((0, 1_000, 1_000, 0), (2, 1_000, 1_000, 0));
            var cooldown = History((5, 1_000, 0, 1_000), (7, 1_000, 0, 1_000));

            // Act & Assert
            Delegation().GetActivationStatus(ulong.MaxValue - 1, warmup).Should().Be(new StakeHistoryEntry(250, 750, 0));
            Delegation(deactivation: 5).GetActivationStatus(ulong.MaxValue, cooldown).Should().Be(new StakeHistoryEntry(750, 0, 750));
        }

        [Test]
        public void ZeroClusterPortion_StopsWithoutReplacingLastCalculatedState()
        {
            // Act & Assert
            Delegation().GetActivationStatus(2, History((0, 1_000, 0, 0))).Should().Be(new StakeHistoryEntry(0, 1_000, 0));
            Delegation().GetActivationStatus(2, History((0, 1_000, 1_000, 0), (1, 1_000, 0, 0))).Should().Be(new StakeHistoryEntry(250, 750, 0));
            Delegation(deactivation: 5).GetActivationStatus(7, History((5, 1_000, 0, 0))).Should().Be(new StakeHistoryEntry(1_000, 0, 1_000));
        }

        [Test]
        public void ZeroClusterEffectiveOrRoundedZero_MakesOneLamportProgressPerEpoch()
        {
            // Arrange
            var warmup = History((0, 0, 100, 0), (1, 0, 100, 0), (2, 0, 100, 0));
            var cooldown = History((5, 0, 0, 100), (6, 0, 0, 100), (7, 0, 0, 100));

            // Act & Assert
            Delegation(lamports: 10).GetActivationStatus(3, warmup).Should().Be(new StakeHistoryEntry(3, 7, 0));
            Delegation(lamports: 10, deactivation: 5).GetActivationStatus(8, cooldown).Should().Be(new StakeHistoryEntry(7, 0, 7));
            Delegation(lamports: 10).GetActivationStatus(1, History((0, 1, 1_000_000, 0))).Should().Be(new StakeHistoryEntry(1, 9, 0));
        }

        [Test]
        public void AllowanceAboveRemainingStake_ClampsAndStops()
        {
            // Act & Assert
            Delegation(lamports: 40).GetActivationStatus(1, History((0, 1_000_000, 100, 0))).Should().Be(new StakeHistoryEntry(40, 0, 0));
            Delegation(lamports: 70, deactivation: 5).GetActivationStatus(6, History((5, 1_000_000, 0, 100))).Should().Be(default(StakeHistoryEntry));
            Delegation(lamports: 1).GetActivationStatus(2, History((0, 0, 1, 0))).Should().Be(new StakeHistoryEntry(1, 0, 0));
            Delegation(lamports: 1, deactivation: 5).GetActivationStatus(7, History((5, 0, 0, 1))).Should().Be(default(StakeHistoryEntry));
        }
    }

    [TestFixture]
    public sealed class IntegerBoundaryVectors
    {
        [TestCase(400_000_000_000_000_000ul, 85_070_591_730_234_615ul)]
        [TestCase(ulong.MaxValue, 1_844_674_407_370_955ul)]
        public void SaturatingUInt128Allowance_MatchesIndependentRustVectors(ulong amount, ulong allowance)
        {
            // Act & Assert
            Delegation(lamports: amount).GetActivationStatus(1, History((0, amount, amount, 0))).Should().Be(new StakeHistoryEntry(allowance, amount - allowance, 0));
            Delegation(lamports: amount, deactivation: 5).GetActivationStatus(6, History((5, amount, 0, amount))).Should().Be(new StakeHistoryEntry(amount - allowance, 0, amount - allowance));
        }

        [Test]
        public void HighPrecisionIntegerAllowance_PreservesUpstreamFiveLamportDifferenceFromLegacyFloat()
        {
            // Arrange
            var history = History((9, 708_104_488_956_562_499, 2_426_138_261_763_124_479, 0));

            // Act
            var status = Delegation(lamports: 342_898_401_157_885_026, activation: 9).GetActivationStatus(10, history, newRateActivationEpoch: 0);

            // Assert
            status.Should().Be(new StakeHistoryEntry(9_007_199_253_579_461, 333_891_201_904_305_565, 0));
        }

        [Test]
        public void MaximumEpoch_DoesNotOverflowAndNullRateStillUsesOriginalRate()
        {
            // Arrange
            var warmup = History((ulong.MaxValue - 1, 1_000, 500, 0));
            var cooldown = History((ulong.MaxValue - 1, 1_000, 0, 500));
            var delegation = Delegation(lamports: 100, activation: ulong.MaxValue - 1);

            // Act & Assert
            delegation.GetActivationStatus(ulong.MaxValue, warmup).Should().Be(new StakeHistoryEntry(50, 0, 50));
            delegation.GetActivationStatus(ulong.MaxValue, warmup, newRateActivationEpoch: ulong.MaxValue).Should().Be(new StakeHistoryEntry(18, 0, 18));
            Delegation(lamports: 100, deactivation: ulong.MaxValue - 1).GetActivationStatus(ulong.MaxValue, cooldown).Should().Be(new StakeHistoryEntry(50, 0, 50));
        }

        [Test]
        public void MaximumHistoryAndDistantTarget_AdvanceOnlyThroughAvailableEntries()
        {
            // Arrange
            var warmup = Enumerable.Range(0, StakeHistorySysvarState.MaximumEntries)
                .Select(static epoch => ((ulong)epoch, 0ul, ulong.MaxValue, 0ul)).ToArray();
            var cooldown = Enumerable.Range(0, StakeHistorySysvarState.MaximumEntries)
                .Select(static epoch => ((ulong)epoch, 0ul, 0ul, ulong.MaxValue)).ToArray();

            // Act & Assert
            Delegation(lamports: ulong.MaxValue).GetActivationStatus(ulong.MaxValue - 1, History(warmup)).Should()
                .Be(new StakeHistoryEntry(512, ulong.MaxValue - 512, 0));
            Delegation(lamports: ulong.MaxValue, activation: ulong.MaxValue, deactivation: 0).GetActivationStatus(ulong.MaxValue, History(cooldown)).Should()
                .Be(new StakeHistoryEntry(ulong.MaxValue - 512, 0, ulong.MaxValue - 512));
        }
    }
}
