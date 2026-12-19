using System.Buffers.Binary;
using FluentAssertions;
using NUnit.Framework;
using SolSharp.Core.Constants;
using SolSharp.Core.Primitives;

namespace SolSharp.Programs.Tests;

public static class AssociatedTokenAccountExpandedTests
{
    private static PublicKey Key(byte value) => new([.. Enumerable.Repeat(value, PublicKey.Length)]);

    [TestFixture]
    public sealed class CreateWithArgs
    {
        [TestCase(AssociatedTokenAccountCreateMode.Always, true, false)]
        [TestCase(AssociatedTokenAccountCreateMode.Idempotent, false, false)]
        [TestCase(AssociatedTokenAccountCreateMode.Always, false, true)]
        [TestCase(AssociatedTokenAccountCreateMode.Idempotent, true, true)]
        public void MatchesUpstreamSevenByteLayoutAndAccountRoles(AssociatedTokenAccountCreateMode mode, bool rent, bool token2022)
        {
            // Arrange
            var program = token2022 ? Token2022Program.ProgramId : TokenProgram.ProgramId;
            // Independently captured with solana-pubkey 4.4.0 and solana-address 2.10.0.
            var address = PublicKey.Parse(token2022
                ? "DB2rSUqWCtYs8BwzuLqJZK1DfqQ22eeudg4LBS1X6Urh"
                : "BKbxqhBJfLZNgac5dEUesF1V5xRZSzxDkcpQBAy4c8sw");
            var bump = token2022 ? (byte)255 : (byte)254;

            // Act
            var instruction = AssociatedTokenAccount.CreateWithArgs(Key(1), Key(2), Key(3), mode, 0x04030201, rent, program);

            // Assert
            instruction.ProgramId.Should().Be(AssociatedTokenAccount.ProgramId);
            instruction.Data.Should().Equal(3, (byte)mode, bump, 1, 2, 3, 4);
            var expected = new List<AccountMeta>
            {
                AccountMeta.WritableSigner(Key(1)),
                AccountMeta.Writable(address),
                AccountMeta.Readonly(Key(2)),
                AccountMeta.Readonly(Key(3)),
                AccountMeta.Readonly(SystemProgram.ProgramId),
                AccountMeta.Readonly(program)
            };
            if (rent)
                expected.Add(AccountMeta.Readonly(PublicKey.Parse(Sysvars.Rent)));
            instruction.Accounts.Should().Equal(expected);
            AssociatedTokenAccount.DecodeInstructionData(instruction.Data).Should().Be("CreateWithArgs");
        }

        [Test]
        public void DefaultsMatchUpstreamCreateArgsNew()
        {
            // Act
            var instruction = AssociatedTokenAccount.CreateWithArgs(Key(1), Key(2), Key(3), AssociatedTokenAccountCreateMode.Always);

            // Assert
            instruction.Data.AsSpan(3).ToArray().Should().Equal(0, 0, 0, 0);
            instruction.Accounts.Should().HaveCount(7);
            instruction.Accounts[1].PublicKey.Should().Be(PublicKey.Parse("BKbxqhBJfLZNgac5dEUesF1V5xRZSzxDkcpQBAy4c8sw"));
            instruction.Accounts[5].PublicKey.Should().Be(TokenProgram.ProgramId);
            instruction.Accounts[6].PublicKey.Should().Be(PublicKey.Parse(Sysvars.Rent));
        }

        [TestCase(1U)]
        [TestCase(165U)]
        [TestCase(169U)]
        [TestCase(355U)]
        public void AlwaysModeRejectsImpossibleToken2022Allocation(uint accountLength)
        {
            // Act
            Action act = () => AssociatedTokenAccount.CreateWithArgs(
                Key(1), Key(2), Key(3), AssociatedTokenAccountCreateMode.Always, accountLength, tokenProgram: Token2022Program.ProgramId);

            // Assert
            act.Should().Throw<ArgumentOutOfRangeException>().WithParameterName(nameof(accountLength));
        }

