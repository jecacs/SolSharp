using System.Buffers.Binary;

namespace SolSharp.Programs;

public static partial class Token2022Program
{
    /// <summary>Gets the fixed value length of a Token-2022 extension, excluding its four-byte TLV header.</summary>
    /// <param name="extensionType">The extension type whose wire size is requested.</param>
    /// <returns>The extension value length in bytes, including zero for marker types.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="extensionType"/> is unknown.</exception>
    /// <exception cref="ArgumentException"><paramref name="extensionType"/> is variable-length TokenMetadata.</exception>
    public static int GetExtensionDataLength(Token2022ExtensionType extensionType)
        => extensionType switch
        {
            Token2022ExtensionType.Uninitialized => 0,
            Token2022ExtensionType.TransferFeeConfig => 108,
            Token2022ExtensionType.TransferFeeAmount => 8,
            Token2022ExtensionType.MintCloseAuthority => 32,
            Token2022ExtensionType.ConfidentialTransferMint => 65,
            Token2022ExtensionType.ConfidentialTransferAccount => 295,
            Token2022ExtensionType.DefaultAccountState => 1,
            Token2022ExtensionType.ImmutableOwner => 0,
            Token2022ExtensionType.MemoTransfer => 1,
            Token2022ExtensionType.NonTransferable => 0,
            Token2022ExtensionType.InterestBearingConfig => 52,
            Token2022ExtensionType.CpiGuard => 1,
            Token2022ExtensionType.PermanentDelegate => 32,
            Token2022ExtensionType.NonTransferableAccount => 0,
            Token2022ExtensionType.TransferHook => 64,
            Token2022ExtensionType.TransferHookAccount => 1,
            Token2022ExtensionType.ConfidentialTransferFeeConfig => 129,
            Token2022ExtensionType.ConfidentialTransferFeeAmount => 64,
            Token2022ExtensionType.MetadataPointer => 64,
            Token2022ExtensionType.TokenMetadata => throw new ArgumentException("TokenMetadata has a variable value length.", nameof(extensionType)),
            Token2022ExtensionType.GroupPointer => 64,
            Token2022ExtensionType.TokenGroup => 80,
            Token2022ExtensionType.GroupMemberPointer => 64,
            Token2022ExtensionType.TokenGroupMember => 72,
            Token2022ExtensionType.ConfidentialMintBurn => 196,
            Token2022ExtensionType.ScaledUiAmount => 56,
            Token2022ExtensionType.Pausable => 33,
            Token2022ExtensionType.PausableAccount => 0,
            Token2022ExtensionType.PermissionedBurn => 32,
            _ => throw new ArgumentOutOfRangeException(nameof(extensionType), extensionType, "Unknown Token-2022 extension type.")
        };

    /// <summary>
    /// Calculates a mint allocation from fixed-length extensions, counting duplicate types once.
    /// Extended mints include padding through byte 164, the account-type byte and TLV headers.
    /// </summary>
    /// <param name="extensionTypes">The mint extension types to allocate. An empty list produces the 82-byte base mint.</param>
    /// <returns>The mint allocation in bytes, padded by two bytes if it would otherwise equal the 355-byte multisig length.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="extensionTypes"/> is <c>null</c>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">An extension type is unknown.</exception>
    /// <exception cref="ArgumentException">An extension is not a mint extension, or is variable-length TokenMetadata.</exception>
    public static int CalculateMintSize(IReadOnlyList<Token2022ExtensionType> extensionTypes)
        => CalculateFixedExtensionAccountSize(extensionTypes, mint: true);

    /// <summary>Calculates a token-account allocation from fixed-length account extensions, counting duplicate types once.</summary>
    /// <param name="extensionTypes">Account extension types. An empty list produces the 165-byte base account.</param>
    /// <returns>The allocation in bytes, including the account-type byte and TLV headers when any extensions are present.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="extensionTypes"/> is <c>null</c>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">An extension type is unknown.</exception>
    /// <exception cref="ArgumentException">An extension is not a token-account extension.</exception>
    public static int CalculateTokenAccountSize(IReadOnlyList<Token2022ExtensionType> extensionTypes)
        => CalculateFixedExtensionAccountSize(extensionTypes, mint: false);

