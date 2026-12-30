namespace NtfyTray.Core;

public enum CatchUpAction { Show, Summarize, Skip }

/// <summary>
/// Keeps a long offline period from flooding the screen, without ever hiding a high priority alert.
/// </summary>
public sealed class CatchUp
{
    public const int Limit = 5;

    int count;

    public void Reset() => count = 0;

    public CatchUpAction Next(int priority)
    {
        if (priority <= 1) return CatchUpAction.Skip; // Never pops up, so it must not use a slot.
        if (priority >= 4) return CatchUpAction.Show;
        count++;
        return count <= Limit ? CatchUpAction.Show
            : count == Limit + 1 ? CatchUpAction.Summarize
            : CatchUpAction.Skip;
    }
}