        [TestCase(0U)]
        [TestCase(170U)]
        [TestCase(171U)]
        [TestCase(354U)]
        [TestCase(356U)]
        public void AlwaysModePreservesNoHintAndPotentiallyValidToken2022Allocations(uint accountLength)
        {
            // Act
            var instruction = AssociatedTokenAccount.CreateWithArgs(
                Key(1), Key(2), Key(3), AssociatedTokenAccountCreateMode.Always, accountLength, tokenProgram: Token2022Program.ProgramId);

            // Assert
            BinaryPrimitives.ReadUInt32LittleEndian(instruction.Data.AsSpan(3)).Should().Be(accountLength);
        }

        [TestCase(1U)]
        [TestCase(169U)]
        [TestCase(355U)]
        [TestCase(uint.MaxValue)]
        public void IdempotentModePreservesHintsIgnoredByExistingToken2022Accounts(uint accountLength)
        {
            // Upstream account_len.rs verifies existing idempotent ATAs ignore even 1 and u32::MAX.
            // Act
            var instruction = AssociatedTokenAccount.CreateWithArgs(
                Key(1), Key(2), Key(3), AssociatedTokenAccountCreateMode.Idempotent, accountLength, tokenProgram: Token2022Program.ProgramId);

            // Assert
            BinaryPrimitives.ReadUInt32LittleEndian(instruction.Data.AsSpan(3)).Should().Be(accountLength);
        }

        [TestCase(AssociatedTokenAccountCreateMode.Always, 1U)]
        [TestCase(AssociatedTokenAccountCreateMode.Always, 355U)]
        [TestCase(AssociatedTokenAccountCreateMode.Always, uint.MaxValue)]
        [TestCase(AssociatedTokenAccountCreateMode.Idempotent, 1U)]
        [TestCase(AssociatedTokenAccountCreateMode.Idempotent, 355U)]
        [TestCase(AssociatedTokenAccountCreateMode.Idempotent, uint.MaxValue)]
        public void ClassicTokenPreservesIgnoredHint(AssociatedTokenAccountCreateMode mode, uint accountLength)
        {
            // Act
            var instruction = AssociatedTokenAccount.CreateWithArgs(Key(1), Key(2), Key(3), mode, accountLength);

            // Assert
            BinaryPrimitives.ReadUInt32LittleEndian(instruction.Data.AsSpan(3)).Should().Be(accountLength);
        }

        [Test]
        public void InvalidModeIsRejected()
        {
            // Act
            Action act = static () => AssociatedTokenAccount.CreateWithArgs(Key(1), Key(2), Key(3), (AssociatedTokenAccountCreateMode)2);

            // Assert
            act.Should().Throw<ArgumentOutOfRangeException>().WithParameterName("mode");
        }
    }

    [TestFixture]
    public sealed class RecoverNestedWithTokenPrograms
    {
        [TestCase(false)]
        [TestCase(true)]
        public void DerivesEachAccountUsingItsOwnMintProgram(bool reverse)
        {
            // Arrange
            var ownerProgram = reverse ? Token2022Program.ProgramId : TokenProgram.ProgramId;
            var nestedProgram = reverse ? TokenProgram.ProgramId : Token2022Program.ProgramId;
            // Independently captured with solana-pubkey 4.4.0 and solana-address 2.10.0.
            var owner = PublicKey.Parse(reverse
                ? "DyaUQ3JTcmWApDibKtBvxLBhUPjvA4KEM99t45qz3bfh"
                : "CsYkfSfTUTWwnoeRkGchtai5kkYz2SC33kKJwA99wVr3");
            var nested = PublicKey.Parse(reverse
                ? "C17Km64CRmmwz9twXebRfsifthMaoAgv6WkFQ8sfJAWg"
                : "G8YH12NNNmzbjgkcGRqLmND6zEu6R2ps7mqk47y5C7sR");
            var destination = PublicKey.Parse(reverse
                ? "HwD4QpS4bsutLbWZWhbmFUZfkXC5Au1DbkzYEzjDgps8"
                : "2FmyddzbW9FLZhBEdPGFddmUMp6XJjQctmyb95hWhqVe");

            // Act
            var instruction = AssociatedTokenAccount.RecoverNestedWithTokenPrograms(Key(1), Key(2), Key(3), ownerProgram, nestedProgram);

            // Assert
            instruction.Data.Should().Equal(2);
            instruction.Accounts.Should().Equal(
                AccountMeta.Writable(nested),
                AccountMeta.Readonly(Key(3)),
                AccountMeta.Writable(destination),
                AccountMeta.Readonly(owner),
                AccountMeta.Readonly(Key(2)),
                AccountMeta.WritableSigner(Key(1)),
                AccountMeta.Readonly(ownerProgram),
                AccountMeta.Readonly(nestedProgram));
        }

