using NowPlayingPanel.Core.Edge;
using static NowPlayingPanel.Core.Edge.EdgeAction;

namespace NowPlayingPanel.Tests.Edge;

public class EdgeRevealMachineTests
{
    // 1080p at 100%, taskbar at the bottom (48 px), panel 400 px wide on the right edge.
    private static readonly PixelRect Monitor = new(0, 0, 1920, 1080);
    private static readonly PixelRect WorkArea = new(0, 0, 1920, 1032);
    private static readonly PixelRect Panel = new(1520, 100, 1920, 900);

    private static readonly (int X, int Y) Edge = (1919, 500);
    private static readonly (int X, int Y) Away = (800, 500);
    private static readonly (int X, int Y) InPanel = (1600, 500);
    private static readonly (int X, int Y) EdgeBelowPanel = (1919, 950); // trigger zone, outside the panel bounds

    private sealed record Step((int X, int Y) Pos, int Ms, bool Visible, EdgeAction Expect,
        bool Button = false, bool Capture = false, bool Locked = false, bool Fullscreen = false);

    private static Step H((int, int) pos, int ms, EdgeAction expect = None, bool button = false, bool locked = false, bool fullscreen = false) =>
        new(pos, ms, Visible: false, expect, button, Locked: locked, Fullscreen: fullscreen);

    private static Step V((int, int) pos, int ms, EdgeAction expect = None, bool button = false, bool capture = false, bool locked = false, bool fullscreen = false) =>
        new(pos, ms, Visible: true, expect, button, capture, locked, fullscreen);

    private static EdgeInput Input(int x, int y, int ms, bool visible = false, bool button = false, bool capture = false,
        bool locked = false, bool fullscreen = false, double dpi = 1.0, PixelRect? monitor = null, PixelRect? workArea = null, PixelRect? panel = null) =>
        new(x, y, monitor ?? Monitor, workArea ?? WorkArea, dpi, button, locked, fullscreen, visible, panel ?? Panel, capture, TimeSpan.FromMilliseconds(ms));

