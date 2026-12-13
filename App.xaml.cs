using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using FocusHaze.Core;
using FocusHaze.Localization;
using FocusHaze.Native;
using Windows.Services.Store;
using WinRT.Interop;

namespace FocusHaze;

public partial class App : Application
{
    private const string MutexName = @"Local\FocusHaze.SingleInstance";

    private static Mutex? s_instanceMutex;

    private DispatcherQueue _dispatcher = null!;
    private DimController? _dimmer;
    private TrayHost? _tray;
    private TrayMenu? _trayMenu;
    private MainWindow? _window;

    // Gives memory back to Windows a few seconds after starting in the tray, or after the settings window
    // or the tray menu closes.
    private DispatcherQueueTimer? _trim;

    internal static new App Current => (App)Application.Current;

    internal AppSettings Settings { get; private set; } = new();

    internal bool HotkeyAvailable => _tray?.HotkeyRegistered ?? false;

    internal string HotkeyText => Hotkey.Text(Settings.HotkeyModifiers, Settings.HotkeyKey);

    /// <summary>True for the first run of a new install, until its first settings window closes.</summary>
    internal bool ShowWelcome { get; private set; }

    /// <summary>Raised after settings change from any source (UI, tray menu, hotkey).</summary>
    internal event Action? SettingsChanged;

    public App()
    {
        InitializeComponent();
        // The app lives in the tray; closing the settings window must not end the process.
        DispatcherShutdownMode = DispatcherShutdownMode.OnExplicitShutdown;

        // Record unexpected errors and keep running instead of closing on the user.
        UnhandledException += (_, e) =>
        {
            CrashLog.Write(e.Exception, "UI");
            e.Handled = true;
        };
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            if (e.ExceptionObject is Exception ex)
                CrashLog.Write(ex, "AppDomain");
        };
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            CrashLog.Write(e.Exception, "Task");
            e.SetObserved();
        };
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        s_instanceMutex = new Mutex(true, MutexName, out bool isFirstInstance);
        if (!isFirstInstance)
        {
            SignalRunningInstance();
            Exit();
            return;
        }

        _dispatcher = DispatcherQueue.GetForCurrentThread();
        bool update = AppSettings.Exists;
        Settings = AppSettings.Load();
        StartupManager.MigrateLegacy();
        Loc.SetLanguage(Settings.Language);

        // Many people install from the Store and never notice an app that lives in the tray, so the first
        // run always opens the settings window with a short note on where FocusHaze is and how to use it.
        // An update from a version before 1.4 only starts the clock for the rating prompt.
        if (Settings.FirstRunUtc is null)
        {
            ShowWelcome = !update;
            Settings.FirstRunUtc = DateTime.UtcNow;
            Settings.Save();
        }

        _dimmer = new DimController(Settings);
        _tray = new TrayHost(Settings.Enabled, Settings.HotkeyModifiers, Settings.HotkeyKey);
        _dimmer.AddIgnoredWindow(_tray.Handle);

        _tray.OpenSettingsRequested += ShowSettings;
        _tray.ToggleRequested += ToggleEnabled;
        _tray.ContextMenuRequested += ShowTrayMenu;

        if (ShowWelcome || !AppEnvironment.LaunchedAtStartup())
            ShowSettings();
        else
            ScheduleTrim();
    }

    private static void SignalRunningInstance()
    {
        IntPtr host = Win32.FindWindow(TrayHost.ClassName, null);
        if (host == IntPtr.Zero)
            return;
        Win32.AllowSetForegroundWindow(Win32.ASFW_ANY);
        Win32.PostMessage(host, TrayHost.WM_SHOW_SETTINGS, IntPtr.Zero, IntPtr.Zero);
    }

    internal void ShowSettings()
    {
        if (_window is null)
        {
            // The window is recreated on demand so the app stays light while it sits in the tray.
            _window = new MainWindow();
            _window.Closed += (_, _) =>
            {
                _window = null;
                ShowWelcome = false;
                ScheduleTrim();
            };
        }
        _window.Activate();
        MainWindow window = _window;
        _dispatcher.TryEnqueue(DispatcherQueuePriority.Low, () => AskForRatingOnce(window));
    }

    // Ratings matter most for the app's place in the Store, so after about a week of use the Store's own
    // rating dialog is shown once, over the settings window (the system dialog needs a visible owner).
    private async void AskForRatingOnce(MainWindow window)
    {
        if (!AppEnvironment.IsPackaged || Settings.RatingRequested
            || DateTime.UtcNow - Settings.FirstRunUtc < TimeSpan.FromDays(7))
            return;
        // Saved first, so a failure or a crash never asks twice.
        Settings.RatingRequested = true;
        Settings.Save();
        try
        {
            StoreContext store = StoreContext.GetDefault();
            InitializeWithWindow.Initialize(store, WindowNative.GetWindowHandle(window));
            await store.RequestRateAndReviewAppAsync();
        }
        catch (Exception ex)
        {
            CrashLog.Write(ex, "rating request");
        }
    }

    internal bool IsHotkeyFree(uint modifiers, uint key) => _tray?.IsHotkeyFree(modifiers, key) ?? false;

    internal void ChangeHotkey(uint modifiers, uint key)
    {
        Settings.HotkeyModifiers = modifiers;
        Settings.HotkeyKey = key;
        _tray?.SetHotkey(modifiers, key);
        ApplySettings();
    }

    private void ShowTrayMenu()
    {
        if (_trayMenu is null)
        {
            // Created on first use and kept: a WinUI window is slow to create the first time.
            _trayMenu = new TrayMenu();
            _dimmer?.AddIgnoredWindow(_trayMenu.Handle);
            _trayMenu.SettingsRequested += ShowSettings;
            _trayMenu.ToggleRequested += ToggleEnabled;
            // Defer: the menu item's click handler is still running.
            _trayMenu.ExitRequested += () => _dispatcher.TryEnqueue(Shutdown);
            _trayMenu.Closed += ScheduleTrim;
        }
        _trayMenu.Show(Settings.Enabled);
    }

    // WinUI keeps tens of megabytes of window resources after a window closes. While FocusHaze sits in the
    // tray none of it is used, so the pages go back to Windows; they come back on their own if needed.
    private void ScheduleTrim()
    {
        if (_trim is null)
        {
            _trim = _dispatcher.CreateTimer();
            _trim.IsRepeating = false;
            _trim.Interval = TimeSpan.FromSeconds(3);
            _trim.Tick += (_, _) =>
            {
                if (_window is not null)
                    return;
                GC.Collect();
                GC.WaitForPendingFinalizers();
                GC.Collect();
                Win32.SetProcessWorkingSetSize(Win32.GetCurrentProcess(), -1, -1);
            };
        }
        _trim.Stop();
        _trim.Start();
    }

    internal void ToggleEnabled()
    {
        Settings.Enabled = !Settings.Enabled;
        ApplySettings();
    }

    internal void ApplySettings()
    {
        Settings.Save();
        if (Loc.SetLanguage(Settings.Language))
            Localize.Refresh();
        _dimmer?.Apply(Settings);
        _tray?.UpdateState(Settings.Enabled);
        SettingsChanged?.Invoke();
    }

    internal void Shutdown()
    {
        _window?.Close();
        _trayMenu?.Close();
        _dimmer?.Dispose();
        _tray?.Dispose();
        s_instanceMutex?.ReleaseMutex();
        Exit();
    }
}
