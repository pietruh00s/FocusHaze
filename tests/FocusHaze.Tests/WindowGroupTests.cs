using FocusHaze.Core;

namespace FocusHaze.Tests;

public class WindowGroupTests
{
    private static readonly IntPtr Root = new(1);
    private static readonly IntPtr Middle = new(2);
    private static readonly IntPtr Foreground = new(3);
    private static readonly IntPtr Other = new(4);
    private static readonly IntPtr MonitorA = new(10);
    private static readonly IntPtr MonitorB = new(11);

    private static IntPtr Target(
        IntPtr foreground,
        Dictionary<IntPtr, IntPtr>? owners = null,
        HashSet<IntPtr>? ignored = null,
        HashSet<IntPtr>? dimmable = null,
        HashSet<IntPtr>? framed = null,
        Dictionary<IntPtr, IntPtr>? monitors = null,
        bool sameMonitorOnly = false) =>
        WindowGroup.Target(
            foreground,
            h => owners?.GetValueOrDefault(h) ?? IntPtr.Zero,
            h => ignored?.Contains(h) ?? false,
            h => dimmable?.Contains(h) ?? false,
            h => framed?.Contains(h) ?? true,
            h => monitors != null && monitors.TryGetValue(h, out var monitor) ? monitor : MonitorA,
            sameMonitorOnly);

    [Fact]
    public void ZeroForeground_ReturnsZero()
    {
        Assert.Equal(IntPtr.Zero, Target(IntPtr.Zero));
    }

    [Fact]
    public void UnownedWindow_RemainsTarget()
    {
        Assert.Equal(Foreground, Target(Foreground, dimmable: [Foreground]));
    }

    [Fact]
    public void OwnedWindow_ResolvesToOwner()
    {
        var owners = new Dictionary<IntPtr, IntPtr> { [Foreground] = Root };
        Assert.Equal(Root, Target(Foreground, owners, dimmable: [Root, Foreground]));
    }

    [Fact]
    public void NestedOwnership_ReturnsHighestDimmableOwner()
    {
        var owners = new Dictionary<IntPtr, IntPtr> { [Foreground] = Middle, [Middle] = Root };
        Assert.Equal(Root, Target(Foreground, owners, dimmable: [Root, Middle, Foreground]));
    }

    [Fact]
    public void HiddenRootOwner_SkipsToHighestVisibleOwner()
    {
        var owners = new Dictionary<IntPtr, IntPtr> { [Foreground] = Middle, [Middle] = Root };
        Assert.Equal(Middle, Target(Foreground, owners, dimmable: [Middle, Foreground]));
    }

    [Fact]
    public void HiddenOwnerOnly_KeepsVisibleForeground()
    {
        var owners = new Dictionary<IntPtr, IntPtr> { [Foreground] = Root };
        Assert.Equal(Foreground, Target(Foreground, owners, dimmable: [Foreground]));
    }

    [Fact]
    public void IgnoredForeground_IsNotReplacedByOwner()
    {
        var owners = new Dictionary<IntPtr, IntPtr> { [Foreground] = Root };
        Assert.Equal(Foreground, Target(Foreground, owners, ignored: [Foreground], dimmable: [Root, Foreground]));
    }

    [Fact]
    public void UnrelatedOwner_IsNotConsidered()
    {
        var owners = new Dictionary<IntPtr, IntPtr> { [Other] = Root };
        Assert.Equal(Foreground, Target(Foreground, owners, dimmable: [Root, Foreground]));
    }

    [Fact]
    public void OwnerOnAnotherMonitor_IsSkippedInPerDisplayModes()
    {
        var owners = new Dictionary<IntPtr, IntPtr> { [Foreground] = Root };
        var monitors = new Dictionary<IntPtr, IntPtr> { [Foreground] = MonitorA, [Root] = MonitorB };
        Assert.Equal(Foreground, Target(Foreground, owners, dimmable: [Root, Foreground],
            monitors: monitors, sameMonitorOnly: true));
    }

    [Fact]
    public void OwnerOnAnotherMonitor_IsKeptInAllDisplaysMode()
    {
        var owners = new Dictionary<IntPtr, IntPtr> { [Foreground] = Root };
        var monitors = new Dictionary<IntPtr, IntPtr> { [Foreground] = MonitorA, [Root] = MonitorB };
        Assert.Equal(Root, Target(Foreground, owners, dimmable: [Root, Foreground], monitors: monitors));
    }

    [Fact]
    public void ZeroSizeOwner_IsSkipped()
    {
        var owners = new Dictionary<IntPtr, IntPtr> { [Foreground] = Root };
        Assert.Equal(Foreground, Target(Foreground, owners, dimmable: [Root, Foreground], framed: [Foreground]));
    }
}
