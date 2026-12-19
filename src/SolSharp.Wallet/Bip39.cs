using System.Security.Cryptography;
using System.Text;

namespace SolSharp.Wallet;

/// <summary>
/// BIP-39 mnemonic-to-seed derivation: PBKDF2-HMAC-SHA512 over the NFKD-normalized phrase, with the salt
/// <c>"mnemonic" + passphrase</c> and 2048 rounds. Explicit raw UTF-8 recovery is also available.
/// The phrase is deliberately not validated against a wordlist, so any mnemonic a wallet produced can be imported.
/// See <see href="https://github.com/bitcoin/bips/blob/master/bip-0039.mediawiki">BIP-39</see>.
/// </summary>
public static class Bip39
{
    private const int Iterations = 2048;
    private const int SeedLength = 64;

    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    // Invariant globalization silently skips Normalize. Probe its behavior rather than configuration,
    // which can be supplied through runtimeconfig, environment variables, or Native AOT compilation.
    private static readonly bool UnicodeNormalizationAvailable =
        "\u00e9\u2163".Normalize(NormalizationForm.FormKD) == "e\u0301IV";

    /// <summary>Derives the 64-byte BIP-39 seed for <paramref name="mnemonic"/>.</summary>
    /// <param name="mnemonic">The mnemonic phrase (typically 12 or 24 space-separated words).</param>
    /// <param name="passphrase">The optional BIP-39 passphrase (the "25th word"); empty by default.</param>
    /// <returns>The 64-byte seed. It is key material: zero it after use.</returns>
    /// <remarks>
    /// ASCII input works with invariant globalization. Non-ASCII input requires runtime Unicode normalization
    /// support. To recover a key previously created without normalization, explicitly use
    /// <see cref="ToSeedWithoutNormalization"/> with the original input.
    /// </remarks>
    /// <exception cref="ArgumentException"><paramref name="mnemonic"/> is <c>null</c>, empty, or whitespace,
    /// or either input contains malformed UTF-16.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="passphrase"/> is <c>null</c>.</exception>
    /// <exception cref="PlatformNotSupportedException">Either input is non-ASCII and runtime Unicode normalization
    /// is unavailable, including with invariant globalization.</exception>
    public static byte[] ToSeed(string mnemonic, string passphrase = "")
        => DeriveSeed(mnemonic, passphrase, normalize: true);

    /// <summary>
    /// Derives a 64-byte seed from the original UTF-8 mnemonic and passphrase without Unicode normalization.
    /// Use this only to recover keys created with historical raw-byte derivation; use <see cref="ToSeed"/>
    /// for new BIP-39 derivations. Non-NFKD inputs can produce different keys. Whitespace is preserved.
    /// </summary>
    /// <param name="mnemonic">The original mnemonic phrase, without trimming or other changes.</param>
    /// <param name="passphrase">The original passphrase; empty by default.</param>
    /// <returns>The 64-byte seed. It is key material: zero it after use.</returns>
    /// <exception cref="ArgumentException"><paramref name="mnemonic"/> is <c>null</c>, empty, or whitespace,
    /// or either input contains malformed UTF-16 and cannot represent original UTF-8 bytes.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="passphrase"/> is <c>null</c>.</exception>
    public static byte[] ToSeedWithoutNormalization(string mnemonic, string passphrase = "")
        => DeriveSeed(mnemonic, passphrase, normalize: false);

    private static byte[] DeriveSeed(string mnemonic, string passphrase, bool normalize)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(mnemonic);
        ArgumentNullException.ThrowIfNull(passphrase);

        ValidateUtf16(mnemonic, nameof(mnemonic));
        ValidateUtf16(passphrase, nameof(passphrase));

        if (normalize)
        {
            if (!UnicodeNormalizationAvailable && (!Ascii.IsValid(mnemonic) || !Ascii.IsValid(passphrase)))
            {
                throw new PlatformNotSupportedException(
                    "BIP-39 non-ASCII input requires Unicode normalization. Disable invariant globalization " +
                    "and provide runtime globalization support. For historical raw UTF-8 recovery only, " +
                    "explicitly use ToSeedWithoutNormalization or the Keypair mnemonic methods ending in WithoutNormalization.");
            }

            mnemonic = mnemonic.Normalize(NormalizationForm.FormKD);
            passphrase = passphrase.Normalize(NormalizationForm.FormKD);
        }

        var password = StrictUtf8.GetBytes(mnemonic);
        byte[] salt = [];
        try
        {
            var prefix = "mnemonic"u8;
            salt = new byte[checked(prefix.Length + StrictUtf8.GetByteCount(passphrase))];
            prefix.CopyTo(salt);
            StrictUtf8.GetBytes(passphrase, salt.AsSpan(prefix.Length));
            return Rfc2898DeriveBytes.Pbkdf2(password, salt, Iterations, HashAlgorithmName.SHA512, SeedLength);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(password);
            CryptographicOperations.ZeroMemory(salt);
        }
    }

    private static void ValidateUtf16(string value, string parameterName)
    {
        try
        {
            _ = StrictUtf8.GetByteCount(value);
        }
        catch (EncoderFallbackException)
        {
            // Encoder fallback errors contain the rejected characters; do not retain them as inner exceptions.
            throw new ArgumentException("Input must contain well-formed UTF-16.", parameterName);
        }
    }
}
