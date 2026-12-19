using System.Buffers.Binary;
using FluentAssertions;
using NUnit.Framework;
using SolSharp.Core.Constants;
using SolSharp.Core.Primitives;
using SolSharp.Wallet;
using LegacyMessage = SolSharp.Programs.Message;

namespace SolSharp.Programs.Tests;

public static class V1AdmissionTests
{
    private static PublicKey Key(int index)
    {
        Span<byte> bytes = stackalloc byte[PublicKey.Length];
        bytes.Clear();
        BinaryPrimitives.WriteInt32BigEndian(bytes, index);
        return new(bytes);
    }

    private static byte[] Golden(string name)
    {
        using var stream = typeof(V1AdmissionTests).Assembly.GetManifestResourceStream(
            $"SolSharp.Programs.Tests.Fixtures.V1.{name}.hex")!;
        using var reader = new StreamReader(stream);
        return Convert.FromHexString(reader.ReadToEnd().Trim());
    }

    private static Instruction ManyAccounts(int count, int dataLength = 0)
        => new()
        {
            ProgramId = Key(count - 1),
            Accounts = [.. Enumerable.Range(1, count - 2).Select(static index => AccountMeta.Readonly(Key(index)))],
            Data = new byte[dataLength]
        };

    private static MessageV1 Message(int accounts, int dataLength = 0)
        => MessageV1.Compile(Key(0), default(Hash), [ManyAccounts(accounts, dataLength)]);

    [TestFixture]
    public sealed class LoaderCanonicalBytes
    {
        [Test]
        public void DeployUpgradeClose_MatchIndependentRustWincodeVectors()
        {
            // Act & Assert
            UpgradeableBpfLoaderProgram.DeployInstruction(Key(1), Key(2), Key(3), Key(4), 42).Data
                .Should().Equal(Golden("loader-deploy"));
            UpgradeableBpfLoaderProgram.Upgrade(Key(1), Key(2), Key(3), Key(4)).Data
                .Should().Equal(Golden("loader-upgrade"));
            UpgradeableBpfLoaderProgram.Close(Key(1), Key(2), Key(3), Key(4)).Data
                .Should().Equal(Golden("loader-close"));
        }
    }

    [TestFixture]
    public sealed class AccountLockLimit
    {
        [TestCase(false, false, 64)]
        [TestCase(false, true, 64)]
        [TestCase(true, false, 96)]
        [TestCase(true, true, 128)]
        public void FeatureGates_SelectAgaveLimit(bool active96, bool active128, int limit)
        {
            // Arrange
            var options = new TransactionAdmissionOptionsV1
            {
                AccountLockLimit96Active = active96,
                AccountLockLimit128Active = active128
            };

            // Act & Assert
            options.AccountLockLimit.Should().Be(limit);
        }

        [Test]
        public void FeatureAddresses_MatchPinnedAgave()
        {
            // Act & Assert
            PublicKey.Parse(SolanaFeatureIds.IncreaseTransactionV1AccountLockLimit96).ToString()
                .Should().Be("28mfE1G1NQXsPZCEFSUe2YdX35v3ZVSKvqZBKQfq7HFp");
            PublicKey.Parse(SolanaFeatureIds.IncreaseTransactionV1AccountLockLimit128).ToString()
                .Should().Be("CqijsG1WUeeLRtFNE89UdY7Z1cnhJ4WLgrSS4knP4xSY");
        }
    }

    [TestFixture]
    public sealed class Compile
    {
        [TestCase(64)]
        [TestCase(65)]
        [TestCase(96)]
        [TestCase(97)]
        [TestCase(128)]
        [TestCase(129)]
        [TestCase(255)]
        public void WireAccountCount_MatchesIndependentRustGoldenVectors(int accounts)
        {
            // Arrange
            var expected = Golden($"v1-{accounts}");

            // Act
            var message = Message(accounts);
            var bytes = message.Serialize();
            var decoded = MessageV1.Deserialize(expected);

            // Assert
            bytes.Should().Equal(expected);
            message.AccountKeys.Should().HaveCount(accounts);
            bytes[41].Should().Be((byte)accounts);
            decoded.AccountKeys.Should().Equal(message.AccountKeys);
            decoded.Serialize().Should().Equal(bytes);
            byte[] expectedTransaction = [.. expected, .. new byte[Transaction.SignatureLength]];
            Transaction.Deserialize(expectedTransaction).Serialize().Should().Equal(expectedTransaction);
        }

