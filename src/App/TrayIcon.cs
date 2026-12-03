using System.Windows.Input;
using H.NotifyIcon;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Imaging;

namespace CoolMediaPlayer;

/// <summary>The app's only persistent presence: a tray icon with a native menu.</summary>
internal sealed class TrayIcon : IDisposable
{
    private readonly TaskbarIcon _icon;
    private readonly ToggleMenuFlyoutItem _lockItem;
    private readonly ToggleMenuFlyoutItem _startupItem;

    public TrayIcon(Action showPanel, Action<bool> setLocked, Action<bool> setStartAtLogin, Action exit, bool locked, bool startAtLogin)
    {
        _lockItem = new ToggleMenuFlyoutItem { Text = "Blocca comparsa dal bordo", IsChecked = locked };
        _lockItem.Command = new Command(() => setLocked(_lockItem.IsChecked));
        _startupItem = new ToggleMenuFlyoutItem { Text = "Avvia con Windows", IsChecked = startAtLogin, IsEnabled = !StartupManager.IsDevBuild };
        _startupItem.Command = new Command(() => setStartAtLogin(_startupItem.IsChecked));

        var menu = new MenuFlyout();
        menu.Items.Add(new MenuFlyoutItem { Text = "Mostra pannello", Command = new Command(showPanel) });
        menu.Items.Add(_lockItem);
        menu.Items.Add(_startupItem);
        menu.Items.Add(new MenuFlyoutSeparator());
        menu.Items.Add(new MenuFlyoutItem { Text = "Esci", Command = new Command(exit) });

        _icon = new TaskbarIcon
        {
            ToolTipText = "Cool Media Player",
            IconSource = new BitmapImage(new Uri(Path.Combine(AppContext.BaseDirectory, "Assets", "AppIcon.ico"))),
            ContextMenuMode = ContextMenuMode.PopupMenu,
            ContextFlyout = menu,
            NoLeftClickDelay = true,
            LeftClickCommand = new Command(showPanel),
        };
        _icon.ForceCreate(enablesEfficiencyMode: false);
    }

    public void SetLocked(bool locked) => _lockItem.IsChecked = locked;

    public void Dispose() => _icon.Dispose();

    private sealed class Command(Action run) : ICommand
    {
        public event EventHandler? CanExecuteChanged { add { } remove { } }
        public bool CanExecute(object? parameter) => true;
        public void Execute(object? parameter) => run();
    }
}