        [Test]
        public void EqualProgramsPreserveOriginalSevenAccounts()
        {
            // Act
            var instruction = AssociatedTokenAccount.RecoverNestedWithTokenPrograms(
                Key(1), Key(2), Key(3), TokenProgram.ProgramId, TokenProgram.ProgramId);

            // Assert
            instruction.Should().BeEquivalentTo(AssociatedTokenAccount.RecoverNested(Key(1), Key(2), Key(3)));
        }
    }

    [TestFixture]
    public sealed class RecoverNestedWithSigners
    {
        [Test]
        public void MultisigIncludesRepeatedProgramBeforeSigners()
        {
            // Act
            var instruction = AssociatedTokenAccount.RecoverNestedWithSigners(Key(1), Key(2), Key(3), [Key(4), Key(5)]);

            // Assert
            instruction.Accounts.Should().HaveCount(10);
            instruction.Accounts[5].Should().Be(AccountMeta.Writable(Key(1)));
            instruction.Accounts[6].Should().Be(AccountMeta.Readonly(TokenProgram.ProgramId));
            instruction.Accounts[7].Should().Be(AccountMeta.Readonly(TokenProgram.ProgramId));
            instruction.Accounts.Skip(8).Should().Equal(AccountMeta.ReadonlySigner(Key(4)), AccountMeta.ReadonlySigner(Key(5)));
        }

        [Test]
        public void EmptySignerListPreservesLegacyWalletSignature()
        {
            // Act
            var instruction = AssociatedTokenAccount.RecoverNestedWithSigners(Key(1), Key(2), Key(3), []);

            // Assert
            instruction.Should().BeEquivalentTo(AssociatedTokenAccount.RecoverNested(Key(1), Key(2), Key(3)));
        }

        [Test]
        public void MaximumSignerCountUsesBoundedIndexesInOrder()
        {
            // Arrange
            var signers = new IndexedSignerList(11);

            // Act
            var instruction = AssociatedTokenAccount.RecoverNestedWithSigners(Key(1), Key(2), Key(3), signers);

            // Assert
            signers.CountReads.Should().Be(1);
            instruction.Accounts.Skip(8).Should().Equal(
                Enumerable.Range(0, 11).Select(static index => AccountMeta.ReadonlySigner(Key((byte)(index + 10)))));
        }

        [TestCase(12)]
        [TestCase(int.MaxValue)]
        public void OversizedSignerListIsRejectedBeforeIndexing(int count)
        {
            // Arrange
            var signers = new IndexedSignerList(count);

            // Act
            Action act = () => AssociatedTokenAccount.RecoverNestedWithSigners(Key(1), Key(2), Key(3), signers);

            // Assert
            act.Should().Throw<ArgumentException>().WithParameterName("signers");
            signers.CountReads.Should().Be(1);
            signers.IndexReads.Should().Be(0);
        }

        [Test]
        public void NullSignersAreRejected()
        {
            // Act
            Action act = static () => AssociatedTokenAccount.RecoverNestedWithSigners(Key(1), Key(2), Key(3), null!);

            // Assert
            act.Should().Throw<ArgumentNullException>().WithParameterName("signers");
        }
    }

