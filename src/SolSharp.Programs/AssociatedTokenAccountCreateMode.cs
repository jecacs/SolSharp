namespace SolSharp.Programs;

/// <summary>How the optimized ATA creation instruction treats an existing account.</summary>
public enum AssociatedTokenAccountCreateMode : byte
{
    /// <summary>Fails if the associated account already exists.</summary>
    Always = 0,

    /// <summary>Succeeds when the associated account already exists for the wallet and mint.</summary>
    Idempotent = 1
}
