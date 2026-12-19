using System.Text;
using FluentAssertions;
using NUnit.Framework;

namespace SolSharp.Wallet.Tests;

public static class KeypairMnemonicTests
{
    private const string Mnemonic =
        "abandon abandon abandon abandon abandon abandon abandon abandon abandon abandon abandon about";

    private static bool HasUnicodeNormalization => "é".Normalize(NormalizationForm.FormKD) == "e\u0301";

    private static void AssertNormalizedImport(Func<Keypair> import, string expectedSeed)
    {
        // Act & Assert
        if (HasUnicodeNormalization)
        {
            using var keypair = import();
            keypair.ToSeedBytes().Should().Equal(Convert.FromHexString(expectedSeed));
            return;
        }

        var act = () =>
        {
            using var keypair = import();
        };
        var exception = act.Should().Throw<PlatformNotSupportedException>().Which;
        exception.Message.Should().Contain("invariant globalization").And.Contain("WithoutNormalization");
        exception.InnerException.Should().BeNull();
    }

    private static void AssertMalformedUtf16IsRejected(
        Func<string, string, Keypair> import,
        int codeUnit,
        bool invalidMnemonic)
    {
        // Arrange
        var malformed = "sensitive-input-" + (char)codeUnit;
        var mnemonic = invalidMnemonic ? malformed : Mnemonic;
        var passphrase = invalidMnemonic ? "" : malformed;
        var parameterName = invalidMnemonic ? "mnemonic" : "passphrase";

        // Act
        var act = () =>
        {
            using var keypair = import(mnemonic, passphrase);
        };

        // Assert
        var exception = act.Should().Throw<ArgumentException>().WithParameterName(parameterName).Which;
        exception.InnerException.Should().BeNull();
        exception.ToString().Should().NotContain("sensitive-input-").And.NotContain($"{codeUnit:X4}");
    }

    [TestFixture]
    public sealed class FromMnemonic
    {
        // Reference addresses from solders Keypair.from_seed_phrase_and_passphrase (the solana-keygen scheme).
        [Test]
        public void MatchesSolanaKeygen()
        {
            // Act
            using var keypair = Keypair.FromMnemonic(Mnemonic);

            // Assert
            keypair.PublicKey.ToString().Should().Be("EHqmfkN89RJ7Y33CXM6uCzhVeuywHoJXZZLszBHHZy7o");
        }

        [Test]
        public void WithPassphrase_MatchesSolanaKeygen()
        {
            // Act
            using var keypair = Keypair.FromMnemonic(Mnemonic, "pass");

            // Assert
            keypair.PublicKey.ToString().Should().Be("JAKUTEyfi3ZKNLJ21CRQeE4vPLeHNwjnGqY6gkpk1TNT");
        }

        [Test]
        public void NonNfkdPassphrase_UsesNormalizedSeed() =>
            AssertNormalizedImport(
                static () => Keypair.FromMnemonic(Mnemonic, "café"),
                "af8bbd2566df7b69d926f2b09dfdbd75db6c994a3399b2cc65f928d63e3fd4e6");

        [TestCase(0xD800, true)]
        [TestCase(0xDC00, true)]
        [TestCase(0xD800, false)]
        [TestCase(0xDC00, false)]
        public void MalformedUtf16_ThrowsWithoutSensitiveDetails(int codeUnit, bool invalidMnemonic) =>
            AssertMalformedUtf16IsRejected(
                static (mnemonic, passphrase) => Keypair.FromMnemonic(mnemonic, passphrase),
                codeUnit,
                invalidMnemonic);
    }

    [TestFixture]
    public sealed class FromMnemonicAtPath
    {
        // Reference addresses derived with bip-utils (Bip32Slip10Ed25519) + solders at the Phantom default paths.
        [Test]
        public void FirstAccount_MatchesPhantomDerivation()
        {
            // Act
            using var keypair = Keypair.FromMnemonicAtPath(Mnemonic, "m/44'/501'/0'/0'");

            // Assert
            keypair.PublicKey.ToString().Should().Be("HAgk14JpMQLgt6rVgv7cBQFJWFto5Dqxi472uT3DKpqk");
        }

        [Test]
        public void SecondAccount_MatchesPhantomDerivation()
        {
            // Act
            using var keypair = Keypair.FromMnemonicAtPath(Mnemonic, "m/44'/501'/1'/0'");

            // Assert
            keypair.PublicKey.ToString().Should().Be("Hh8QwFUA6MtVu1qAoq12ucvFHNwCcVTV7hpWjeY1Hztb");
        }

        [Test]
        public void InvalidPath_Throws()
        {
            // Act & Assert
            Action act = static () => _ = Keypair.FromMnemonicAtPath(Mnemonic, "m/44/501");
            act.Should().Throw<FormatException>();
        }

        [Test]
        public void NonNfkdPassphrase_UsesNormalizedSeed()
        {
            // Arrange: independent Python hashlib/hmac SLIP-0010 derivation at the first Phantom path.
            const string expected = "82ecffa76244438a075fe4dcde8211990963ff265febc222dbb2d536654979fa";

            // Act & Assert
            AssertNormalizedImport(
                static () => Keypair.FromMnemonicAtPath(Mnemonic, "m/44'/501'/0'/0'", "café"),
                expected);
        }

        [TestCase(0xD800, true)]
        [TestCase(0xDC00, true)]
        [TestCase(0xD800, false)]
        [TestCase(0xDC00, false)]
        public void MalformedUtf16_ThrowsWithoutSensitiveDetails(int codeUnit, bool invalidMnemonic) =>
            AssertMalformedUtf16IsRejected(
                static (mnemonic, passphrase) => Keypair.FromMnemonicAtPath(mnemonic, "m/44'/501'/0'/0'", passphrase),
                codeUnit,
                invalidMnemonic);
    }

