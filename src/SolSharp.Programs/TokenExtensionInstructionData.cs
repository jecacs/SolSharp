using SolSharp.Core.Primitives;

namespace SolSharp.Programs;

/// <summary>A strictly decoded Token-2022 extension instruction. The outer and inner tags identify the variant.</summary>
public abstract class TokenExtensionInstructionData
{
    internal TokenExtensionInstructionData(byte discriminator, byte extensionDiscriminator, string name, ReadOnlyMemory<byte> payload)
    {
        Discriminator = discriminator;
        ExtensionInstructionDiscriminator = extensionDiscriminator;
        Name = name;
        Payload = payload;
    }

    /// <summary>The outer Token-2022 instruction tag.</summary>
    public byte Discriminator { get; }

    /// <summary>The inner extension instruction tag.</summary>
    public byte ExtensionInstructionDiscriminator { get; }

    /// <summary>The upstream extension variant name.</summary>
    public string Name { get; }

    /// <summary>The owned wire fields following both instruction tags.</summary>
    public ReadOnlyMemory<byte> Payload { get; }
}

/// <summary>Transfer-fee instruction fields. Nullable properties apply only to the named variant.</summary>
public sealed class TokenTransferFeeInstructionData : TokenExtensionInstructionData
{
    internal TokenTransferFeeInstructionData(byte outer, byte inner, string name, ReadOnlyMemory<byte> payload)
        : base(outer, inner, name, payload)
    {
    }

    /// <summary>The optional configuration authority for InitializeTransferFeeConfig.</summary>
    public PublicKey? TransferFeeConfigAuthority { get; internal set; }

    /// <summary>The optional withheld-fee authority for InitializeTransferFeeConfig.</summary>
    public PublicKey? WithdrawWithheldAuthority { get; internal set; }

    /// <summary>The fee basis points for initialize or set-fee data.</summary>
    public ushort? TransferFeeBasisPoints { get; internal set; }

    /// <summary>The maximum fee in raw token units for initialize or set-fee data.</summary>
    public ulong? MaximumFee { get; internal set; }

    /// <summary>The transfer amount for TransferCheckedWithFee.</summary>
    public ulong? Amount { get; internal set; }

    /// <summary>The expected decimals for TransferCheckedWithFee.</summary>
    public byte? Decimals { get; internal set; }

    /// <summary>The expected fee for TransferCheckedWithFee.</summary>
    public ulong? Fee { get; internal set; }

    /// <summary>The source-account count for WithdrawWithheldTokensFromAccounts.</summary>
    public byte? TokenAccountCount { get; internal set; }
}

/// <summary>Confidential-transfer wire fields. Ciphertexts and keys are opaque POD bytes; no proof is verified.</summary>
public sealed class TokenConfidentialTransferInstructionData : TokenExtensionInstructionData
{
    internal TokenConfidentialTransferInstructionData(byte outer, byte inner, string name, ReadOnlyMemory<byte> payload)
        : base(outer, inner, name, payload)
    {
    }

    /// <summary>The optional confidential mint authority for InitializeMint.</summary>
    public PublicKey? Authority { get; internal set; }

    /// <summary>The approval policy for InitializeMint or UpdateMint.</summary>
    public bool? AutoApproveNewAccounts { get; internal set; }

    /// <summary>The optional 32-byte auditor key for InitializeMint or UpdateMint; all zero bytes encode none.</summary>
    public ReadOnlyMemory<byte>? AuditorElGamalPublicKey { get; internal set; }

    /// <summary>The 36-byte decryptable zero balance for ConfigureAccount.</summary>
    public ReadOnlyMemory<byte>? DecryptableZeroBalance { get; internal set; }

    /// <summary>The maximum credit counter for ConfigureAccount.</summary>
    public ulong? MaximumPendingBalanceCreditCounter { get; internal set; }

    /// <summary>The signed proof offset for ConfigureAccount or EmptyAccount; zero selects a context account.</summary>
    public sbyte? ProofInstructionOffset { get; internal set; }

    /// <summary>The raw token amount for Deposit or Withdraw.</summary>
    public ulong? Amount { get; internal set; }

    /// <summary>The expected decimals for Deposit or Withdraw.</summary>
    public byte? Decimals { get; internal set; }

    /// <summary>The 36-byte updated balance for Withdraw, Transfer, TransferWithFee or ApplyPendingBalance.</summary>
    public ReadOnlyMemory<byte>? NewDecryptableAvailableBalance { get; internal set; }

    /// <summary>The 64-byte low transfer-amount auditor ciphertext for Transfer or TransferWithFee.</summary>
    public ReadOnlyMemory<byte>? AuditorCiphertextLow { get; internal set; }

