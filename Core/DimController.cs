using FocusHaze.Native;
using Microsoft.UI.Dispatching;

namespace FocusHaze.Core;

/// <summary>
/// Watches foreground/minimize/destroy events system-wide and keeps the haze positioned under the active window
/// (with <see cref="DisplayMode.Each"/>, under the most recently used window of every display).
/// </summary>
internal sealed class DimController : IDisposable
{
    // Shell surfaces that may briefly take focus; the haze stays where it is while they are active.
    private static readonly HashSet<string> IgnoredClasses = new(StringComparer.Ordinal)
    {
        "Shell_TrayWnd",
        "Shell_SecondaryTrayWnd",
        "NotifyIconOverflowWindow",
        "TopLevelWindowForOverflowXamlIsland",
        "XamlExplorerHostIslandWindow",
        "MultitaskingViewFrame",
        "ForegroundStaging",
        "TaskListThumbnailWnd",
        "Windows.UI.Core.CoreWindow",
        "#32768", // popup menu
    };

    // Focusing the desktop (e.g. Win+D) lifts the haze entirely.
    private static readonly HashSet<string> DesktopClasses = new(StringComparer.Ordinal) { "Progman", "WorkerW" };

    private enum TargetKind { Dim, Hide, Ignore }

    // One zone for the whole desktop or the active display, or one per display. Created on demand and
    // kept (hidden) when unused, since their window classes can only be registered once.
    private readonly List<DimZone> _zones = [];

    // Topmost haze cut to the taskbars of dimmed displays (AppSettings.DimTaskbar); spans the virtual screen.
    private readonly DimOverlay _taskbar;

    private readonly Win32.WinEventProc _winEventProc;
    private readonly List<IntPtr> _hooks = [];
    private readonly HashSet<IntPtr> _ownWindows = [];
    private readonly DispatcherQueue _dispatcher;
    private AppSettings _settings;

    // The foreground window the zones were last arranged for.
    private IntPtr _target;

    // Holds back dimming after a window switch for AppSettings.DimDelayMs.
    private readonly DispatcherQueueTimer _delay;
    private IntPtr _delayFor;

    // Windows of excluded apps found by the last Cuts(), and the hook that follows them (only with exclusions set).
    private readonly HashSet<IntPtr> _excludedWindows = [];
    private readonly DispatcherQueueTimer _recut;
    private IntPtr _locationHook;

    public DimController(AppSettings settings)
    {
        _settings = settings;
        _dispatcher = DispatcherQueue.GetForCurrentThread();
        AddZone().DisplayChanged += () => Refresh();
        _taskbar = new DimOverlay("FocusHaze.TaskbarOverlay", settings.ColorRef);
        _ownWindows.Add(_taskbar.Handle);

        _delay = _dispatcher.CreateTimer();
        _delay.IsRepeating = false;
        _delay.Tick += (_, _) => SafeRefresh(switching: true, delayed: true);

        // Window events come in bursts; the clear areas are updated once per burst.
        _recut = _dispatcher.CreateTimer();
        _recut.IsRepeating = false;
        _recut.Interval = TimeSpan.FromMilliseconds(30);
        _recut.Tick += (_, _) => SafeUpdateCuts();

        _winEventProc = OnWinEvent;
        Hook(Win32.EVENT_SYSTEM_FOREGROUND);
        Hook(Win32.EVENT_SYSTEM_MOVESIZEEND);
        Hook(Win32.EVENT_SYSTEM_MINIMIZESTART, Win32.EVENT_SYSTEM_MINIMIZEEND);
        Hook(Win32.EVENT_OBJECT_DESTROY, Win32.EVENT_OBJECT_HIDE);
        Hook(Win32.EVENT_OBJECT_CLOAKED, Win32.EVENT_OBJECT_UNCLOAKED);
        UpdateLocationHook();

        Refresh();
    }

    /// <summary>Windows of this app that should never become the haze target (tray host, menus).</summary>
    public void AddIgnoredWindow(IntPtr hwnd) => _ownWindows.Add(hwnd);

    public void Apply(AppSettings settings)
    {
        _settings = settings;
        foreach (DimZone zone in _zones)
            zone.SetColor(settings.ColorRef);
        _taskbar.SetColor(settings.ColorRef);
        UpdateLocationHook();
        Refresh();
    }

