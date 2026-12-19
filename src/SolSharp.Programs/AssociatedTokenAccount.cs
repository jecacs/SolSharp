using System.Buffers.Binary;
using SolSharp.Core.Constants;
using SolSharp.Core.Primitives;

namespace SolSharp.Programs;

/// <summary>Derives Associated Token Account (ATA) addresses - the canonical token account a wallet holds for a mint.</summary>
public static class AssociatedTokenAccount
{
    /// <summary>The Associated Token Account program's address.</summary>
    public static readonly PublicKey ProgramId = PublicKey.Parse(SolanaProgramIds.AssociatedTokenProgram);

    private const int MaxMultisigSigners = 11;

    private static readonly PublicKey DefaultTokenProgram = PublicKey.Parse(SolanaProgramIds.TokenProgram);

    /// <summary>Decodes an ATA instruction tag.</summary>
    /// <param name="data">
    /// Complete ATA instruction data. Empty data is the original encoding the program still accepts and
    /// decodes as <c>Create</c>, so historical instructions classify the same way the program does.
    /// </param>
    /// <returns><c>Create</c>, <c>CreateIdempotent</c>, <c>RecoverNested</c>, or <c>CreateWithArgs</c>; otherwise <c>null</c>.</returns>
    public static string? DecodeInstructionData(ReadOnlySpan<byte> data)
        => data.Length switch
        {
            0 => "Create",
            1 => data[0] switch
            {
                0 => "Create",
                1 => "CreateIdempotent",
                2 => "RecoverNested",
                _ => null
            },
            7 when data[0] == 3 && data[1] <= 1 => "CreateWithArgs",
            _ => null
        };

    /// <summary>Derives the associated token account address holding <paramref name="mint"/> for <paramref name="owner"/>.</summary>
    /// <param name="owner">The wallet that owns the token account.</param>
    /// <param name="mint">The token mint.</param>
    /// <param name="tokenProgram">The token program; SPL Token by default, or pass Token-2022 for its mints.</param>
    /// <returns>The associated token account address.</returns>
    public static PublicKey GetAddress(PublicKey owner, PublicKey mint, PublicKey? tokenProgram = null)
    {
        var program = tokenProgram ?? DefaultTokenProgram;
        byte[][] seeds = [owner.ToBytes(), program.ToBytes(), mint.ToBytes()];
        return ProgramDerivedAddress.FindProgramAddress(seeds, ProgramId).Address;
    }

    /// <summary>Builds the instruction that creates the associated token account for <paramref name="owner"/> and <paramref name="mint"/>.</summary>
    /// <param name="payer">The account that funds the new token account; signs the transaction.</param>
    /// <param name="owner">The wallet that will own the token account.</param>
    /// <param name="mint">The token mint.</param>
    /// <param name="tokenProgram">The token program; SPL Token by default, or pass Token-2022 for its mints.</param>
    /// <returns>The create-account instruction.</returns>
    public static Instruction Create(PublicKey payer, PublicKey owner, PublicKey mint, PublicKey? tokenProgram = null)
        => Build(payer, owner, mint, tokenProgram, data: [0]);

    /// <summary>
    /// Builds the idempotent create instruction: like <see cref="Create"/>, but succeeds as a no-op when the
    /// associated token account already exists instead of failing the transaction.
    /// </summary>
    /// <param name="payer">The account that funds the new token account; signs the transaction.</param>
    /// <param name="owner">The wallet that will own the token account.</param>
    /// <param name="mint">The token mint.</param>
    /// <param name="tokenProgram">The token program; SPL Token by default, or pass Token-2022 for its mints.</param>
    /// <returns>The createIdempotent instruction.</returns>
    public static Instruction CreateIdempotent(PublicKey payer, PublicKey owner, PublicKey mint, PublicKey? tokenProgram = null)
        => Build(payer, owner, mint, tokenProgram, data: [1]);

