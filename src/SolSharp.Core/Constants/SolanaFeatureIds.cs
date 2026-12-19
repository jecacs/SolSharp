namespace SolSharp.Core.Constants;

/// <summary>Well-known runtime feature account addresses from the pinned Agave feature set.</summary>
public static class SolanaFeatureIds
{
    /// <summary>The feature gate for SIMD-0385 version-1 transactions.</summary>
    public const string EnableTransactionV1 = "txv1aq4pp281K9um3tnPgkfX8UqtFT6wcVW3hNezGLL";

    /// <summary>The Agave 4.5.0 feature gate for a V1 account-lock limit of 96.</summary>
    public const string IncreaseTransactionV1AccountLockLimit96 = "28mfE1G1NQXsPZCEFSUe2YdX35v3ZVSKvqZBKQfq7HFp";

    /// <summary>The development feature gate for a V1 account-lock limit of 128; requires the 96-account gate.</summary>
    public const string IncreaseTransactionV1AccountLockLimit128 = "CqijsG1WUeeLRtFNE89UdY7Z1cnhJ4WLgrSS4knP4xSY";
}
