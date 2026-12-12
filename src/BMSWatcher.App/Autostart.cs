using Microsoft.Win32;

namespace BMSWatcher.App;

/// <summary>"Start with Windows" for the current user. The registry is the only place this is stored.</summary>
public static class Autostart
{
    public const string TrayOnlyArgument = "--tray";
    private const string KeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    /// <summary>Where Task Manager and Windows Settings record that the user switched an entry off.</summary>
    private const string ApprovedKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
    private const string ValueName = "BMSWatcher";

    private static string Command => $"\"{Environment.ProcessPath}\" {TrayOnlyArgument}";

    public static bool IsEnabled
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(KeyPath);
            return key?.GetValue(ValueName) is not null && !IsSwitchedOffInWindows;
        }
        set
        {
            using var key = Registry.CurrentUser.CreateSubKey(KeyPath);
            if (value)
            {
                key.SetValue(ValueName, Command);
                using var approved = Registry.CurrentUser.OpenSubKey(ApprovedKeyPath, writable: true);
                approved?.DeleteValue(ValueName, throwOnMissingValue: false); // without an entry, Windows runs it
            }
            else
                key.DeleteValue(ValueName, throwOnMissingValue: false);
        }
    }

    private static bool IsSwitchedOffInWindows
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(ApprovedKeyPath);
            return key?.GetValue(ValueName) is byte[] { Length: > 0 } state && (state[0] & 1) != 0; // odd means off
        }
    }

    /// <summary>Keeps the entry pointing at the .exe if it has been moved.</summary>
    public static void Refresh()
    {
        if (IsEnabled)
            IsEnabled = true;
    }
}
