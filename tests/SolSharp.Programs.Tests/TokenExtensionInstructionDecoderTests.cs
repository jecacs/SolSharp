using FluentAssertions;
using NUnit.Framework;
using SolSharp.Core.Primitives;

namespace SolSharp.Programs.Tests;

public static class TokenExtensionInstructionDecoderTests
{
    // Wire layouts independently transcribed from token-2022 23050008 interface/src/extension/*/instruction.rs.
    public static IEnumerable<TestCaseData> Layouts()
    {
        yield return new((byte)26, (byte)0, 12, "InitializeTransferFeeConfig", typeof(TokenTransferFeeInstructionData));
        yield return new((byte)26, (byte)1, 17, "TransferCheckedWithFee", typeof(TokenTransferFeeInstructionData));
        yield return new((byte)26, (byte)2, 0, "WithdrawWithheldTokensFromMint", typeof(TokenTransferFeeInstructionData));
        yield return new((byte)26, (byte)3, 1, "WithdrawWithheldTokensFromAccounts", typeof(TokenTransferFeeInstructionData));
        yield return new((byte)26, (byte)4, 0, "HarvestWithheldTokensToMint", typeof(TokenTransferFeeInstructionData));
        yield return new((byte)26, (byte)5, 10, "SetTransferFee", typeof(TokenTransferFeeInstructionData));
        yield return new((byte)27, (byte)0, 65, "InitializeMint", typeof(TokenConfidentialTransferInstructionData));
        yield return new((byte)27, (byte)1, 33, "UpdateMint", typeof(TokenConfidentialTransferInstructionData));
        yield return new((byte)27, (byte)2, 45, "ConfigureAccount", typeof(TokenConfidentialTransferInstructionData));
        yield return new((byte)27, (byte)3, 0, "ApproveAccount", typeof(TokenConfidentialTransferInstructionData));
        yield return new((byte)27, (byte)4, 1, "EmptyAccount", typeof(TokenConfidentialTransferInstructionData));
        yield return new((byte)27, (byte)5, 9, "Deposit", typeof(TokenConfidentialTransferInstructionData));
        yield return new((byte)27, (byte)6, 47, "Withdraw", typeof(TokenConfidentialTransferInstructionData));
        yield return new((byte)27, (byte)7, 167, "Transfer", typeof(TokenConfidentialTransferInstructionData));
        yield return new((byte)27, (byte)8, 44, "ApplyPendingBalance", typeof(TokenConfidentialTransferInstructionData));
        yield return new((byte)27, (byte)9, 0, "EnableConfidentialCredits", typeof(TokenConfidentialTransferInstructionData));
        yield return new((byte)27, (byte)10, 0, "DisableConfidentialCredits", typeof(TokenConfidentialTransferInstructionData));
        yield return new((byte)27, (byte)11, 0, "EnableNonConfidentialCredits", typeof(TokenConfidentialTransferInstructionData));
        yield return new((byte)27, (byte)12, 0, "DisableNonConfidentialCredits", typeof(TokenConfidentialTransferInstructionData));
        yield return new((byte)27, (byte)13, 169, "TransferWithFee", typeof(TokenConfidentialTransferInstructionData));
        yield return new((byte)27, (byte)14, 0, "ConfigureAccountWithRegistry", typeof(TokenConfidentialTransferInstructionData));
        yield return new((byte)28, (byte)0, 1, "Initialize", typeof(TokenDefaultAccountStateInstructionData));
        yield return new((byte)28, (byte)1, 1, "Update", typeof(TokenDefaultAccountStateInstructionData));
        yield return new((byte)30, (byte)0, 0, "Enable", typeof(TokenToggleInstructionData));
        yield return new((byte)30, (byte)1, 0, "Disable", typeof(TokenToggleInstructionData));
        yield return new((byte)33, (byte)0, 34, "Initialize", typeof(TokenInterestBearingInstructionData));
        yield return new((byte)33, (byte)1, 2, "UpdateRate", typeof(TokenInterestBearingInstructionData));
        yield return new((byte)34, (byte)0, 0, "Enable", typeof(TokenToggleInstructionData));
        yield return new((byte)34, (byte)1, 0, "Disable", typeof(TokenToggleInstructionData));
        yield return new((byte)36, (byte)0, 64, "Initialize", typeof(TokenPointerInstructionData));
        yield return new((byte)36, (byte)1, 32, "Update", typeof(TokenPointerInstructionData));
        yield return new((byte)37, (byte)0, 64, "InitializeConfidentialTransferFeeConfig", typeof(TokenConfidentialTransferFeeInstructionData));
        yield return new((byte)37, (byte)1, 37, "WithdrawWithheldTokensFromMint", typeof(TokenConfidentialTransferFeeInstructionData));
        yield return new((byte)37, (byte)2, 38, "WithdrawWithheldTokensFromAccounts", typeof(TokenConfidentialTransferFeeInstructionData));
        yield return new((byte)37, (byte)3, 0, "HarvestWithheldTokensToMint", typeof(TokenConfidentialTransferFeeInstructionData));
        yield return new((byte)37, (byte)4, 0, "EnableHarvestToMint", typeof(TokenConfidentialTransferFeeInstructionData));
        yield return new((byte)37, (byte)5, 0, "DisableHarvestToMint", typeof(TokenConfidentialTransferFeeInstructionData));
        yield return new((byte)39, (byte)0, 64, "Initialize", typeof(TokenPointerInstructionData));
        yield return new((byte)39, (byte)1, 32, "Update", typeof(TokenPointerInstructionData));
        yield return new((byte)40, (byte)0, 64, "Initialize", typeof(TokenPointerInstructionData));
        yield return new((byte)40, (byte)1, 32, "Update", typeof(TokenPointerInstructionData));
        yield return new((byte)41, (byte)0, 64, "Initialize", typeof(TokenPointerInstructionData));
        yield return new((byte)41, (byte)1, 32, "Update", typeof(TokenPointerInstructionData));
        yield return new((byte)42, (byte)0, 68, "InitializeMint", typeof(TokenConfidentialMintBurnInstructionData));
        yield return new((byte)42, (byte)1, 33, "RotateSupplyElGamalPubkey", typeof(TokenConfidentialMintBurnInstructionData));
        yield return new((byte)42, (byte)2, 36, "UpdateDecryptableSupply", typeof(TokenConfidentialMintBurnInstructionData));
        yield return new((byte)42, (byte)3, 167, "Mint", typeof(TokenConfidentialMintBurnInstructionData));
        yield return new((byte)42, (byte)4, 167, "Burn", typeof(TokenConfidentialMintBurnInstructionData));
        yield return new((byte)42, (byte)5, 0, "ApplyPendingBurn", typeof(TokenConfidentialMintBurnInstructionData));
        yield return new((byte)43, (byte)0, 40, "Initialize", typeof(TokenScaledUiAmountInstructionData));
        yield return new((byte)43, (byte)1, 16, "UpdateMultiplier", typeof(TokenScaledUiAmountInstructionData));
        yield return new((byte)44, (byte)0, 32, "Initialize", typeof(TokenPausableInstructionData));
        yield return new((byte)44, (byte)1, 0, "Pause", typeof(TokenPausableInstructionData));
        yield return new((byte)44, (byte)2, 0, "Resume", typeof(TokenPausableInstructionData));
        yield return new((byte)46, (byte)0, 32, "Initialize", typeof(TokenPermissionedBurnInstructionData));
        yield return new((byte)46, (byte)1, 8, "Burn", typeof(TokenPermissionedBurnInstructionData));
        yield return new((byte)46, (byte)2, 9, "BurnChecked", typeof(TokenPermissionedBurnInstructionData));
        yield return new((byte)46, (byte)3, 167, "ConfidentialBurn", typeof(TokenPermissionedBurnInstructionData));
    }