    [TestFixture]
    public sealed class FromMnemonicWithoutNormalization
    {
        [Test]
        public void ComposedPassphrase_MatchesPublishedRawSeedPrefix()
        {
            // Arrange: published solana-sdk seed-phrase raw UTF-8 vector, first 32 seed bytes.
            const string expected = "3f71749629d237c8505c83d334e9a05d9430650ee41a5da768cb4bfe1ebd0882";

            // Act
            using var keypair = Keypair.FromMnemonicWithoutNormalization(Mnemonic, "café");

            // Assert
            keypair.ToSeedBytes().Should().Equal(Convert.FromHexString(expected));
            if (HasUnicodeNormalization)
            {
                using var normalized = Keypair.FromMnemonic(Mnemonic, "café");
                keypair.PublicKey.Should().NotBe(normalized.PublicKey);
            }
        }

        [Test]
        public void AsciiInput_MatchesSolanaKeygen()
        {
            // Act
            using var keypair = Keypair.FromMnemonicWithoutNormalization(Mnemonic);

            // Assert
            keypair.PublicKey.ToString().Should().Be("EHqmfkN89RJ7Y33CXM6uCzhVeuywHoJXZZLszBHHZy7o");
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase(" \n")]
        public void MissingMnemonic_Throws(string? mnemonic)
        {
            // Act
            Action act = () => _ = Keypair.FromMnemonicWithoutNormalization(mnemonic!);

            // Assert
            act.Should().Throw<ArgumentException>().WithParameterName(nameof(mnemonic));
        }

        [Test]
        public void NullPassphrase_Throws()
        {
            // Act
            Action act = static () => _ = Keypair.FromMnemonicWithoutNormalization(Mnemonic, null!);

            // Assert
            act.Should().Throw<ArgumentNullException>().WithParameterName("passphrase");
        }

        [TestCase(0xD800, true)]
        [TestCase(0xDC00, true)]
        [TestCase(0xD800, false)]
        [TestCase(0xDC00, false)]
        public void MalformedUtf16_ThrowsWithoutSensitiveDetails(int codeUnit, bool invalidMnemonic) =>
            AssertMalformedUtf16IsRejected(
                static (mnemonic, passphrase) => Keypair.FromMnemonicWithoutNormalization(mnemonic, passphrase),
                codeUnit,
                invalidMnemonic);
    }

    [TestFixture]
    public sealed class FromMnemonicAtPathWithoutNormalization
    {
        [TestCase("café", "c9feafc00cc23e7f9925b4b410f70ffb8e31e369e8cd912a2788827030a137a1")]
        [TestCase("Ⅳ", "f4af5a410c32e0d2b887c9c80fd33080d055fb0d341ca2a2c3b0d68a472aadc4")]
        public void NonNfkdPassphrase_MatchesIndependentSlip10Vector(string passphrase, string expected)
        {
            // Arrange: independent Python hashlib/hmac, using the original UTF-8 input bytes.
            const string path = "m/44'/501'/0'/0'";

            // Act
            using var keypair = Keypair.FromMnemonicAtPathWithoutNormalization(Mnemonic, path, passphrase);

            // Assert
            keypair.ToSeedBytes().Should().Equal(Convert.FromHexString(expected));
            if (HasUnicodeNormalization)
            {
                using var normalized = Keypair.FromMnemonicAtPath(Mnemonic, path, passphrase);
                keypair.PublicKey.Should().NotBe(normalized.PublicKey);
            }
        }

        [Test]
        public void AsciiInput_MatchesPhantomDerivation()
        {
            // Act
            using var keypair = Keypair.FromMnemonicAtPathWithoutNormalization(Mnemonic, "m/44'/501'/0'/0'");

            // Assert
            keypair.PublicKey.ToString().Should().Be("HAgk14JpMQLgt6rVgv7cBQFJWFto5Dqxi472uT3DKpqk");
        }

        [TestCase("m/44/501")]
        [TestCase("n/44'")]
        [TestCase("m/2147483648'")]
        public void InvalidPath_Throws(string path)
        {
            // Act
            Action act = () => _ = Keypair.FromMnemonicAtPathWithoutNormalization(Mnemonic, path, "café");

            // Assert
            act.Should().Throw<FormatException>();
        }

        [Test]
        public void NullPath_Throws()
        {
            // Act
            Action act = static () => _ = Keypair.FromMnemonicAtPathWithoutNormalization(Mnemonic, null!);

            // Assert
            act.Should().Throw<ArgumentNullException>().WithParameterName("path");
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase(" \n")]
        public void MissingMnemonic_Throws(string? mnemonic)
        {
            // Act
            Action act = () => _ = Keypair.FromMnemonicAtPathWithoutNormalization(mnemonic!, "m/44'");

            // Assert
            act.Should().Throw<ArgumentException>().WithParameterName(nameof(mnemonic));
        }

        [Test]
        public void NullPassphrase_Throws()
        {
            // Act
            Action act = static () => _ = Keypair.FromMnemonicAtPathWithoutNormalization(Mnemonic, "m/44'", null!);

            // Assert
            act.Should().Throw<ArgumentNullException>().WithParameterName("passphrase");
        }

        [TestCase(0xD800, true)]
        [TestCase(0xDC00, true)]
        [TestCase(0xD800, false)]
        [TestCase(0xDC00, false)]
        public void MalformedUtf16_ThrowsWithoutSensitiveDetails(int codeUnit, bool invalidMnemonic) =>
            AssertMalformedUtf16IsRejected(
                static (mnemonic, passphrase) => Keypair.FromMnemonicAtPathWithoutNormalization(mnemonic, "m/44'/501'/0'/0'", passphrase),
                codeUnit,
                invalidMnemonic);
    }
}
