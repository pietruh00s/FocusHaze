using System.Runtime.InteropServices;
using FocusHaze.Localization;
using FocusHaze.Native;

namespace FocusHaze.Core;

/// <summary>
/// Hidden window that owns the notification-area icon and the global hotkey; the icon's menu is <see cref="TrayMenu"/>.
/// A second app instance finds it by class name and asks it to show the settings window.
/// </summary>
internal sealed class TrayHost : IDisposable
{
    public const string ClassName = "FocusHaze.TrayHost";
    public const uint WM_SHOW_SETTINGS = Win32.WM_APP + 2;

    private const uint WM_TRAYICON = Win32.WM_APP + 1;
    private const uint IconId = 1;
    private const int HotkeyId = 1;
    private const int TestHotkeyId = 2;

    private readonly Win32.WndProc _wndProc;
    private readonly IntPtr _hwnd;
    private readonly IntPtr _icon;
    private readonly bool _ownsIcon;
    private readonly uint _taskbarCreatedMessage;
    private bool _enabled;
    private bool _disposed;

    public event Action? OpenSettingsRequested;
    public event Action? ToggleRequested;
    public event Action? ContextMenuRequested;

    public IntPtr Handle => _hwnd;
    public bool HotkeyRegistered { get; private set; }
    private uint _hotkeyModifiers;
    private uint _hotkeyKey;

    public TrayHost(bool enabled, uint hotkeyModifiers, uint hotkeyKey)
    {
        _enabled = enabled;
        _wndProc = WndProc;
        _hwnd = Win32.CreateNativeWindow(ClassName, "FocusHaze", 0, 0, _wndProc);
        _taskbarCreatedMessage = Win32.RegisterWindowMessage("TaskbarCreated");
        (_icon, _ownsIcon) = LoadIcon();

        AddIcon();
        SetHotkey(hotkeyModifiers, hotkeyKey);
    }

    /// <summary>Replaces the global shortcut; key 0 removes it. Returns false when another app owns the combination.</summary>
    public bool SetHotkey(uint modifiers, uint key)
    {
        if (HotkeyRegistered)
            Win32.UnregisterHotKey(_hwnd, HotkeyId);
        (_hotkeyModifiers, _hotkeyKey) = (modifiers, key);
        HotkeyRegistered = key != 0 && Win32.RegisterHotKey(_hwnd, HotkeyId, modifiers | Win32.MOD_NOREPEAT, key);
        return HotkeyRegistered;
    }

    /// <summary>True when the combination is ours already or nobody (another app, Windows) has taken it.</summary>
    public bool IsHotkeyFree(uint modifiers, uint key)
    {
        if (HotkeyRegistered && modifiers == _hotkeyModifiers && key == _hotkeyKey)
            return true;
        if (!Win32.RegisterHotKey(_hwnd, TestHotkeyId, modifiers | Win32.MOD_NOREPEAT, key))
            return false;
        Win32.UnregisterHotKey(_hwnd, TestHotkeyId);
        return true;
    }

    public void UpdateState(bool enabled)
    {
        _enabled = enabled;
        var data = CreateIconData(Win32.NIF_TIP);
        Win32.Shell_NotifyIcon(Win32.NIM_MODIFY, ref data);
    }

    private static (IntPtr Icon, bool Owned) LoadIcon()
    {
        string path = Path.Combine(AppContext.BaseDirectory, "Assets", "FocusHaze.ico");
        IntPtr icon = Win32.LoadImage(IntPtr.Zero, path, Win32.IMAGE_ICON,
            Win32.GetSystemMetrics(Win32.SM_CXSMICON), Win32.GetSystemMetrics(Win32.SM_CYSMICON), Win32.LR_LOADFROMFILE);
        return icon != IntPtr.Zero
            ? (icon, true)
            : (Win32.LoadIcon(IntPtr.Zero, Win32.IDI_APPLICATION), false);
    }

    private Win32.NOTIFYICONDATA CreateIconData(uint flags) => new()
    {
        cbSize = (uint)Marshal.SizeOf<Win32.NOTIFYICONDATA>(),
        hWnd = _hwnd,
        uID = IconId,
        uFlags = flags,
        uCallbackMessage = WM_TRAYICON,
        hIcon = _icon,
        szTip = Loc.Get(_enabled ? "Tray_TooltipOn" : "Tray_TooltipOff"),
        szInfo = "",
        szInfoTitle = "",
    };

    private void AddIcon()
    {
        var data = CreateIconData(Win32.NIF_MESSAGE | Win32.NIF_ICON | Win32.NIF_TIP);
        Win32.Shell_NotifyIcon(Win32.NIM_ADD, ref data);
    }

    // Called from native code: an exception escaping here would terminate the process.
    private IntPtr WndProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam)
    {
        try
        {
            return WndProcCore(hWnd, msg, wParam, lParam);
        }
        catch (Exception ex)
        {
            CrashLog.Write(ex, "tray message 0x" + msg.ToString("X4"));
            return Win32.DefWindowProc(hWnd, msg, wParam, lParam);
        }
    }

    private IntPtr WndProcCore(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam)
    {
        switch (msg)
        {
            case WM_TRAYICON:
                switch ((uint)lParam)
                {
                    case Win32.WM_LBUTTONUP: OpenSettingsRequested?.Invoke(); break;
                    case Win32.WM_RBUTTONUP: ContextMenuRequested?.Invoke(); break;
                }
                return IntPtr.Zero;

            case Win32.WM_HOTKEY when (int)wParam == HotkeyId:
                ToggleRequested?.Invoke();
                return IntPtr.Zero;

            case WM_SHOW_SETTINGS:
                OpenSettingsRequested?.Invoke();
                return IntPtr.Zero;
        }

        // Explorer restarted: the icon has to be added again.
        if (msg == _taskbarCreatedMessage && _taskbarCreatedMessage != 0)
            AddIcon();

        return Win32.DefWindowProc(hWnd, msg, wParam, lParam);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        var data = CreateIconData(0);
        Win32.Shell_NotifyIcon(Win32.NIM_DELETE, ref data);
        if (HotkeyRegistered)
            Win32.UnregisterHotKey(_hwnd, HotkeyId);
        if (_ownsIcon)
            Win32.DestroyIcon(_icon);
        Win32.DestroyWindow(_hwnd);
    }
}