        [Test]
        public void TwoHundredFiftySixUniqueKeys_RejectsBeforeCountWraps()
        {
            // Act
            Action act = static () => Message(256);

            // Assert
            act.Should().Throw<ArgumentException>().WithMessage("*at most 255 accounts*");
        }
    }

    [TestFixture]
    public sealed class GetSerializedLength
    {
        [Test]
        public void MutatedOversizedKeyList_RejectsBeforeAllocatingWireBuffer()
        {
            // Arrange
            var message = Message(255);
            ((List<PublicKey>)message.AccountKeys).Add(Key(255));

            // Act
            Action length = () => message.GetSerializedLength();
            Action serialize = () => message.Serialize();
            Action transaction = () => Transaction.Create(message).Serialize();

            // Assert
            length.Should().Throw<FormatException>().WithMessage("*at most 255 account addresses*");
            serialize.Should().Throw<FormatException>().WithMessage("*at most 255 account addresses*");
            transaction.Should().Throw<FormatException>().WithMessage("*at most 255 account addresses*");
        }
    }

    [TestFixture]
    public sealed class ValidateForSubmission
    {
        [TestCase(64, false, false, true)]
        [TestCase(65, false, false, false)]
        [TestCase(65, false, true, false)]
        [TestCase(65, true, false, true)]
        [TestCase(96, true, false, true)]
        [TestCase(97, true, false, false)]
        [TestCase(97, true, true, true)]
        public void AccountBoundaries_UseExplicitFeatureSettings(int accounts, bool active96, bool active128, bool accepted)
        {
            // Arrange
            var message = Message(accounts);
            var options = new TransactionAdmissionOptionsV1
            {
                AccountLockLimit96Active = active96,
                AccountLockLimit128Active = active128
            };

            // Act
            var act = () => message.ValidateForSubmission(options);

            // Assert
            if (accepted)
                act.Should().NotThrow();
            else
                act.Should().Throw<FormatException>().WithMessage("*account-lock limit*");
        }

        [TestCase(128, "*at most 4096 bytes*")]
        [TestCase(129, "*account-lock limit*")]
        public void Development128Gate_StillAppliesTransactionSize(int accounts, string error)
        {
            // Arrange
            var message = Message(accounts);
            var options = new TransactionAdmissionOptionsV1 { AccountLockLimit96Active = true, AccountLockLimit128Active = true };

            // Act
            var act = () => message.ValidateForSubmission(options);

            // Assert
            act.Should().Throw<FormatException>().WithMessage(error);
        }

        [TestCase(3_922, 4096, true)]
        [TestCase(3_923, 4097, false)]
        public void WireSizeBoundary_IncludesAllSignatureSlots(int dataLength, int size, bool accepted)
        {
            // Arrange
            var message = Message(2, dataLength);
            Transaction.Create(message).GetSerializedLength().Should().Be(size);

            // Act
            var act = () => message.ValidateForSubmission(new());

            // Assert
            if (accepted)
                act.Should().NotThrow();
            else
                act.Should().Throw<FormatException>().WithMessage("*at most 4096 bytes*");
        }

        [Test]
        public void NullOptions_Throws()
        {
            // Arrange
            var message = Message(2);

            // Act
            var act = () => message.ValidateForSubmission(null!);

            // Assert
            act.Should().Throw<ArgumentNullException>().WithParameterName("options");
        }

        [Test]
        public void MutatedInstruction_RetainsStrictValidation()
        {
            // Arrange
            var message = Message(2);
            ((CompiledInstruction[])message.Instructions)[0] = new()
            {
                ProgramIdIndex = 0,
                AccountIndexes = [],
                Data = []
            };

            // Act
            var act = () => message.ValidateForSubmission(new());

            // Assert
            act.Should().Throw<FormatException>().WithMessage("*non-payer inline account*");
        }
    }

