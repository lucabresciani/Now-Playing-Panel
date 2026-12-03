using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;

namespace CoolMediaPlayer;

public sealed partial class PanelWindow : Window
{
    public PanelWindow()
    {
        InitializeComponent();
        if (AppWindow.Presenter is OverlappedPresenter p)
        {
            p.SetBorderAndTitleBar(false, false);
            p.IsResizable = p.IsMinimizable = p.IsMaximizable = false;
            p.IsAlwaysOnTop = true;
        }
        AppWindow.IsShownInSwitchers = false;
    }

    public void ShowPanel() => AppWindow.Show(false);
}
