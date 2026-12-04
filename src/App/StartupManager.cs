using NowPlayingPanel.Core;
using Microsoft.Win32;

namespace NowPlayingPanel;

/// <summary>Launch at Windows sign-in through the per-user Run key.</summary>
internal static class StartupManager
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "NowPlayingPanel";

    /// <summary>Development builds never register themselves, so a stale bin\Debug path can't end up in Run.</summary>
    public static bool IsDevBuild => Environment.ProcessPath?.Contains(@"\bin\", StringComparison.OrdinalIgnoreCase) == true;

    public static void Apply(bool enabled)
    {
        if (IsDevBuild) return;
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKey);
            if (enabled) key.SetValue(ValueName, $"\"{Environment.ProcessPath}\" --background");
            else key.DeleteValue(ValueName, throwOnMissingValue: false);
        }
        catch (Exception ex)
        {
            Log.Error("Updating the startup entry failed", ex);
        }
    }
}
