using System.Diagnostics;
using NowPlayingPanel.Core;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.Windows.AppLifecycle;

namespace NowPlayingPanel;

/// <summary>Custom entry point: one instance only. Launching it again just shows the panel.</summary>
public static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        WinRT.ComWrappersSupport.InitializeComWrappers();
        Log.Info($"Launch (pid {Environment.ProcessId}, args: {string.Join(' ', args)})");

        // A test instance with its own data dir (NPP_DATA_DIR) must not redirect into the user's real instance.
        var key = Environment.GetEnvironmentVariable("NPP_DATA_DIR") is { Length: > 0 } dir
            // A stable hash: string.GetHashCode is randomized per process, so two launches would never meet.
            ? "NowPlayingPanel.Test." + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
                System.Text.Encoding.UTF8.GetBytes(Path.GetFullPath(dir).TrimEnd('\\').ToUpperInvariant())))[..16]
            : "NowPlayingPanel.Main";
        var main = AppInstance.FindOrRegisterForKey(key);
        if (!main.IsCurrent)
        {
            // Hand over to the running instance, but never vanish silently: if that instance is gone (a stale
            // registration, e.g. after a logoff killed it mid-flight) or does not answer, run this one instead.
            if (IsAlive(main.ProcessId) && TryRedirect(main))
            {
                Log.Info($"Already running (pid {main.ProcessId}): handed the launch over");
                return 0;
            }
            Log.Warn($"Instance key held by pid {main.ProcessId}, which is gone or not answering: starting here");
        }
        else
        {
            main.Activated += (_, _) => App.Current?.OnRedirectedLaunch();
        }

        App.StartedInBackground = args.Contains("--background", StringComparer.OrdinalIgnoreCase);
        App.Pinned = args.Contains("--pin", StringComparer.OrdinalIgnoreCase);
        Application.Start(p =>
        {
            SynchronizationContext.SetSynchronizationContext(new DispatcherQueueSynchronizationContext(DispatcherQueue.GetForCurrentThread()));
            _ = new App();
        });
        Log.Info("Exited");
        return 0;
    }

    private static bool IsAlive(uint pid)
    {
        try
        {
            using var p = Process.GetProcessById((int)pid);
            return !p.HasExited && string.Equals(p.ProcessName, Process.GetCurrentProcess().ProcessName, StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false; // no such process
        }
    }

    private static bool TryRedirect(AppInstance main)
    {
        try
        {
            var activation = AppInstance.GetCurrent().GetActivatedEventArgs();
            // Off the STA thread (waiting on it here would deadlock), and bounded: a hung target must not hang us.
            return Task.Run(() => main.RedirectActivationToAsync(activation).AsTask()).Wait(TimeSpan.FromSeconds(5));
        }
        catch (Exception ex)
        {
            Log.Warn($"Redirect to pid {main.ProcessId} failed: {ex.Message}");
            return false;
        }
    }
}
