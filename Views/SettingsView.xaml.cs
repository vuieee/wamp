using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using Wamp.Models;
using Wamp.Services;
using ThemeMode = Wamp.Models.ThemeMode;

namespace Wamp.Views;

public partial class SettingsView : UserControl
{
    private bool _isLoading;

    public event EventHandler? BackRequested;
    public event EventHandler<ThemeMode>? ThemeChanged;
    public event EventHandler<FontPreset>? FontChanged;
    public event EventHandler<TitleBarMode>? TitleBarChanged;
    public event EventHandler<FolderPathMode>? FolderPathChanged;
    public event EventHandler<bool>? TransparencyChanged;
    public event EventHandler<BackdropStyle>? BackdropChanged;
    public event EventHandler<string>? OutputDeviceChanged;
    public event EventHandler? BrowseLibraryRequested;
    public event EventHandler<bool>? ScanSubfoldersChanged;
    public event EventHandler<bool>? RememberSessionChanged;
    public event EventHandler<int>? BarCountChanged;
    public event EventHandler<bool>? GhostBarsChanged;
    public event EventHandler<VisualizerSensitivity>? SensitivityChanged;
    public event EventHandler? SetDefaultAppRequested;
    public event EventHandler? ShortcutsRequested;

    public SettingsView()
    {
        InitializeComponent();
        var ver = Assembly.GetExecutingAssembly().GetName().Version;
        if (ver is not null)
        {
            VersionText.Text = $"Version {ver.Major}.{ver.Minor}.{Math.Max(0, ver.Build)}";
        }
    }

    public void BindSettings(AppSettings settings, string activeLibraryPath)
    {
        _isLoading = true;
        try
        {
            SelectByTag(ThemeCombo, settings.Theme.ToString());
            SelectByTag(FontCombo, settings.Font.ToString());
            SelectByTag(TitleBarCombo, settings.TitleBar.ToString());
            SelectByTag(FolderPathCombo, settings.FolderPath.ToString());
            TransparencyToggle.IsOn = settings.TransparencyEnabled;
            SelectByTag(BackdropCombo, settings.Backdrop.ToString());
            BackdropCombo.IsEnabled = settings.TransparencyEnabled;

            LibraryPathText.Text = string.IsNullOrWhiteSpace(activeLibraryPath)
                ? "Not selected"
                : activeLibraryPath;

            SubfoldersToggle.IsOn = settings.ScanSubfolders;
            RememberToggle.IsOn = settings.RememberSession;

            SelectByTag(BarCountCombo, settings.SpectrumBarCount.ToString());
            GhostBarsToggle.IsOn = settings.ShowGhostBars;
            SelectByTag(SensitivityCombo, settings.Sensitivity.ToString());
        }
        finally
        {
            _isLoading = false;
        }
    }

    public void UpdateLibraryPath(string path)
    {
        LibraryPathText.Text = string.IsNullOrWhiteSpace(path) ? "Not selected" : path;
    }

    public void SetAudioDevices(IReadOnlyList<AudioDeviceInfo> devices, string selectedDeviceId)
    {
        _isLoading = true;
        try
        {
            DeviceCombo.Items.Clear();
            ComboBoxItem? toSelect = null;

            foreach (var device in devices)
            {
                var item = new ComboBoxItem
                {
                    Content = device.Name,
                    Tag = device.Id
                };
                DeviceCombo.Items.Add(item);
                if (string.Equals(device.Id, selectedDeviceId, StringComparison.Ordinal))
                {
                    toSelect = item;
                }
            }

            DeviceCombo.SelectedItem = toSelect ?? (DeviceCombo.Items.Count > 0 ? DeviceCombo.Items[0] : null);
        }
        finally
        {
            _isLoading = false;
        }
    }

    private static void SelectByTag(ComboBox combo, string tag)
    {
        foreach (var obj in combo.Items)
        {
            if (obj is ComboBoxItem item && string.Equals(item.Tag?.ToString(), tag, StringComparison.OrdinalIgnoreCase))
            {
                combo.SelectedItem = item;
                return;
            }
        }
        if (combo.Items.Count > 0) combo.SelectedIndex = 0;
    }

