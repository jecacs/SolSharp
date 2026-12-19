using System.Buffers.Binary;
using SolSharp.Core.Primitives;

namespace SolSharp.Programs;

public static partial class Token2022Program
{
    /// <summary>
    /// Strictly decodes the complete data of one of the fifteen Token-2022 extension instruction families.
    /// Requires exact canonical field lengths, known tags, canonical booleans and valid state enum values.
    /// POD ciphertexts, keys and floating-point values are preserved without cryptographic or runtime validation.
    /// </summary>
    /// <param name="data">Complete instruction data, including the outer token and inner extension tags.</param>
    /// <returns>The typed extension fields, or <c>null</c> for unsupported, truncated or noncanonical data.</returns>
    public static TokenExtensionInstructionData? DecodeExtensionInstructionData(ReadOnlySpan<byte> data)
    {
        if (data.Length < 2 || !TryGetExtensionInstructionName(data[0], data[1], data[2..], out var name))
            return null;
        return DecodeExtensionFields(data[0], data[1], name, data[2..].ToArray());
    }

    internal static TokenExtensionInstructionData? DecodeExtensionPayload(byte outer, ReadOnlyMemory<byte> payload)
    {
        if (payload.IsEmpty || !TryGetExtensionInstructionName(outer, payload.Span[0], payload.Span[1..], out var name))
            return null;
        return DecodeExtensionFields(outer, payload.Span[0], name, payload[1..]);
    }

    private static bool TryGetExtensionInstructionName(byte outer, byte inner, ReadOnlySpan<byte> fields, out string name)
    {
        var shape = (outer, inner) switch
        {
            (26, 0) => ("InitializeTransferFeeConfig", -2),
            (26, 1) => ("TransferCheckedWithFee", 17),
            (26, 2) => ("WithdrawWithheldTokensFromMint", 0),
            (26, 3) => ("WithdrawWithheldTokensFromAccounts", 1),
            (26, 4) => ("HarvestWithheldTokensToMint", 0),
            (26, 5) => ("SetTransferFee", 10),
            (27, 0) => ("InitializeMint", 65),
            (27, 1) => ("UpdateMint", 33),
            (27, 2) => ("ConfigureAccount", 45),
            (27, 3) => ("ApproveAccount", 0),
            (27, 4) => ("EmptyAccount", 1),
            (27, 5) => ("Deposit", 9),
            (27, 6) => ("Withdraw", 47),
            (27, 7) => ("Transfer", 167),
            (27, 8) => ("ApplyPendingBalance", 44),
            (27, 9) => ("EnableConfidentialCredits", 0),
            (27, 10) => ("DisableConfidentialCredits", 0),
            (27, 11) => ("EnableNonConfidentialCredits", 0),
            (27, 12) => ("DisableNonConfidentialCredits", 0),
            (27, 13) => ("TransferWithFee", 169),
            (27, 14) => ("ConfigureAccountWithRegistry", 0),
            (28, 0) => ("Initialize", 1),
            (28, 1) => ("Update", 1),
            (30 or 34, 0) => ("Enable", 0),
            (30 or 34, 1) => ("Disable", 0),
            (33, 0) => ("Initialize", 34),
            (33, 1) => ("UpdateRate", 2),
            (36 or 39 or 40 or 41, 0) => ("Initialize", 64),
            (36 or 39 or 40 or 41, 1) => ("Update", 32),
            (37, 0) => ("InitializeConfidentialTransferFeeConfig", 64),
            (37, 1) => ("WithdrawWithheldTokensFromMint", 37),
            (37, 2) => ("WithdrawWithheldTokensFromAccounts", 38),
            (37, 3) => ("HarvestWithheldTokensToMint", 0),
            (37, 4) => ("EnableHarvestToMint", 0),
            (37, 5) => ("DisableHarvestToMint", 0),
            (42, 0) => ("InitializeMint", 68),
            (42, 1) => ("RotateSupplyElGamalPubkey", 33),
            (42, 2) => ("UpdateDecryptableSupply", 36),
            (42, 3) => ("Mint", 167),
            (42, 4) => ("Burn", 167),
            (42, 5) => ("ApplyPendingBurn", 0),
            (43, 0) => ("Initialize", 40),
            (43, 1) => ("UpdateMultiplier", 16),
            (44, 0) => ("Initialize", 32),
            (44, 1) => ("Pause", 0),
            (44, 2) => ("Resume", 0),
            (46, 0) => ("Initialize", 32),
            (46, 1) => ("Burn", 8),
            (46, 2) => ("BurnChecked", 9),
            (46, 3) => ("ConfidentialBurn", 167),
            _ => (string.Empty, -1)
        };
        name = shape.Item1;
        if (shape.Item2 == -2)
        {
            var offset = 0;
            return TryReadFeeAuthority(fields, ref offset, out _) &&
                TryReadFeeAuthority(fields, ref offset, out _) && fields.Length - offset == 10;
        }

        if (shape.Item2 < 0 || fields.Length != shape.Item2)
            return false;
        return (outer, inner) switch
        {
            (27, 0) => fields[32] <= 1,
            (27, 1) => fields[0] <= 1,
            (28, _) => fields[0] <= (byte)DefaultTokenAccountState.Frozen,
            _ => true
        };
    }

