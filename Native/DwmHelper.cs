using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Win32;
using Wamp.Models;
using ThemeMode = Wamp.Models.ThemeMode;

namespace Wamp.Native;

public static class DwmHelper
{
    private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
    private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
    private const int DWMWA_BORDER_COLOR = 34;
    private const int DWMWA_SYSTEMBACKDROP_TYPE = 38;

    private const int DWMWCP_ROUND = 2;

    private const int DWMSBT_NONE = 1;
    private const int DWMSBT_MAINWINDOW = 2;      // Mica
    private const int DWMSBT_TRANSIENTWINDOW = 3; // Acrylic
    private const int DWMSBT_TABBEDWINDOW = 4;    // Mica Alt

    private const uint DWMWA_COLOR_NONE = 0xFFFFFFFE;

    // COLORREF is 0x00BBGGRR
    private const uint DarkBorderColor = 0x003D3A3A;
    private const uint LightBorderColor = 0x00CCC8C8;

    [StructLayout(LayoutKind.Sequential)]
    private struct MARGINS
    {
        public int cxLeftWidth;
        public int cxRightWidth;
        public int cyTopHeight;
        public int cyBottomHeight;

        public MARGINS(int all)
        {
            cxLeftWidth = all;
            cxRightWidth = all;
            cyTopHeight = all;
            cyBottomHeight = all;
        }
    }

    [DllImport("dwmapi.dll", PreserveSig = true)]
    private static extern int DwmSetWindowAttribute(
        nint hwnd,
        int attr,
        ref int attrValue,
        int attrSize);

    [DllImport("dwmapi.dll", PreserveSig = true)]
    private static extern int DwmSetWindowAttribute(
        nint hwnd,
        int attr,
        ref uint attrValue,
        int attrSize);

    private const int GWL_STYLE = -16;
    private const nint WS_SYSMENU = 0x00080000;
    private const uint SWP_NOSIZE = 0x0001;
    private const uint SWP_NOMOVE = 0x0002;
    private const uint SWP_NOZORDER = 0x0004;
    private const uint SWP_NOACTIVATE = 0x0010;
    private const uint SWP_FRAMECHANGED = 0x0020;

    [DllImport("dwmapi.dll", PreserveSig = true)]
    private static extern int DwmExtendFrameIntoClientArea(
        nint hwnd,
        ref MARGINS pMarInset);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW", SetLastError = true)]
    private static extern nint GetWindowLongPtr(nint hwnd, int nIndex);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW", SetLastError = true)]
    private static extern nint SetWindowLongPtr(nint hwnd, int nIndex, nint dwNewLong);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPos(
        nint hwnd,
        nint hWndInsertAfter,
        int x,
        int y,
        int cx,
        int cy,
        uint uFlags);

    public static void HideNativeCaptionButtons(nint hwnd)
    {
        if (hwnd == 0) return;

        nint style = GetWindowLongPtr(hwnd, GWL_STYLE);
        nint nextStyle = style & ~WS_SYSMENU;
        if (nextStyle != style)
        {
            _ = SetWindowLongPtr(hwnd, GWL_STYLE, nextStyle);
            _ = SetWindowPos(
                hwnd, 0, 0, 0, 0, 0,
                SWP_NOMOVE | SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE | SWP_FRAMECHANGED);
        }
    }

    public static void ApplyWindowBackdrop(
        Window window,
        bool isDark,
        bool transparencyEnabled,
        BackdropStyle style)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == 0) return;

        HideNativeCaptionButtons(hwnd);

        var source = HwndSource.FromHwnd(hwnd);
        if (source?.CompositionTarget is not null)
        {
            source.CompositionTarget.BackgroundColor = Colors.Transparent;
        }

        // Extend glass frame into the entire client area so system backdrops shine through.
        var margins = new MARGINS(-1);
        _ = DwmExtendFrameIntoClientArea(hwnd, ref margins);

        // Dark/light mode for DWM chrome and backdrop tint.
        int darkMode = isDark ? 1 : 0;
        _ = DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref darkMode, sizeof(int));

        // Rounded corners on Windows 11.
        int cornerPref = DWMWCP_ROUND;
        _ = DwmSetWindowAttribute(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref cornerPref, sizeof(int));

        // Subtle outer border color.
        uint borderColor = transparencyEnabled
            ? (isDark ? DarkBorderColor : LightBorderColor)
            : (isDark ? DarkBorderColor : DWMWA_COLOR_NONE);
        _ = DwmSetWindowAttribute(hwnd, DWMWA_BORDER_COLOR, ref borderColor, sizeof(uint));

        // System backdrop type (Windows 11 22H2+).
        int backdropType = !transparencyEnabled
            ? DWMSBT_NONE
            : style switch
            {
                BackdropStyle.Acrylic => DWMSBT_TRANSIENTWINDOW,
                BackdropStyle.Mica => DWMSBT_MAINWINDOW,
                BackdropStyle.MicaAlt => DWMSBT_TABBEDWINDOW,
                _ => DWMSBT_TRANSIENTWINDOW
            };

        _ = DwmSetWindowAttribute(hwnd, DWMWA_SYSTEMBACKDROP_TYPE, ref backdropType, sizeof(int));
    }

    public static bool IsSystemDarkTheme()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            if (key?.GetValue("AppsUseLightTheme") is int value)
            {
                return value == 0;
            }
        }
        catch
        {
            // Default to dark theme if registry read is blocked or unavailable.
        }

        return true;
    }

    public static bool IsDarkThemeActive(ThemeMode mode) => mode switch
    {
        ThemeMode.Dark => true,
        ThemeMode.Light => false,
        ThemeMode.System => IsSystemDarkTheme(),
        _ => true
    };
}