    [TestFixture]
    public sealed class DecodeExtensionInstructionData
    {
        [TestCaseSource(typeof(TokenExtensionInstructionDecoderTests), nameof(Layouts))]
        public void ReferenceLayouts_DecodeAndRejectEveryTruncationOrTrailingByte(byte outer, byte inner, int length, string name, Type expectedType)
        {
            // Arrange
            var data = ReferenceData(outer, inner, length);

            // Act
            var decoded = Token2022Program.DecodeExtensionInstructionData(data);
            var classified = TokenProgram.DecodeInstructionData(data);

            // Assert
            decoded.Should().BeOfType(expectedType);
            decoded.Discriminator.Should().Be(outer);
            decoded.ExtensionInstructionDiscriminator.Should().Be(inner);
            decoded.Name.Should().Be(name);
            decoded.Payload.ToArray().Should().Equal(data[2..]);
            classified!.ExtensionData.Should().BeOfType(expectedType);
            classified.ExtensionInstructionDiscriminator.Should().Be(inner);
            for (var prefix = 0; prefix < data.Length; prefix++)
                Token2022Program.DecodeExtensionInstructionData(data.AsSpan(0, prefix)).Should().BeNull($"prefix {prefix} is truncated");
            Token2022Program.DecodeExtensionInstructionData([.. data, 0]).Should().BeNull();
        }

