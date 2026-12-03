using CoolMediaPlayer.Core;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.Windows.AppLifecycle;

namespace CoolMediaPlayer;

/// <summary>Custom entry point: one instance only. Launching it again just shows the panel.</summary>
public static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        WinRT.ComWrappersSupport.InitializeComWrappers();

        // A test instance with its own data dir (CMP_DATA_DIR) must not redirect into the user's real instance.
        var key = Environment.GetEnvironmentVariable("CMP_DATA_DIR") is { Length: > 0 } dir
            ? "CoolMediaPlayer.Test." + (uint)StringComparer.OrdinalIgnoreCase.GetHashCode(dir)
            : "CoolMediaPlayer.Main";
        var main = AppInstance.FindOrRegisterForKey(key);
        if (!main.IsCurrent)
        {
            var activation = AppInstance.GetCurrent().GetActivatedEventArgs();
            // Redirect off the STA thread: waiting on it here would deadlock.
            Task.Run(() => main.RedirectActivationToAsync(activation).AsTask()).Wait();
            return 0;
        }
        main.Activated += (_, _) => App.Current?.OnRedirectedLaunch();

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
}
