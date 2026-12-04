using NowPlayingPanel.Core;
using NowPlayingPanel.Core.Audio;
using NowPlayingPanel.Core.Media;
using Microsoft.UI.Xaml;

namespace NowPlayingPanel;

public partial class App : Application
{
    public static bool StartedInBackground { get; set; }
    /// <summary>Dev flag (--pin): keep the panel open and skip the edge trigger, for screenshots.</summary>
    public static bool Pinned { get; set; }
    public static new App? Current => Application.Current as App;

    private readonly SettingsStore _store = new();
    private Settings _settings = new();
    private PanelWindow? _panel;
    private EdgeTrigger? _edge;
    private TrayIcon? _tray;
    private Microsoft.UI.Dispatching.DispatcherQueueTimer? _hello; // held so the login hello can't be collected
    private readonly MediaService _media = new();
    private readonly VolumeService _volume = new();

    public App()
    {
        InitializeComponent();
        UnhandledException += (_, e) => { Log.Error("Unhandled UI exception", e.Exception); e.Handled = true; };
        TaskScheduler.UnobservedTaskException += (_, e) => { Log.Error("Unobserved task exception", e.Exception); e.SetObserved(); };
    }

    protected override async void OnLaunched(LaunchActivatedEventArgs args)
    {
        Log.Info($"Starting (OS {Environment.OSVersion.Version}, background={StartedInBackground})");
        _settings = _store.Load();
        StartupManager.Apply(_settings.StartAtLogin);

        _panel = new PanelWindow();
        _panel.PrimeInput();
        _panel.SetLocked(_settings.Locked);
        _panel.LockRequested += () =>
        {
            SetLocked(!_settings.Locked);
            if (_settings.Locked) _panel.HidePanel();
        };

        _volume.Start();
        _panel.Attach(_media, _volume);
        try { await _media.StartAsync(); }
        catch (Exception ex) { Log.Error("Media service failed to start", ex); }

        _edge = new EdgeTrigger(_panel, () => _settings.Locked, _settings.DwellMs, _settings.HideDelayMs);
        if (Pinned) { _panel.ShowPanel(); return; }
        _edge.Start();

        _tray = new TrayIcon(
            showPanel: () => _edge.ShowManually(),
            setLocked: SetLocked,
            setStartAtLogin: on => { _settings = _settings with { StartAtLogin = on }; _store.Save(_settings); StartupManager.Apply(on); },
            exit: Exit,
            locked: _settings.Locked,
            startAtLogin: _settings.StartAtLogin);

        if (!StartedInBackground) _edge.ShowManually(); // a manual launch shows that it is running
        else if (!_settings.Locked)
        {
            // At login it says hello once: the panel slides out for a moment (it hides on its own after the
            // manual-show grace unless the pointer goes to it), so the owner sees it is running.
            var hello = _hello = _panel.DispatcherQueue.CreateTimer();
            hello.Interval = TimeSpan.FromSeconds(2);
            hello.IsRepeating = false;
            hello.Tick += (_, _) => { if (!_panel.IsShown) _edge.ShowManually(); };
            hello.Start();
        }
    }

    /// <summary>Someone launched the exe again while it was running.</summary>
    public void OnRedirectedLaunch() => _panel?.DispatcherQueue.TryEnqueue(() => _edge?.ShowManually());

    private void SetLocked(bool locked)
    {
        _settings = _settings with { Locked = locked };
        _store.Save(_settings);
        _panel?.SetLocked(locked);
        _tray?.SetLocked(locked);
        Log.Info(locked ? "Edge reveal locked" : "Edge reveal unlocked");
    }

    private new async void Exit()
    {
        _tray?.Dispose();
        _volume.Dispose();
        await _media.DisposeAsync();
        _panel?.Close();
        base.Exit();
    }
}