    private static TokenExtensionInstructionData DecodeExtensionFields(byte outer, byte inner, string name, ReadOnlyMemory<byte> fields)
    {
        var span = fields.Span;
        switch (outer)
        {
            case 26:
                var fee = new TokenTransferFeeInstructionData(outer, inner, name, fields);
                switch (inner)
                {
                    case 0:
                        var offset = 0;
                        _ = TryReadFeeAuthority(span, ref offset, out var configAuthority);
                        _ = TryReadFeeAuthority(span, ref offset, out var withdrawAuthority);
                        fee.TransferFeeConfigAuthority = configAuthority;
                        fee.WithdrawWithheldAuthority = withdrawAuthority;
                        fee.TransferFeeBasisPoints = BinaryPrimitives.ReadUInt16LittleEndian(span[offset..]);
                        fee.MaximumFee = BinaryPrimitives.ReadUInt64LittleEndian(span[(offset + 2)..]);
                        break;
                    case 1:
                        fee.Amount = BinaryPrimitives.ReadUInt64LittleEndian(span);
                        fee.Decimals = span[8];
                        fee.Fee = BinaryPrimitives.ReadUInt64LittleEndian(span[9..]);
                        break;
                    case 3:
                        fee.TokenAccountCount = span[0];
                        break;
                    case 5:
                        fee.TransferFeeBasisPoints = BinaryPrimitives.ReadUInt16LittleEndian(span);
                        fee.MaximumFee = BinaryPrimitives.ReadUInt64LittleEndian(span[2..]);
                        break;
                }

                return fee;
            case 27:
                return DecodeConfidentialTransferFields(inner, name, fields);
            case 28:
                return new TokenDefaultAccountStateInstructionData(outer, inner, name, fields) { State = (DefaultTokenAccountState)span[0] };
            case 30:
            case 34:
                return new TokenToggleInstructionData(outer, inner, name, fields) { Enabled = inner == 0 };
            case 33:
                return new TokenInterestBearingInstructionData(outer, inner, name, fields)
                {
                    RateAuthority = inner == 0 ? ReadNullableInstructionKey(span) : null,
                    Rate = BinaryPrimitives.ReadInt16LittleEndian(span[(inner == 0 ? 32 : 0)..])
                };
            case 36:
            case 39:
            case 40:
            case 41:
                return new TokenPointerInstructionData(outer, inner, name, fields)
                {
                    Authority = inner == 0 ? ReadNullableInstructionKey(span) : null,
                    Address = ReadNullableInstructionKey(span[(inner == 0 ? 32 : 0)..])
                };
            case 37:
                var confidentialFee = new TokenConfidentialTransferFeeInstructionData(outer, inner, name, fields);
                if (inner == 0)
                {
                    confidentialFee.Authority = ReadNullableInstructionKey(span);
                    confidentialFee.WithdrawWithheldAuthorityElGamalPublicKey = fields[32..];
                }
                else if (inner is 1 or 2)
                {
                    var offset = inner == 1 ? 0 : 1;
                    confidentialFee.TokenAccountCount = inner == 2 ? span[0] : null;
                    confidentialFee.ProofInstructionOffset = unchecked((sbyte)span[offset]);
                    confidentialFee.NewDecryptableAvailableBalance = fields[(offset + 1)..];
                }

                return confidentialFee;
            case 42:
                var mintBurn = new TokenConfidentialMintBurnInstructionData(outer, inner, name, fields);
                switch (inner)
                {
                    case 0:
                        mintBurn.SupplyElGamalPublicKey = fields[..32];
                        mintBurn.DecryptableSupply = fields[32..];
                        break;
                    case 1:
                        mintBurn.SupplyElGamalPublicKey = fields[..32];
                        mintBurn.ProofInstructionOffset = unchecked((sbyte)span[32]);
                        break;
                    case 2:
                        mintBurn.DecryptableSupply = fields;
                        break;
                    case 3:
                    case 4:
                        mintBurn.Operation = new(fields);
                        if (inner == 3)
                            mintBurn.DecryptableSupply = fields[..36];
                        break;
                }

                return mintBurn;
            case 43:
                return new TokenScaledUiAmountInstructionData(outer, inner, name, fields)
                {
                    Authority = inner == 0 ? ReadNullableInstructionKey(span) : null,
                    Multiplier = BinaryPrimitives.ReadDoubleLittleEndian(span[(inner == 0 ? 32 : 0)..]),
                    EffectiveTimestamp = inner == 1 ? BinaryPrimitives.ReadInt64LittleEndian(span[8..]) : null
                };
            case 44:
                return new TokenPausableInstructionData(outer, inner, name, fields)
                {
                    Authority = inner == 0 ? new PublicKey(span) : null
                };
            case 46:
                return new TokenPermissionedBurnInstructionData(outer, inner, name, fields)
                {
                    Authority = inner == 0 ? new PublicKey(span) : null,
                    Amount = inner is 1 or 2 ? BinaryPrimitives.ReadUInt64LittleEndian(span) : null,
                    Decimals = inner == 2 ? span[8] : null,
                    Operation = inner == 3 ? new(fields) : null
                };
            default:
                throw new InvalidOperationException("The extension family was not validated.");
        }
    }