    // This event fires for everything that moves on screen, so it is only listened to when it is needed.
    private void UpdateLocationHook()
    {
        bool needed = _settings.ExcludedApps.Count > 0;
        if (needed && _locationHook == IntPtr.Zero)
        {
            _locationHook = Win32.SetWinEventHook(Win32.EVENT_OBJECT_LOCATIONCHANGE, Win32.EVENT_OBJECT_LOCATIONCHANGE,
                IntPtr.Zero, _winEventProc, 0, 0, Win32.WINEVENT_OUTOFCONTEXT);
        }
        else if (!needed && _locationHook != IntPtr.Zero)
        {
            Win32.UnhookWinEvent(_locationHook);
            _locationHook = IntPtr.Zero;
        }
    }

    private DimZone AddZone()
    {
        var zone = new DimZone(_zones.Count, _settings.ColorRef);
        _zones.Add(zone);
        _ownWindows.UnionWith(zone.Handles);
        return zone;
    }

    private void Hook(uint eventMin, uint? eventMax = null)
    {
        IntPtr hook = Win32.SetWinEventHook(eventMin, eventMax ?? eventMin, IntPtr.Zero, _winEventProc,
            0, 0, Win32.WINEVENT_OUTOFCONTEXT);
        if (hook != IntPtr.Zero)
            _hooks.Add(hook);
    }

    // Called from native code: an exception escaping here would terminate the process.
    private void OnWinEvent(IntPtr hook, uint eventType, IntPtr hwnd, int idObject, int idChild, uint thread, uint time)
    {
        try
        {
            OnWinEventCore(eventType, hwnd, idObject, idChild);
        }
        catch (Exception ex)
        {
            CrashLog.Write(ex, "win event 0x" + eventType.ToString("X4"));
        }
    }

    private void OnWinEventCore(uint eventType, IntPtr hwnd, int idObject, int idChild)
    {
        if (idObject != Win32.OBJID_WINDOW || idChild != 0)
            return;

        if (eventType == Win32.EVENT_OBJECT_LOCATIONCHANGE)
        {
            if (_excludedWindows.Contains(hwnd) && hwnd != _target && !_recut.IsRunning)
                _recut.Start();
            return;
        }

        // Any window that comes, goes or moves can uncover or cover one of an excluded app.
        if (_settings.ExcludedApps.Count > 0 && !_recut.IsRunning)
            _recut.Start();

        // The window being faded in went away: finish its transition right away.
        if (eventType is Win32.EVENT_SYSTEM_MINIMIZESTART or Win32.EVENT_OBJECT_DESTROY
                or Win32.EVENT_OBJECT_HIDE or Win32.EVENT_OBJECT_CLOAKED)
        {
            foreach (DimZone zone in _zones)
                if (zone.TransitionFrom == hwnd)
                    zone.CompleteTransition();
        }

        switch (eventType)
        {
            // GetForegroundWindow may still return the previous window here, and no other event follows.
            case Win32.EVENT_SYSTEM_FOREGROUND:
                Refresh(switching: true, activated: hwnd);
                break;

            case Win32.EVENT_SYSTEM_MINIMIZEEND:
                Refresh(switching: true);
                break;

            case Win32.EVENT_SYSTEM_MINIMIZESTART when hwnd == _target:
                HideAll();
                break;

            // The bright window of another display was minimized: once it is, the next one there takes its place.
            case Win32.EVENT_SYSTEM_MINIMIZESTART when IsZoneTarget(hwnd):
                _dispatcher.TryEnqueue(() => SafeRefresh());
                break;

            case Win32.EVENT_SYSTEM_MOVESIZEEND when IsZoneTarget(hwnd) && _settings.Displays != DisplayMode.All:
                Refresh();
                break;

            // Explorer and packaged apps take the foreground while still hidden or cloaked, which lifted the
            // haze; once the foreground window actually appears, dim around it.
            case Win32.EVENT_OBJECT_SHOW or Win32.EVENT_OBJECT_UNCLOAKED
                when hwnd != _target && hwnd == ResolveTarget(Win32.GetForegroundWindow()):
                Refresh(switching: true);
                break;

            case Win32.EVENT_OBJECT_DESTROY when IsZoneTarget(hwnd):
            case Win32.EVENT_OBJECT_HIDE when IsZoneTarget(hwnd):
            case Win32.EVENT_OBJECT_CLOAKED when IsZoneTarget(hwnd):
                Refresh(switching: true);
                break;
        }
    }

    private bool IsZoneTarget(IntPtr hwnd) => hwnd != IntPtr.Zero && _zones.Exists(zone => zone.Target == hwnd);

    private int FadeMs => _settings.Animate ? _settings.FadeDurationMs : 0;

