using FluentAssertions;
using NUnit.Framework;
using SolSharp.Core.Primitives;

namespace SolSharp.Wallet.Tests;

public static class SignatureTests
{
    // solana-sdk/signature/src/lib.rs test_signature_fromstr vector.
    private const string UpstreamBase58 =
        "34UR3rLRtnsQVHNQ49AtUzYP5mLWsvoEBPYMGa1dmSHvg6pZup8ysqtM5LEg2vbcGfi91Upu2JkLyw3uRm7Y1fqX";

    private const string RfcPublicKey = "d75a980182b10ab7d54bfed3c964073a0ee172f3daa62325af021a68f707511a";

    private const string RfcSignature =
        "e5564300c360ac729086e2cc806e828a84877f1eb8e5d974d873e06522490155" +
        "5fb8821590a33bacc61e39701cf9b46bd25bf5f0595bbe24655141438e7a100b";

    private static readonly byte[] UpstreamBytes = Convert.FromHexString(
        "67075860CB8CBF2FE7251EDC3D235D70E102050B9E69F69385406DFC77496CF8"
        + "A7F0A012DE03013033435E135B6CE37E6419D4875A3C3D4EBA68163AF24A9406");

    private static byte[] Hex(string hex) => Convert.FromHexString(hex);

    [TestFixture]
    public sealed class Construct
    {
        [Test]
        public void UpstreamKnownVector_RoundTripsBytesAndBase58()
        {
            // Act
            var signature = new Signature(UpstreamBytes);

            // Assert
            signature.ToBytes().Should().Equal(UpstreamBytes);
            signature.ToString().Should().Be(UpstreamBase58);
        }

        [TestCase(0)]
        [TestCase(63)]
        [TestCase(65)]
        public void WrongLength_Throws(int length)
        {
            // Act
            Action act = () => _ = new Signature(new byte[length]);

            // Assert
            act.Should().Throw<ArgumentException>();
        }
    }

    [TestFixture]
    public sealed class Parse
    {
        [Test]
        public void UpstreamKnownVector_RoundTripsToSameBytes()
            => Signature.Parse(UpstreamBase58).ToBytes().Should().Equal(UpstreamBytes);

        [TestCase("0")]
        [TestCase("abc")]
        public void Invalid_Throws(string input)
        {
            // Act
            Action act = () => Signature.Parse(input);

            // Assert
            act.Should().Throw<ArgumentException>();
        }

        [Test]
        public void OverLongInput_IsNotCopiedIntoTheException()
        {
            // Arrange
            var input = new string('z', 10_000);

            // Act
            Action act = () => Signature.Parse(input);

            // Assert
            var exception = act.Should().Throw<ArgumentException>().Which;
            exception.Message.Length.Should().BeLessThan(256);
            exception.Message.Should().NotContain(input);
            exception.Message.Should().Contain(input.Length.ToString());
        }
    }

    [TestFixture]
    public sealed class TryParse
    {
        [Test]
        public void ValidBase58_ReturnsTrueAndSignature()
        {
            // Act
            var parsed = Signature.TryParse(UpstreamBase58, out var signature);

            // Assert
            parsed.Should().BeTrue();
            signature.ToBytes().Should().Equal(UpstreamBytes);
        }

        [TestCase("0")]
        [TestCase("abc")]
        [TestCase(null)]
        [TestCase("")]
        public void Invalid_ReturnsFalseAndDefault(string? input)
        {
            // Act
            var parsed = Signature.TryParse(input, out var signature);

            // Assert
            parsed.Should().BeFalse();
            signature.Should().Be(default(Signature));
        }
    }

    [TestFixture]
    public sealed class Equality
    {
        [Test]
        public void SameBytes_AreEqual()
        {
            // Arrange
            var a = Signature.Parse(UpstreamBase58);
            var b = new Signature(a.ToBytes());

            // Act & Assert
            a.Should().Be(b);
            (a == b).Should().BeTrue();
            a.GetHashCode().Should().Be(b.GetHashCode());
        }

