using System.Buffers.Binary;
using SolSharp.Core.Primitives;

namespace SolSharp.Programs;

/// <summary>Builds the compact Stake account lists introduced by stake-interface 5.1.1.</summary>
/// <remarks>Use these opt-in builders only with a deployed Stake processor accepting compact account lists. Existing StakeProgram builders retain their legacy lists.</remarks>
public static class StakeProgramCompact
{
    /// <summary>Initializes an allocated stake account with authorities and a lockup.</summary>
    /// <param name="stakeAccount">The uninitialized writable stake account.</param>
    /// <param name="authorized">The stake and withdrawal authorities.</param>
    /// <param name="lockup">The initial withdrawal lockup.</param>
    /// <returns>The initialize instruction.</returns>
    /// <remarks>Uses the compact upstream account list; requires processor support for this account layout.</remarks>
    public static Instruction Initialize(
        PublicKey stakeAccount,
        StakeAuthorized authorized,
        StakeLockup lockup)
        => Compact(StakeProgram.Initialize(stakeAccount, authorized, lockup));

    /// <summary>Initializes a stake account while requiring the withdrawal authority to sign.</summary>
    /// <param name="stakeAccount">The uninitialized writable stake account.</param>
    /// <param name="authorized">The stake and withdrawal authorities.</param>
    /// <returns>The checked initialize instruction.</returns>
    /// <remarks>Uses the compact upstream account list; requires processor support for this account layout.</remarks>
    public static Instruction InitializeChecked(PublicKey stakeAccount, StakeAuthorized authorized)
        => Compact(StakeProgram.InitializeChecked(stakeAccount, authorized));

    /// <summary>Creates and initializes a stake account.</summary>
    /// <param name="payer">The funding signer.</param>
    /// <param name="stakeAccount">The new stake-account signer.</param>
    /// <param name="authorized">The stake and withdrawal authorities.</param>
    /// <param name="lockup">The initial lockup.</param>
    /// <param name="lamports">The lamports to fund.</param>
    /// <returns>The System create instruction followed by Stake initialize.</returns>
    /// <remarks>Uses the compact upstream account list; requires processor support for this account layout.</remarks>
    public static Instruction[] CreateAccount(
        PublicKey payer,
        PublicKey stakeAccount,
        StakeAuthorized authorized,
        StakeLockup lockup,
        ulong lamports)
        => Compact(StakeProgram.CreateAccount(payer, stakeAccount, authorized, lockup, lamports));

    /// <summary>Creates and checked-initializes a stake account.</summary>
    /// <param name="payer">The funding signer.</param>
    /// <param name="stakeAccount">The new stake-account signer.</param>
    /// <param name="authorized">The stake and withdrawal authorities.</param>
    /// <param name="lamports">The lamports to fund.</param>
    /// <returns>The System create instruction followed by checked initialization.</returns>
    /// <remarks>Uses the compact upstream account list; requires processor support for this account layout.</remarks>
    public static Instruction[] CreateAccountChecked(
        PublicKey payer,
        PublicKey stakeAccount,
        StakeAuthorized authorized,
        ulong lamports)
        => Compact(StakeProgram.CreateAccountChecked(payer, stakeAccount, authorized, lamports));

    /// <summary>Creates and initializes a stake account derived with a System-program seed.</summary>
    /// <param name="payer">The funding signer.</param>
    /// <param name="stakeAccount">The derived stake-account address.</param>
    /// <param name="baseAccount">The derivation base signer.</param>
    /// <param name="seed">The System-program derivation seed.</param>
    /// <param name="authorized">The stake and withdrawal authorities.</param>
    /// <param name="lockup">The initial lockup.</param>
    /// <param name="lamports">The lamports to fund.</param>
    /// <returns>The System create-with-seed instruction followed by Stake initialize.</returns>
    /// <remarks>Uses the compact upstream account list; requires processor support for this account layout.</remarks>
    /// <exception cref="ArgumentNullException">The seed is null.</exception>
    /// <exception cref="ArgumentException">The seed contains invalid Unicode text or exceeds 32 UTF-8 bytes.</exception>
    public static Instruction[] CreateAccountWithSeed(
        PublicKey payer,
        PublicKey stakeAccount,
        PublicKey baseAccount,
        string seed,
        StakeAuthorized authorized,
        StakeLockup lockup,
        ulong lamports)
        => Compact(StakeProgram.CreateAccountWithSeed(payer, stakeAccount, baseAccount, seed, authorized, lockup, lamports));