    // Defaults: dwell 200 ms, hide delay 400 ms, manual grace 4 s.
    private static readonly Dictionary<string, (int? ManualAtMs, Step[] Steps)> Scenarios = new()
    {
        ["dwell: shows once the cursor rested on the edge for dwellMs"] = (null,
        [
            H(Edge, 0), H(Edge, 100), H(Edge, 199), H(Edge, 200, Show),
        ]),
        ["dwell: a late first sample starts the dwell, not the poll start"] = (null,
        [
            H(Away, 0), H(Away, 500), H(Edge, 600), H(Edge, 799), H(Edge, 800, Show),
        ]),
        ["dwell: leaving the zone resets it"] = (null,
        [
            H(Edge, 0), H(Edge, 150), H(Away, 160), H(Edge, 170), H(Edge, 300), H(Edge, 369), H(Edge, 370, Show),
        ]),
        ["dwell: drifting into the top corner resets it"] = (null,
        [
            H(Edge, 0), H(Edge, 150), H((1919, 10), 160), H(Edge, 170), H(Edge, 369), H(Edge, 370, Show),
        ]),
        ["dwell: drifting onto the taskbar band resets it"] = (null,
        [
            H(Edge, 0), H(Edge, 150), H((1919, 1050), 160), H(Edge, 170), H(Edge, 369), H(Edge, 370, Show),
        ]),
        ["dwell: second-to-last column counts and moving between the two columns doesn't reset"] = (null,
        [
            H((1918, 500), 0), H(Edge, 100), H((1918, 500), 199), H((1918, 500), 200, Show),
        ]),
        ["button: a press resets the dwell"] = (null,
        [
            H(Edge, 0), H(Edge, 150), H(Edge, 160, button: true), H(Edge, 170), H(Edge, 369), H(Edge, 370, Show),
        ]),
        ["button: held on the edge never reveals (e.g. dragging a window)"] = (null,
        [
            H(Edge, 0, button: true), H(Edge, 200, button: true), H(Edge, 1000, button: true), H(Edge, 5000, button: true),
        ]),
        ["locked: never reveals"] = (null,
        [
            H(Edge, 0, locked: true), H(Edge, 200, locked: true), H(Edge, 5000, locked: true),
        ]),
        ["locked: a lock blip resets the dwell"] = (null,
        [
            H(Edge, 0), H(Edge, 150), H(Edge, 160, locked: true), H(Edge, 170), H(Edge, 369), H(Edge, 370, Show),
        ]),
        ["fullscreen: never reveals"] = (null,
        [
            H(Edge, 0, fullscreen: true), H(Edge, 200, fullscreen: true), H(Edge, 5000, fullscreen: true),
        ]),
        ["fullscreen: ending fullscreen needs a fresh dwell"] = (null,
        [
            H(Edge, 0, fullscreen: true), H(Edge, 1000, fullscreen: true), H(Edge, 1100), H(Edge, 1299), H(Edge, 1300, Show),
        ]),
        ["visible: no re-show while already visible"] = (null,
        [
            V(Edge, 0), V(Edge, 200), V(Edge, 1000), V(Edge, 5000),
        ]),
        ["visible: the next reveal after a hide needs a fresh dwell"] = (null,
        [
            H(Edge, 0), H(Edge, 200, Show), V(Away, 300), V(Away, 700, Hide), H(Edge, 800), H(Edge, 999), H(Edge, 1000, Show),
        ]),
        ["hide: cursor inside the panel keeps it open"] = (null,
        [
            V(InPanel, 0), V(InPanel, 400), V(InPanel, 10_000),
        ]),
        ["hide: hides after hideDelayMs outside"] = (null,
        [
            V(InPanel, 0), V(Away, 100), V(Away, 499), V(Away, 500, Hide),
        ]),
        ["hide: re-entering resets the delay"] = (null,
        [
            V(Away, 0), V(Away, 300), V(InPanel, 310), V(Away, 320), V(Away, 719), V(Away, 720, Hide),
        ]),
        ["hide: the trigger zone counts as inside"] = (null,
        [
            V(EdgeBelowPanel, 0), V(EdgeBelowPanel, 400), V(EdgeBelowPanel, 5000), V(Away, 5100), V(Away, 5500, Hide),
        ]),
        ["hide: button held outside never hides; delay restarts on release"] = (null,
        [
            V(Away, 0, button: true), V(Away, 400, button: true), V(Away, 3000, button: true),
            V(Away, 3010), V(Away, 3409), V(Away, 3410, Hide),
        ]),
        ["hide: a press mid-delay restarts it"] = (null,
        [
            V(Away, 0), V(Away, 300), V(Away, 310, button: true), V(Away, 320), V(Away, 719), V(Away, 720, Hide),
        ]),
        ["hide: pointer capture (slider drag) never hides; delay restarts on release"] = (null,
        [
            V(Away, 0, capture: true), V(Away, 400, capture: true), V(Away, 3000, capture: true),
            V(Away, 3010), V(Away, 3409), V(Away, 3410, Hide),
        ]),
        ["lock while visible hides immediately, even inside the panel"] = (null,
        [
            V(InPanel, 0), V(InPanel, 10, Hide, locked: true),
        ]),
        ["lock while visible hides even during a slider drag"] = (null,
        [
            V(InPanel, 0, capture: true, button: true), V(InPanel, 10, Hide, capture: true, button: true, locked: true),
        ]),
        ["fullscreen while visible hides"] = (null,
        [
            V(InPanel, 0), V(InPanel, 10, Hide, fullscreen: true),
        ]),
        ["fullscreen: a manual show over an already-fullscreen app is not hidden by it"] = (100,
        [
            H(Away, 0, fullscreen: true), V(Away, 116, fullscreen: true), V(Away, 366, fullscreen: true),
            V(Away, 4099, fullscreen: true), V(Away, 4100, Hide, fullscreen: true),
        ]),
        ["fullscreen: cursor in a manually shown panel keeps it open over fullscreen"] = (0,
        [
            H(Away, 0, fullscreen: true), V(InPanel, 16, fullscreen: true), V(InPanel, 10_000, fullscreen: true),
        ]),
        ["fullscreen: starting again while shown hides"] = (0,
        [
            H(Away, 0, fullscreen: true), V(InPanel, 16, fullscreen: true), V(InPanel, 100), V(InPanel, 116, Hide, fullscreen: true),
        ]),
        ["repeat: lock returns Hide on every sample until the panel is hidden"] = (null,
        [
            V(InPanel, 0), V(InPanel, 10, Hide, locked: true), V(InPanel, 20, Hide, locked: true), H(InPanel, 30, locked: true),
        ]),
        ["repeat: Hide comes again after hideDelayMs while the panel still reports visible"] = (null,
        [
            V(Away, 0), V(Away, 400, Hide), V(Away, 416), V(Away, 815), V(Away, 816, Hide),
        ]),
        ["repeat: Show comes again after dwellMs while the panel still reports hidden"] = (null,
        [
            H(Edge, 0), H(Edge, 200, Show), H(Edge, 216), H(Edge, 415), H(Edge, 416, Show),
        ]),
        ["manual: cursor never enters -> hides after 4 s"] = (0,
        [
            V(Away, 0), V(Away, 500), V(Away, 3999), V(Away, 4000, Hide),
        ]),
        ["manual: once entered, normal hide delay applies"] = (0,
        [
            V(Away, 0), V(Away, 1000), V(InPanel, 1500), V(Away, 1600), V(Away, 1999), V(Away, 2000, Hide),
        ]),
        ["manual: still respects pointer capture after the grace"] = (0,
        [
            V(Away, 0), V(Away, 4000, capture: true), V(Away, 5000), V(Away, 5399), V(Away, 5400, Hide),
        ]),
        ["manual: lock still hides immediately during the grace"] = (0,
        [
            V(Away, 0), V(Away, 100, Hide, locked: true),
        ]),
        ["manual: notified just before the panel is visible"] = (0,
        [
            H(Away, 0), V(Away, 16), V(Away, 3999), V(Away, 4000, Hide),
        ]),
        ["manual: grace is dropped once the panel is hidden by someone else"] = (0,
        [
            V(Away, 0), H(Away, 100), H(Edge, 200), H(Edge, 400, Show), V(Away, 500), V(Away, 899), V(Away, 900, Hide),
        ]),
    };

