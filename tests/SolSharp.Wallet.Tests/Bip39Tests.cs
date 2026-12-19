using System.Text;
using FluentAssertions;
using NUnit.Framework;

namespace SolSharp.Wallet.Tests;

public static class Bip39Tests
{
    private const string Mnemonic =
        "abandon abandon abandon abandon abandon abandon abandon abandon abandon abandon abandon about";

    private static bool HasUnicodeNormalization => "é".Normalize(NormalizationForm.FormKD) == "e\u0301";

    private static void AssertNormalizedSeed(string mnemonic, string passphrase, byte[] expected)
    {
        // Act & Assert
        if (HasUnicodeNormalization)
        {
            Bip39.ToSeed(mnemonic, passphrase).Should().Equal(expected);
            return;
        }

        var act = () => _ = Bip39.ToSeed(mnemonic, passphrase);
        var exception = act.Should().Throw<PlatformNotSupportedException>().Which;
        exception.Message.Should().Contain("invariant globalization").And.Contain("ToSeedWithoutNormalization");
        exception.InnerException.Should().BeNull();
    }

    private static void AssertMalformedUtf16IsRejected(bool normalize, int codeUnit, bool invalidMnemonic)
    {
        // Arrange
        var malformed = "sensitive-input-" + (char)codeUnit;
        var mnemonic = invalidMnemonic ? malformed : Mnemonic;
        var passphrase = invalidMnemonic ? "" : malformed;
        var parameterName = invalidMnemonic ? "mnemonic" : "passphrase";

        // Act
        var act = () => _ = normalize
            ? Bip39.ToSeed(mnemonic, passphrase)
            : Bip39.ToSeedWithoutNormalization(mnemonic, passphrase);

        // Assert
        var exception = act.Should().Throw<ArgumentException>().WithParameterName(parameterName).Which;
        exception.InnerException.Should().BeNull();
        exception.ToString().Should().NotContain("sensitive-input-").And.NotContain($"{codeUnit:X4}");
    }

    [TestFixture]
    public sealed class ToSeed
    {
        // BIP-39 reference vectors (Trezor test set, English wordlist).
        [Test]
        public void EmptyPassphrase_MatchesReferenceVector()
        {
            // Act
            var seed = Bip39.ToSeed(Mnemonic);

            // Assert
            Convert.ToHexString(seed).ToLowerInvariant().Should().Be(
                "5eb00bbddcf069084889a8ab9155568165f5c453ccb85e70811aaed6f6da5fc1" +
                "9a5ac40b389cd370d086206dec8aa6c43daea6690f20ad3d8d48b2d2ce9e38e4");
        }

        [Test]
        public void TrezorPassphrase_MatchesReferenceVector()
        {
            // Act
            var seed = Bip39.ToSeed(Mnemonic, "TREZOR");

            // Assert
            Convert.ToHexString(seed).ToLowerInvariant().Should().Be(
                "c55257c360c07c72029aebc1b53c05ed0362ada38ead3e3e9efa3708e5349553" +
                "1f09a6987599d18264c1e1c92f2cf141630c7a3c4ab7c81b2f001698e7463b04");
        }

        [Test]
        public void JapaneseNfkd_MatchesReferenceVector()
        {
            // Arrange
            const string mnemonic =
                "あいこくしん　あいこくしん　あいこくしん　あいこくしん　あいこくしん　あいこくしん　" +
                "あいこくしん　あいこくしん　あいこくしん　あいこくしん　あいこくしん　あおぞら";

            // Act & Assert
            AssertNormalizedSeed(mnemonic, "㍍ガバヴァぱばぐゞちぢ十人十色", Convert.FromHexString(
                "a262d6fb6122ecf45be09c50492b31f92e9beb7d9a845987a02cefda57a15f9c" +
                "467a17872029a9e92299b5cbdf306e3a0ee620245cbd508959b6cb7ca637bd55"));
        }

        [Test]
        public void WhitespaceMnemonic_Throws()
        {
            // Act & Assert
            Action act = static () => _ = Bip39.ToSeed("   ");
            act.Should().Throw<ArgumentException>();
        }

        [TestCase("café", "cafe\u0301")]
        [TestCase("Ⅳ", "IV")]
        public void NonNfkdPassphrase_MatchesNormalizedInput(string passphrase, string normalized) =>
            AssertNormalizedSeed(Mnemonic, passphrase, Bip39.ToSeedWithoutNormalization(Mnemonic, normalized));

        [TestCase("académie", "acade\u0301mie")]
        [TestCase("Ⅳ", "IV")]
        public void NonNfkdMnemonic_MatchesNormalizedInput(string mnemonic, string normalized) =>
            AssertNormalizedSeed(mnemonic, "", Bip39.ToSeedWithoutNormalization(normalized));

        [TestCase("cafe\u0301", "")]
        [TestCase(Mnemonic, "cafe\u0301")]
        [TestCase("mnemonic😀", "")]
        [TestCase(Mnemonic, "passphrase😀")]
        public void AlreadyNormalizedNonAsciiInput_RequiresRuntimeNormalization(string mnemonic, string passphrase) =>
            AssertNormalizedSeed(mnemonic, passphrase, Bip39.ToSeedWithoutNormalization(mnemonic, passphrase));

