using FocusHaze.Native;

namespace FocusHaze.Core;

/// <summary>An app whose windows are never dimmed. Matched by <see cref="Exe"/> alone: folders change with app updates.</summary>
internal sealed class ExcludedApp
{
    private const string FrameClass = "ApplicationFrameWindow";

    /// <summary>File name, e.g. "vlc.exe".</summary>
    public string Exe { get; set; } = "";

    /// <summary>Name shown in the settings.</summary>
    public string Name { get; set; } = "";

    /// <summary>Where the file was when it was added; only used for its icon.</summary>
    public string Path { get; set; } = "";

    /// <summary>The program behind a window, or null if Windows won't tell.</summary>
    public static string? PathOf(IntPtr hwnd)
    {
        // Packaged apps such as Calculator sit in a frame that belongs to ApplicationFrameHost.exe.
        if (Win32.GetClassName(hwnd) == FrameClass)
        {
            IntPtr core = Win32.FindWindowEx(hwnd, IntPtr.Zero, "Windows.UI.Core.CoreWindow", null);
            if (core != IntPtr.Zero)
                hwnd = core;
        }
        Win32.GetWindowThreadProcessId(hwnd, out uint processId);
        return Win32.GetProcessPath(processId);
    }
}