    public static TheoryData<string> ScenarioNames() => new(Scenarios.Keys);

    [Theory]
    [MemberData(nameof(ScenarioNames))]
    public void Scenario(string name)
    {
        var (manualAt, steps) = Scenarios[name];
        var machine = new EdgeRevealMachine();
        if (manualAt is { } m)
            machine.NotifyShownManually(TimeSpan.FromMilliseconds(m));

        foreach (var s in steps)
        {
            var actual = machine.Update(Input(s.Pos.X, s.Pos.Y, s.Ms, s.Visible, s.Button, s.Capture, s.Locked, s.Fullscreen));
            Assert.True(s.Expect == actual, $"t={s.Ms}ms at {s.Pos}: expected {s.Expect}, got {actual}");
        }
    }

    [Fact]
    public void Manual_NotifiedWhileAHideIsInFlight_KeepsTheGrace()
    {
        // Cursor left the panel for the tray; the tray is clicked before the poll sees the panel hidden.
        var machine = new EdgeRevealMachine();
        Assert.Equal(None, machine.Update(Input(Away.X, Away.Y, 0, visible: true)));
        machine.NotifyShownManually(TimeSpan.FromMilliseconds(5));

        Assert.Equal(None, machine.Update(Input(Away.X, Away.Y, 16, visible: false)));
        Assert.Equal(None, machine.Update(Input(Away.X, Away.Y, 30, visible: true)));
        Assert.Equal(None, machine.Update(Input(Away.X, Away.Y, 4004, visible: true)));
        Assert.Equal(Hide, machine.Update(Input(Away.X, Away.Y, 4005, visible: true)));
    }