        [Test]
        public void DifferentBytes_AreNotEqual()
        {
            // Arrange
            var a = Signature.Parse(UpstreamBase58);
            var b = default(Signature);

            // Act & Assert
            a.Should().NotBe(b);
            (a != b).Should().BeTrue();
        }

        [Test]
        public void Default_EqualsAllZeroSignature()
            => default(Signature).Should().Be(new Signature(new byte[Signature.Length]));
    }

    [TestFixture]
    public sealed class Bytes
    {
        [Test]
        public void CopyTo_WritesAllBytes()
        {
            // Arrange
            var signature = Signature.Parse(UpstreamBase58);
            var destination = new byte[Signature.Length];

            // Act
            signature.CopyTo(destination);

            // Assert
            destination.Should().Equal(UpstreamBytes);
        }

        [Test]
        public void CopyTo_DestinationTooSmall_Throws()
        {
            // Arrange
            var signature = Signature.Parse(UpstreamBase58);

            // Act
            var act = () => signature.CopyTo(new byte[Signature.Length - 1]);

            // Assert
            act.Should().Throw<ArgumentException>();
        }
    }

    [TestFixture]
    public sealed class Verify
    {
        [Test]
        public void Rfc8032Vector_UsesStrictVerification()
        {
            // Arrange
            var signature = new Signature(Hex(RfcSignature));
            var publicKey = new PublicKey(Hex(RfcPublicKey));

            // Act & Assert
            signature.Verify(publicKey, []).Should().BeTrue();
            signature.Verify(publicKey, "tampered"u8).Should().BeFalse();
        }

        [Test]
        public void SmallOrderR_ReturnsFalse()
        {
            // Arrange: C2SP CCTV vector 5, pinned by Agave's strict-verification regression test.
            var publicKey = new PublicKey(Hex("10eb7c3acfb2bed3e0d6ab89bf5a3d6afddd1176ce4812e38d9fd485058fdb1f"));
            var signature = new Signature(Hex(
                "0000000000000000000000000000000000000000000000000000000000000000" +
                "9472a69cd9a701a50d130ed52189e2455b23767db52cacb8716fb896ffeeac09"));

            // Act & Assert
            signature.Verify(publicKey, "ed25519vectors 3"u8).Should().BeFalse();
        }
    }

    [TestFixture]
    public sealed class VerifyAll
    {
        private const string SecondRfcPublicKey = "3d4017c3e843895a92b70aa74d1b7ebc9c982ccf2ec4968cc0cd55f12af4660c";
        private const string SecondRfcSignature =
            "92a009a9f0d4cab8720e820b5f642540a2b27b5416503f8fb3762223ebdb69da" +
            "085ac1e43e15996e458f3613d0f11d8c387b2eaeb4302aeeb00d291612bb0c00";

        [Test]
        public void EmptySpan_ReturnsTrue() => Signature.VerifyAll([]).Should().BeTrue();

        [TestCase(1)]
        [TestCase(2)]
        [TestCase(63)]
        [TestCase(64)]
        [TestCase(65)]
        [TestCase(257)]
        public void PublishedRfc8032Vectors_AreAcceptedAtEverySize(int count)
        {
            // Arrange
            var items = ReferenceItems(count);

            // Act
            var result = Signature.VerifyAll(items);

            // Assert
            result.Should().BeTrue();
        }

        [TestCase(0)]
        [TestCase(1)]
        [TestCase(64)]
        public void TamperedMessageAtAnyPosition_ReturnsFalse(int position)
        {
            // Arrange
            var items = ReferenceItems(65);
            items[position].Message = "s"u8.ToArray();

            // Act
            var result = Signature.VerifyAll(items);

            // Assert
            result.Should().BeFalse();
            result.Should().Be(items.All(static item => item.Signature.Verify(item.PublicKey, item.Message.Span)));
        }

        [Test]
        public void WrongPublicKey_ReturnsFalse()
        {
            // Arrange
            var items = ReferenceItems(2);
            items[1].PublicKey = items[0].PublicKey;

            // Act & Assert
            Signature.VerifyAll(items).Should().BeFalse();
        }

