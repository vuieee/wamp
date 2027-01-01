using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Wamp.Services;

/// <summary>
/// Registers per-user (HKCU) Windows audio file associations for wamp
/// and opens the Windows Default apps settings page.
/// </summary>
public static class FileAssociationService
{
    private const string ProgId = "wamp.AudioFile";
    private const string AppName = "wamp";
    private const string AppDescription = "Minimalist Acrylic Audio Player";
    private const uint SHCNE_ASSOCCHANGED = 0x08000000;
    private const uint SHCNF_IDLIST = 0x0000;

    [DllImport("shell32.dll")]
    private static extern void SHChangeNotify(uint wEventId, uint uFlags, nint dwItem1, nint dwItem2);

    public static void RegisterCurrentUserAssociations(bool notifyShell = false)
    {
        try
        {
            string? exePath = Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(exePath) || !exePath.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                return;

            string openCommand = $"\"{exePath}\" \"%1\"";
            string iconValue = $"\"{exePath}\",0";

            using (var progKey = Registry.CurrentUser.CreateSubKey($@"Software\Classes\{ProgId}"))
            {
                progKey.SetValue(null, "Audio File (wamp)");
                progKey.SetValue("FriendlyTypeName", "Audio File");

                using var defaultIcon = progKey.CreateSubKey("DefaultIcon");
                defaultIcon.SetValue(null, iconValue);

                using var cmdKey = progKey.CreateSubKey(@"shell\open\command");
                cmdKey.SetValue(null, openCommand);
            }

            using (var appKey = Registry.CurrentUser.CreateSubKey(@"Software\Classes\Applications\wamp.exe"))
            {
                appKey.SetValue("FriendlyAppName", AppName);

                using var cmdKey = appKey.CreateSubKey(@"shell\open\command");
                cmdKey.SetValue(null, openCommand);

                using var supportedTypes = appKey.CreateSubKey("SupportedTypes");
                foreach (string ext in AudioMetadataReader.SupportedExtensions)
                {
                    supportedTypes.SetValue(ext, string.Empty);
                }
            }

            using (var capKey = Registry.CurrentUser.CreateSubKey(@"Software\wamp\Capabilities"))
            {
                capKey.SetValue("ApplicationName", AppName);
                capKey.SetValue("ApplicationDescription", AppDescription);

                using var assocKey = capKey.CreateSubKey("FileAssociations");
                foreach (string ext in AudioMetadataReader.SupportedExtensions)
                {
                    assocKey.SetValue(ext, ProgId);
                }
            }

            using (var regApps = Registry.CurrentUser.CreateSubKey(@"Software\RegisteredApplications"))
            {
                regApps.SetValue(AppName, @"Software\wamp\Capabilities");
            }

            if (notifyShell)
            {
                SHChangeNotify(SHCNE_ASSOCCHANGED, SHCNF_IDLIST, 0, 0);
            }
        }
        catch
        {
            // Never crash startup or settings if registry access is restricted.
        }
    }

    public static bool IsMachineRegistered()
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"Software\RegisteredApplications");
            return key?.GetValue(AppName) is string;
        }
        catch
        {
            return false;
        }
    }

    public static void RegisterAndOpenDefaultApps()
    {
        string settingsUri;
        if (IsMachineRegistered())
        {
            settingsUri = "ms-settings:defaultapps?registeredAppMachine=wamp";
        }
        else
        {
            RegisterCurrentUserAssociations(notifyShell: true);
            settingsUri = "ms-settings:defaultapps?registeredAppUser=wamp";
        }

        try
        {
            Process.Start(new ProcessStartInfo(settingsUri)
            {
                UseShellExecute = true
            });
        }
        catch
        {
            try
            {
                Process.Start(new ProcessStartInfo("ms-settings:defaultapps")
                {
                    UseShellExecute = true
                });
            }
            catch { }
        }
    }
}