        [Test]
        public void TransferFeeCompactAuthorities_AndAmountsHaveIndependentGoldenValues()
        {
            // Arrange
            var data = Convert.FromHexString("1A0001" + new string('1', 64) + "01" + new string('2', 64) + "3412FFFFFFFFFFFFFFFF");
            var transfer = Convert.FromHexString("1A010102030405060708091112131415161718");
            var setFee = Convert.FromHexString("1A05FFFF0102030405060708");

            // Act
            var initialize = (TokenTransferFeeInstructionData)Token2022Program.DecodeExtensionInstructionData(data)!;
            var checkedFee = (TokenTransferFeeInstructionData)Token2022Program.DecodeExtensionInstructionData(transfer)!;
            var update = (TokenTransferFeeInstructionData)Token2022Program.DecodeExtensionInstructionData(setFee)!;

            // Assert
            initialize.TransferFeeConfigAuthority.Should().Be(new PublicKey(Enumerable.Repeat((byte)0x11, 32).ToArray()));
            initialize.WithdrawWithheldAuthority.Should().Be(new PublicKey(Enumerable.Repeat((byte)0x22, 32).ToArray()));
            initialize.TransferFeeBasisPoints.Should().Be(0x1234);
            initialize.MaximumFee.Should().Be(ulong.MaxValue);
            checkedFee.Amount.Should().Be(0x0807060504030201UL);
            checkedFee.Decimals.Should().Be(9);
            checkedFee.Fee.Should().Be(0x1817161514131211UL);
            update.TransferFeeBasisPoints.Should().Be(ushort.MaxValue);
            update.MaximumFee.Should().Be(0x0807060504030201UL);
            ((TokenTransferFeeInstructionData)Token2022Program.DecodeExtensionInstructionData([26, 3, 255])!).TokenAccountCount.Should().Be(255);
            var none = (TokenTransferFeeInstructionData)Token2022Program.DecodeExtensionInstructionData([26, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0])!;
            none.TransferFeeConfigAuthority.Should().BeNull();
            none.WithdrawWithheldAuthority.Should().BeNull();
        }

