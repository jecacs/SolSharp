using System.Globalization;
using FluentAssertions;
using NUnit.Framework;
using SolSharp.Rpc.Models.Token2022;

namespace SolSharp.Rpc.Tests;

public static class Token2022CalculationsTests
{
    private const long Year = 31_556_736;

    private static TransferFee Fee(ushort basisPoints = 1, ulong maximum = 5_000) => new()
    {
        Epoch = 0,
        BasisPoints = basisPoints,
        MaximumFee = maximum
    };

    private static InterestBearingConfig Interest(short rate = 500) => new()
    {
        RateAuthority = null,
        InitializationTimestamp = 0,
        PreUpdateAverageRate = rate,
        LastUpdateTimestamp = Year,
        CurrentRate = rate
    };

    private static ScaledUiAmountConfig Scaled(double multiplier = 5) => new()
    {
        Authority = null,
        Multiplier = multiplier,
        NewMultiplierEffectiveTimestamp = 1,
        NewMultiplier = 10
    };

    [TestFixture]
    public sealed class TransferFees
    {
        [TestCase(0ul, 0ul)]
        [TestCase(1ul, 1ul)]
        [TestCase(2ul, 1ul)]
        [TestCase(10_000ul, 1ul)]
        [TestCase(10_001ul, 2ul)]
        [TestCase(49_999_999ul, 5_000ul)]
        [TestCase(50_000_000ul, 5_000ul)]
        [TestCase(50_000_001ul, 5_000ul)]
        [TestCase(ulong.MaxValue, 5_000ul)]
        public void Fee_RoundsUpAndCapsLikeUpstream(ulong input, ulong expected)
        {
            Fee().CalculateFee(input).Should().Be(expected);
            Fee().CalculatePostFeeAmount(input).Should().Be(input - expected);
        }

        [Test]
        public void ZeroRatesCapsAndFullRate_MatchUpstream()
        {
            // Act & Assert
            Fee(0, ulong.MaxValue).CalculateFee(ulong.MaxValue).Should().Be(0);
            Fee(0, ulong.MaxValue).CalculatePreFeeAmount(ulong.MaxValue).Should().Be(ulong.MaxValue);
            Fee(10_000, 0).CalculateFee(ulong.MaxValue).Should().Be(0);
            Fee(10_000, 10).CalculatePreFeeAmount(1).Should().Be(11);
            Fee(10_000, 10).CalculatePreFeeAmount(0).Should().Be(0);
            Fee(10_000, 10).CalculateInverseFee(0).Should().Be(0);
            Fee(10_000, 10).CalculatePreFeeAmount(ulong.MaxValue).Should().BeNull();
            Fee(10_000, ulong.MaxValue).CalculateFee(ulong.MaxValue).Should().Be(ulong.MaxValue);
        }

        [Test]
        public void Inverse_SelectsSmallerInputAndDetectsOverflow()
        {
            // Act & Assert
            Fee(1_000, ulong.MaxValue).CalculatePreFeeAmount(9).Should().Be(10);
            Fee(1_000, ulong.MaxValue).CalculateFee(11).Should().Be(2);
            Fee(1_000, ulong.MaxValue).CalculateInverseFee(9).Should().Be(1);
            Fee().CalculatePreFeeAmount(49_995_000).Should().Be(50_000_000);
            Fee().CalculatePreFeeAmount(49_995_001).Should().Be(50_000_001);
            Fee().CalculatePreFeeAmount(ulong.MaxValue - 5_000).Should().Be(ulong.MaxValue);
            Fee().CalculatePreFeeAmount(ulong.MaxValue - 4_999).Should().BeNull();
            Fee().CalculateInverseFee(ulong.MaxValue).Should().BeNull();
            Fee(9_999, ulong.MaxValue).CalculatePreFeeAmount(ulong.MaxValue).Should().BeNull();
        }

