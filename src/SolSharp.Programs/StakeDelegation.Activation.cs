using SolSharp.Core.SysvarStates;

namespace SolSharp.Programs;

public readonly partial record struct StakeDelegation
{
    /// <summary>Calculates effective, activating and deactivating stake using the stake-interface integer warmup and cooldown rules.</summary>
    /// <param name="epoch">The epoch at which to evaluate the delegation.</param>
    /// <param name="history">The cluster stake-history snapshot used to model per-epoch warmup and cooldown.</param>
    /// <param name="newRateActivationEpoch">The first epoch using the 9% rate, or <c>null</c> to retain the original 25% rate.</param>
    /// <returns>The delegation's lamports in each activation state; deactivating lamports are also included in effective stake.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="history"/> is <c>null</c>.</exception>
    /// <remarks>
    /// Matches <c>solana-stake-interface</c> 5.1.1 <c>stake_activating_and_deactivating_v2</c>, including
    /// saturating integer allowance calculations. Missing activation history assumes fully effective stake;
    /// missing deactivation history assumes fully inactive stake. A gap after a known starting entry retains
    /// the last calculated state. Work is bounded by the supplied history rather than the target epoch.
    /// </remarks>
    public StakeHistoryEntry GetActivationStatus(ulong epoch, StakeHistorySysvarState history, ulong? newRateActivationEpoch = null)
    {
        ArgumentNullException.ThrowIfNull(history);

        var (effective, activating) = GetEffectiveAndActivating(epoch, history, newRateActivationEpoch);
        if (epoch < DeactivationEpoch)
            return new(effective, activating, 0);

        if (epoch == DeactivationEpoch)
            return new(effective, 0, effective);

        if (FindHistoryEntry(history, DeactivationEpoch) is not { } previous)
            return default;

        var previousEpoch = DeactivationEpoch;
        var remaining = effective;
        for (var transition = 0; transition < history.Entries.Count; transition++)
        {
            var currentEpoch = checked(previousEpoch + 1);
            if (previous.Deactivating == 0)
                break;

            var allowance = Math.Max(CalculateAllowance(currentEpoch, remaining, previous.Deactivating, previous.Effective, newRateActivationEpoch), 1);
            remaining = remaining > allowance ? checked(remaining - allowance) : 0;
            if (remaining == 0 || currentEpoch >= epoch)
                break;

            if (FindHistoryEntry(history, currentEpoch) is not { } current)
                break;

            previousEpoch = currentEpoch;
            previous = current;
        }

        return new(remaining, 0, remaining);
    }

    private static StakeHistoryEntry? FindHistoryEntry(StakeHistorySysvarState history, ulong epoch)
    {
        for (var index = 0; index < history.Entries.Count; index++)
        {
            var entry = history.Entries[index];
            if (entry.Epoch == epoch)
                return entry.Entry;
        }

        return null;
    }

    private static ulong CalculateAllowance(ulong epoch, ulong portion, ulong clusterPortion, ulong clusterEffective, ulong? newRateActivationEpoch)
    {
        if (portion == 0 || clusterPortion == 0 || clusterEffective == 0)
            return 0;

        var rate = newRateActivationEpoch is { } activationEpoch && epoch >= activationEpoch ? 900u : 2_500u;
        var numerator = checked((UInt128)portion * clusterEffective);
        numerator = numerator > UInt128.MaxValue / rate ? UInt128.MaxValue : checked(numerator * rate);
        var allowance = numerator / checked((UInt128)clusterPortion * 10_000);
        return allowance >= portion ? portion : checked((ulong)allowance);
    }

    private (ulong Effective, ulong Activating) GetEffectiveAndActivating(ulong epoch, StakeHistorySysvarState history, ulong? newRateActivationEpoch)
    {
        if (ActivationEpoch == ulong.MaxValue)
            return (Lamports, 0);

        if (ActivationEpoch == DeactivationEpoch)
            return (0, 0);

        if (epoch == ActivationEpoch)
            return (0, Lamports);

        if (epoch < ActivationEpoch)
            return (0, 0);

        if (FindHistoryEntry(history, ActivationEpoch) is not { } previous)
            return (Lamports, 0);

        var previousEpoch = ActivationEpoch;
        ulong effective = 0;
        for (var transition = 0; transition < history.Entries.Count; transition++)
        {
            var currentEpoch = checked(previousEpoch + 1);
            if (previous.Activating == 0)
                break;

            var allowance = CalculateAllowance(currentEpoch, checked(Lamports - effective), previous.Activating, previous.Effective, newRateActivationEpoch);
            effective = checked(effective + Math.Max(allowance, 1));
            if (effective >= Lamports)
            {
                effective = Lamports;
                break;
            }

            if (currentEpoch >= epoch || currentEpoch >= DeactivationEpoch)
                break;

            if (FindHistoryEntry(history, currentEpoch) is not { } current)
                break;

            previousEpoch = currentEpoch;
            previous = current;
        }

        return (effective, checked(Lamports - effective));
    }
}