        [TestCase(true, false)]
        [TestCase(false, true)]
        [TestCase(true, true)]
        public void CompactAuthorities_UseIndependentPresenceTagsIncludingAnExplicitZeroKey(bool firstPresent, bool secondPresent)
        {
            // Arrange
            var bytes = new List<byte> { 26, 0, firstPresent ? (byte)1 : (byte)0 };
            if (firstPresent)
                bytes.AddRange(new byte[32]);
            bytes.Add(secondPresent ? (byte)1 : (byte)0);
            if (secondPresent)
                bytes.AddRange(new byte[32]);
            bytes.AddRange(new byte[10]);

            // Act
            var decoded = (TokenTransferFeeInstructionData)Token2022Program.DecodeExtensionInstructionData(bytes.ToArray())!;

            // Assert
            decoded.TransferFeeConfigAuthority.HasValue.Should().Be(firstPresent);
            decoded.WithdrawWithheldAuthority.HasValue.Should().Be(secondPresent);
            var data = bytes.ToArray();
            for (var prefix = 0; prefix < data.Length; prefix++)
                Token2022Program.DecodeExtensionInstructionData(data.AsSpan(0, prefix)).Should().BeNull();
            Token2022Program.DecodeExtensionInstructionData([.. data, 0]).Should().BeNull();
        }

        [Test]
        public void ConfidentialTransfer_AllDataShapesExposePodFieldsAndSignedOffsets()
        {
            // Arrange
            var initializeData = ReferenceData(27, 0, 65);
            var updateData = ReferenceData(27, 1, 33);
            var configureData = ReferenceData(27, 2, 45);
            var withdrawData = ReferenceData(27, 6, 47);
            var transferData = ReferenceData(27, 13, 169);
            var applyData = ReferenceData(27, 8, 44);

            // Act
            var initialize = DecodeConfidential(initializeData);
            var update = DecodeConfidential(updateData);
            var configure = DecodeConfidential(configureData);
            var empty = DecodeConfidential([27, 4, 128]);
            var deposit = DecodeConfidential(ReferenceData(27, 5, 9));
            var withdraw = DecodeConfidential(withdrawData);
            var transfer = DecodeConfidential(transferData);
            var noFee = DecodeConfidential(ReferenceData(27, 7, 167));
            var apply = DecodeConfidential(applyData);

            // Assert
            initialize.Authority.Should().Be(new PublicKey(initializeData.AsSpan(2, 32)));
            initialize.AutoApproveNewAccounts.Should().BeTrue();
            initialize.AuditorElGamalPublicKey!.Value.ToArray().Should().Equal(initializeData[35..]);
            update.Authority.Should().BeNull();
            update.AutoApproveNewAccounts.Should().BeTrue();
            update.AuditorElGamalPublicKey!.Value.ToArray().Should().Equal(updateData[3..]);
            configure.DecryptableZeroBalance!.Value.ToArray().Should().Equal(configureData[2..38]);
            configure.MaximumPendingBalanceCreditCounter.Should().Be(0x2C2B2A2928272625UL);
            configure.ProofInstructionOffset.Should().Be(45);
            empty.ProofInstructionOffset.Should().Be(sbyte.MinValue);
            deposit.Amount.Should().Be(0x0807060504030201UL);
            deposit.Decimals.Should().Be(9);
            withdraw.Amount.Should().Be(deposit.Amount);
            withdraw.Decimals.Should().Be(9);
            withdraw.NewDecryptableAvailableBalance!.Value.ToArray().Should().Equal(withdrawData[11..47]);
            withdraw.EqualityProofInstructionOffset.Should().Be(46);
            withdraw.RangeProofInstructionOffset.Should().Be(47);
            transfer.NewDecryptableAvailableBalance!.Value.ToArray().Should().Equal(transferData[2..38]);
            transfer.AuditorCiphertextLow!.Value.ToArray().Should().Equal(transferData[38..102]);
            transfer.AuditorCiphertextHigh!.Value.ToArray().Should().Equal(transferData[102..166]);
            transfer.EqualityProofInstructionOffset.Should().Be(-91);
            transfer.CiphertextValidityProofInstructionOffset.Should().Be(-90);
            transfer.FeeSigmaProofInstructionOffset.Should().Be(-89);
            transfer.FeeCiphertextValidityProofInstructionOffset.Should().Be(-88);
            transfer.RangeProofInstructionOffset.Should().Be(-87);
            noFee.RangeProofInstructionOffset.Should().Be(-89);
            noFee.FeeSigmaProofInstructionOffset.Should().BeNull();
            apply.ExpectedPendingBalanceCreditCounter.Should().Be(deposit.Amount);
            apply.NewDecryptableAvailableBalance!.Value.ToArray().Should().Equal(applyData[10..]);
        }

