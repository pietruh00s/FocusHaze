using FocusHaze.Native;

namespace FocusHaze.Core;

/// <summary>The on/off shortcut as RegisterHotKey takes it: MOD_* flags and a virtual-key code (0 = no shortcut).</summary>
internal static class Hotkey
{
    public const uint DefaultModifiers = Win32.MOD_CONTROL | Win32.MOD_ALT;
    public const uint DefaultKey = 'H';

    /// <summary>The keys in PowerToys order, e.g. ["Win", "Ctrl", "Alt", "Shift", "H"]; empty when there is no shortcut.</summary>
    public static List<string> KeyNames(uint modifiers, uint key)
    {
        var names = new List<string>();
        if ((modifiers & Win32.MOD_WIN) != 0) names.Add("Win");
        if ((modifiers & Win32.MOD_CONTROL) != 0) names.Add("Ctrl");
        if ((modifiers & Win32.MOD_ALT) != 0) names.Add("Alt");
        if ((modifiers & Win32.MOD_SHIFT) != 0) names.Add("Shift");
        if (key != 0) names.Add(KeyName(key));
        return names;
    }

    public static string Text(uint modifiers, uint key) => string.Join("+", KeyNames(modifiers, key));

    /// <summary>MOD_* flag for a modifier key's virtual-key code (left/right/generic), 0 for any other key.</summary>
    public static uint ModifierOf(uint vk) => vk switch
    {
        0x10 or 0xA0 or 0xA1 => Win32.MOD_SHIFT,
        0x11 or 0xA2 or 0xA3 => Win32.MOD_CONTROL,
        0x12 or 0xA4 or 0xA5 => Win32.MOD_ALT,
        0x5B or 0x5C => Win32.MOD_WIN,
        _ => 0,
    };

    private static string KeyName(uint vk)
    {
        if (vk is >= 'A' and <= 'Z' or >= '0' and <= '9')
            return ((char)vk).ToString();
        if (vk is >= 0x70 and <= 0x87)
            return "F" + (vk - 0x6F);

        // Everything else is named by the keyboard layout (e.g. "Space", "Page Up", "ß").
        uint scan = Win32.MapVirtualKey(vk, Win32.MAPVK_VK_TO_VSC_EX);
        int lParam = (int)((scan & 0xFF) << 16) | ((scan & 0xFF00) != 0 ? 1 << 24 : 0);
        var buffer = new char[64];
        int length = Win32.GetKeyNameText(lParam, buffer, buffer.Length);
        return length > 0 ? new string(buffer, 0, length) : $"0x{vk:X2}";
    }
}