    [TestFixture]
    public sealed class RecoverNestedWithTokenProgramsAndSigners
    {
        [Test]
        public void MixedProgramMultisigPreservesSignerOrder()
        {
            // Act
            var instruction = AssociatedTokenAccount.RecoverNestedWithTokenProgramsAndSigners(
                Key(1), Key(2), Key(3), TokenProgram.ProgramId, Token2022Program.ProgramId, [Key(5), Key(4)]);

            // Assert
            instruction.Accounts[5].Should().Be(AccountMeta.Writable(Key(1)));
            instruction.Accounts[7].Should().Be(AccountMeta.Readonly(Token2022Program.ProgramId));
            instruction.Accounts.Skip(8).Should().Equal(AccountMeta.ReadonlySigner(Key(5)), AccountMeta.ReadonlySigner(Key(4)));
        }

        [Test]
        public void MaximumSignerCountPreservesMixedProgramAndSignerOrder()
        {
            // Arrange
            var signers = new IndexedSignerList(11);

            // Act
            var instruction = AssociatedTokenAccount.RecoverNestedWithTokenProgramsAndSigners(
                Key(1), Key(2), Key(3), TokenProgram.ProgramId, Token2022Program.ProgramId, signers);

            // Assert
            signers.CountReads.Should().Be(1);
            instruction.Accounts[7].Should().Be(AccountMeta.Readonly(Token2022Program.ProgramId));
            instruction.Accounts.Skip(8).Should().Equal(
                Enumerable.Range(0, 11).Select(static index => AccountMeta.ReadonlySigner(Key((byte)(index + 10)))));
        }

        [Test]
        public void OversizedSignerListIsRejectedBeforeIndexing()
        {
            // Arrange
            var signers = new IndexedSignerList(12);

            // Act
            Action act = () => AssociatedTokenAccount.RecoverNestedWithTokenProgramsAndSigners(
                Key(1), Key(2), Key(3), TokenProgram.ProgramId, Token2022Program.ProgramId, signers);

            // Assert
            act.Should().Throw<ArgumentException>().WithParameterName("signers");
            signers.IndexReads.Should().Be(0);
        }

        [Test]
        public void NullSignersAreRejected()
        {
            // Act
            Action act = static () => AssociatedTokenAccount.RecoverNestedWithTokenProgramsAndSigners(
                Key(1), Key(2), Key(3), TokenProgram.ProgramId, Token2022Program.ProgramId, null!);

            // Assert
            act.Should().Throw<ArgumentNullException>().WithParameterName("signers");
        }
    }

    [TestFixture]
    public sealed class DecodeInstructionData
    {
        [TestCase(new byte[] { 3, 0, 255, 0, 0, 0, 0 })]
        [TestCase(new byte[] { 3, 1, 0, 255, 255, 255, 255 })]
        public void ValidModesAndHintsAreRecognized(byte[] data)
            => AssociatedTokenAccount.DecodeInstructionData(data).Should().Be("CreateWithArgs");

        [TestCase(new byte[] { 3 })]
        [TestCase(new byte[] { 3, 0, 255, 0, 0, 0 })]
        [TestCase(new byte[] { 3, 0, 255, 0, 0, 0, 0, 0 })]
        [TestCase(new byte[] { 3, 2, 255, 0, 0, 0, 0 })]
        [TestCase(new byte[] { 0, 0, 0, 0, 0, 0, 0 })]
        public void InvalidTagModeOrLengthIsNotRecognized(byte[] data)
            => AssociatedTokenAccount.DecodeInstructionData(data).Should().BeNull();
    }

    private sealed class IndexedSignerList(int count) : IReadOnlyList<PublicKey>
    {
        public int CountReads { get; private set; }

        public int IndexReads { get; private set; }

        public int Count
        {
            get
            {
                CountReads++;
                return CountReads == 1 ? count : int.MaxValue;
            }
        }

        public PublicKey this[int index]
        {
            get
            {
                IndexReads++;
                return Key((byte)(index + 10));
            }
        }

        public IEnumerator<PublicKey> GetEnumerator() => throw new InvalidOperationException("The signer list must use bounded indexing.");

        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