        [Test]
        public void DefaultSignature_ReturnsFalse()
        {
            // Arrange
            var items = ReferenceItems(2);
            items[1].Signature = default;

            // Act & Assert
            Signature.VerifyAll(items).Should().BeFalse();
        }

        [Test]
        public void OffCurvePublicKey_ReturnsFalse()
        {
            // Arrange
            var items = ReferenceItems(2);
            items[0].PublicKey = new(Hex(new('f', 64)));

            // Act & Assert
            Signature.VerifyAll(items).Should().BeFalse();
        }

        [Test]
        public void MessageMemorySlice_VerifiesOnlySelectedBytes()
        {
            // Arrange
            var items = ReferenceItems(2);
            items[1].Message = new byte[] { 0xff, 0x72, 0xff }.AsMemory(1, 1);

            // Act & Assert
            Signature.VerifyAll(items).Should().BeTrue();
        }

        [Test]
        public void GroupingAndDuplicateItems_MatchIndividualVerification()
        {
            // Arrange
            var items = ReferenceItems(65);
            items[32].Message = "s"u8.ToArray();

            // Act
            var combined = Signature.VerifyAll(items);
            var grouped = Signature.VerifyAll(items.AsSpan(0, 32)) && Signature.VerifyAll(items.AsSpan(32));
            var individual = items.All(static item => item.Signature.Verify(item.PublicKey, item.Message.Span));

            // Assert
            combined.Should().Be(individual).And.Be(grouped);
        }

        [TestCase(1)]
        [TestCase(2)]
        [TestCase(65)]
        public void PublishedSmallOrderRVector_MatchesIndividualRejection(int count)
        {
            // Arrange: C2SP CCTV vector 5, also used by the individual Wallet verification tests.
            var items = ReferenceItems(count);
            items[^1] = (
                new(Hex(
                    "0000000000000000000000000000000000000000000000000000000000000000" +
                    "9472a69cd9a701a50d130ed52189e2455b23767db52cacb8716fb896ffeeac09")),
                new(Hex("10eb7c3acfb2bed3e0d6ab89bf5a3d6afddd1176ce4812e38d9fd485058fdb1f")),
                "ed25519vectors 3"u8.ToArray());

            // Act & Assert
            Signature.VerifyAll(items).Should().BeFalse();
            items[^1].Signature.Verify(items[^1].PublicKey, items[^1].Message.Span).Should().BeFalse();
        }

        [Test]
        public void PublishedMixedTorsionVector_MatchesIndividualAcceptance()
        {
            // Arrange: C2SP CCTV vector 7, already accepted by the individual Wallet verifier.
            var items = ReferenceItems(3);
            items[1] = (
                new(Hex(
                    "36684ea91032ba5b1dbab2d02f4debc74c3327f2b3802e2e4d371aa42b12b56b" +
                    "bbfd00bd9c259d8d222d15e67a3d8228585050dbb9b9585be20d8fadc721da03")),
                new(Hex("10eb7c3acfb2bed3e0d6ab89bf5a3d6afddd1176ce4812e38d9fd485058fdb1f")),
                "ed25519vectors"u8.ToArray());

            // Act & Assert
            Signature.VerifyAll(items).Should().BeTrue();
            items[1].Signature.Verify(items[1].PublicKey, items[1].Message.Span).Should().BeTrue();
        }

        private static (Signature Signature, PublicKey PublicKey, ReadOnlyMemory<byte> Message)[] ReferenceItems(int count)
        {
            var first = new Signature(Hex(RfcSignature));
            var firstKey = new PublicKey(Hex(RfcPublicKey));
            var second = new Signature(Hex(SecondRfcSignature));
            var secondKey = new PublicKey(Hex(SecondRfcPublicKey));
            ReadOnlyMemory<byte> secondMessage = "r"u8.ToArray();
            return
            [
                .. Enumerable.Range(0, count)
                    .Select(index => index % 2 == 0
                        ? (first, firstKey, ReadOnlyMemory<byte>.Empty)
                        : (second, secondKey, secondMessage))
            ];
        }
    }
}
