using System.Runtime.InteropServices;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using FocusHaze.Core;
using FocusHaze.Localization;
using FocusHaze.Native;

namespace FocusHaze;

/// <summary>
/// Records a new on/off shortcut, like PowerToys' shortcut dialog: press the keys, see them as key caps, Save.
/// A low-level keyboard hook catches the keys before Windows does, so Win+… doesn't open Start, Alt doesn't
/// move focus and the current Ctrl+Alt+H doesn't toggle dimming while recording.
/// </summary>
public sealed partial class ShortcutDialog : ContentDialog
{
    private const uint RequiredModifiers = Win32.MOD_CONTROL | Win32.MOD_ALT | Win32.MOD_WIN;

    // Tab, Enter, Esc, Space and arrows still work the dialog when no Ctrl/Alt/Win is held.
    private static readonly uint[] NavigationKeys = [0x09, 0x0D, 0x1B, 0x20, 0x25, 0x26, 0x27, 0x28];

    private readonly IntPtr _window;
    private readonly Win32.LowLevelKeyboardProc _hookProc;
    private readonly HashSet<uint> _swallowed = [];
    private IntPtr _hook;
    private uint _held;

    public uint Modifiers { get; private set; }
    public uint Key { get; private set; }

    /// <summary>The user chose "Remove shortcut".</summary>
    public bool Removed { get; private set; }

    public ShortcutDialog(IntPtr window, uint modifiers, uint key)
    {
        InitializeComponent();
        _window = window;
        _hookProc = HookProc;
        (Modifiers, Key) = (modifiers, key);

        Title = Loc.Get("Shortcut_Title");
        PrimaryButtonText = Loc.Get("ShortcutDialog_Save");
        SecondaryButtonText = Loc.Get("ShortcutDialog_Reset");
        CloseButtonText = Loc.Get("ShortcutDialog_Cancel");
        PromptText.Text = Loc.Get("ShortcutDialog_Prompt");
        InvalidBar.Message = Loc.Get("ShortcutDialog_Invalid");
        TakenBar.Message = Loc.Get("ShortcutDialog_Taken");
        AltGrBar.Message = Loc.Get("ShortcutDialog_AltGr");
        TipText.Text = Loc.Get("ShortcutDialog_Tip");
        RemoveButton.Content = Loc.Get("ShortcutDialog_Remove");
        RemoveButton.Visibility = key != 0 ? Visibility.Visible : Visibility.Collapsed;

        KeysView.ItemsSource = Hotkey.KeyNames(modifiers, key);
        // Saving needs a new combination; the current one is only shown.
        IsPrimaryButtonEnabled = false;

        Opened += (_, _) => _hook = Win32.SetWindowsHookEx(Win32.WH_KEYBOARD_LL, _hookProc, Win32.GetModuleHandle(null), 0);
        Closed += (_, _) => Unhook();
    }

    private void Unhook()
    {
        if (_hook == IntPtr.Zero) return;
        Win32.UnhookWindowsHookEx(_hook);
        _hook = IntPtr.Zero;
    }

    private void OnRemoveClicked(object sender, RoutedEventArgs e)
    {
        Removed = true;
        Hide();
    }

    // Called from native code on the UI thread: an exception escaping here would terminate the process.
    private IntPtr HookProc(int code, IntPtr wParam, IntPtr lParam)
    {
        try
        {
            // Only while the settings window is in front: keys typed into other apps are left alone.
            if (code >= 0 && Win32.GetForegroundWindow() == _window)
            {
                var info = Marshal.PtrToStructure<Win32.KBDLLHOOKSTRUCT>(lParam);
                bool down = (uint)wParam is Win32.WM_KEYDOWN or Win32.WM_SYSKEYDOWN;
                if (OnKey(info.vkCode, down))
                    return 1;
            }
        }
        catch (Exception ex)
        {
            CrashLog.Write(ex, "shortcut hook");
        }
        return Win32.CallNextHookEx(_hook, code, wParam, lParam);
    }

    /// <summary>Tracks the keys and returns true when the key must not reach Windows.</summary>
    private bool OnKey(uint vk, bool down)
    {
        uint modifier = Hotkey.ModifierOf(vk);
        if (!down)
        {
            _held &= ~modifier;
            if (modifier != 0 && Key == 0)
                Show(_held, 0);
            // Only key-ups whose key-down was swallowed, so no key gets stuck down in Windows.
            return _swallowed.Remove(vk);
        }

        if (modifier != 0)
        {
            _held |= modifier;
            Show(_held, 0);
            // Shift passes through, so Shift+Tab still moves focus backwards.
            if (modifier == Win32.MOD_SHIFT)
                return false;
        }
        else
        {
            if ((_held & RequiredModifiers) == 0 && NavigationKeys.Contains(vk))
                return false;
            Show(_held, vk);
        }
        _swallowed.Add(vk);
        return true;
    }

    private void Show(uint modifiers, uint key)
    {
        if (modifiers == Modifiers && key == Key)
            return;
        (Modifiers, Key) = (modifiers, key);
        DispatcherQueue.TryEnqueue(() =>
        {
            KeysView.ItemsSource = Hotkey.KeyNames(Modifiers, Key);
            bool complete = Key != 0;
            bool valid = complete && (Modifiers & RequiredModifiers) != 0;
            bool free = valid && App.Current.IsHotkeyFree(Modifiers, Key);
            InvalidBar.IsOpen = complete && !valid;
            TakenBar.IsOpen = valid && !free;
            AltGrBar.IsOpen = free && (Modifiers & RequiredModifiers) == (Win32.MOD_CONTROL | Win32.MOD_ALT);
            IsPrimaryButtonEnabled = free;
        });
    }
}
