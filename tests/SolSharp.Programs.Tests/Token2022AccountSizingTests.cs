using System.Buffers.Binary;
using FluentAssertions;
using NUnit.Framework;

namespace SolSharp.Programs.Tests;

public static class Token2022AccountSizingTests
{
    [TestFixture]
    public sealed class GetExtensionDataLength
    {
        // Sizes transcribed from token-2022 23050008 repr(C) POD structs and extension/mod.rs.
        [TestCase(0, 0)]
        [TestCase(1, 108)]
        [TestCase(2, 8)]
        [TestCase(3, 32)]
        [TestCase(4, 65)]
        [TestCase(5, 295)]
        [TestCase(6, 1)]
        [TestCase(7, 0)]
        [TestCase(8, 1)]
        [TestCase(9, 0)]
        [TestCase(10, 52)]
        [TestCase(11, 1)]
        [TestCase(12, 32)]
        [TestCase(13, 0)]
        [TestCase(14, 64)]
        [TestCase(15, 1)]
        [TestCase(16, 129)]
        [TestCase(17, 64)]
        [TestCase(18, 64)]
        [TestCase(20, 64)]
        [TestCase(21, 80)]
        [TestCase(22, 64)]
        [TestCase(23, 72)]
        [TestCase(24, 196)]
        [TestCase(25, 56)]
        [TestCase(26, 33)]
        [TestCase(27, 0)]
        [TestCase(28, 32)]
        public void ReferencePodSizes_MatchUpstream(int type, int expected)
            => Token2022Program.GetExtensionDataLength((Token2022ExtensionType)type).Should().Be(expected);

        [Test]
        public void VariableLengthAndUnknownTypes_AreRejected()
        {
            // Act & Assert
            var variable = static () => Token2022Program.GetExtensionDataLength(Token2022ExtensionType.TokenMetadata);
            var unknown = static () => Token2022Program.GetExtensionDataLength((Token2022ExtensionType)29);
            variable.Should().Throw<ArgumentException>();
            unknown.Should().Throw<ArgumentOutOfRangeException>();
        }
    }

    [TestFixture]
    public sealed class CalculateMintSize
    {
        [Test]
        public void BaseExtendedAndDuplicateAllocations_MatchReferenceLengths()
        {
            // Act & Assert
            Token2022Program.CalculateMintSize([]).Should().Be(82);
            Token2022Program.CalculateMintSize([Token2022ExtensionType.TransferFeeConfig]).Should().Be(278);
            Token2022Program.CalculateMintSize([Token2022ExtensionType.MetadataPointer, Token2022ExtensionType.MetadataPointer]).Should().Be(234);
            Token2022Program.CalculateMintSize([Token2022ExtensionType.ConfidentialMintBurn]).Should().Be(366);
        }

        [Test]
        public void MultisigLengthCollision_IsPaddedByTwoBytes()
        {
            // Arrange
            Token2022ExtensionType[] types = [Token2022ExtensionType.ConfidentialTransferFeeConfig, Token2022ExtensionType.InterestBearingConfig];

            // Act & Assert
            Token2022Program.CalculateMintSize(types).Should().Be(357);
        }

        [Test]
        public void WrongAccountTypeVariableLengthAndNullInputs_AreRejected()
        {
            // Act & Assert
            var accountType = static () => Token2022Program.CalculateMintSize([Token2022ExtensionType.ImmutableOwner]);
            var uninitialized = static () => Token2022Program.CalculateMintSize([Token2022ExtensionType.Uninitialized]);
            var variable = static () => Token2022Program.CalculateMintSize([Token2022ExtensionType.TokenMetadata]);
            var unknown = static () => Token2022Program.CalculateMintSize([(Token2022ExtensionType)ushort.MaxValue]);
            var nullList = static () => Token2022Program.CalculateMintSize(null!);
            accountType.Should().Throw<ArgumentException>();
            uninitialized.Should().Throw<ArgumentException>();
            variable.Should().Throw<ArgumentException>();
            unknown.Should().Throw<ArgumentOutOfRangeException>();
            nullList.Should().Throw<ArgumentNullException>();
        }
    }