    /// <summary>The 64-byte high transfer-amount auditor ciphertext for Transfer or TransferWithFee.</summary>
    public ReadOnlyMemory<byte>? AuditorCiphertextHigh { get; internal set; }

    /// <summary>The signed equality-proof offset for Withdraw or transfer variants.</summary>
    public sbyte? EqualityProofInstructionOffset { get; internal set; }

    /// <summary>The signed transfer ciphertext-validity proof offset for transfer variants.</summary>
    public sbyte? CiphertextValidityProofInstructionOffset { get; internal set; }

    /// <summary>The signed fee-sigma proof offset for TransferWithFee.</summary>
    public sbyte? FeeSigmaProofInstructionOffset { get; internal set; }

    /// <summary>The signed fee ciphertext-validity proof offset for TransferWithFee.</summary>
    public sbyte? FeeCiphertextValidityProofInstructionOffset { get; internal set; }

    /// <summary>The signed range-proof offset for Withdraw or transfer variants.</summary>
    public sbyte? RangeProofInstructionOffset { get; internal set; }

    /// <summary>The expected credit counter for ApplyPendingBalance.</summary>
    public ulong? ExpectedPendingBalanceCreditCounter { get; internal set; }
}

/// <summary>Default-account-state instruction fields.</summary>
public sealed class TokenDefaultAccountStateInstructionData : TokenExtensionInstructionData
{
    internal TokenDefaultAccountStateInstructionData(byte outer, byte inner, string name, ReadOnlyMemory<byte> payload)
        : base(outer, inner, name, payload)
    {
    }

    /// <summary>The default state encoded by Initialize or Update.</summary>
    public DefaultTokenAccountState State { get; internal set; }
}

/// <summary>An Enable or Disable instruction in the memo-transfer or CPI-guard family.</summary>
public sealed class TokenToggleInstructionData : TokenExtensionInstructionData
{
    internal TokenToggleInstructionData(byte outer, byte inner, string name, ReadOnlyMemory<byte> payload)
        : base(outer, inner, name, payload)
    {
    }

    /// <summary>Whether the instruction enables the account feature.</summary>
    public bool Enabled { get; internal set; }
}

/// <summary>Interest-bearing mint instruction fields.</summary>
public sealed class TokenInterestBearingInstructionData : TokenExtensionInstructionData
{
    internal TokenInterestBearingInstructionData(byte outer, byte inner, string name, ReadOnlyMemory<byte> payload)
        : base(outer, inner, name, payload)
    {
    }

    /// <summary>The optional rate authority for Initialize.</summary>
    public PublicKey? RateAuthority { get; internal set; }

    /// <summary>The signed interest rate in basis points.</summary>
    public short Rate { get; internal set; }
}

/// <summary>Transfer-hook, metadata-pointer, group-pointer or group-member-pointer instruction fields.</summary>
public sealed class TokenPointerInstructionData : TokenExtensionInstructionData
{
    internal TokenPointerInstructionData(byte outer, byte inner, string name, ReadOnlyMemory<byte> payload)
        : base(outer, inner, name, payload)
    {
    }

    /// <summary>The optional configuration authority for Initialize.</summary>
    public PublicKey? Authority { get; internal set; }

    /// <summary>The optional program ID, metadata address, group address or member address for Initialize or Update.</summary>
    public PublicKey? Address { get; internal set; }
}

/// <summary>Confidential transfer-fee instruction fields; POD bytes are exposed without cryptographic interpretation.</summary>
public sealed class TokenConfidentialTransferFeeInstructionData : TokenExtensionInstructionData
{
    internal TokenConfidentialTransferFeeInstructionData(byte outer, byte inner, string name, ReadOnlyMemory<byte> payload)
        : base(outer, inner, name, payload)
    {
    }

    /// <summary>The optional authority for InitializeConfidentialTransferFeeConfig.</summary>
    public PublicKey? Authority { get; internal set; }

    /// <summary>The 32-byte withheld-fee ElGamal key for InitializeConfidentialTransferFeeConfig.</summary>
    public ReadOnlyMemory<byte>? WithdrawWithheldAuthorityElGamalPublicKey { get; internal set; }

    /// <summary>The source-account count for WithdrawWithheldTokensFromAccounts.</summary>
    public byte? TokenAccountCount { get; internal set; }

    /// <summary>The signed equality-proof offset for either withdrawal variant.</summary>
    public sbyte? ProofInstructionOffset { get; internal set; }

    /// <summary>The 36-byte updated balance for either withdrawal variant.</summary>
    public ReadOnlyMemory<byte>? NewDecryptableAvailableBalance { get; internal set; }
}