        [Test]
        public void OptionalPodAndPointerKeys_UseAllZeroSentinelAndOwnTheirBytes()
        {
            // Arrange
            var data = new byte[67];
            data[0] = 27;
            data[34] = 1;
            var pointerData = ReferenceData(39, 0, 64);
            var pointerUpdate = ReferenceData(41, 1, 32);

            // Act
            var confidential = DecodeConfidential(data);
            var pointer = (TokenPointerInstructionData)Token2022Program.DecodeExtensionInstructionData(pointerData)!;
            var update = (TokenPointerInstructionData)Token2022Program.DecodeExtensionInstructionData(pointerUpdate)!;
            var snapshot = pointer.Payload.ToArray();
            Array.Fill(pointerData, (byte)0);

            // Assert
            confidential.Authority.Should().BeNull();
            confidential.AutoApproveNewAccounts.Should().BeTrue();
            confidential.AuditorElGamalPublicKey.Should().BeNull();
            pointer.Authority.Should().Be(new PublicKey(snapshot.AsSpan(0, 32)));
            pointer.Address.Should().Be(new PublicKey(snapshot.AsSpan(32, 32)));
            pointer.Payload.ToArray().Should().Equal(snapshot);
            update.Authority.Should().BeNull();
            update.Address.Should().Be(new PublicKey(pointerUpdate.AsSpan(2, 32)));
            ((TokenPointerInstructionData)Token2022Program.DecodeExtensionInstructionData([39, 1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0])!).Address.Should().BeNull();
        }

        [Test]
        public void ConfidentialFees_ExposeAuthorityCountsAndPodBalance()
        {
            // Arrange
            var initializeData = ReferenceData(37, 0, 64);
            var mintData = ReferenceData(37, 1, 37);
            var accountsData = ReferenceData(37, 2, 38);

            // Act
            var initialize = (TokenConfidentialTransferFeeInstructionData)Token2022Program.DecodeExtensionInstructionData(initializeData)!;
            var mint = (TokenConfidentialTransferFeeInstructionData)Token2022Program.DecodeExtensionInstructionData(mintData)!;
            var accounts = (TokenConfidentialTransferFeeInstructionData)Token2022Program.DecodeExtensionInstructionData(accountsData)!;

            // Assert
            initialize.Authority.Should().Be(new PublicKey(initializeData.AsSpan(2, 32)));
            initialize.WithdrawWithheldAuthorityElGamalPublicKey!.Value.ToArray().Should().Equal(initializeData[34..]);
            mint.ProofInstructionOffset.Should().Be(1);
            mint.TokenAccountCount.Should().BeNull();
            mint.NewDecryptableAvailableBalance!.Value.ToArray().Should().Equal(mintData[3..]);
            accounts.TokenAccountCount.Should().Be(1);
            accounts.ProofInstructionOffset.Should().Be(2);
            accounts.NewDecryptableAvailableBalance!.Value.ToArray().Should().Equal(accountsData[4..]);
        }

