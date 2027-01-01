using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Wamp.Models;
using Wamp.Services;

namespace Wamp;

public partial class App : Application
{
    private static readonly Uri DarkThemeUri = new("Themes/DarkTheme.xaml", UriKind.Relative);
    private static readonly Uri LightThemeUri = new("Themes/LightTheme.xaml", UriKind.Relative);

    private SingleInstanceService? _singleInstance;
    private MainWindow? _mainWindow;

    static App()
    {
        // Fast tooltip display and immediate swap when hovering between adjacent controls.
        ToolTipService.InitialShowDelayProperty.OverrideMetadata(
            typeof(FrameworkElement), new FrameworkPropertyMetadata(300));
        ToolTipService.BetweenShowDelayProperty.OverrideMetadata(
            typeof(FrameworkElement), new FrameworkPropertyMetadata(0));
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _singleInstance = new SingleInstanceService();
        if (!_singleInstance.IsPrimary)
        {
            _singleInstance.TryForwardArgsToPrimary(e.Args);
            _singleInstance.Dispose();
            _singleInstance = null;
            Shutdown();
            return;
        }

        // Silently ensure HKCU audio file association points to the current exe path.
        FileAssociationService.RegisterCurrentUserAssociations(notifyShell: false);

        _mainWindow = new MainWindow(e.Args);
        MainWindow = _mainWindow;
        _mainWindow.Show();

        _singleInstance.ArgsReceived += args =>
        {
            Dispatcher.InvokeAsync(async () =>
            {
                if (_mainWindow is not null)
                {
                    await _mainWindow.HandleIncomingPathsAsync(args);
                }
            });
        };
        _singleInstance.StartListening();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _singleInstance?.Dispose();
        _singleInstance = null;
        base.OnExit(e);
    }

    public static void ApplyTheme(bool isDark)
    {
        var merged = Current?.Resources.MergedDictionaries;
        if (merged is null || merged.Count == 0) return;

        var targetUri = isDark ? DarkThemeUri : LightThemeUri;
        if (merged[0].Source == targetUri) return;

        merged[0] = new ResourceDictionary { Source = targetUri };
    }

    public static void ApplyFont(FontPreset preset)
    {
        if (Current is null) return;

        FontFamily family = preset switch
        {
            FontPreset.Monospace => new FontFamily("Cascadia Mono, Consolas, Courier New"),
            FontPreset.Consolas => new FontFamily("Consolas, Courier New"),
            FontPreset.SegoeUI => new FontFamily("Segoe UI Variable Text, Segoe UI"),
            FontPreset.SystemDefault => SystemFonts.MessageFontFamily,
            _ => new FontFamily("Cascadia Mono, Consolas, Courier New")
        };

        Current.Resources["AppFontFamily"] = family;
    }
}
