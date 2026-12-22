using System.ComponentModel;
using System.Diagnostics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Storage;
using Windows.Storage.FileProperties;
using FocusHaze.Core;
using FocusHaze.Localization;
using FocusHaze.Native;

namespace FocusHaze;

/// <summary>An app as shown in the excluded apps list and in the dialog that adds to it.</summary>
public sealed partial class AppEntry : INotifyPropertyChanged
{
    internal AppEntry(ExcludedApp app)
    {
        App = app;
        LoadIcon();
    }

    internal ExcludedApp App { get; }

    public string Name => App.Name.Length > 0 ? App.Name : App.Exe;
    public string Exe => App.Exe;
    public string RemoveText => Loc.Format("Excluded_Remove", Name);

    public ImageSource? Icon { get; private set; }

    /// <summary>A generic app symbol stands in until there is an icon.</summary>
    public Visibility GlyphVisibility => Icon is null ? Visibility.Visible : Visibility.Collapsed;

    public event PropertyChangedEventHandler? PropertyChanged;

    // Screen readers read a list item by its text.
    public override string ToString() => Name;

    internal static AppEntry FromFile(string path, string fallbackName = "")
    {
        string name = "";
        try
        {
            name = FileVersionInfo.GetVersionInfo(path).FileDescription?.Trim() ?? "";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
        return new AppEntry(new ExcludedApp
        {
            Exe = Path.GetFileName(path),
            Name = name.Length > 0 ? name : fallbackName,
            Path = path,
        });
    }

    /// <summary>Apps with a window that Alt+Tab would show, by name, without FocusHaze itself.</summary>
    internal static List<AppEntry> OpenApps(IEnumerable<string> except)
    {
        var seen = new HashSet<string>(except, StringComparer.OrdinalIgnoreCase) { Path.GetFileName(Environment.ProcessPath) ?? "" };
        var apps = new List<AppEntry>();
        for (IntPtr h = Win32.GetTopWindow(IntPtr.Zero); h != IntPtr.Zero; h = Win32.GetWindow(h, Win32.GW_HWNDNEXT))
        {
            if (!Win32.IsWindowVisible(h) || Win32.IsCloaked(h) || Win32.IsToolWindow(h)
                || Win32.GetWindow(h, Win32.GW_OWNER) != IntPtr.Zero || Win32.GetClassName(h) == "Progman"
                || Win32.GetWindowText(h) is not { Length: > 0 } title || ExcludedApp.PathOf(h) is not { } path)
                continue;
            if (seen.Add(Path.GetFileName(path)))
                apps.Add(FromFile(path, title));
        }
        return [.. apps.OrderBy(app => app.Name, StringComparer.CurrentCultureIgnoreCase)];
    }

    private async void LoadIcon()
    {
        try
        {
            if (!File.Exists(App.Path))
                return;
            StorageFile file = await StorageFile.GetFileFromPathAsync(App.Path);
            using StorageItemThumbnail thumbnail = await GetThumbnailAsync(file);
            var image = new BitmapImage();
            await image.SetSourceAsync(thumbnail);
            Icon = image;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Icon)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(GlyphVisibility)));
        }
        catch (Exception)
        {
            // Not readable: the generic symbol stays.
        }
    }

    // The first request for a file's icon can fail while Windows is still preparing it.
    private static async Task<StorageItemThumbnail> GetThumbnailAsync(StorageFile file)
    {
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                return await file.GetThumbnailAsync(ThumbnailMode.SingleItem, 48);
            }
            catch (Exception) when (attempt < 5)
            {
                await Task.Delay(200);
            }
        }
    }
}