    [TestFixture]
    public sealed class ValidateV1ForSubmission
    {
        [TestCase(64, true)]
        [TestCase(65, false)]
        public void UnsignedTransaction_ValidatesCurrentMessage(int count, bool accepted)
        {
            // Arrange
            var transaction = Transaction.Create(Message(count));

            // Act
            var act = () => transaction.ValidateV1ForSubmission(new());

            // Assert
            if (accepted)
                act.Should().NotThrow();
            else
                act.Should().Throw<FormatException>();
        }

        [Test]
        public void DeserializedTransaction_ValidatesCapturedBytesDespiteMutation()
        {
            // Arrange
            var transaction = Transaction.Deserialize(Transaction.Create(Message(65)).Serialize());
            var keys = (List<PublicKey>)transaction.Message.AccountKeys;
            keys.Clear();

            // Act
            var act = () => transaction.ValidateV1ForSubmission(new() { AccountLockLimit96Active = true });

            // Assert
            act.Should().NotThrow();
        }

        [Test]
        public void DeserializedOversizedTransaction_RejectsCapturedSize()
        {
            // Arrange
            var transaction = Transaction.Deserialize(Transaction.Create(Message(2, 3_923)).Serialize());

            // Act
            var act = () => transaction.ValidateV1ForSubmission(new());

            // Assert
            act.Should().Throw<FormatException>().WithMessage("*4097*");
        }

        [Test]
        public void LegacyTransaction_Throws()
        {
            // Arrange
            var message = LegacyMessage.Compile(Key(0), default(Hash), [ManyAccounts(2)]);
            var transaction = Transaction.Create(message);

            // Act
            var act = () => transaction.ValidateV1ForSubmission(new());

            // Assert
            act.Should().Throw<InvalidOperationException>();
        }

        [Test]
        public void NullOptions_Throws()
        {
            // Arrange
            var transaction = Transaction.Create(Message(2));

            // Act
            var act = () => transaction.ValidateV1ForSubmission(null!);

            // Assert
            act.Should().Throw<ArgumentNullException>().WithParameterName("options");
        }
    }

    [TestFixture]
    public sealed class SetV1AdmissionOptions
    {
        [Test]
        public void NullOptions_Throws()
        {
            // Arrange
            var builder = new TransactionBuilder();

            // Act
            Action act = () => builder.SetV1AdmissionOptions(null!);

            // Assert
            act.Should().Throw<ArgumentNullException>().WithParameterName("options");
        }

        [Test]
        public void ReturnsBuilder_AndRejectsBeforeSigning()
        {
            // Arrange
            var signer = new TrackingSigner(Key(0));
            var builder = new TransactionBuilder().SetRecentBlockhash(default(Hash)).AddInstruction(ManyAccounts(65));

            // Act
            var returned = builder.SetV1AdmissionOptions(new());
            Action act = () => builder.BuildV1(signer);

            // Assert
            returned.Should().BeSameAs(builder);
            act.Should().Throw<FormatException>().WithMessage("*account-lock limit*");
            signer.SignCalls.Should().Be(0);
        }

        [Test]
        public void MessageBuild_UsesSelectedAdmissionOptions()
        {
            // Arrange
            var builder = new TransactionBuilder().SetFeePayer(Key(0)).SetRecentBlockhash(default(Hash))
                .AddInstruction(ManyAccounts(65)).SetV1AdmissionOptions(new() { AccountLockLimit96Active = true });

            // Act
            var message = builder.BuildMessageV1();

            // Assert
            message.AccountKeys.Should().HaveCount(65);
        }

        [Test]
        public void DefaultBuild_DoesNotAssumeClusterAdmission()
        {
            // Arrange
            var builder = new TransactionBuilder().SetFeePayer(Key(0)).SetRecentBlockhash(default(Hash))
                .AddInstruction(ManyAccounts(65));

            // Act
            var message = builder.BuildMessageV1();
            var transaction = builder.BuildV1();

            // Assert
            message.AccountKeys.Should().HaveCount(65);
            transaction.Message.AccountKeys.Should().HaveCount(65);
        }
    }

    private sealed class TrackingSigner(PublicKey publicKey) : ISigner
    {
        public PublicKey PublicKey { get; } = publicKey;

        public int SignCalls { get; private set; }

        public byte[] Sign(ReadOnlySpan<byte> message)
        {
            SignCalls++;
            return new byte[Transaction.SignatureLength];
        }
    }
}