    private void OnBackClick(object sender, RoutedEventArgs e)
        => BackRequested?.Invoke(this, EventArgs.Empty);

    private void OnThemeChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isLoading) return;
        if (ThemeCombo.SelectedItem is ComboBoxItem item &&
            Enum.TryParse<ThemeMode>(item.Tag?.ToString(), out var mode))
        {
            ThemeChanged?.Invoke(this, mode);
        }
    }

    private void OnFontChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isLoading) return;
        if (FontCombo.SelectedItem is ComboBoxItem item &&
            Enum.TryParse<FontPreset>(item.Tag?.ToString(), out var preset))
        {
            FontChanged?.Invoke(this, preset);
        }
    }

    private void OnTitleBarChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isLoading) return;
        if (TitleBarCombo.SelectedItem is ComboBoxItem item &&
            Enum.TryParse<TitleBarMode>(item.Tag?.ToString(), out var mode))
        {
            TitleBarChanged?.Invoke(this, mode);
        }
    }

    private void OnFolderPathChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isLoading) return;
        if (FolderPathCombo.SelectedItem is ComboBoxItem item &&
            Enum.TryParse<FolderPathMode>(item.Tag?.ToString(), out var mode))
        {
            FolderPathChanged?.Invoke(this, mode);
        }
    }

    private void OnTransparencyToggled(object? sender, bool isOn)
    {
        if (_isLoading) return;
        BackdropCombo.IsEnabled = isOn;
        TransparencyChanged?.Invoke(this, isOn);
    }

    private void OnBackdropChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isLoading) return;
        if (BackdropCombo.SelectedItem is ComboBoxItem item &&
            Enum.TryParse<BackdropStyle>(item.Tag?.ToString(), out var style))
        {
            BackdropChanged?.Invoke(this, style);
        }
    }

    private void OnDeviceChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isLoading) return;
        if (DeviceCombo.SelectedItem is ComboBoxItem item)
        {
            OutputDeviceChanged?.Invoke(this, item.Tag?.ToString() ?? string.Empty);
        }
    }

    private void OnBrowseLibraryClick(object sender, RoutedEventArgs e)
        => BrowseLibraryRequested?.Invoke(this, EventArgs.Empty);

    private void OnSubfoldersToggled(object? sender, bool isOn)
    {
        if (_isLoading) return;
        ScanSubfoldersChanged?.Invoke(this, isOn);
    }

    private void OnRememberToggled(object? sender, bool isOn)
    {
        if (_isLoading) return;
        RememberSessionChanged?.Invoke(this, isOn);
    }

    private void OnBarCountChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isLoading) return;
        if (BarCountCombo.SelectedItem is ComboBoxItem item &&
            int.TryParse(item.Tag?.ToString(), out int count))
        {
            BarCountChanged?.Invoke(this, count);
        }
    }

    private void OnGhostBarsToggled(object? sender, bool isOn)
    {
        if (_isLoading) return;
        GhostBarsChanged?.Invoke(this, isOn);
    }

    private void OnSensitivityChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isLoading) return;
        if (SensitivityCombo.SelectedItem is ComboBoxItem item &&
            Enum.TryParse<VisualizerSensitivity>(item.Tag?.ToString(), out var sens))
        {
            SensitivityChanged?.Invoke(this, sens);
        }
    }

    private void OnSetDefaultAppClick(object sender, RoutedEventArgs e)
        => SetDefaultAppRequested?.Invoke(this, EventArgs.Empty);

    private void OnGitHubClick(object sender, RoutedEventArgs e)
        => OpenUrl("https://github.com/vuieee/wamp");

    private void OnReportIssueClick(object sender, RoutedEventArgs e)
        => OpenUrl("https://github.com/vuieee/wamp/issues/new");

    private static void OpenUrl(string url)
    {
        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch { }
    }

    private void OnShortcutsClick(object sender, RoutedEventArgs e)
        => ShortcutsRequested?.Invoke(this, EventArgs.Empty);
}