/// <summary>Confidential mint/burn instruction fields; POD bytes are exposed without proof verification.</summary>
public sealed class TokenConfidentialMintBurnInstructionData : TokenExtensionInstructionData
{
    internal TokenConfidentialMintBurnInstructionData(byte outer, byte inner, string name, ReadOnlyMemory<byte> payload)
        : base(outer, inner, name, payload)
    {
    }

    /// <summary>The 32-byte supply key for InitializeMint or RotateSupplyElGamalPubkey.</summary>
    public ReadOnlyMemory<byte>? SupplyElGamalPublicKey { get; internal set; }

    /// <summary>The 36-byte supply for InitializeMint, UpdateDecryptableSupply or Mint.</summary>
    public ReadOnlyMemory<byte>? DecryptableSupply { get; internal set; }

    /// <summary>The signed proof offset for RotateSupplyElGamalPubkey.</summary>
    public sbyte? ProofInstructionOffset { get; internal set; }

    /// <summary>The ciphertexts and split-proof offsets for Mint or Burn.</summary>
    public TokenConfidentialOperationData? Operation { get; internal set; }
}

/// <summary>Scaled-UI-amount mint instruction fields.</summary>
public sealed class TokenScaledUiAmountInstructionData : TokenExtensionInstructionData
{
    internal TokenScaledUiAmountInstructionData(byte outer, byte inner, string name, ReadOnlyMemory<byte> payload)
        : base(outer, inner, name, payload)
    {
    }

    /// <summary>The optional authority for Initialize.</summary>
    public PublicKey? Authority { get; internal set; }

    /// <summary>The little-endian IEEE 754 multiplier, preserved without semantic validation.</summary>
    public double Multiplier { get; internal set; }

    /// <summary>The signed Unix timestamp for UpdateMultiplier.</summary>
    public long? EffectiveTimestamp { get; internal set; }
}

/// <summary>Pausable mint instruction fields.</summary>
public sealed class TokenPausableInstructionData : TokenExtensionInstructionData
{
    internal TokenPausableInstructionData(byte outer, byte inner, string name, ReadOnlyMemory<byte> payload)
        : base(outer, inner, name, payload)
    {
    }

    /// <summary>The authority for Initialize; absent for Pause or Resume.</summary>
    public PublicKey? Authority { get; internal set; }
}

/// <summary>Permissioned-burn instruction fields.</summary>
public sealed class TokenPermissionedBurnInstructionData : TokenExtensionInstructionData
{
    internal TokenPermissionedBurnInstructionData(byte outer, byte inner, string name, ReadOnlyMemory<byte> payload)
        : base(outer, inner, name, payload)
    {
    }

    /// <summary>The required permissioned-burn authority for Initialize.</summary>
    public PublicKey? Authority { get; internal set; }

    /// <summary>The raw burn amount for Burn or BurnChecked.</summary>
    public ulong? Amount { get; internal set; }

    /// <summary>The expected decimals for BurnChecked.</summary>
    public byte? Decimals { get; internal set; }

    /// <summary>The ciphertexts and split-proof offsets for ConfidentialBurn.</summary>
    public TokenConfidentialOperationData? Operation { get; internal set; }
}

/// <summary>The shared 167-byte ciphertext and proof-offset layout used for confidential minting and burning.</summary>
public sealed class TokenConfidentialOperationData
{
    internal TokenConfidentialOperationData(ReadOnlyMemory<byte> payload)
    {
        DecryptableBalance = payload[..36];
        AuditorCiphertextLow = payload.Slice(36, 64);
        AuditorCiphertextHigh = payload.Slice(100, 64);
        EqualityProofInstructionOffset = unchecked((sbyte)payload.Span[164]);
        CiphertextValidityProofInstructionOffset = unchecked((sbyte)payload.Span[165]);
        RangeProofInstructionOffset = unchecked((sbyte)payload.Span[166]);
    }

    /// <summary>The 36-byte updated decryptable supply for minting, or available balance for burning.</summary>
    public ReadOnlyMemory<byte> DecryptableBalance { get; }

    /// <summary>The 64-byte low amount auditor ciphertext.</summary>
    public ReadOnlyMemory<byte> AuditorCiphertextLow { get; }

    /// <summary>The 64-byte high amount auditor ciphertext.</summary>
    public ReadOnlyMemory<byte> AuditorCiphertextHigh { get; }

    /// <summary>The signed equality-proof offset; zero selects a proof context account.</summary>
    public sbyte EqualityProofInstructionOffset { get; }

    /// <summary>The signed ciphertext-validity proof offset; zero selects a proof context account.</summary>
    public sbyte CiphertextValidityProofInstructionOffset { get; }

    /// <summary>The signed range-proof offset; zero selects a proof context account.</summary>
    public sbyte RangeProofInstructionOffset { get; }
}
