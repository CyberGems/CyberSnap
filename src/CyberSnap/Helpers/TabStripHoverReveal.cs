namespace CyberSnap.Helpers;

/// <summary>
/// Shared geometry helper for revealing partially clipped tabs on hover.
/// </summary>
public static class TabStripHoverReveal
{
    public const int HoverRevealDelayMs = 140;
    public const int DefaultPadding = 4;
    public const double ClipTolerance = 1.0;
    public const double MoveThreshold = 3.0;

    /// <summary>
    /// Computes the minimal horizontal scroll delta needed to bring a partially
    /// clipped tab fully inside the visible viewport. Returns <c>0</c> when the
    /// tab already fits or overflows both edges at once.
    /// </summary>
    public static double ComputeClippedTabScrollDelta(
        double tabLeft,
        double tabRight,
        double stripLeft,
        double stripRight,
        double padding = DefaultPadding)
    {
        double tabWidth = tabRight - tabLeft;
        double stripWidth = stripRight - stripLeft;
        if (tabWidth <= 0 || stripWidth <= 0)
            return 0;

        bool clippedRight = tabRight > stripRight + ClipTolerance;
        bool clippedLeft = tabLeft < stripLeft - ClipTolerance;
        if (clippedLeft == clippedRight)
            return 0;

        double effectivePadding = Math.Max(0, Math.Min(padding, Math.Floor((stripWidth - tabWidth) / 2.0)));
        if (clippedRight)
            return Math.Ceiling(tabRight - stripRight + effectivePadding);

        return Math.Floor(tabLeft - stripLeft - effectivePadding);
    }

    public static int ComputeClippedTabScrollDelta(
        int tabLeft,
        int tabRight,
        int stripLeft,
        int stripRight,
        int padding = DefaultPadding)
    {
        return (int)ComputeClippedTabScrollDelta(
            (double)tabLeft,
            (double)tabRight,
            (double)stripLeft,
            (double)stripRight,
            (double)padding);
    }
}
