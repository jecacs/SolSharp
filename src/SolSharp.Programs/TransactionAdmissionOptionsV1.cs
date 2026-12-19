namespace SolSharp.Programs;

/// <summary>Explicit target-cluster feature settings for optional V1 transaction admission checks.</summary>
/// <remarks>
/// These settings are supplied by the caller; the SDK does not discover or assume cluster activation.
/// The 96-account gate is in Agave 4.5.0; the dependent 128-account gate is a development interface.
/// Node configuration can override feature-selected limits, and other admission rules still apply.
/// </remarks>
public sealed record TransactionAdmissionOptionsV1
{
    /// <summary>Whether the target cluster has activated the V1 96-account-lock feature.</summary>
    public bool AccountLockLimit96Active { get; init; }

    /// <summary>
    /// Whether the target cluster has activated the development V1 128-account-lock feature. This has
    /// no effect unless <see cref="AccountLockLimit96Active"/> is also <c>true</c>. This is a count ceiling;
    /// 128 unique inline keys already exceed the 4096-byte transaction-size limit with the header and signatures.
    /// </summary>
    public bool AccountLockLimit128Active { get; init; }

    /// <summary>The feature-selected account-lock limit: 64 by default, 96, or 128 when both gates are active.</summary>
    public int AccountLockLimit => AccountLockLimit96Active ? (AccountLockLimit128Active ? 128 : 96) : 64;
}