        [Test]
        public void InvalidDecodedRates_FollowUpstreamCheckedArithmetic()
        {
            // Act & Assert
            Fee(ushort.MaxValue, 0).CalculateFee(ulong.MaxValue).Should().BeNull();
            Fee(ushort.MaxValue, ulong.MaxValue).CalculatePostFeeAmount(1).Should().BeNull();
            Fee(ushort.MaxValue, 0).CalculatePreFeeAmount(1).Should().BeNull();
            Fee(ushort.MaxValue, 0).CalculatePreFeeAmount(0).Should().Be(0);
            Fee(ushort.MaxValue, 0).CalculateFee(1).Should().Be(0);
        }

        [Test]
        public void EpochWrappers_SelectScheduleAtBoundary()
        {
            // Arrange
            var config = new TransferFeeConfig
            {
                TransferFeeConfigAuthority = null,
                WithdrawWithheldAuthority = null,
                WithheldAmount = 0,
                OlderTransferFee = Fee(100, 10),
                NewerTransferFee = Fee() with { Epoch = 100 }
            };

            // Act & Assert
            config.CalculateEpochFee(99, 10_000).Should().Be(10);
            config.CalculateEpochFee(100, 10_000).Should().Be(1);
            config.CalculateInverseEpochFee(99, 10_000).Should().Be(10);
            config.CalculateInverseEpochFee(100, 10_000).Should().Be(2);
        }

        [Test]
        public void DeterministicSmallAmounts_InverseRecoversNetAndChoosesMinimalGross()
        {
            foreach (var rate in new ushort[] { 0, 1, 100, 1_000, 9_999, 10_000 })
                foreach (var cap in new ulong[] { 0, 1, 7, ulong.MaxValue })
                    for (ulong input = 0; input <= 128; input++)
                    {
                        var fee = Fee(rate, cap);
                        var net = fee.CalculatePostFeeAmount(input)!.Value;
                        var gross = fee.CalculatePreFeeAmount(net)!.Value;
                        gross.Should().BeLessThanOrEqualTo(input);
                        fee.CalculatePostFeeAmount(gross).Should().Be(net);
                        if (gross > 0)
                            fee.CalculatePostFeeAmount(gross - 1).Should().BeLessThan(net);
                    }
        }
    }

    [TestFixture]
    public sealed class InterestConversions
    {
        [TestCase(18, "1.051271096376024117")]
        [TestCase(19, "0.1051271096376024117")]
        [TestCase(28, "0.0000000001051271096376024175")]
        public void ContinuousInterest_KnownUpstreamStrings(byte decimals, string expected)
            => Interest().AmountToUiAmount(1_000_000_000_000_000_000, decimals, Year).Should().Be(expected);

        [Test]
        public void NegativeRatesAndRateChanges_MatchUpstream()
        {
            // Act & Assert
            Interest(-500).AmountToUiAmount(1_000_000_000_000_000_000, 18, Year).Should().Be("0.951229424500713905");
            (Interest(-500) with { CurrentRate = 500 }).AmountToUiAmount(1, 0, Year * 2).Should().Be("1");
            Interest().AmountToUiAmount(10_000_000_000, 10, Year).Should().Be("1.0512710964");
            Interest().AmountToUiAmount(ulong.MaxValue, 0, Year * 2).Should().Be("20386805083448098816");
            Interest().TryUiAmountToAmount("20386805083448100000", 0, Year * 2, out var maximum).Should().BeTrue();
            maximum.Should().Be(ulong.MaxValue);
            Interest().TryUiAmountToAmount("1.0512710963760241", 10, Year, out var amount).Should().BeTrue();
            amount.Should().Be(10_000_000_000);
        }