    /// <summary>Creates and checked-initializes a derived stake account.</summary>
    /// <param name="payer">The funding signer.</param>
    /// <param name="stakeAccount">The derived stake-account address.</param>
    /// <param name="baseAccount">The derivation base signer.</param>
    /// <param name="seed">The System-program derivation seed.</param>
    /// <param name="authorized">The stake and withdrawal authorities.</param>
    /// <param name="lamports">The lamports to fund.</param>
    /// <returns>The System create-with-seed instruction followed by checked initialization.</returns>
    /// <remarks>Uses the compact upstream account list; requires processor support for this account layout.</remarks>
    /// <exception cref="ArgumentNullException">The seed is null.</exception>
    /// <exception cref="ArgumentException">The seed contains invalid Unicode text or exceeds 32 UTF-8 bytes.</exception>
    public static Instruction[] CreateAccountWithSeedChecked(
        PublicKey payer,
        PublicKey stakeAccount,
        PublicKey baseAccount,
        string seed,
        StakeAuthorized authorized,
        ulong lamports)
        => Compact(StakeProgram.CreateAccountWithSeedChecked(payer, stakeAccount, baseAccount, seed, authorized, lamports));

    /// <summary>Delegates all stake in an initialized account to a vote account.</summary>
    /// <param name="stakeAccount">The writable stake account.</param>
    /// <param name="stakeAuthority">The stake-authority signer.</param>
    /// <param name="voteAccount">The vote account receiving the delegation.</param>
    /// <returns>The delegate instruction.</returns>
    /// <remarks>Uses the compact upstream account list; requires processor support for this account layout.</remarks>
    public static Instruction DelegateStake(
        PublicKey stakeAccount,
        PublicKey stakeAuthority,
        PublicKey voteAccount)
        => Compact(StakeProgram.DelegateStake(stakeAccount, stakeAuthority, voteAccount));

    /// <summary>Creates, initializes, and delegates a stake account.</summary>
    /// <param name="payer">The funding signer.</param>
    /// <param name="stakeAccount">The new stake-account signer.</param>
    /// <param name="voteAccount">The vote account receiving the delegation.</param>
    /// <param name="authorized">The stake and withdrawal authorities.</param>
    /// <param name="lockup">The initial lockup.</param>
    /// <param name="lamports">The lamports to fund.</param>
    /// <returns>The create, initialize, and delegate instructions.</returns>
    /// <remarks>Uses the compact upstream account list; requires processor support for this account layout.</remarks>
    public static Instruction[] CreateAccountAndDelegateStake(
        PublicKey payer,
        PublicKey stakeAccount,
        PublicKey voteAccount,
        StakeAuthorized authorized,
        StakeLockup lockup,
        ulong lamports)
        => Compact(StakeProgram.CreateAccountAndDelegateStake(payer, stakeAccount, voteAccount, authorized, lockup, lamports));

    /// <summary>Creates, initializes, and delegates a derived stake account.</summary>
    /// <param name="payer">The funding signer.</param>
    /// <param name="stakeAccount">The derived stake account.</param>
    /// <param name="baseAccount">The derivation base signer.</param>
    /// <param name="seed">The System-program derivation seed.</param>
    /// <param name="voteAccount">The vote account receiving the delegation.</param>
    /// <param name="authorized">The stake and withdrawal authorities.</param>
    /// <param name="lockup">The initial lockup.</param>
    /// <param name="lamports">The lamports to fund.</param>
    /// <returns>The create-with-seed, initialize, and delegate instructions.</returns>
    /// <remarks>Uses the compact upstream account list; requires processor support for this account layout.</remarks>
    /// <exception cref="ArgumentNullException">The seed is null.</exception>
    /// <exception cref="ArgumentException">The seed contains invalid Unicode text or exceeds 32 UTF-8 bytes.</exception>
    public static Instruction[] CreateAccountWithSeedAndDelegateStake(
        PublicKey payer,
        PublicKey stakeAccount,
        PublicKey baseAccount,
        string seed,
        PublicKey voteAccount,
        StakeAuthorized authorized,
        StakeLockup lockup,
        ulong lamports)
        => Compact(StakeProgram.CreateAccountWithSeedAndDelegateStake(payer, stakeAccount, baseAccount, seed, voteAccount, authorized, lockup, lamports));

