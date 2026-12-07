using CyberSnap.Helpers;

namespace CyberSnap.Tests;

public sealed class TabStripHoverRevealTests
{
    [Fact]
    public void ReturnsZeroWhenTabFitsInsideStripWithinTolerance()
    {
        Assert.Equal(0, TabStripHoverReveal.ComputeClippedTabScrollDelta(120, 280, 100, 600));
        Assert.Equal(0, TabStripHoverReveal.ComputeClippedTabScrollDelta(99.5, 600.8, 100, 600));
    }

    [Fact]
    public void RevealsRightClippedTabWithPadding()
    {
        Assert.Equal(39, TabStripHoverReveal.ComputeClippedTabScrollDelta(480, 635, 100, 600));
    }

    [Fact]
    public void RevealsLeftClippedTabWithPadding()
    {
        Assert.Equal(-42, TabStripHoverReveal.ComputeClippedTabScrollDelta(62, 220, 100, 600));
    }

    [Fact]
    public void ClampsPaddingInTightStripSoOppositeEdgeStaysVisible()
    {
        Assert.Equal(29, TabStripHoverReveal.ComputeClippedTabScrollDelta(130, 290, 100, 262));
    }

    [Fact]
    public void ReturnsZeroForInvalidDimensionsOrTabsClippedOnBothSides()
    {
        Assert.Equal(0, TabStripHoverReveal.ComputeClippedTabScrollDelta(90, 260, 100, 250));
        Assert.Equal(0, TabStripHoverReveal.ComputeClippedTabScrollDelta(100, 100, 100, 250));
        Assert.Equal(0, TabStripHoverReveal.ComputeClippedTabScrollDelta(100, 200, 10, 10));
    }
}