        [Test]
        public void TimestampOverflowAndNonfiniteInterest_PreserveUpstreamFailureRules()
        {
            // Arrange
            var invalid = Interest() with { InitializationTimestamp = long.MinValue, LastUpdateTimestamp = long.MaxValue };
            var postOverflow = Interest() with { LastUpdateTimestamp = long.MinValue, InitializationTimestamp = long.MinValue };

            // Act & Assert
            invalid.AmountToUiAmount(1, 0, long.MaxValue).Should().BeNull();
            invalid.TryUiAmountToAmount("1", 0, long.MaxValue, out var failed).Should().BeFalse();
            failed.Should().Be(0);
            postOverflow.AmountToUiAmount(1, 0, long.MaxValue).Should().BeNull();
            Interest().AmountToUiAmount(1, 0, long.MaxValue).Should().Be("inf");
            Interest().TryUiAmountToAmount("1", 0, long.MaxValue, out var underflow).Should().BeTrue();
            underflow.Should().Be(0);
            Interest().TryUiAmountToAmount("inf", 0, long.MaxValue, out _).Should().BeFalse();
            Interest(-500).AmountToUiAmount(1, 2, long.MaxValue).Should().Be("0");
            Interest(-500).TryUiAmountToAmount("1", 2, long.MaxValue, out _).Should().BeFalse();
        }

        [Test]
        public void WeightedAverage_UsesWideSignedArithmeticAndTruncatesTowardsZero()
        {
            // Act & Assert
            (Interest(400) with { CurrentRate = 500 }).TimeWeightedAverageRate(Year * 2).Should().Be(450);
            (Interest(0) with { LastUpdateTimestamp = 1, CurrentRate = -1 }).TimeWeightedAverageRate(3).Should().Be(0);
            Interest().TimeWeightedAverageRate(0).Should().Be(500);
            (Interest(short.MinValue) with { CurrentRate = short.MaxValue }).TimeWeightedAverageRate(Year / 2).Should().BeNull();
            (Interest(10) with { InitializationTimestamp = long.MinValue, LastUpdateTimestamp = 0 }).TimeWeightedAverageRate(long.MaxValue).Should().Be(10);
        }

        [TestCase("0.005", 1ul)]
        [TestCase("0.015", 2ul)]
        [TestCase("0.111", 11ul)]
        [TestCase(".2", 20ul)]
        [TestCase("42.", 4200ul)]
        [TestCase("-0", 0ul)]
        public void NoInterest_UsesNearestRoundingAndInvariantFloatGrammar(string text, ulong expected)
        {
            Interest(0).TryUiAmountToAmount(text, 2, Year, out var amount).Should().BeTrue();
            amount.Should().Be(expected);
        }
    }

    [TestFixture]
    public sealed class ScaledConversions
    {
        [TestCase(0, "5")]
        [TestCase(1, "0.5")]
        [TestCase(10, "0.0000000005")]
        public void Scale_KnownUpstreamStrings(byte decimals, string expected)
            => Scaled().AmountToUiAmount(1, decimals, 0).Should().Be(expected);

        [Test]
        public void ScheduledMultiplier_ChangesAtExactTimestamp()
        {
            // Act & Assert
            Scaled().AmountToUiAmount(1, 0, long.MinValue).Should().Be("5");
            Scaled().AmountToUiAmount(1, 0, 0).Should().Be("5");
            Scaled().AmountToUiAmount(1, 0, 1).Should().Be("10");
            Scaled().AmountToUiAmount(1, 0, long.MaxValue).Should().Be("10");
            Scaled().TryUiAmountToAmount("10", 0, 1, out var amount).Should().BeTrue();
            amount.Should().Be(1);
        }

        [Test]
        public void TruncationAndLargeFloatBoundaries_MatchUpstream()
        {
            // Act & Assert
            Scaled(0.99).AmountToUiAmount(101, 2, 0).Should().Be("0.99");
            Scaled(0.99).TryUiAmountToAmount("0.99", 2, 0, out var truncated).Should().BeTrue();
            truncated.Should().Be(100);
            Scaled(1).TryUiAmountToAmount("18446744073709551616", 0, 0, out var saturated).Should().BeTrue();
            saturated.Should().Be(ulong.MaxValue);
            Scaled(0.1).TryUiAmountToAmount("18446744073709551615", 0, 0, out _).Should().BeFalse();
            Scaled().TryUiAmountToAmount("92233720368547758075", 0, 0, out var maximum).Should().BeTrue();
            maximum.Should().Be(ulong.MaxValue);
            Scaled(double.MaxValue).TryUiAmountToAmount("1.7976931348623157E308", 0, 0, out var one).Should().BeTrue();
            one.Should().Be(1);
            Scaled(double.MaxValue).AmountToUiAmount(ulong.MaxValue, 0, 0).Should().Be("inf");
        }

