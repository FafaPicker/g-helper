namespace GHelper.AutoGameMode;

internal sealed class GameModeState
{
    public static readonly TimeSpan MinDowngradeDelay = TimeSpan.FromSeconds(5);
    public static readonly TimeSpan LowLoadHoldDuration = TimeSpan.FromSeconds(3);
    public static readonly TimeSpan MaxDowngradeWait = TimeSpan.FromSeconds(45);
    public static readonly TimeSpan LoadPollInterval = TimeSpan.FromSeconds(1);
    public const double LowLoadThresholdPercent = 20.0;

    public DateTimeOffset? SwitchAt { get; private set; }
    private GamePerformanceMode? pendingMode;
    private DateTimeOffset? downgradeStartedAt;
    private DateTimeOffset? lowLoadSince;

    public GamePerformanceMode? Evaluate(GamePerformanceMode targetMode, GamePerformanceMode currentMode,
        DateTimeOffset now, bool immediate = false, double? cpuLoadPercent = null)
    {
        if (immediate || targetMode.GetPriority() >= currentMode.GetPriority())
        {
            Reset();
            return targetMode;
        }

        if (pendingMode != targetMode)
        {
            pendingMode = targetMode;
            downgradeStartedAt = now;
            lowLoadSince = null;
            SwitchAt = now + MinDowngradeDelay;
            return null;
        }

        var minReadyAt = downgradeStartedAt!.Value + MinDowngradeDelay;
        if (now < minReadyAt)
        {
            SwitchAt = minReadyAt;
            return null;
        }

        if (now >= downgradeStartedAt.Value + MaxDowngradeWait)
        {
            Reset();
            return targetMode;
        }

        if (cpuLoadPercent == null)
        {
            SwitchAt = now + LoadPollInterval;
            return null;
        }

        if (cpuLoadPercent.Value <= LowLoadThresholdPercent)
        {
            lowLoadSince ??= now;
            if (now - lowLoadSince.Value >= LowLoadHoldDuration)
            {
                Reset();
                return targetMode;
            }
        }
        else
        {
            lowLoadSince = null;
        }

        SwitchAt = now + LoadPollInterval;
        return null;
    }

    public void Reset()
    {
        SwitchAt = null;
        pendingMode = null;
        downgradeStartedAt = null;
        lowLoadSince = null;
    }
}