    // For callbacks from the dispatcher, where an exception would take the app down.
    private void SafeRefresh(bool switching = false, bool delayed = false)
    {
        try
        {
            Refresh(switching, delayed);
        }
        catch (Exception ex)
        {
            CrashLog.Write(ex, "refresh");
        }
    }

    public void Refresh(bool switching = false, bool delayed = false, IntPtr activated = default)
    {
        if (!_settings.Enabled)
        {
            HideAll();
            return;
        }

        IntPtr foreground = ResolveTarget(activated != IntPtr.Zero ? activated : Win32.GetForegroundWindow());
        switch (Classify(foreground))
        {
            case TargetKind.Ignore:
                // Using the taskbar, Start or the tray: show the taskbar undimmed meanwhile.
                if (IsShellSurface(foreground))
                {
                    _taskbar.Hide(FadeMs);

                    // A window that hides to the tray hands the foreground to the taskbar; once it is
                    // gone there is nothing left to dim around, so lift the haze with it.
                    if (!_zones.Exists(zone => Classify(zone.Target) == TargetKind.Dim))
                        HideAll();
                }
                return;
            case TargetKind.Hide:
                HideAll();
                return;
        }

        // The newly activated window is already above the haze, so until the delay runs out the window
        // that lost focus simply stays bright as well.
        if (switching && !delayed && _settings.DimDelayMs > 0 && foreground != _target)
        {
            // Repeated events for the same window must not restart the countdown.
            if (_delay.IsRunning && _delayFor == foreground)
                return;
            _delayFor = foreground;
            _delay.Interval = TimeSpan.FromMilliseconds(_settings.DimDelayMs);
            _delay.Start();
            return;
        }
        _delay.Stop();

        _target = foreground;
        List<(IntPtr Target, Win32.RECT Bounds)> plan = Plan(foreground);
        while (_zones.Count < plan.Count)
            AddZone();

        byte alpha = _settings.Alpha;
        int fadeMs = FadeMs;
        // The taskbar is see-through (with transparency effects on), so haze beneath it would dim it
        // even with DimTaskbar off, and twice with it on: the taskbar gets only its own haze.
        // shortcut: a transition overlay over a window reaching behind the taskbar still shows through it for the fade.
        List<Win32.RECT> taskbars = TaskbarRects().ToList();
        List<(IntPtr Handle, Cut Cut)> windows = CuttingWindows();
        for (int i = 0; i < _zones.Count; i++)
        {
            if (i < plan.Count && plan[i].Target != IntPtr.Zero)
                _zones[i].Show(plan[i].Target, plan[i].Bounds, Cuts(plan[i].Target, windows, taskbars),
                    !_excludedWindows.Contains(_zones[i].Target), switching, alpha, fadeMs);
            else
                _zones[i].Hide(fadeMs);
        }

        ShowTaskbarHaze(taskbars, plan.Where(p => p.Target != IntPtr.Zero).Select(p => p.Bounds), alpha, fadeMs);
    }

    private void SafeUpdateCuts()
    {
        try
        {
            if (_target == IntPtr.Zero)
                return;
            List<Win32.RECT> taskbars = TaskbarRects().ToList();
            List<(IntPtr Handle, Cut Cut)> windows = CuttingWindows();
            foreach (DimZone zone in _zones)
                if (zone.Target != IntPtr.Zero)
                    zone.SetCuts(Cuts(zone.Target, windows, taskbars));
        }
        catch (Exception ex)
        {
            CrashLog.Write(ex, "cuts");
        }
    }

    private uint _passes;

    // The windows that shape the haze, front to back; none without excluded apps.
    private List<(IntPtr Handle, Cut Cut)> CuttingWindows()
    {
        var windows = new List<(IntPtr, Cut)>();
        _excludedWindows.Clear();
        if (_settings.ExcludedApps.Count == 0)
            return windows;

        // Each pass leaves a few kilobytes of garbage, which .NET would let grow to tens of megabytes before collecting it.
        if (++_passes % 100 == 0)
            GC.Collect(0);

        var names = _settings.ExcludedApps.Select(app => app.Exe).ToHashSet(StringComparer.OrdinalIgnoreCase);
        for (IntPtr h = Win32.GetTopWindow(IntPtr.Zero); h != IntPtr.Zero; h = Win32.GetWindow(h, Win32.GW_HWNDNEXT))
        {
            // Most windows are invisible: skipping them first keeps this cheap while a window is being moved.
            // Topmost windows are above the haze anyway, and often invisible full-screen overlays.
            if (!Win32.IsWindowVisible(h) || Win32.IsTopmost(h) || Classify(h) != TargetKind.Dim || !Win32.TryGetFrameBounds(h, out var frame) || frame.IsEmpty)
                continue;
            bool excluded = ExcludedApp.PathOf(h) is { } path && names.Contains(Path.GetFileName(path));
            if (excluded)
                _excludedWindows.Add(h);
            windows.Add((h, new Cut(frame, excluded, CornerRadius(h, frame))));
        }
        return windows;
    }