    /// <summary>Merges a compatible source stake account into a destination.</summary>
    /// <param name="destinationStakeAccount">The writable destination.</param>
    /// <param name="sourceStakeAccount">The writable source that will be drained.</param>
    /// <param name="stakeAuthority">The shared stake-authority signer.</param>
    /// <returns>The merge instruction.</returns>
    /// <remarks>Uses the compact upstream account list; requires processor support for this account layout.</remarks>
    public static Instruction Merge(
        PublicKey destinationStakeAccount,
        PublicKey sourceStakeAccount,
        PublicKey stakeAuthority)
        => Compact(StakeProgram.Merge(destinationStakeAccount, sourceStakeAccount, stakeAuthority));

    /// <summary>Changes a stake or withdrawal authority.</summary>
    /// <param name="stakeAccount">The writable stake account.</param>
    /// <param name="currentAuthority">The current authority signer.</param>
    /// <param name="newAuthority">The replacement authority.</param>
    /// <param name="authorityType">The authority role to replace.</param>
    /// <param name="custodian">An optional lockup-custodian signer.</param>
    /// <returns>The authorize instruction.</returns>
    /// <remarks>Uses the compact upstream account list; requires processor support for this account layout.</remarks>
    /// <exception cref="ArgumentOutOfRangeException">The authority role is unknown.</exception>
    public static Instruction Authorize(
        PublicKey stakeAccount,
        PublicKey currentAuthority,
        PublicKey newAuthority,
        StakeAuthorityType authorityType,
        PublicKey? custodian = null)
        => Compact(StakeProgram.Authorize(stakeAccount, currentAuthority, newAuthority, authorityType, custodian));

    /// <summary>Changes an authority and requires the replacement key to sign.</summary>
    /// <param name="stakeAccount">The writable stake account.</param>
    /// <param name="currentAuthority">The current authority signer.</param>
    /// <param name="newAuthority">The replacement authority signer.</param>
    /// <param name="authorityType">The authority role to replace.</param>
    /// <param name="custodian">An optional lockup-custodian signer.</param>
    /// <returns>The checked authorize instruction.</returns>
    /// <remarks>Uses the compact upstream account list; requires processor support for this account layout.</remarks>
    /// <exception cref="ArgumentOutOfRangeException">The authority role is unknown.</exception>
    public static Instruction AuthorizeChecked(
        PublicKey stakeAccount,
        PublicKey currentAuthority,
        PublicKey newAuthority,
        StakeAuthorityType authorityType,
        PublicKey? custodian = null)
        => Compact(StakeProgram.AuthorizeChecked(stakeAccount, currentAuthority, newAuthority, authorityType, custodian));

    /// <summary>Changes an authority using a signer derived from a base key and seed.</summary>
    /// <param name="stakeAccount">The writable stake account.</param>
    /// <param name="authorityBase">The current authority's base signer.</param>
    /// <param name="authoritySeed">The current authority's seed.</param>
    /// <param name="authorityOwner">The program owner used in the derivation.</param>
    /// <param name="newAuthority">The replacement authority.</param>
    /// <param name="authorityType">The authority role to replace.</param>
    /// <param name="custodian">An optional lockup-custodian signer.</param>
    /// <returns>The authorize-with-seed instruction.</returns>
    /// <remarks>Uses the compact upstream account list; requires processor support for this account layout.</remarks>
    /// <exception cref="ArgumentOutOfRangeException">The authority role is unknown.</exception>
    /// <exception cref="ArgumentNullException">The seed is null.</exception>
    /// <exception cref="ArgumentException">The seed contains invalid Unicode text.</exception>
    public static Instruction AuthorizeWithSeed(
        PublicKey stakeAccount,
        PublicKey authorityBase,
        string authoritySeed,
        PublicKey authorityOwner,
        PublicKey newAuthority,
        StakeAuthorityType authorityType,
        PublicKey? custodian = null)
        => Compact(StakeProgram.AuthorizeWithSeed(stakeAccount, authorityBase, authoritySeed, authorityOwner, newAuthority, authorityType, custodian));