    [Theory]
    // dpi, monitor W x H, work-area bottom, x, y, reveals
    // 100 %: top guard 40 px, taskbar 48 px.
    [InlineData(1.0, 1920, 1080, 1032, 1919, 500, true)]
    [InlineData(1.0, 1920, 1080, 1032, 1918, 500, true)]
    [InlineData(1.0, 1920, 1080, 1032, 1917, 500, false)]
    [InlineData(1.0, 1920, 1080, 1032, 1919, 39, false)]
    [InlineData(1.0, 1920, 1080, 1032, 1919, 40, true)]
    [InlineData(1.0, 1920, 1080, 1032, 1919, 1031, true)]
    [InlineData(1.0, 1920, 1080, 1032, 1919, 1032, false)]
    [InlineData(1.0, 1920, 1080, 1032, 1919, 1079, false)]
    // 125 %: guard round(50).
    [InlineData(1.25, 2400, 1350, 1290, 2399, 49, false)]
    [InlineData(1.25, 2400, 1350, 1290, 2399, 50, true)]
    // 150 %: guard 60 px, taskbar 72 px.
    [InlineData(1.5, 2880, 1620, 1548, 2879, 59, false)]
    [InlineData(1.5, 2880, 1620, 1548, 2879, 60, true)]
    [InlineData(1.5, 2880, 1620, 1548, 2878, 800, true)]
    [InlineData(1.5, 2880, 1620, 1548, 2877, 800, false)]
    [InlineData(1.5, 2880, 1620, 1548, 2879, 1547, true)]
    [InlineData(1.5, 2880, 1620, 1548, 2879, 1548, false)]
    // 200 %: guard 80 px, taskbar 96 px.
    [InlineData(2.0, 3840, 2160, 2064, 3839, 79, false)]
    [InlineData(2.0, 3840, 2160, 2064, 3839, 80, true)]
    [InlineData(2.0, 3840, 2160, 2064, 3839, 2063, true)]
    [InlineData(2.0, 3840, 2160, 2064, 3839, 2064, false)]
    public void TriggerZone(double dpi, int width, int height, int workBottom, int x, int y, bool reveals)
    {
        var monitor = new PixelRect(0, 0, width, height);
        var work = new PixelRect(0, 0, width, workBottom);
        var machine = new EdgeRevealMachine();

        machine.Update(Input(x, y, 0, dpi: dpi, monitor: monitor, workArea: work));
        var action = machine.Update(Input(x, y, 200, dpi: dpi, monitor: monitor, workArea: work));

        Assert.Equal(reveals ? Show : None, action);
    }

    [Theory]
    // Monitor not at the origin (e.g. secondary placed above-right), taskbar at the top.
    // monitor L,T,R,B, work-area top, x, y, reveals
    [InlineData(1920, -1080, 3840, 0, -1032, 3839, -1033, false)] // on the top taskbar
    [InlineData(1920, -1080, 3840, 0, -1032, 3839, -1032, true)]  // first work-area row, below the 40 px guard
    [InlineData(1920, -1080, 3840, 0, -1080, 3839, -1041, false)] // no top taskbar: guard is relative to Monitor.Top
    [InlineData(1920, -1080, 3840, 0, -1080, 3839, -1040, true)]
    [InlineData(1920, -1080, 3840, 0, -1080, 1919, -500, false)]  // right edge of the *other* monitor
    public void TriggerZone_OffsetMonitorAndTopTaskbar(int l, int t, int r, int b, int workTop, int x, int y, bool reveals)
    {
        var monitor = new PixelRect(l, t, r, b);
        var work = new PixelRect(l, workTop, r, b);
        var machine = new EdgeRevealMachine();

        machine.Update(Input(x, y, 0, monitor: monitor, workArea: work));
        var action = machine.Update(Input(x, y, 200, monitor: monitor, workArea: work));

        Assert.Equal(reveals ? Show : None, action);
    }

    [Theory]
    [InlineData(0, 0, Show)]
    [InlineData(500, 499, None)]
    [InlineData(500, 500, Show)]
    public void CustomDwell(int dwellMs, int secondSampleMs, EdgeAction expected)
    {
        var machine = new EdgeRevealMachine(dwellMs: dwellMs);
        var first = machine.Update(Input(Edge.X, Edge.Y, 0));
        if (secondSampleMs == 0)
        {
            Assert.Equal(expected, first);
            return;
        }
        Assert.Equal(None, first);
        Assert.Equal(expected, machine.Update(Input(Edge.X, Edge.Y, secondSampleMs)));
    }