    [TestFixture]
    public sealed class CalculateTokenAccountSize
    {
        [Test]
        public void StandaloneExtensions_MatchReferenceLengths()
        {
            // Act & Assert
            Token2022Program.CalculateTokenAccountSize([]).Should().Be(165);
            Token2022Program.CalculateTokenAccountSize([Token2022ExtensionType.ImmutableOwner]).Should().Be(170);
            Token2022Program.CalculateTokenAccountSize([Token2022ExtensionType.ImmutableOwner, Token2022ExtensionType.MemoTransfer, Token2022ExtensionType.CpiGuard]).Should().Be(180);
            Token2022Program.CalculateTokenAccountSize([Token2022ExtensionType.ConfidentialTransferAccount, Token2022ExtensionType.ConfidentialTransferFeeAmount]).Should().Be(533);
        }

        [Test]
        public void MintDataSizing_MatchesUpstreamAccountLenReferenceVectors()
        {
            // Arrange
            var classic = Mint();
            var fee = MintWithExtensions((Token2022ExtensionType.TransferFeeConfig, 0));
            var nonTransferable = MintWithExtensions((Token2022ExtensionType.NonTransferable, 0));
            var allRequired = MintWithExtensions(
                (Token2022ExtensionType.TransferFeeConfig, 108),
                (Token2022ExtensionType.NonTransferable, 0),
                (Token2022ExtensionType.TransferHook, 64),
                (Token2022ExtensionType.Pausable, 33));

            // Act & Assert
            Token2022Program.CalculateTokenAccountSize(classic).Should().Be(165);
            Token2022Program.CalculateTokenAccountSize(fee).Should().Be(178);
            Token2022Program.CalculateTokenAccountSize(nonTransferable).Should().Be(174);
            Token2022Program.CalculateTokenAccountSize(
                nonTransferable,
                [Token2022ExtensionType.ImmutableOwner, Token2022ExtensionType.NonTransferableAccount, Token2022ExtensionType.ImmutableOwner]).Should().Be(174);
            Token2022Program.CalculateTokenAccountSize(
                classic,
                [Token2022ExtensionType.ImmutableOwner, Token2022ExtensionType.MemoTransfer, Token2022ExtensionType.CpiGuard]).Should().Be(180);
            Token2022Program.CalculateTokenAccountSize(allRequired, [Token2022ExtensionType.TransferFeeAmount]).Should().Be(195);
        }

        [Test]
        public void TypeOnlyTlvWalk_AcceptsUpstreamEdgeCasesAndVariableMintMetadata()
        {
            // Arrange
            var duplicate = MintWithExtensions((Token2022ExtensionType.NonTransferable, 0), (Token2022ExtensionType.NonTransferable, 0));
            var wrongValueLength = MintWithExtensions((Token2022ExtensionType.TransferFeeConfig, 5));
            var accountTypeInMint = MintWithExtensions((Token2022ExtensionType.ImmutableOwner, 0));
            var variableMetadata = MintWithExtensions((Token2022ExtensionType.TokenMetadata, 9));
            var terminalGarbage = new List<byte>(MintWithExtensions((Token2022ExtensionType.TransferFeeConfig, 0))) { 0, 0, 255, 255, 255 };
            var finalAllocationByte = new List<byte>(MintWithExtensions((Token2022ExtensionType.TransferFeeConfig, 0))) { 255 };

            // Act & Assert
            Token2022Program.CalculateTokenAccountSize(duplicate).Should().Be(174);
            Token2022Program.CalculateTokenAccountSize(wrongValueLength).Should().Be(178);
            Token2022Program.CalculateTokenAccountSize(accountTypeInMint).Should().Be(165);
            Token2022Program.CalculateTokenAccountSize(variableMetadata).Should().Be(165);
            Token2022Program.CalculateTokenAccountSize(terminalGarbage.ToArray()).Should().Be(178);
            Token2022Program.CalculateTokenAccountSize(finalAllocationByte.ToArray()).Should().Be(178);
        }

