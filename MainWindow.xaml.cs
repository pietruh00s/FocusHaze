using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;
using Windows.Graphics;
using FocusHaze.Core;
using FocusHaze.Localization;
using FocusHaze.Native;
using WinRT.Interop;
using Color = Windows.UI.Color;

namespace FocusHaze;

public sealed partial class MainWindow : Window
{
    private static readonly string[] PresetColors = ["#000000", "#1B1F3B", "#2B1B10", "#0F2A1E", "#3A3A3A"];
    private static readonly int[] DelayOptionsMs = [0, 1000, 2000, 5000, 10000, 30000, 60000, 120000, 300000];

    // Guards against control events echoing back into settings while the UI is being synced.
    // Starts true: InitializeComponent coerces slider values to their Minimum and raises
    // ValueChanged, which must not overwrite the saved settings.
    private bool _syncing = true;

    private static AppSettings Settings => App.Current.Settings;

    public MainWindow()
    {
        InitializeComponent();

        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);
        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "FocusHaze.ico"));
        if (AppWindow.Presenter is OverlappedPresenter presenter)
            presenter.IsMaximizable = false;
        SizeAndCenter(620, 760);

        BuildColorPresets();
        BuildLanguageList();
        foreach (int ms in DelayOptionsMs)
            DelayCombo.Items.Add(new ComboBoxItem { Tag = ms });
        foreach (DisplayMode mode in Enum.GetValues<DisplayMode>())
            DisplaysCombo.Items.Add(new ComboBoxItem { Tag = mode });
        SyncFromSettings();
        WelcomeBar.IsOpen = App.Current.ShowWelcome;

        App.Current.SettingsChanged += SyncFromSettings;
        Closed += (_, _) => App.Current.SettingsChanged -= SyncFromSettings;
    }

    private void SizeAndCenter(int width, int height)
    {
        double scale = Win32.GetDpiForWindow(WindowNative.GetWindowHandle(this)) / 96.0;
        var size = new SizeInt32((int)(width * scale), (int)(height * scale));
        RectInt32 workArea = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Nearest).WorkArea;
        size.Height = Math.Min(size.Height, workArea.Height);
        AppWindow.MoveAndResize(new RectInt32(
            workArea.X + (workArea.Width - size.Width) / 2,
            workArea.Y + (workArea.Height - size.Height) / 2,
            size.Width, size.Height));
    }

    private void BuildColorPresets()
    {
        foreach (string hex in PresetColors)
        {
            var button = new Button
            {
                Width = 32,
                Height = 32,
                Padding = new Thickness(0),
                CornerRadius = new CornerRadius(16),
                Background = new SolidColorBrush(ToColor(hex)),
                Tag = hex,
            };
            ToolTipService.SetToolTip(button, hex);
            button.Click += (_, _) => HazeColorPicker.Color = ToColor(hex);
            PresetPanel.Children.Add(button);
        }
    }

    private void BuildLanguageList()
    {
        var systemItem = new ComboBoxItem { Tag = "" };
        Localize.SetKey(systemItem, "Language_System");
        LanguageCombo.Items.Add(systemItem);

        foreach (string language in Loc.SupportedLanguages)
            LanguageCombo.Items.Add(new ComboBoxItem { Content = Loc.NativeName(language), Tag = language });
    }

    private void SyncFromSettings()
    {
        _syncing = true;
        try
        {
            LanguageCombo.SelectedItem = LanguageCombo.Items.Cast<ComboBoxItem>()
                .FirstOrDefault(item => (string)item.Tag == Loc.Language) ?? LanguageCombo.Items[0];
            AutomationProperties.SetName(ColorButton, Loc.Get("Color_Title"));
            AutomationProperties.SetName(LanguageCombo, Loc.Get("Language_Title"));
            AutomationProperties.SetName(DelayCombo, Loc.Get("Delay_Title"));
            AutomationProperties.SetName(DisplaysCombo, Loc.Get("Displays_Title"));

            EnabledToggle.IsOn = Settings.Enabled;
            IntensitySlider.Value = Settings.Intensity;
            IntensityText.Text = $"{Settings.Intensity}%";
            HazeColorPicker.Color = ToColor(Settings.Color);
            ColorSwatch.Background = new SolidColorBrush(ToColor(Settings.Color));
            AnimateToggle.IsOn = Settings.Animate;
            FadeSlider.Value = Settings.FadeDurationMs;
            FadeText.Text = $"{Settings.FadeDurationMs} ms";
            FadePanel.Visibility = Settings.Animate ? Visibility.Visible : Visibility.Collapsed;
            foreach (ComboBoxItem item in DisplaysCombo.Items)
                item.Content = Loc.Get("Displays_" + item.Tag);
            // A closed ComboBox keeps showing the old text of its selected item after a language switch;
            // clearing the selection first makes it redraw.
            DisplaysCombo.SelectedItem = null;
            DelayCombo.SelectedItem = null;
            DisplaysCombo.SelectedItem = DisplaysCombo.Items.Cast<ComboBoxItem>()
                .FirstOrDefault(item => (DisplayMode)item.Tag == Settings.Displays) ?? DisplaysCombo.Items[0];
            TaskbarToggle.IsOn = Settings.DimTaskbar;
            foreach (ComboBoxItem item in DelayCombo.Items)
                item.Content = DelayText((int)item.Tag);
            // A delay set by hand in settings.json shows up as the nearest option at or below it.
            DelayCombo.SelectedItem = DelayCombo.Items.Cast<ComboBoxItem>().Last(item => (int)item.Tag <= Math.Max(0, Settings.DimDelayMs));
            _ = RefreshStartupAsync();

            List<string> keys = Hotkey.KeyNames(Settings.HotkeyModifiers, Settings.HotkeyKey);
            ShortcutKeys.ItemsSource = keys;
            ShortcutNone.Visibility = keys.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            ShortcutDescription.Text = keys.Count > 0 && !App.Current.HotkeyAvailable
                ? Loc.Format("Hotkey_Taken", App.Current.HotkeyText)
                : Loc.Get("Shortcut_Description");
            AutomationProperties.SetName(ShortcutButton,
                Loc.Get("Shortcut_Edit") + ": " + (keys.Count > 0 ? App.Current.HotkeyText : Loc.Get("Shortcut_None")));
            ToolTipService.SetToolTip(ShortcutButton, Loc.Get("Shortcut_Edit"));

            ShowExcludedApps();

            WelcomeBar.Title = Loc.Get("Welcome_Title");
            WelcomeBar.Message = Loc.Format("Welcome_Message", keys.Count > 0 ? App.Current.HotkeyText : "Ctrl+Alt+H");
        }
        finally
        {
            _syncing = false;
        }
    }

    // Rebuilt only when it changed, so the icons don't reload while a slider moves.
    private string? _excludedShown;

    private void ShowExcludedApps()
    {
        string key = Loc.Culture.Name + "|" + string.Join("|", Settings.ExcludedApps.Select(app => app.Exe));
        if (key == _excludedShown)
            return;
        _excludedShown = key;
        ExcludedList.ItemsSource = Settings.ExcludedApps.Select(app => new AppEntry(app)).ToList();
        ExcludedList.Visibility = Settings.ExcludedApps.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private async void OnAddExcludedClicked(object sender, RoutedEventArgs e)
    {
        var dialog = new ExcludedAppsDialog(AppWindow.Id, Settings.ExcludedApps.Select(app => app.Exe))
        {
            XamlRoot = Content.XamlRoot,
        };
        if (await dialog.ShowAsync() != ContentDialogResult.Primary)
            return;
        List<ExcludedApp> added = [.. dialog.Selected];
        Update(s => s.ExcludedApps = [.. s.ExcludedApps.Concat(added).DistinctBy(app => app.Exe, StringComparer.OrdinalIgnoreCase)
            .OrderBy(app => app.Name, StringComparer.CurrentCultureIgnoreCase)]);
    }

    private void OnRemoveExcludedClicked(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: AppEntry entry })
            Update(s => s.ExcludedApps.Remove(entry.App));
    }

    private void Update(Action<AppSettings> change)
    {
        if (_syncing) return;
        change(Settings);
        App.Current.ApplySettings();
    }

    private void OnEnabledToggled(object sender, RoutedEventArgs e) =>
        Update(s => s.Enabled = EnabledToggle.IsOn);

    private void OnIntensityChanged(object sender, RangeBaseValueChangedEventArgs e)
    {
        IntensityText.Text = $"{(int)e.NewValue}%";
        Update(s => s.Intensity = (int)e.NewValue);
    }

    private void OnColorChanged(ColorPicker sender, ColorChangedEventArgs args)
    {
        ColorSwatch.Background = new SolidColorBrush(args.NewColor);
        Update(s => s.Color = AppSettings.FormatColor(args.NewColor.R, args.NewColor.G, args.NewColor.B));
    }

    private void OnAnimateToggled(object sender, RoutedEventArgs e)
    {
        FadePanel.Visibility = AnimateToggle.IsOn ? Visibility.Visible : Visibility.Collapsed;
        Update(s => s.Animate = AnimateToggle.IsOn);
    }

    private void OnFadeChanged(object sender, RangeBaseValueChangedEventArgs e)
    {
        FadeText.Text = $"{(int)e.NewValue} ms";
        Update(s => s.FadeDurationMs = (int)e.NewValue);
    }

    private void OnDisplaysChanged(object sender, SelectionChangedEventArgs e)
    {
        if (DisplaysCombo.SelectedItem is ComboBoxItem { Tag: DisplayMode mode })
            Update(s => s.Displays = mode);
    }

    private void OnTaskbarToggled(object sender, RoutedEventArgs e) =>
        Update(s => s.DimTaskbar = TaskbarToggle.IsOn);

    private void OnDelayChanged(object sender, SelectionChangedEventArgs e)
    {
        if (DelayCombo.SelectedItem is ComboBoxItem { Tag: int ms })
            Update(s => s.DimDelayMs = ms);
    }

    private static string DelayText(int ms) => ms switch
    {
        0 => Loc.Get("Delay_Immediately"),
        < 60000 => Loc.Format("Delay_Seconds", ms / 1000),
        _ => Loc.Format("Delay_Minutes", ms / 60000),
    };

    private void OnLanguageChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_syncing || LanguageCombo.SelectedItem is not ComboBoxItem { Tag: string language })
            return;
        Update(s => s.Language = language);

        // "System default" is itself translated, but a closed ComboBox doesn't redraw the selected
        // item's new text; reselecting it (outside this handler) refreshes the display.
        if (language.Length == 0)
        {
            DispatcherQueue.TryEnqueue(() =>
            {
                _syncing = true;
                LanguageCombo.SelectedIndex = -1;
                LanguageCombo.SelectedIndex = 0;
                _syncing = false;
            });
        }
    }

    private async void OnStartupToggled(object sender, RoutedEventArgs e)
    {
        if (_syncing) return;
        try
        {
            ShowStartupState(await StartupManager.SetEnabledAsync(StartupToggle.IsOn));
        }
        catch (Exception ex)
        {
            CrashLog.Write(ex, "startup toggle");
            await RefreshStartupAsync();
        }
    }

    private async Task RefreshStartupAsync()
    {
        try
        {
            ShowStartupState(await StartupManager.GetStateAsync());
        }
        catch (Exception ex)
        {
            CrashLog.Write(ex, "startup state");
        }
    }

    private void ShowStartupState(StartupState state)
    {
        bool wasSyncing = _syncing;
        _syncing = true;
        StartupToggle.IsOn = state == StartupState.Enabled;
        _syncing = wasSyncing;

        // When the user turned startup off in Windows Settings, only they can turn it back on there.
        bool blocked = state is StartupState.BlockedByUser or StartupState.BlockedByPolicy;
        StartupToggle.IsEnabled = state != StartupState.BlockedByPolicy;
        Localize.SetKey(StartupDescription, blocked ? "Startup_Blocked" : "Startup_Description");
    }

    private async void OnShortcutClicked(object sender, RoutedEventArgs e)
    {
        var dialog = new ShortcutDialog(WindowNative.GetWindowHandle(this), Settings.HotkeyModifiers, Settings.HotkeyKey)
        {
            XamlRoot = Content.XamlRoot,
        };
        ContentDialogResult result = await dialog.ShowAsync();
        if (result == ContentDialogResult.Primary)
            App.Current.ChangeHotkey(dialog.Modifiers, dialog.Key);
        else if (result == ContentDialogResult.Secondary)
            App.Current.ChangeHotkey(Hotkey.DefaultModifiers, Hotkey.DefaultKey);
        else if (dialog.Removed)
            App.Current.ChangeHotkey(0, 0);
    }

    private void OnQuitClicked(object sender, RoutedEventArgs e) => App.Current.Shutdown();

    private static Color ToColor(string hex)
    {
        var (r, g, b) = AppSettings.ParseColor(hex);
        return ColorHelper.FromArgb(255, r, g, b);
    }
}