        [Test]
        public void NonfiniteAndZeroMultipliers_ArePreservedByPodViewAndConversions()
        {
            // Act & Assert
            Scaled(double.NaN).AmountToUiAmount(1, 0, 0).Should().Be("NaN");
            Scaled(double.NegativeInfinity).AmountToUiAmount(1, 0, 0).Should().Be("-inf");
            Scaled(double.PositiveInfinity).TryUiAmountToAmount("1", 0, 0, out var zero).Should().BeTrue();
            zero.Should().Be(0);
            Scaled(double.PositiveInfinity).TryUiAmountToAmount("inf", 0, 0, out _).Should().BeFalse();
            Scaled(0).TryUiAmountToAmount("0", 0, 0, out _).Should().BeFalse();
            Scaled(double.NaN).TryUiAmountToAmount("1", 0, 0, out _).Should().BeFalse();
        }

        [TestCase("0.111", 11ul)]
        [TestCase(".2", 20ul)]
        [TestCase("42.", 4200ul)]
        [TestCase("2e-1", 20ul)]
        [TestCase("-0", 0ul)]
        public void NoScale_TruncatesUsingInvariantFloatGrammar(string text, ulong expected)
        {
            Scaled(1).TryUiAmountToAmount(text, 2, 0, out var amount).Should().BeTrue();
            amount.Should().Be(expected);
        }
    }

    [TestFixture]
    public sealed class SharedFloatRules
    {
        [TestCase(null)]
        [TestCase("")]
        [TestCase(".")]
        [TestCase("0.t")]
        [TestCase(" 1")]
        [TestCase("1 ")]
        [TestCase("1\0")]
        [TestCase("1,000")]
        [TestCase("-0.0000000000000000000001")]
        [TestCase("inf")]
        [TestCase("-inf")]
        [TestCase("NaN")]
        [TestCase("Infinity")]
        public void InvalidUiAmounts_ReturnFalseAndZero(string? text)
        {
            Scaled(1).TryUiAmountToAmount(text, 2, 0, out var scaled).Should().BeFalse();
            scaled.Should().Be(0);
            Interest(0).TryUiAmountToAmount(text, 2, Year, out var interest).Should().BeFalse();
            interest.Should().Be(0);
        }

        [TestCase(23ul, "0.23")]
        [TestCase(110ul, "1.1")]
        [TestCase(4200ul, "42")]
        [TestCase(0ul, "0")]
        public void NoInterestOrScale_TrimsFractionalZeroes(ulong amount, string expected)
        {
            Interest(0).AmountToUiAmount(amount, 2, Year).Should().Be(expected);
            Scaled(1).AmountToUiAmount(amount, 2, 0).Should().Be(expected);
        }

        [Test]
        public void FormattingAndParsing_AreIndependentOfCurrentCulture()
        {
            // Arrange
            var previous = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("pl-PL");

                // Act & Assert
                Scaled(1).AmountToUiAmount(23, 2, 0).Should().Be("0.23");
                Interest(0).AmountToUiAmount(23, 2, Year).Should().Be("0.23");
                Scaled(1).TryUiAmountToAmount("0.23", 2, 0, out var amount).Should().BeTrue();
                amount.Should().Be(23);
                Interest(0).TryUiAmountToAmount("0,23", 2, Year, out _).Should().BeFalse();
            }
            finally
            {
                CultureInfo.CurrentCulture = previous;
            }
        }
    }
}
