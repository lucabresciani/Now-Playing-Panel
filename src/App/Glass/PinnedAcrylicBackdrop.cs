using Microsoft.UI.Composition;
using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace CoolMediaPlayer.Glass;

/// <summary>
/// Thin desktop acrylic that always renders in its "active" look.
/// The panel never takes activation (WS_EX_NOACTIVATE), so the stock backdrop
/// would fall back to its flat inactive colour; pinning IsInputActive keeps the live blur.
/// </summary>
public sealed partial class PinnedAcrylicBackdrop : SystemBackdrop
{
    private DesktopAcrylicController? _controller;
    private SystemBackdropConfiguration? _config;

    protected override void OnTargetConnected(ICompositionSupportsSystemBackdrop connectedTarget, XamlRoot xamlRoot)
    {
        base.OnTargetConnected(connectedTarget, xamlRoot);
        bool dark = Application.Current.RequestedTheme == ApplicationTheme.Dark;

        _config = new SystemBackdropConfiguration
        {
            IsInputActive = true,
            Theme = dark ? SystemBackdropTheme.Dark : SystemBackdropTheme.Light,
        };
        _controller = new DesktopAcrylicController
        {
            Kind = DesktopAcrylicKind.Thin,
            TintColor = dark ? Color.FromArgb(255, 16, 16, 20) : Color.FromArgb(255, 250, 250, 252),
            TintOpacity = dark ? 0.42f : 0.30f,
            LuminosityOpacity = dark ? 0.62f : 0.70f,
            FallbackColor = dark ? Color.FromArgb(255, 32, 32, 36) : Color.FromArgb(255, 238, 238, 242),
        };
        _controller.AddSystemBackdropTarget(connectedTarget);
        _controller.SetSystemBackdropConfiguration(_config);
    }

    protected override void OnTargetDisconnected(ICompositionSupportsSystemBackdrop disconnectedTarget)
    {
        base.OnTargetDisconnected(disconnectedTarget);
        _controller?.RemoveSystemBackdropTarget(disconnectedTarget);
        _controller?.Dispose();
        _controller = null;
    }
}