    /// <summary>
    /// Calculates the token-account allocation required by an initialized mint and additional account extensions,
    /// without RPC. Matches the upstream mint TLV type walk: duplicate types are counted once, extension values
    /// need not have their nominal length, a zero tag terminates the walk and a final single allocation byte is ignored.
    /// Variable-length mint metadata does not contribute an account extension.
    /// </summary>
    /// <param name="mintData">Complete initialized mint bytes, with optional Token-2022 padding, type byte and TLV entries.</param>
    /// <param name="additionalAccountExtensions">Additional token-account extension types, or <c>null</c> for none.</param>
    /// <returns>The required allocation in bytes, including required account extensions and the deduplicated requested types.</returns>
    /// <exception cref="ArgumentException">Mint data is uninitialized or malformed, or a requested extension is not an account extension.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A requested extension type is unknown.</exception>
    public static int CalculateTokenAccountSize(
        ReadOnlySpan<byte> mintData,
        IReadOnlyList<Token2022ExtensionType>? additionalAccountExtensions = null)
    {
        ulong extensions = 0;
        if (additionalAccountExtensions is not null)
        {
            foreach (var type in additionalAccountExtensions)
                AddSizedExtension(ref extensions, type, mint: false);
        }

        // The upstream POD mint reader tests initialization without decoding its COption authorities.
        if (mintData.Length < 82 || mintData.Length == 355 || mintData[45] == 0)
            throw new ArgumentException("Mint data is truncated, reserved for multisig, or uninitialized.", nameof(mintData));
        if (mintData.Length == 82)
            return AccountSizeFromExtensionBits(extensions, 165);
        if (mintData.Length < 166 || mintData.Slice(82, 83).IndexOfAnyExcept((byte)0) >= 0 || mintData[165] != 1)
            throw new ArgumentException("Invalid Token-2022 mint envelope.", nameof(mintData));

        var tlv = mintData[166..];
        var offset = 0;
        while (tlv.Length - offset >= 2)
        {
            var type = BinaryPrimitives.ReadUInt16LittleEndian(tlv[offset..]);
            if (type == 0)
                break;
            if (type > (ushort)Token2022ExtensionType.PermissionedBurn || tlv.Length - offset < 4)
                throw new ArgumentException("Unknown extension type or truncated mint TLV header.", nameof(mintData));
            var length = BinaryPrimitives.ReadUInt16LittleEndian(tlv[(offset + 2)..]);
            offset += 4;
            if (length > tlv.Length - offset)
                throw new ArgumentException("Mint TLV value exceeds the available bytes.", nameof(mintData));
            switch ((Token2022ExtensionType)type)
            {
                case Token2022ExtensionType.TransferFeeConfig:
                    extensions |= 1UL << (int)Token2022ExtensionType.TransferFeeAmount;
                    break;
                case Token2022ExtensionType.NonTransferable:
                    extensions |= (1UL << (int)Token2022ExtensionType.NonTransferableAccount) |
                        (1UL << (int)Token2022ExtensionType.ImmutableOwner);
                    break;
                case Token2022ExtensionType.TransferHook:
                    extensions |= 1UL << (int)Token2022ExtensionType.TransferHookAccount;
                    break;
                case Token2022ExtensionType.Pausable:
                    extensions |= 1UL << (int)Token2022ExtensionType.PausableAccount;
                    break;
            }

            offset += length;
        }

        return AccountSizeFromExtensionBits(extensions, 165);
    }

    private static int CalculateFixedExtensionAccountSize(IReadOnlyList<Token2022ExtensionType> types, bool mint)
    {
        ArgumentNullException.ThrowIfNull(types);
        ulong extensions = 0;
        foreach (var type in types)
            AddSizedExtension(ref extensions, type, mint);
        return AccountSizeFromExtensionBits(extensions, mint ? 82 : 165);
    }

    private static void AddSizedExtension(ref ulong extensions, Token2022ExtensionType type, bool mint)
    {
        if ((ushort)type > (ushort)Token2022ExtensionType.PermissionedBurn)
            throw new ArgumentOutOfRangeException(nameof(type), type, "Unknown Token-2022 extension type.");
        var accountExtension = type is Token2022ExtensionType.TransferFeeAmount or
            Token2022ExtensionType.ConfidentialTransferAccount or Token2022ExtensionType.ImmutableOwner or
            Token2022ExtensionType.MemoTransfer or Token2022ExtensionType.CpiGuard or
            Token2022ExtensionType.NonTransferableAccount or Token2022ExtensionType.TransferHookAccount or
            Token2022ExtensionType.ConfidentialTransferFeeAmount or Token2022ExtensionType.PausableAccount;
        if (type == Token2022ExtensionType.Uninitialized || accountExtension == mint)
            throw new ArgumentException("Extension type does not match the requested base account.", nameof(type));
        _ = GetExtensionDataLength(type);
        extensions |= 1UL << (int)type;
    }

    private static int AccountSizeFromExtensionBits(ulong extensions, int baseSize)
    {
        if (extensions == 0)
            return baseSize;
        var size = 166;
        for (var type = 1; type <= (int)Token2022ExtensionType.PermissionedBurn; type++)
        {
            if ((extensions & (1UL << type)) != 0)
                size += 4 + GetExtensionDataLength((Token2022ExtensionType)type);
        }

        return size == 355 ? 357 : size;
    }
}
