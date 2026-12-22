using FocusHaze.Native;

namespace FocusHaze.Core;

/// <summary>One step in shaping the haze: makes a hole in it, or fills the area again (screen coordinates).</summary>
internal readonly record struct Cut(Win32.RECT Area, bool Hole, int Corner = 0);