    /// <summary>Creates an ATA using the optimized interface with a derived bump hint.</summary>
    /// <param name="payer">The writable funding signer.</param>
    /// <param name="owner">The wallet that will own the token account.</param>
    /// <param name="mint">The token mint.</param>
    /// <param name="mode">Whether an existing account is an error or an idempotent success.</param>
    /// <param name="accountLength">The Token-2022 allocation hint, including ImmutableOwner; zero omits the hint. SPL Token ignores it.</param>
    /// <param name="includeRentSysvar">Whether to include the optional rent sysvar; the upstream builder defaults to true.</param>
    /// <param name="tokenProgram">The token program, defaulting to SPL Token.</param>
    /// <returns>The seven-byte CreateWithArgs instruction.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The creation mode is unknown, or an Always-mode Token-2022 hint is nonzero and below 170 bytes or exactly 355 bytes.</exception>
    /// <remarks>
    /// Requires a deployed ATA program supporting tag 3. New Token-2022 accounts need at least 170 bytes
    /// for ImmutableOwner and cannot use the 355-byte multisig length. The mint may require additional
    /// extensions, and runtime allocation limits still apply. Idempotent mode preserves every hint:
    /// a valid existing ATA succeeds before the processor reads the hint, while new accounts must satisfy
    /// the same size requirements. SPL Token ignores the hint in both modes.
    /// </remarks>
    public static Instruction CreateWithArgs(
        PublicKey payer,
        PublicKey owner,
        PublicKey mint,
        AssociatedTokenAccountCreateMode mode,
        uint accountLength = 0,
        bool includeRentSysvar = true,
        PublicKey? tokenProgram = null)
    {
        if (mode is not AssociatedTokenAccountCreateMode.Always and not AssociatedTokenAccountCreateMode.Idempotent)
            throw new ArgumentOutOfRangeException(nameof(mode), mode, "Unknown ATA creation mode.");

        var program = tokenProgram ?? DefaultTokenProgram;
        if (mode == AssociatedTokenAccountCreateMode.Always &&
            program == Token2022Program.ProgramId &&
            accountLength != 0 &&
            (accountLength < 170 || accountLength == TokenMultisigState.Length))
        {
            throw new ArgumentOutOfRangeException(
                nameof(accountLength), accountLength, "A new Token-2022 ATA needs at least 170 bytes and cannot use the multisig length.");
        }

        byte[][] seeds = [owner.ToBytes(), program.ToBytes(), mint.ToBytes()];
        var (address, bump) = ProgramDerivedAddress.FindProgramAddress(seeds, ProgramId);
        var accounts = CreateAccounts(payer, owner, mint, program, address);
        if (includeRentSysvar)
            accounts.Add(AccountMeta.Readonly(PublicKey.Parse(Sysvars.Rent)));

        byte[] data = [3, (byte)mode, bump, 0, 0, 0, 0];
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(3), accountLength);
        return new() { ProgramId = ProgramId, Accounts = accounts, Data = data };
    }

    /// <summary>
    /// Recovers tokens and lamports from an accidentally nested associated token account into the wallet's
    /// canonical associated token account.
    /// </summary>
    /// <param name="wallet">The wallet that owns the outer associated token account; writable and signs.</param>
    /// <param name="ownerMint">The mint of the outer associated token account.</param>
    /// <param name="nestedMint">The mint held by the nested associated token account.</param>
    /// <param name="tokenProgram">The token program; SPL Token by default, or pass Token-2022 for its mints.</param>
    /// <returns>The recover-nested instruction.</returns>
    public static Instruction RecoverNested(
        PublicKey wallet,
        PublicKey ownerMint,
        PublicKey nestedMint,
        PublicKey? tokenProgram = null)
        => RecoverNestedWithTokenProgramsAndSigners(
            wallet, ownerMint, nestedMint, tokenProgram ?? DefaultTokenProgram, tokenProgram ?? DefaultTokenProgram, []);

    /// <summary>Recovers nested tokens when the owner and nested mints use different token programs.</summary>
    /// <param name="wallet">The writable wallet signer.</param>
    /// <param name="ownerMint">The outer account's mint.</param>
    /// <param name="nestedMint">The nested account's mint.</param>
    /// <param name="ownerTokenProgram">The outer mint's token program.</param>
    /// <param name="nestedTokenProgram">The nested mint's token program.</param>
    /// <returns>The recover-nested instruction with an extra program account when needed.</returns>
    /// <remarks>Requires a deployed ATA program supporting mixed token programs.</remarks>
    public static Instruction RecoverNestedWithTokenPrograms(
        PublicKey wallet,
        PublicKey ownerMint,
        PublicKey nestedMint,
        PublicKey ownerTokenProgram,
        PublicKey nestedTokenProgram)
        => RecoverNestedWithTokenProgramsAndSigners(wallet, ownerMint, nestedMint, ownerTokenProgram, nestedTokenProgram, []);

    /// <summary>Recovers nested tokens for a multisig wallet under one token program.</summary>
    /// <param name="wallet">The writable wallet; signs only when the signer list is empty.</param>
    /// <param name="ownerMint">The outer account's mint.</param>
    /// <param name="nestedMint">The nested account's mint.</param>
    /// <param name="signers">The multisig signer addresses, in instruction order; empty selects a single-owner wallet.</param>
    /// <param name="tokenProgram">The token program, defaulting to SPL Token.</param>
    /// <returns>The recover-nested instruction.</returns>
    /// <exception cref="ArgumentNullException">The signer list is null.</exception>
    /// <exception cref="ArgumentException">The signer count exceeds the SPL multisig maximum of eleven.</exception>
    /// <remarks>Requires a deployed ATA program supporting multisig recovery.</remarks>
    public static Instruction RecoverNestedWithSigners(
        PublicKey wallet,
        PublicKey ownerMint,
        PublicKey nestedMint,
        IReadOnlyList<PublicKey> signers,
        PublicKey? tokenProgram = null)
        => RecoverNestedWithTokenProgramsAndSigners(
            wallet, ownerMint, nestedMint, tokenProgram ?? DefaultTokenProgram, tokenProgram ?? DefaultTokenProgram, signers);

    /// <summary>Recovers nested tokens with independently selected token programs and optional multisig signers.</summary>
    /// <param name="wallet">The writable wallet; signs only when the signer list is empty.</param>
    /// <param name="ownerMint">The outer account's mint.</param>
    /// <param name="nestedMint">The nested account's mint.</param>
    /// <param name="ownerTokenProgram">The outer mint's token program.</param>
    /// <param name="nestedTokenProgram">The nested mint's token program.</param>
    /// <param name="signers">The multisig signer addresses, in instruction order; empty selects a single-owner wallet.</param>
    /// <returns>The recover-nested instruction with signers starting at account index eight.</returns>
    /// <exception cref="ArgumentNullException">The signer list is null.</exception>
    /// <exception cref="ArgumentException">The signer count exceeds the SPL multisig maximum of eleven.</exception>
    /// <remarks>Requires a deployed ATA program supporting mixed token programs and multisig recovery.</remarks>
    public static Instruction RecoverNestedWithTokenProgramsAndSigners(
        PublicKey wallet,
        PublicKey ownerMint,
        PublicKey nestedMint,
        PublicKey ownerTokenProgram,
        PublicKey nestedTokenProgram,
        IReadOnlyList<PublicKey> signers)
    {
        ArgumentNullException.ThrowIfNull(signers);
        var signerCount = signers.Count;
        if ((uint)signerCount > MaxMultisigSigners)
            throw new ArgumentException($"An SPL multisig supports at most {MaxMultisigSigners} member signer accounts.", nameof(signers));

        var ownerAssociatedAccount = GetAddress(wallet, ownerMint, ownerTokenProgram);
        var destinationAssociatedAccount = GetAddress(wallet, nestedMint, nestedTokenProgram);
        var nestedAssociatedAccount = GetAddress(ownerAssociatedAccount, nestedMint, nestedTokenProgram);
        var accounts = new List<AccountMeta>
        {
            AccountMeta.Writable(nestedAssociatedAccount),
            AccountMeta.Readonly(nestedMint),
            AccountMeta.Writable(destinationAssociatedAccount),
            AccountMeta.Readonly(ownerAssociatedAccount),
            AccountMeta.Readonly(ownerMint),
            signerCount == 0 ? AccountMeta.WritableSigner(wallet) : AccountMeta.Writable(wallet),
            AccountMeta.Readonly(ownerTokenProgram)
        };
        if (ownerTokenProgram != nestedTokenProgram || signerCount != 0)
            accounts.Add(AccountMeta.Readonly(nestedTokenProgram));
        for (var i = 0; i < signerCount; i++)
            accounts.Add(AccountMeta.ReadonlySigner(signers[i]));
        return new() { ProgramId = ProgramId, Accounts = accounts, Data = [2] };
    }

    private static Instruction Build(PublicKey payer, PublicKey owner, PublicKey mint, PublicKey? tokenProgram, byte[] data)
    {
        var program = tokenProgram ?? DefaultTokenProgram;
        var address = GetAddress(owner, mint, program);

        return new()
        {
            ProgramId = ProgramId,
            Accounts = CreateAccounts(payer, owner, mint, program, address),
            Data = data
        };
    }

    private static List<AccountMeta> CreateAccounts(PublicKey payer, PublicKey owner, PublicKey mint, PublicKey program, PublicKey address)
        =>
        [
            AccountMeta.WritableSigner(payer),
            AccountMeta.Writable(address),
            AccountMeta.Readonly(owner),
            AccountMeta.Readonly(mint),
            AccountMeta.Readonly(SystemProgram.ProgramId),
            AccountMeta.Readonly(program)
        ];
}