        [Test]
        public void AllOptionalMintExtensions_OnlyTheFourRequiredMappingsContribute()
        {
            // Arrange
            var required = new HashSet<Token2022ExtensionType>
            {
                Token2022ExtensionType.TransferFeeConfig,
                Token2022ExtensionType.NonTransferable,
                Token2022ExtensionType.TransferHook,
                Token2022ExtensionType.Pausable
            };

            // Act & Assert
            foreach (var type in Enum.GetValues<Token2022ExtensionType>())
            {
                if (!required.Contains(type) && type != Token2022ExtensionType.Uninitialized)
                    Token2022Program.CalculateTokenAccountSize(MintWithExtensions((type, 0))).Should().Be(165, $"{type} does not require an account extension");
            }
        }

        [Test]
        public void MalformedMintEnvelopeAndTlvLengths_AreRejected()
        {
            // Arrange
            var uninitialized = new byte[82];
            var padding = MintWithExtensions();
            padding[82] = 1;
            var accountType = MintWithExtensions();
            accountType[165] = 2;
            var reserved = new byte[355];
            Mint().CopyTo(reserved, 0);
            var intermediate = new byte[165];
            Mint().CopyTo(intermediate, 0);
            var unknown = new List<byte>(MintWithExtensions()) { 255, 255, 0, 0 };
            var header = new List<byte>(MintWithExtensions()) { 1, 0, 0 };
            var overflow = new List<byte>(MintWithExtensions()) { 1, 0, 255, 255 };
            byte[][] invalid = [[], new byte[81], uninitialized, padding, accountType, reserved, intermediate, [.. unknown], [.. header], [.. overflow]];

            // Act & Assert
            foreach (var data in invalid)
            {
                var act = () => Token2022Program.CalculateTokenAccountSize(data);
                act.Should().Throw<ArgumentException>();
            }
        }

        [Test]
        public void WrongRequestedExtensionTypesAndNullFixedList_AreRejected()
        {
            // Act & Assert
            var mintType = static () => Token2022Program.CalculateTokenAccountSize(Mint(), [Token2022ExtensionType.TransferFeeConfig]);
            var uninitialized = static () => Token2022Program.CalculateTokenAccountSize(Mint(), [Token2022ExtensionType.Uninitialized]);
            var unknown = static () => Token2022Program.CalculateTokenAccountSize(Mint(), [(Token2022ExtensionType)ushort.MaxValue]);
            var wrongFixed = static () => Token2022Program.CalculateTokenAccountSize([Token2022ExtensionType.MintCloseAuthority]);
            var nullList = static () => Token2022Program.CalculateTokenAccountSize(extensionTypes: null!);
            mintType.Should().Throw<ArgumentException>();
            uninitialized.Should().Throw<ArgumentException>();
            unknown.Should().Throw<ArgumentOutOfRangeException>();
            wrongFixed.Should().Throw<ArgumentException>();
            nullList.Should().Throw<ArgumentNullException>();
        }

        [Test]
        public void PodMintInitializationAndAuthorities_MatchUpstreamTypeOnlyValidation()
        {
            // Arrange
            var data = Mint();
            data[0] = 255;
            data[45] = 2;
            data[46] = 255;

            // Act & Assert
            Token2022Program.CalculateTokenAccountSize(data).Should().Be(165);
        }

        private static byte[] Mint()
        {
            var data = new byte[82];
            data[45] = 1;
            return data;
        }

        private static byte[] MintWithExtensions(params (Token2022ExtensionType Type, ushort Length)[] entries)
        {
            List<byte> bytes = [.. Mint()];
            bytes.AddRange(new byte[83]);
            bytes.Add(1);
            foreach (var (type, length) in entries)
            {
                var header = new byte[4];
                BinaryPrimitives.WriteUInt16LittleEndian(header, (ushort)type);
                BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(2), length);
                bytes.AddRange(header);
                bytes.AddRange(new byte[length]);
            }

            return [.. bytes];
        }
    }
}
