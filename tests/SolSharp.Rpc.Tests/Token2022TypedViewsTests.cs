using System.Buffers.Binary;
using FluentAssertions;
using NUnit.Framework;
using SolSharp.Core.Primitives;
using SolSharp.Rpc.Models.Token2022;

namespace SolSharp.Rpc.Tests;

public static class Token2022TypedViewsTests
{
    private static TokenExtensionSet Decode(ExtensionType type, byte[] value)
    {
        var data = new byte[170 + value.Length];
        var accountExtension = type is ExtensionType.ConfidentialTransferAccount or ExtensionType.CpiGuard or
            ExtensionType.TransferHookAccount or ExtensionType.ConfidentialTransferFeeAmount;
        data[165] = accountExtension ? (byte)2 : (byte)1;
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(166), (ushort)type);
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(168), checked((ushort)value.Length));
        value.CopyTo(data.AsSpan(170));
        return (data[165] == 1 ? TokenExtensionSet.DecodeMint(data) : TokenExtensionSet.DecodeAccount(data))!;
    }

    private static byte[] Pattern(int length) => [.. Enumerable.Range(0, length).Select(static i => (byte)((i % 251) + 1))];

    private static object? View(TokenExtensionSet set, ExtensionType type) => type switch
    {
        ExtensionType.ConfidentialTransferMint => set.GetConfidentialTransferMint(),
        ExtensionType.ConfidentialTransferAccount => set.GetConfidentialTransferAccount(),
        ExtensionType.ConfidentialTransferFeeConfig => set.GetConfidentialTransferFeeConfig(),
        ExtensionType.ConfidentialTransferFeeAmount => set.GetConfidentialTransferFeeAmount(),
        ExtensionType.ConfidentialMintBurn => set.GetConfidentialMintBurn(),
        ExtensionType.InterestBearingConfig => set.GetInterestBearingConfig(),
        ExtensionType.CpiGuard => set.GetCpiGuard(),
        ExtensionType.TransferHook => set.GetTransferHook(),
        ExtensionType.TransferHookAccount => set.GetTransferHookAccount(),
        ExtensionType.GroupPointer => set.GetGroupPointer(),
        ExtensionType.GroupMemberPointer => set.GetGroupMemberPointer(),
        ExtensionType.ScaledUiAmount => set.GetScaledUiAmountConfig(),
        ExtensionType.Pausable => set.GetPausableConfig(),
        ExtensionType.PermissionedBurn => set.GetPermissionedBurnConfig(),
        _ => throw new ArgumentOutOfRangeException(nameof(type))
    };

    [TestFixture]
    public sealed class FixedLayouts
    {
        [TestCase(ExtensionType.ConfidentialTransferMint, ConfidentialTransferMint.Length)]
        [TestCase(ExtensionType.ConfidentialTransferAccount, ConfidentialTransferAccount.Length)]
        [TestCase(ExtensionType.ConfidentialTransferFeeConfig, ConfidentialTransferFeeConfig.Length)]
        [TestCase(ExtensionType.ConfidentialTransferFeeAmount, ConfidentialTransferFeeAmount.Length)]
        [TestCase(ExtensionType.ConfidentialMintBurn, ConfidentialMintBurn.Length)]
        [TestCase(ExtensionType.InterestBearingConfig, InterestBearingConfig.Length)]
        [TestCase(ExtensionType.CpiGuard, CpiGuard.Length)]
        [TestCase(ExtensionType.TransferHook, TransferHook.Length)]
        [TestCase(ExtensionType.TransferHookAccount, TransferHookAccount.Length)]
        [TestCase(ExtensionType.GroupPointer, GroupPointer.Length)]
        [TestCase(ExtensionType.GroupMemberPointer, GroupMemberPointer.Length)]
        [TestCase(ExtensionType.ScaledUiAmount, ScaledUiAmountConfig.Length)]
        [TestCase(ExtensionType.Pausable, PausableConfig.Length)]
        [TestCase(ExtensionType.PermissionedBurn, PermissionedBurnConfig.Length)]
        public void TypedGetter_RequiresExactLengthAndPreservesRawEntry(ExtensionType type, int length)
        {
            // Arrange
            var empty = new TokenExtensionSet { Extensions = [] };

            // Act & Assert
            View(empty, type).Should().BeNull();
            foreach (var size in new[] { 0, length - 1, length, length + 1 })
            {
                var bytes = Pattern(size);
                var set = Decode(type, bytes);
                set.Has(type).Should().BeTrue();
                set.Find(type).Should().Equal(bytes);
                (View(set, type) is not null).Should().Be(size == length);
            }
        }

        [Test]
        public void PointerAndAuthorityLayouts_ReadOptionalRawKeys()
        {
            // Arrange
            var data = Pattern(64);
            var authority = new PublicKey(data.AsSpan(0, 32));
            var target = new PublicKey(data.AsSpan(32, 32));

            // Act & Assert
            var hook = Decode(ExtensionType.TransferHook, data).GetTransferHook()!;
            hook.Authority.Should().Be(authority);
            hook.ProgramId.Should().Be(target);
            var group = Decode(ExtensionType.GroupPointer, data).GetGroupPointer()!;
            group.Authority.Should().Be(authority);
            group.GroupAddress.Should().Be(target);
            var member = Decode(ExtensionType.GroupMemberPointer, data).GetGroupMemberPointer()!;
            member.Authority.Should().Be(authority);
            member.MemberAddress.Should().Be(target);
            Decode(ExtensionType.PermissionedBurn, data[..32]).GetPermissionedBurnConfig()!.Authority.Should().Be(authority);

            Array.Clear(data);
            hook = Decode(ExtensionType.TransferHook, data).GetTransferHook()!;
            hook.Authority.Should().BeNull();
            hook.ProgramId.Should().BeNull();
            group = Decode(ExtensionType.GroupPointer, data).GetGroupPointer()!;
            group.Authority.Should().BeNull();
            group.GroupAddress.Should().BeNull();
            member = Decode(ExtensionType.GroupMemberPointer, data).GetGroupMemberPointer()!;
            member.Authority.Should().BeNull();
            member.MemberAddress.Should().BeNull();
            Decode(ExtensionType.PermissionedBurn, data[..32]).GetPermissionedBurnConfig()!.Authority.Should().BeNull();
        }

        [TestCase((byte)0, false)]
        [TestCase((byte)1, true)]
        [TestCase((byte)2, true)]
        [TestCase(byte.MaxValue, true)]
        public void PodBools_AcceptEveryNonzeroEncoding(byte value, bool expected)
        {
            // Arrange
            var pausable = Pattern(PausableConfig.Length);
            pausable[32] = value;

            // Act & Assert
            Decode(ExtensionType.CpiGuard, [value]).GetCpiGuard()!.LockCpi.Should().Be(expected);
            Decode(ExtensionType.TransferHookAccount, [value]).GetTransferHookAccount()!.Transferring.Should().Be(expected);
            var pause = Decode(ExtensionType.Pausable, pausable).GetPausableConfig()!;
            pause.Authority.Should().Be(new PublicKey(pausable.AsSpan(0, 32)));
            pause.Paused.Should().Be(expected);
            Decode(ExtensionType.Pausable, new byte[PausableConfig.Length]).GetPausableConfig()!.Authority.Should().BeNull();
        }

        [Test]
        public void InterestAndScaledLayouts_ReadUnalignedSignedAndFloatingPointFields()
        {
            // Arrange
            var interest = Pattern(InterestBearingConfig.Length);
            BinaryPrimitives.WriteInt64LittleEndian(interest.AsSpan(32), long.MinValue);
            BinaryPrimitives.WriteInt16LittleEndian(interest.AsSpan(40), short.MinValue);
            BinaryPrimitives.WriteInt64LittleEndian(interest.AsSpan(42), long.MaxValue);
            BinaryPrimitives.WriteInt16LittleEndian(interest.AsSpan(50), short.MaxValue);
            var scaled = Pattern(ScaledUiAmountConfig.Length);
            BinaryPrimitives.WriteDoubleLittleEndian(scaled.AsSpan(32), 0.99);
            BinaryPrimitives.WriteInt64LittleEndian(scaled.AsSpan(40), -123);
            BinaryPrimitives.WriteDoubleLittleEndian(scaled.AsSpan(48), double.PositiveInfinity);

            // Act
            var rate = Decode(ExtensionType.InterestBearingConfig, interest).GetInterestBearingConfig()!;
            var multiplier = Decode(ExtensionType.ScaledUiAmount, scaled).GetScaledUiAmountConfig()!;

            // Assert
            rate.RateAuthority.Should().Be(new PublicKey(interest.AsSpan(0, 32)));
            rate.InitializationTimestamp.Should().Be(long.MinValue);
            rate.PreUpdateAverageRate.Should().Be(short.MinValue);
            rate.LastUpdateTimestamp.Should().Be(long.MaxValue);
            rate.CurrentRate.Should().Be(short.MaxValue);
            multiplier.Authority.Should().Be(new PublicKey(scaled.AsSpan(0, 32)));
            multiplier.Multiplier.Should().Be(0.99);
            multiplier.NewMultiplierEffectiveTimestamp.Should().Be(-123);
            multiplier.NewMultiplier.Should().Be(double.PositiveInfinity);
            Decode(ExtensionType.InterestBearingConfig, new byte[InterestBearingConfig.Length]).GetInterestBearingConfig()!.RateAuthority.Should().BeNull();
            Decode(ExtensionType.ScaledUiAmount, new byte[ScaledUiAmountConfig.Length]).GetScaledUiAmountConfig()!.Authority.Should().BeNull();
        }

        [Test]
        public void ConfidentialMint_OptionalKeysAndNoncanonicalBoolAreDecodedWithoutCrypto()
        {
            // Arrange
            var data = Pattern(ConfidentialTransferMint.Length);
            data[32] = byte.MaxValue;

            // Act
            var mint = Decode(ExtensionType.ConfidentialTransferMint, data).GetConfidentialTransferMint()!;

            // Assert
            mint.Authority.Should().Be(new PublicKey(data.AsSpan(0, 32)));
            mint.AutoApproveNewAccounts.Should().BeTrue();
            mint.AuditorElGamalPublicKey.Should().Equal(data[33..]);
            var empty = Decode(ExtensionType.ConfidentialTransferMint, new byte[ConfidentialTransferMint.Length]).GetConfidentialTransferMint()!;
            empty.Authority.Should().BeNull();
            empty.AutoApproveNewAccounts.Should().BeFalse();
            empty.AuditorElGamalPublicKey.Should().BeNull();
        }

        [TestCase((byte)0, false, (byte)0)]
        [TestCase((byte)1, true, (byte)0)]
        [TestCase((byte)2, true, (byte)1)]
        [TestCase((byte)10, true, (byte)5)]
        [TestCase((byte)11, true, (byte)5)]
        [TestCase(byte.MaxValue, true, (byte)127)]
        public void ConfidentialAccount_PreservesPODFieldsAndApprovalKeyEpoch(byte approval, bool approved, byte epoch)
        {
            // Arrange
            var data = Pattern(ConfidentialTransferAccount.Length);
            data[0] = approval;
            data[261] = 2;
            data[262] = 0;
            BinaryPrimitives.WriteUInt64LittleEndian(data.AsSpan(263), ulong.MaxValue);
            BinaryPrimitives.WriteUInt64LittleEndian(data.AsSpan(271), 65536);
            BinaryPrimitives.WriteUInt64LittleEndian(data.AsSpan(279), 123);
            BinaryPrimitives.WriteUInt64LittleEndian(data.AsSpan(287), 124);

            // Act
            var set = Decode(ExtensionType.ConfidentialTransferAccount, data);
            var account = set.GetConfidentialTransferAccount()!;

            // Assert
            account.Approval.Should().Be(approval);
            account.Approved.Should().Be(approved);
            account.FeeKeyEpoch.Should().Be(epoch);
            account.ElGamalPublicKey.Should().Equal(data[1..33]);
            account.PendingBalanceLow.Should().Equal(data[33..97]);
            account.PendingBalanceHigh.Should().Equal(data[97..161]);
            account.AvailableBalance.Should().Equal(data[161..225]);
            account.DecryptableAvailableBalance.Should().Equal(data[225..261]);
            account.AllowConfidentialCredits.Should().BeTrue();
            account.AllowNonConfidentialCredits.Should().BeFalse();
            account.PendingBalanceCreditCounter.Should().Be(ulong.MaxValue);
            account.MaximumPendingBalanceCreditCounter.Should().Be(65536);
            account.ExpectedPendingBalanceCreditCounter.Should().Be(123);
            account.ActualPendingBalanceCreditCounter.Should().Be(124);
            Array.Clear(set.Find(ExtensionType.ConfidentialTransferAccount)!);
            account.PendingBalanceLow.Should().Equal(data[33..97], "typed POD fields own their byte arrays");
        }

        [Test]
        public void ConfidentialFeesAndMintBurn_PreserveEveryPODBoundary()
        {
            // Arrange
            var fee = Pattern(ConfidentialTransferFeeConfig.Length);
            fee[64] = byte.MaxValue;
            var burn = Pattern(ConfidentialMintBurn.Length);

            // Act
            var config = Decode(ExtensionType.ConfidentialTransferFeeConfig, fee).GetConfidentialTransferFeeConfig()!;
            var supply = Decode(ExtensionType.ConfidentialMintBurn, burn).GetConfidentialMintBurn()!;

            // Assert
            config.Authority.Should().Be(new PublicKey(fee.AsSpan(0, 32)));
            config.WithdrawWithheldAuthorityElGamalPublicKey.Should().Equal(fee[32..64]);
            config.HarvestToMintEnabled.Should().BeTrue();
            config.WithheldAmount.Should().Equal(fee[65..]);
            var empty = Decode(ExtensionType.ConfidentialTransferFeeConfig, new byte[ConfidentialTransferFeeConfig.Length]).GetConfidentialTransferFeeConfig()!;
            empty.Authority.Should().BeNull();
            empty.HarvestToMintEnabled.Should().BeFalse();
            Decode(ExtensionType.ConfidentialTransferFeeAmount, fee[..64]).GetConfidentialTransferFeeAmount()!.WithheldAmount.Should().Equal(fee[..64]);
            supply.ConfidentialSupply.Should().Equal(burn[..64]);
            supply.DecryptableSupply.Should().Equal(burn[64..100]);
            supply.SupplyElGamalPublicKey.Should().Equal(burn[100..132]);
            supply.PendingBurn.Should().Equal(burn[132..]);
        }
    }
}