        [Test]
        public void ConfidentialMintAndBurn_AllPodLayoutsAreAccessible()
        {
            // Arrange
            var initializeData = ReferenceData(42, 0, 68);
            var rotateData = ReferenceData(42, 1, 33);
            var updateData = ReferenceData(42, 2, 36);
            var operationData = ReferenceData(42, 3, 167);

            // Act
            var initialize = DecodeMintBurn(initializeData);
            var rotate = DecodeMintBurn(rotateData);
            var update = DecodeMintBurn(updateData);
            var mint = DecodeMintBurn(operationData);
            var burn = DecodeMintBurn(ReferenceData(42, 4, 167));
            var permissioned = (TokenPermissionedBurnInstructionData)Token2022Program.DecodeExtensionInstructionData(ReferenceData(46, 3, 167))!;

            // Assert
            initialize.SupplyElGamalPublicKey!.Value.ToArray().Should().Equal(initializeData[2..34]);
            initialize.DecryptableSupply!.Value.ToArray().Should().Equal(initializeData[34..]);
            rotate.SupplyElGamalPublicKey!.Value.ToArray().Should().Equal(rotateData[2..34]);
            rotate.ProofInstructionOffset.Should().Be(33);
            update.DecryptableSupply!.Value.ToArray().Should().Equal(updateData[2..]);
            mint.DecryptableSupply!.Value.ToArray().Should().Equal(operationData[2..38]);
            foreach (var operation in new[] { mint.Operation!, burn.Operation!, permissioned.Operation! })
            {
                operation.DecryptableBalance.ToArray().Should().Equal(operationData[2..38]);
                operation.AuditorCiphertextLow.ToArray().Should().Equal(operationData[38..102]);
                operation.AuditorCiphertextHigh.ToArray().Should().Equal(operationData[102..166]);
                operation.EqualityProofInstructionOffset.Should().Be(-91);
                operation.CiphertextValidityProofInstructionOffset.Should().Be(-90);
                operation.RangeProofInstructionOffset.Should().Be(-89);
            }
        }

        [Test]
        public void ScalarFamilies_DecodeSignedRatesTimestampsAndRequiredAuthorities()
        {
            // Arrange
            var interestData = new byte[36];
            interestData[0] = 33;
            interestData[34] = 0;
            interestData[35] = 128;
            var scaledData = Convert.FromHexString("2B01000000000000F83FFFFFFFFFFFFFFFFF");
            var scaledInitialize = new byte[42];
            scaledInitialize[0] = 43;
            Convert.FromHexString("0000000000000040").CopyTo(scaledInitialize, 34);
            var pausableData = ReferenceData(44, 0, 32);
            var burnData = ReferenceData(46, 2, 9);
            var authorityData = ReferenceData(46, 0, 32);
            var rateAuthorityData = ReferenceData(33, 0, 34);

            // Act
            var interest = (TokenInterestBearingInstructionData)Token2022Program.DecodeExtensionInstructionData(interestData)!;
            var scaled = (TokenScaledUiAmountInstructionData)Token2022Program.DecodeExtensionInstructionData(scaledData)!;
            var initializedScaled = (TokenScaledUiAmountInstructionData)Token2022Program.DecodeExtensionInstructionData(scaledInitialize)!;
            var pausable = (TokenPausableInstructionData)Token2022Program.DecodeExtensionInstructionData(pausableData)!;
            var burn = (TokenPermissionedBurnInstructionData)Token2022Program.DecodeExtensionInstructionData(burnData)!;

            // Assert
            interest.RateAuthority.Should().BeNull();
            interest.Rate.Should().Be(short.MinValue);
            ((TokenInterestBearingInstructionData)Token2022Program.DecodeExtensionInstructionData(rateAuthorityData)!).RateAuthority.Should().Be(new PublicKey(rateAuthorityData.AsSpan(2, 32)));
            ((TokenInterestBearingInstructionData)Token2022Program.DecodeExtensionInstructionData([33, 1, 255, 127])!).Rate.Should().Be(short.MaxValue);
            initializedScaled.Authority.Should().BeNull();
            initializedScaled.Multiplier.Should().Be(2);
            initializedScaled.EffectiveTimestamp.Should().BeNull();
            scaled.Multiplier.Should().Be(1.5);
            scaled.EffectiveTimestamp.Should().Be(-1);
            pausable.Authority.Should().Be(new PublicKey(pausableData.AsSpan(2)));
            ((TokenPausableInstructionData)Token2022Program.DecodeExtensionInstructionData([44, 1])!).Authority.Should().BeNull();
            burn.Amount.Should().Be(0x0807060504030201UL);
            burn.Decimals.Should().Be(9);
            ((TokenPermissionedBurnInstructionData)Token2022Program.DecodeExtensionInstructionData(ReferenceData(46, 1, 8))!).Amount.Should().Be(burn.Amount);
            ((TokenPermissionedBurnInstructionData)Token2022Program.DecodeExtensionInstructionData(authorityData)!).Authority.Should().Be(new PublicKey(authorityData.AsSpan(2)));
            ((TokenDefaultAccountStateInstructionData)Token2022Program.DecodeExtensionInstructionData([28, 1, 2])!).State.Should().Be(DefaultTokenAccountState.Frozen);
            ((TokenToggleInstructionData)Token2022Program.DecodeExtensionInstructionData([30, 0])!).Enabled.Should().BeTrue();
            ((TokenToggleInstructionData)Token2022Program.DecodeExtensionInstructionData([34, 1])!).Enabled.Should().BeFalse();
        }

