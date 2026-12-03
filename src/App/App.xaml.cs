using CoolMediaPlayer.Core;
using Microsoft.UI.Xaml;

namespace CoolMediaPlayer;

public partial class App : Application
{
    private PanelWindow? _panel;

    public App()
    {
        InitializeComponent();
        UnhandledException += (_, e) => Log.Error("Unhandled UI exception", e.Exception);
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        Log.Info($"Starting (OS {Environment.OSVersion.Version})");
        _panel = new PanelWindow();
        _panel.ShowPanel();
    }
}
