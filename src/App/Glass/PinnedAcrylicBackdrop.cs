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
/// Dark glass is smoky so white text reads over any wallpaper; light glass is milky for dark text.
/// </summary>
public sealed partial class PinnedAcrylicBackdrop : SystemBackdrop
{
    private DesktopAcrylicController? _controller;
    private readonly SystemBackdropConfiguration _config = new() { IsInputActive = true };
    private bool _dark = true;

    public bool IsDark
    {
        get => _dark;
        set { _dark = value; Apply(); }
    }

    protected override void OnTargetConnected(ICompositionSupportsSystemBackdrop connectedTarget, XamlRoot xamlRoot)
    {
        base.OnTargetConnected(connectedTarget, xamlRoot);
        _controller = new DesktopAcrylicController { Kind = DesktopAcrylicKind.Thin };
        Apply();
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

    private void Apply()
    {
        _config.Theme = _dark ? SystemBackdropTheme.Dark : SystemBackdropTheme.Light;
        if (_controller is not { } c) return;
        c.TintColor = _dark ? Color.FromArgb(255, 16, 16, 20) : Color.FromArgb(255, 250, 250, 252);
        // Dark values measured against a white window behind the panel: every text run must hold 4.5:1.
        c.TintOpacity = _dark ? 0.62f : 0.30f;
        c.LuminosityOpacity = _dark ? 0.85f : 0.70f;
        c.FallbackColor = _dark ? Color.FromArgb(255, 32, 32, 36) : Color.FromArgb(255, 238, 238, 242);
    }
}