        [Test]
        public void MalformedFieldsAndUnknownTags_ReturnNullWithoutChangingRawClassification()
        {
            // Arrange
            var invalidBoolean = new byte[35];
            invalidBoolean[0] = 27;
            invalidBoolean[1] = 1;
            invalidBoolean[2] = 2;
            var invalidInitializeBoolean = ReferenceData(27, 0, 65);
            invalidInitializeBoolean[34] = 255;
            var invalidFirstOption = ReferenceData(26, 0, 12);
            invalidFirstOption[2] = 2;
            var invalidSecondOption = ReferenceData(26, 0, 12);
            invalidSecondOption[3] = 2;
            byte[][] malformed = [[], [26], [26, 0, 2], [26, 0, 1], [27, 255], [28, 0, 3], [30, 2], [33, 2], [34, 2], [36, 2], [37, 6], [39, 2], [40, 2], [41, 2], [42, 6], [43, 2], [44, 3], [46, 4], [3, 0], invalidBoolean, invalidInitializeBoolean, invalidFirstOption, invalidSecondOption];

            // Act & Assert
            foreach (var data in malformed)
                Token2022Program.DecodeExtensionInstructionData(data).Should().BeNull();
            TokenProgram.DecodeInstructionData([27, 255])!.ExtensionInstructionDiscriminator.Should().Be(255);
            TokenProgram.DecodeInstructionData([27, 255])!.ExtensionData.Should().BeNull();
            TokenProgram.DecodeInstructionData([27])!.ExtensionData.Should().BeNull();
        }

        [Test]
        public void BoundedHostileBytes_DoNotThrowOrRetainCallerStorage()
        {
            // Arrange
            var random = new Random(614405);

            // Act & Assert
            for (var i = 0; i < 2048; i++)
            {
                var bytes = new byte[random.Next(0, 512)];
                random.NextBytes(bytes);
                var decoded = Token2022Program.DecodeExtensionInstructionData(bytes);
                if (decoded is null)
                    continue;
                var snapshot = decoded.Payload.ToArray();
                Array.Clear(bytes);
                decoded.Payload.ToArray().Should().Equal(snapshot);
            }
        }

        private static byte[] ReferenceData(byte outer, byte inner, int length)
        {
            var data = new byte[length + 2];
            data[0] = outer;
            data[1] = inner;
            for (var i = 0; i < length; i++)
                data[i + 2] = checked((byte)(i + 1));
            if (outer == 26 && inner == 0)
            {
                data[2] = 0;
                data[3] = 0;
            }
            else if (outer == 27 && inner == 0)
                data[34] = 1;
            return data;
        }

        private static TokenConfidentialTransferInstructionData DecodeConfidential(byte[] data)
            => (TokenConfidentialTransferInstructionData)Token2022Program.DecodeExtensionInstructionData(data)!;

        private static TokenConfidentialMintBurnInstructionData DecodeMintBurn(byte[] data)
            => (TokenConfidentialMintBurnInstructionData)Token2022Program.DecodeExtensionInstructionData(data)!;
    }
}
