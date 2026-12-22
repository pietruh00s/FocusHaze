namespace FocusHaze.Core;

/// <summary>
/// Resolves the window that stays bright for a foreground window. An owned window and its owner are one
/// window group: the highest visible, dimmable window in the owner chain is the target, and since Windows
/// keeps owned windows above their owner, the foreground window stays bright too.
/// </summary>
internal static class WindowGroup
{
    public static IntPtr Target(
        IntPtr foreground,
        Func<IntPtr, IntPtr> ownerOf,
        Func<IntPtr, bool> isIgnoredSurface,
        Func<IntPtr, bool> isDimmable,
        Func<IntPtr, bool> hasBounds,
        Func<IntPtr, IntPtr> monitorOf,
        bool sameMonitorOnly)
    {
        if (foreground == IntPtr.Zero || isIgnoredSurface(foreground))
            return foreground;

        IntPtr monitor = monitorOf(foreground);
        IntPtr target = foreground;
        for (IntPtr owner = ownerOf(foreground); owner != IntPtr.Zero; owner = ownerOf(owner))
        {
            if (isDimmable(owner) && hasBounds(owner) && (!sameMonitorOnly || monitorOf(owner) == monitor))
                target = owner;
        }
        return target;
    }
}