        [TestCase(0xD800, true)]
        [TestCase(0xDC00, true)]
        [TestCase(0xD800, false)]
        [TestCase(0xDC00, false)]
        public void MalformedUtf16_ThrowsWithoutSensitiveDetails(int codeUnit, bool invalidMnemonic) =>
            AssertMalformedUtf16IsRejected(true, codeUnit, invalidMnemonic);

        [Test]
        public void NullPassphrase_Throws()
        {
            // Act
            Action act = static () => _ = Bip39.ToSeed(Mnemonic, null!);

            // Assert
            act.Should().Throw<ArgumentNullException>().WithParameterName("passphrase");
        }
    }

    [TestFixture]
    public sealed class ToSeedWithoutNormalization
    {
        [Test]
        public void AsciiInput_MatchesPublishedBip39Vector()
        {
            // Act
            var seed = Bip39.ToSeedWithoutNormalization(Mnemonic, "TREZOR");

            // Assert
            Convert.ToHexString(seed).ToLowerInvariant().Should().Be(
                "c55257c360c07c72029aebc1b53c05ed0362ada38ead3e3e9efa3708e5349553" +
                "1f09a6987599d18264c1e1c92f2cf141630c7a3c4ab7c81b2f001698e7463b04");
        }

        [Test]
        public void ComposedPassphrase_MatchesPublishedSolanaRawUtf8Vector()
        {
            // Arrange: solana-sdk/seed-phrase/tests/seed_phrase.rs, without_unicode_normalization_preserves_raw_utf8.
            const string expected =
                "3f71749629d237c8505c83d334e9a05d9430650ee41a5da768cb4bfe1ebd0882d" +
                "4ee4fe800aed9a22d8769a9bd404eedec49dcdb80b4e07e624312de775e995e";

            // Act
            var seed = Bip39.ToSeedWithoutNormalization(Mnemonic, "café");

            // Assert
            seed.Should().Equal(Convert.FromHexString(expected));
            if (HasUnicodeNormalization)
                seed.Should().NotEqual(Bip39.ToSeed(Mnemonic, "café"));
        }

        [TestCase("cafe\u0301")]
        [TestCase("TREZOR")]
        [TestCase("")]
        public void NfkdInput_MatchesDefaultOrRequiresNormalization(string passphrase)
        {
            // Act & Assert
            var seed = Bip39.ToSeedWithoutNormalization(Mnemonic, passphrase);
            if (Ascii.IsValid(passphrase))
                seed.Should().Equal(Bip39.ToSeed(Mnemonic, passphrase));
            else
                AssertNormalizedSeed(Mnemonic, passphrase, seed);
        }

        [TestCase("académie", "acade\u0301mie")]
        [TestCase("Ⅳ", "IV")]
        [TestCase("abandon\u3000abandon", "abandon abandon")]
        public void NonNfkdMnemonic_PreservesOriginalBytes(string mnemonic, string normalized)
        {
            // Act & Assert
            Bip39.ToSeedWithoutNormalization(mnemonic).Should().NotEqual(Bip39.ToSeedWithoutNormalization(normalized));
            if (HasUnicodeNormalization)
                Bip39.ToSeedWithoutNormalization(mnemonic).Should().NotEqual(Bip39.ToSeed(mnemonic));
        }

        [TestCase(" abandon abandon")]
        [TestCase("abandon abandon\n")]
        [TestCase("abandon  abandon")]
        public void ExtraWhitespace_IsPreserved(string mnemonic)
        {
            // Act
            var seed = Bip39.ToSeedWithoutNormalization(mnemonic);

            // Assert
            seed.Should().Equal(Bip39.ToSeed(mnemonic));
            seed.Should().NotEqual(Bip39.ToSeedWithoutNormalization("abandon abandon"));
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase(" \t\n")]
        public void MissingMnemonic_Throws(string? mnemonic)
        {
            // Act
            Action act = () => _ = Bip39.ToSeedWithoutNormalization(mnemonic!);

            // Assert
            act.Should().Throw<ArgumentException>().WithParameterName(nameof(mnemonic));
        }

        [TestCase(0xD800, true)]
        [TestCase(0xDC00, true)]
        [TestCase(0xD800, false)]
        [TestCase(0xDC00, false)]
        public void MalformedUtf16_ThrowsWithoutSensitiveDetails(int codeUnit, bool invalidMnemonic) =>
            AssertMalformedUtf16IsRejected(false, codeUnit, invalidMnemonic);

        [TestCase("mnemonic\ufffd", "")]
        [TestCase(Mnemonic, "passphrase\ufffd")]
        [TestCase("mnemonic😀", "")]
        [TestCase(Mnemonic, "passphrase😀")]
        public void WellFormedNonAsciiInput_IsAccepted(string mnemonic, string passphrase) =>
            Bip39.ToSeedWithoutNormalization(mnemonic, passphrase).Should().HaveCount(64);

        [Test]
        public void NullPassphrase_Throws()
        {
            // Act
            Action act = static () => _ = Bip39.ToSeedWithoutNormalization(Mnemonic, null!);

            // Assert
            act.Should().Throw<ArgumentNullException>().WithParameterName("passphrase");
        }
    }
}
