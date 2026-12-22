using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace FocusHaze.Core;

internal enum DisplayMode
{
    /// <summary>Everything except the active window, on every display.</summary>
    All,
    /// <summary>Only the display that contains the active window.</summary>
    Active,
    /// <summary>Every display, each keeping its most recently used window bright.</summary>
    Each,
}

internal sealed class AppSettings
{
    public const int MinIntensity = 5;
    public const int MaxIntensity = 90;

    private static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FocusHaze", "settings.json");

    // Versions up to 1.0.3 shipped as "WinDimmer"; their settings are picked up until the first save.
    private static readonly string LegacyFilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WinDimmer", "settings.json");

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public bool Enabled { get; set; } = true;

    /// <summary>Haze opacity in percent.</summary>
    public int Intensity { get; set; } = 50;

    /// <summary>Haze color as #RRGGBB.</summary>
    public string Color { get; set; } = "#000000";

    public bool Animate { get; set; } = true;

    public int FadeDurationMs { get; set; } = 500;

    /// <summary>How long to wait after a window switch before the rest of the screen is dimmed.</summary>
    public int DimDelayMs { get; set; }

    public bool DimTaskbar { get; set; }

    [JsonConverter(typeof(JsonStringEnumConverter<DisplayMode>))]
    public DisplayMode Displays { get; set; } = DisplayMode.All;

    /// <summary>The on/off setting saved before 1.3 ("only the display with the active window"); read, never written.</summary>
    [JsonPropertyName("ActiveDisplayOnly"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool LegacyActiveDisplayOnly
    {
        get => false;
        set { if (value) Displays = DisplayMode.Active; }
    }

    /// <summary>Apps whose windows are never dimmed.</summary>
    public List<ExcludedApp> ExcludedApps
    {
        get;
        // A hand-edited settings file can hold nulls here.
        set => field = [.. (value ?? []).Where(app => !string.IsNullOrEmpty(app?.Exe))];
    } = [];

    /// <summary>On/off shortcut: MOD_* flags and a virtual-key code; key 0 means no shortcut.</summary>
    public uint HotkeyModifiers { get; set; } = Hotkey.DefaultModifiers;

    public uint HotkeyKey { get; set; } = Hotkey.DefaultKey;

    /// <summary>When this install first ran a version that records it (1.4+); null until then.</summary>
    public DateTime? FirstRunUtc { get; set; }

    /// <summary>The Store rating prompt is shown once, ever.</summary>
    public bool RatingRequested { get; set; }

    /// <summary>UI language code (e.g. "de"); empty follows the Windows display language.</summary>
    public string Language { get; set; } = "";

    [JsonIgnore]
    public byte Alpha => (byte)Math.Round(Math.Clamp(Intensity, MinIntensity, MaxIntensity) * 255 / 100.0);

    /// <summary>The color as a GDI COLORREF (0x00BBGGRR).</summary>
    [JsonIgnore]
    public uint ColorRef
    {
        get
        {
            var (r, g, b) = ParseColor(Color);
            return (uint)(r | (g << 8) | (b << 16));
        }
    }

    public static (byte R, byte G, byte B) ParseColor(string hex)
    {
        string digits = hex.TrimStart('#');
        if (digits.Length == 6 && uint.TryParse(digits, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint value))
            return ((byte)(value >> 16), (byte)(value >> 8), (byte)value);
        return (0, 0, 0);
    }

    public static string FormatColor(byte r, byte g, byte b) => $"#{r:X2}{g:X2}{b:X2}";

    /// <summary>True when an earlier version already saved settings (an update rather than a new install).</summary>
    public static bool Exists => File.Exists(FilePath) || File.Exists(LegacyFilePath);

    public static AppSettings Load()
    {
        try
        {
            string path = File.Exists(FilePath) ? FilePath : LegacyFilePath;
            if (File.Exists(path))
                return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(path), JsonOptions) ?? new AppSettings();
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            // Corrupt or unreadable settings fall back to defaults.
        }
        return new AppSettings();
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, JsonOptions));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Not fatal: settings stay in memory for this session.
        }
    }
}