    [Theory]
    [InlineData(1000, 999, None)]
    [InlineData(1000, 1000, Hide)]
    [InlineData(0, 0, Hide)]
    public void CustomHideDelay(int hideDelayMs, int secondSampleMs, EdgeAction expected)
    {
        var machine = new EdgeRevealMachine(hideDelayMs: hideDelayMs);
        var first = machine.Update(Input(Away.X, Away.Y, 0, visible: true));
        if (secondSampleMs == 0)
        {
            Assert.Equal(expected, first);
            return;
        }
        Assert.Equal(None, first);
        Assert.Equal(expected, machine.Update(Input(Away.X, Away.Y, secondSampleMs, visible: true)));
    }

    [Theory]
    // dpi, panel left (panel spans top 100..900 scaled), cursor x, stays open
    // Margin round(8 * dpi): 8 / 12 / 16 px.
    [InlineData(1.0, 1520, 1512, true)]
    [InlineData(1.0, 1520, 1511, false)]
    [InlineData(1.25, 1520, 1510, true)]
    [InlineData(1.25, 1520, 1509, false)]
    [InlineData(1.5, 1520, 1508, true)]
    [InlineData(1.5, 1520, 1507, false)]
    [InlineData(2.0, 1520, 1504, true)]
    [InlineData(2.0, 1520, 1503, false)]
    public void HideMargin_ScalesWithDpi(double dpi, int panelLeft, int x, bool staysOpen)
    {
        var monitor = new PixelRect(0, 0, 3840, 2160);
        var panel = new PixelRect(panelLeft, 100, 3840, 900);
        var machine = new EdgeRevealMachine();

        machine.Update(Input(x, 500, 0, visible: true, dpi: dpi, monitor: monitor, workArea: monitor, panel: panel));
        var action = machine.Update(Input(x, 500, 400, visible: true, dpi: dpi, monitor: monitor, workArea: monitor, panel: panel));

        Assert.Equal(staysOpen ? None : Hide, action);
    }

    [Theory]
    [InlineData(1600, 91, false)] // above the 8 px margin
    [InlineData(1600, 92, true)]
    [InlineData(1600, 907, true)]
    [InlineData(1600, 908, false)]
    public void HideMargin_AppliesVertically(int x, int y, bool staysOpen)
    {
        var machine = new EdgeRevealMachine();
        // x = 1600 is far from the edge, so the trigger zone can't keep it open.
        machine.Update(Input(x, y, 0, visible: true));
        Assert.Equal(staysOpen ? None : Hide, machine.Update(Input(x, y, 400, visible: true)));
    }

    [Theory]
    // dpi, monitor width, x, visible, locked, fullscreen, expected ms
    [InlineData(1.0, 1920, 800, false, false, false, 100)]
    [InlineData(1.0, 1920, 1869, false, false, false, 100)]
    [InlineData(1.0, 1920, 1870, false, false, false, 16)]  // within 50 px of the edge
    [InlineData(1.0, 1920, 1919, false, false, false, 16)]
    [InlineData(1.0, 1920, 800, true, false, false, 16)]    // panel visible
    [InlineData(1.5, 2880, 2804, false, false, false, 100)]
    [InlineData(1.5, 2880, 2805, false, false, false, 16)]  // 75 px at 150 %
    [InlineData(2.0, 3840, 3739, false, false, false, 100)]
    [InlineData(2.0, 3840, 3740, false, false, false, 16)]  // 100 px at 200 %
    [InlineData(1.0, 1920, 800, false, false, true, 250)]
    [InlineData(1.0, 1920, 1919, false, false, true, 250)]  // fullscreen beats near-edge
    [InlineData(1.0, 1920, 800, true, false, true, 250)]    // ...and visible
    [InlineData(1.0, 1920, 800, false, true, false, 250)]
    [InlineData(1.0, 1920, 1919, true, true, false, 250)]
    public void PollInterval(double dpi, int width, int x, bool visible, bool locked, bool fullscreen, int expected)
    {
        var monitor = new PixelRect(0, 0, width, 2160);
        var input = Input(x, 500, 0, visible, locked: locked, fullscreen: fullscreen, dpi: dpi, monitor: monitor, workArea: monitor);
        Assert.Equal(expected, new EdgeRevealMachine().SuggestedPollIntervalMs(input));
    }
}