    private static TokenConfidentialTransferInstructionData DecodeConfidentialTransferFields(byte inner, string name, ReadOnlyMemory<byte> fields)
    {
        var decoded = new TokenConfidentialTransferInstructionData(27, inner, name, fields);
        var span = fields.Span;
        switch (inner)
        {
            case 0:
            case 1:
                var offset = inner == 0 ? 32 : 0;
                if (inner == 0)
                    decoded.Authority = ReadNullableInstructionKey(span);
                decoded.AutoApproveNewAccounts = span[offset] == 1;
                var auditor = fields[(offset + 1)..];
                decoded.AuditorElGamalPublicKey = auditor.Span.IndexOfAnyExcept((byte)0) < 0 ? (ReadOnlyMemory<byte>?)null : auditor;
                break;
            case 2:
                decoded.DecryptableZeroBalance = fields[..36];
                decoded.MaximumPendingBalanceCreditCounter = BinaryPrimitives.ReadUInt64LittleEndian(span[36..]);
                decoded.ProofInstructionOffset = unchecked((sbyte)span[44]);
                break;
            case 4:
                decoded.ProofInstructionOffset = unchecked((sbyte)span[0]);
                break;
            case 5:
            case 6:
                decoded.Amount = BinaryPrimitives.ReadUInt64LittleEndian(span);
                decoded.Decimals = span[8];
                if (inner == 6)
                {
                    decoded.NewDecryptableAvailableBalance = fields.Slice(9, 36);
                    decoded.EqualityProofInstructionOffset = unchecked((sbyte)span[45]);
                    decoded.RangeProofInstructionOffset = unchecked((sbyte)span[46]);
                }

                break;
            case 7:
            case 13:
                decoded.NewDecryptableAvailableBalance = fields[..36];
                decoded.AuditorCiphertextLow = fields.Slice(36, 64);
                decoded.AuditorCiphertextHigh = fields.Slice(100, 64);
                decoded.EqualityProofInstructionOffset = unchecked((sbyte)span[164]);
                decoded.CiphertextValidityProofInstructionOffset = unchecked((sbyte)span[165]);
                if (inner == 13)
                {
                    decoded.FeeSigmaProofInstructionOffset = unchecked((sbyte)span[166]);
                    decoded.FeeCiphertextValidityProofInstructionOffset = unchecked((sbyte)span[167]);
                }

                decoded.RangeProofInstructionOffset = unchecked((sbyte)span[^1]);
                break;
            case 8:
                decoded.ExpectedPendingBalanceCreditCounter = BinaryPrimitives.ReadUInt64LittleEndian(span);
                decoded.NewDecryptableAvailableBalance = fields[8..];
                break;
        }

        return decoded;
    }

    private static PublicKey? ReadNullableInstructionKey(ReadOnlySpan<byte> data)
    {
        var key = data[..PublicKey.Length];
        return key.IndexOfAnyExcept((byte)0) < 0 ? null : new PublicKey(key);
    }

    private static bool TryReadFeeAuthority(ReadOnlySpan<byte> data, ref int offset, out PublicKey? authority)
    {
        authority = null;
        if (offset >= data.Length)
            return false;
        var tag = data[offset++];
        if (tag == 0)
            return true;
        if (tag != 1 || data.Length - offset < PublicKey.Length)
            return false;
        authority = new PublicKey(data.Slice(offset, PublicKey.Length));
        offset += PublicKey.Length;
        return true;
    }
}