    /// <summary>
    /// What the haze beneath <paramref name="target"/> leaves clear: the taskbars, and windows of excluded apps where
    /// they can be seen. Windows are painted from the bottom up: an excluded one makes a hole, any other one above it
    /// closes the part it covers. The target and ordinary windows in front of it are above the haze, so they don't
    /// count; otherwise dragging the target would leave its old shape on an excluded window.
    /// </summary>
    private static List<Cut> Cuts(IntPtr target, List<(IntPtr Handle, Cut Cut)> windows, List<Win32.RECT> taskbars)
    {
        // A topmost target is not in the list: then every window is beneath the haze.
        int front = windows.FindIndex(w => w.Handle == target);
        List<Cut> cuts = windows.Where((w, i) => i > front || (i < front && w.Cut.Hole)).Select(w => w.Cut).Reverse().ToList();
        cuts.AddRange(taskbars.Select(rect => new Cut(rect, Hole: true)));
        return cuts;
    }

    // Windows 11 rounds window corners by 8 px, except for maximized and full-screen windows.
    private static int CornerRadius(IntPtr hwnd, Win32.RECT frame)
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000) || Win32.IsZoomed(hwnd)
            || MonitorBounds(Win32.MonitorFromWindow(hwnd, Win32.MONITOR_DEFAULTTONEAREST)) is { } monitor && monitor.Equals(frame))
            return 0;
        return (int)(8 * Win32.GetDpiForWindow(hwnd) / 96);
    }

    /// <summary>Which window stays bright over which area, one entry per zone.</summary>
    private List<(IntPtr Target, Win32.RECT Bounds)> Plan(IntPtr foreground)
    {
        switch (_settings.Displays)
        {
            case DisplayMode.Active:
                IntPtr monitor = Win32.MonitorFromWindow(foreground, Win32.MONITOR_DEFAULTTONEAREST);
                return [(foreground, MonitorBounds(monitor) ?? VirtualScreen())];

            case DisplayMode.Each:
                IntPtr active = Win32.MonitorFromWindow(foreground, Win32.MONITOR_DEFAULTTONEAREST);
                return Monitors()
                    .Select(m => (m.Handle == active ? foreground : TopWindowOn(m.Handle), m.Bounds))
                    .ToList();

            default:
                return [(foreground, VirtualScreen())];
        }
    }

    // The highest app window on a display, which is the one used there most recently (activating a window
    // brings it to the top). Owned windows resolve to their owner group; topmost windows are skipped.
    private IntPtr TopWindowOn(IntPtr monitor)
    {
        for (IntPtr h = Win32.GetTopWindow(IntPtr.Zero); h != IntPtr.Zero; h = Win32.GetWindow(h, Win32.GW_HWNDNEXT))
        {
            if (Win32.IsTopmost(h))
                continue;
            IntPtr target = ResolveTarget(h);
            if (!Win32.IsTopmost(target) && Classify(target) == TargetKind.Dim
                && Win32.TryGetFrameBounds(target, out var frame) && !frame.IsEmpty
                && Win32.MonitorFromWindow(target, Win32.MONITOR_DEFAULTTONEAREST) == monitor)
                return target;
        }
        return IntPtr.Zero;
    }

    private static List<(IntPtr Handle, Win32.RECT Bounds)> Monitors()
    {
        var monitors = new List<(IntPtr, Win32.RECT)>();
        Win32.EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (IntPtr monitor, IntPtr hdc, ref Win32.RECT rect, IntPtr data) =>
        {
            monitors.Add((monitor, rect));
            return true;
        }, IntPtr.Zero);
        return monitors;
    }

    private static Win32.RECT? MonitorBounds(IntPtr monitor)
    {
        var info = new Win32.MONITORINFO { cbSize = (uint)System.Runtime.InteropServices.Marshal.SizeOf<Win32.MONITORINFO>() };
        return Win32.GetMonitorInfo(monitor, ref info) ? info.rcMonitor : null;
    }

    private void ShowTaskbarHaze(List<Win32.RECT> taskbars, IEnumerable<Win32.RECT> dimmed, byte alpha, int fadeMs)
    {
        var rects = _settings.DimTaskbar
            ? taskbars.SelectMany(t => dimmed.Select(d => t.Intersect(d))).Where(r => !r.IsEmpty).ToList()
            : [];
        if (rects.Count == 0)
        {
            _taskbar.Hide(fadeMs);
            return;
        }

        // Hidden means fully transparent, so nothing shows before the region is set.
        if (!_taskbar.IsShown)
            _taskbar.SetAlpha(0);
        // Placing it again each time puts it back above the taskbar, which raises itself when used.
        _taskbar.Place(Win32.HWND_TOPMOST, VirtualScreen());
        _taskbar.SetRegion(rects);
        _taskbar.FadeTo(alpha, fadeMs);
    }

    // shortcut: an auto-hiding taskbar is dimmed where it was at the last refresh, not as it slides in;
    // tracking EVENT_OBJECT_LOCATIONCHANGE for the taskbar windows would fix that if people ask.
    private static IEnumerable<Win32.RECT> TaskbarRects()
    {
        foreach (string className in (string[])["Shell_TrayWnd", "Shell_SecondaryTrayWnd"])
        {
            for (IntPtr h = Win32.FindWindowEx(IntPtr.Zero, IntPtr.Zero, className, null); h != IntPtr.Zero;
                 h = Win32.FindWindowEx(IntPtr.Zero, h, className, null))
            {
                if (Win32.IsWindowVisible(h) && Win32.GetWindowRect(h, out var rect))
                    yield return rect;
            }
        }
    }

    private void HideAll()
    {
        _delay.Stop();
        _target = IntPtr.Zero;
        foreach (DimZone zone in _zones)
            zone.Hide(FadeMs);
        _taskbar.Hide(FadeMs);
    }

    // Resolves a window to the highest visible, dimmable owner in its chain: an owned window and its
    // owner form one bright group. Unowned windows (including unowned tool windows) resolve to themselves.
    // Owners need frame bounds, and in per-display modes they must be on the same monitor as the window.
    private IntPtr ResolveTarget(IntPtr hwnd) =>
        WindowGroup.Target(
            hwnd,
            h => Win32.GetWindow(h, Win32.GW_OWNER),
            h => IgnoredClasses.Contains(Win32.GetClassName(h)),
            h => Classify(h) == TargetKind.Dim,
            h => Win32.TryGetFrameBounds(h, out var frame) && !frame.IsEmpty,
            h => Win32.MonitorFromWindow(h, Win32.MONITOR_DEFAULTTONEAREST),
            _settings.Displays != DisplayMode.All);

    // Popup menus are ignored too, but they belong to apps rather than to the taskbar.
    private static bool IsShellSurface(IntPtr hwnd)
    {
        string className = Win32.GetClassName(hwnd);
        return className != "#32768" && IgnoredClasses.Contains(className);
    }

    private TargetKind Classify(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero || !Win32.IsWindow(hwnd))
            return TargetKind.Hide;
        // Also the tray menu's popup, which is owned by the menu's host window.
        if (_ownWindows.Contains(hwnd) || _ownWindows.Contains(Win32.GetAncestor(hwnd, Win32.GA_ROOTOWNER)))
            return TargetKind.Ignore;

        string className = Win32.GetClassName(hwnd);
        if (DesktopClasses.Contains(className))
            return TargetKind.Hide;
        if (IgnoredClasses.Contains(className))
            return TargetKind.Ignore;
        if (Win32.IsIconic(hwnd))
            return TargetKind.Hide;
        // Still appearing (EVENT_OBJECT_SHOW/UNCLOAKED follows), or hidden for good: keep the haze where it is.
        if (!Win32.IsWindowVisible(hwnd) || Win32.IsCloaked(hwnd))
            return TargetKind.Ignore;

        return TargetKind.Dim;
    }

    private static Win32.RECT VirtualScreen()
    {
        int x = Win32.GetSystemMetrics(Win32.SM_XVIRTUALSCREEN);
        int y = Win32.GetSystemMetrics(Win32.SM_YVIRTUALSCREEN);
        return new Win32.RECT(x, y,
            x + Win32.GetSystemMetrics(Win32.SM_CXVIRTUALSCREEN),
            y + Win32.GetSystemMetrics(Win32.SM_CYVIRTUALSCREEN));
    }

    public void Dispose()
    {
        foreach (IntPtr hook in _hooks)
            Win32.UnhookWinEvent(hook);
        _hooks.Clear();
        if (_locationHook != IntPtr.Zero)
            Win32.UnhookWinEvent(_locationHook);
        _delay.Stop();
        _recut.Stop();
        foreach (DimZone zone in _zones)
            zone.Dispose();
        _taskbar.Dispose();
    }
}
