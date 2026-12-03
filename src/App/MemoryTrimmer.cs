using Microsoft.UI.Dispatching;
using static CoolMediaPlayer.Native.Win32;

namespace CoolMediaPlayer;

/// <summary>
/// Gives memory back while the panel sits hidden. The managed heap is tiny, so the GC rarely runs on its own,
/// yet each cover, brush and animation also holds native memory that is freed only when its wrapper is
/// collected. After the panel has been hidden and quiet for a while: a full, compacting collection (with
/// finalizers, which release those native parts), then the working set is trimmed so Windows can reuse the
/// pages. Anything touched again on the next reveal comes back from the standby list in milliseconds.
/// </summary>
internal sealed class MemoryTrimmer
{
    private static readonly TimeSpan QuietDelay = TimeSpan.FromSeconds(30);
    private readonly DispatcherQueueTimer _timer;
    private readonly Func<bool> _isShown;

    public MemoryTrimmer(DispatcherQueue queue, Func<bool> isShown)
    {
        _isShown = isShown;
        _timer = queue.CreateTimer();
        _timer.IsRepeating = false;
        _timer.Interval = QuietDelay;
        _timer.Tick += (_, _) => Trim();
    }

    /// <summary>Something allocated while hidden (hide, track change): trim once things have been quiet for 30 s.</summary>
    public void Poke()
    {
        _timer.Stop();
        _timer.Start();
    }

    public void Cancel() => _timer.Stop();

    private void Trim()
    {
        if (_isShown()) return;
        try
        {
            System.Runtime.GCSettings.LargeObjectHeapCompactionMode = System.Runtime.GCLargeObjectHeapCompactionMode.CompactOnce;
            GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
            GC.WaitForPendingFinalizers();
            GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true, compacting: true);
            EmptyWorkingSet(GetCurrentProcess());
        }
        catch (Exception ex)
        {
            Core.Log.Warn($"Memory trim failed: {ex.Message}");
        }
    }
}
