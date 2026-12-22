using System.Collections.ObjectModel;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Windows.Storage.Pickers;
using FocusHaze.Core;
using FocusHaze.Localization;

namespace FocusHaze;

/// <summary>Picks apps to exclude: tick any of the open ones, or browse for a program that isn't running.</summary>
public sealed partial class ExcludedAppsDialog : ContentDialog
{
    private readonly WindowId _window;
    private readonly ObservableCollection<AppEntry> _apps;

    internal IEnumerable<ExcludedApp> Selected => AppList.SelectedItems.Cast<AppEntry>().Select(entry => entry.App);

    internal ExcludedAppsDialog(WindowId window, IEnumerable<string> alreadyExcluded)
    {
        InitializeComponent();
        _window = window;
        _apps = new ObservableCollection<AppEntry>(AppEntry.OpenApps(alreadyExcluded));

        Title = Loc.Get("ExcludedDialog_Title");
        PrimaryButtonText = Loc.Get("ExcludedDialog_Add");
        CloseButtonText = Loc.Get("ShortcutDialog_Cancel");
        PromptText.Text = Loc.Get("ExcludedDialog_Prompt");
        EmptyText.Text = Loc.Get("ExcludedDialog_Empty");
        BrowseButton.Content = Loc.Get("ExcludedDialog_Browse");
        AutomationProperties.SetName(AppList, PromptText.Text);

        AppList.ItemsSource = _apps;
        ShowEmptyState();
        IsPrimaryButtonEnabled = false;
    }

    private void ShowEmptyState() =>
        EmptyText.Visibility = _apps.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e) =>
        IsPrimaryButtonEnabled = AppList.SelectedItems.Count > 0;

    private async void OnBrowseClicked(object sender, RoutedEventArgs e)
    {
        try
        {
            var picker = new FileOpenPicker(_window) { SuggestedStartLocation = PickerLocationId.ComputerFolder };
            picker.FileTypeFilter.Add(".exe");
            if (await picker.PickSingleFileAsync() is not { } file)
                return;

            string exe = Path.GetFileName(file.Path);
            AppEntry? entry = _apps.FirstOrDefault(app => app.Exe.Equals(exe, StringComparison.OrdinalIgnoreCase));
            if (entry is null)
            {
                entry = AppEntry.FromFile(file.Path);
                _apps.Insert(0, entry);
                ShowEmptyState();
            }
            if (!AppList.SelectedItems.Contains(entry))
                AppList.SelectedItems.Add(entry);
            AppList.ScrollIntoView(entry);
        }
        catch (Exception ex)
        {
            CrashLog.Write(ex, "browse for app");
        }
    }
}