    /// <summary>Changes a derived authority and requires the replacement key to sign.</summary>
    /// <param name="stakeAccount">The writable stake account.</param>
    /// <param name="authorityBase">The current authority's base signer.</param>
    /// <param name="authoritySeed">The current authority's seed.</param>
    /// <param name="authorityOwner">The program owner used in the derivation.</param>
    /// <param name="newAuthority">The replacement authority signer.</param>
    /// <param name="authorityType">The authority role to replace.</param>
    /// <param name="custodian">An optional lockup-custodian signer.</param>
    /// <returns>The checked authorize-with-seed instruction.</returns>
    /// <remarks>Uses the compact upstream account list; requires processor support for this account layout.</remarks>
    /// <exception cref="ArgumentOutOfRangeException">The authority role is unknown.</exception>
    /// <exception cref="ArgumentNullException">The seed is null.</exception>
    /// <exception cref="ArgumentException">The seed contains invalid Unicode text.</exception>
    public static Instruction AuthorizeCheckedWithSeed(
        PublicKey stakeAccount,
        PublicKey authorityBase,
        string authoritySeed,
        PublicKey authorityOwner,
        PublicKey newAuthority,
        StakeAuthorityType authorityType,
        PublicKey? custodian = null)
        => Compact(StakeProgram.AuthorizeCheckedWithSeed(stakeAccount, authorityBase, authoritySeed, authorityOwner, newAuthority, authorityType, custodian));

    /// <summary>Withdraws unstaked lamports from a stake account.</summary>
    /// <param name="stakeAccount">The writable stake account.</param>
    /// <param name="withdrawAuthority">The withdrawal-authority signer.</param>
    /// <param name="recipient">The writable recipient.</param>
    /// <param name="lamports">The amount to withdraw.</param>
    /// <param name="custodian">An optional lockup-custodian signer.</param>
    /// <returns>The withdraw instruction.</returns>
    /// <remarks>Uses the compact upstream account list; requires processor support for this account layout.</remarks>
    public static Instruction Withdraw(
        PublicKey stakeAccount,
        PublicKey withdrawAuthority,
        PublicKey recipient,
        ulong lamports,
        PublicKey? custodian = null)
        => Compact(StakeProgram.Withdraw(stakeAccount, withdrawAuthority, recipient, lamports, custodian));

    /// <summary>Deactivates delegated stake.</summary>
    /// <param name="stakeAccount">The writable delegated stake account.</param>
    /// <param name="stakeAuthority">The stake-authority signer.</param>
    /// <returns>The deactivate instruction.</returns>
    /// <remarks>Uses the compact upstream account list; requires processor support for this account layout.</remarks>
    public static Instruction Deactivate(PublicKey stakeAccount, PublicKey stakeAuthority)
        => Compact(StakeProgram.Deactivate(stakeAccount, stakeAuthority));

    private static Instruction[] Compact(Instruction[] instructions)
    {
        for (var i = 0; i < instructions.Length; i++)
            instructions[i] = Compact(instructions[i]);
        return instructions;
    }

    private static Instruction Compact(Instruction instruction)
    {
        if (instruction.ProgramId != StakeProgram.ProgramId)
            return instruction;

        var tag = BinaryPrimitives.ReadUInt32LittleEndian(instruction.Data);
        var accounts = new List<AccountMeta>(instruction.Accounts.Count);
        for (var i = 0; i < instruction.Accounts.Count; i++)
        {
            // Remove by legacy position, never by key: an authority may equal a sysvar address.
            var omit = tag switch
            {
                0 or 9 or 1 or 10 or 5 => i == 1,
                8 or 11 => i == 2,
                2 => i is 2 or 3 or 4,
                4 or 7 => i is 2 or 3,
                _ => false
            };
            if (!omit)
                accounts.Add(instruction.Accounts[i]);
        }

        return new() { ProgramId = instruction.ProgramId, Data = instruction.Data, Accounts = accounts };
    }
}
