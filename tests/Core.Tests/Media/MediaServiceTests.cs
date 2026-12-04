using System.Runtime.InteropServices.WindowsRuntime;
using NowPlayingPanel.Core.Media;
using Windows.Foundation;
using Windows.Storage.Streams;

public class MediaServiceTests
{
    private static readonly DateTimeOffset T0 = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Unstamped = default;

    private static MediaSnapshot Snap(DateTimeOffset stamp, double position = 10, PlaybackState state = PlaybackState.Playing,
        string trackKey = "k", double rate = 1) =>
        new("Chrome", false, "t", "a", "b", null, trackKey, state,
            TimeSpan.FromSeconds(position), TimeSpan.FromSeconds(100), stamp, rate, true, true, true, true);

    // ---- unstamped timelines ----

    [Fact]
    public void StampedSampleIsKept() =>
        Assert.Equal(T0, MediaService.StabilizeStamp(Snap(T0), Snap(T0.AddDays(-1)), T0.AddHours(1)).PositionUpdatedAt);

    [Fact]
    public void FirstUnstampedSampleIsStampedNow() =>
        Assert.Equal(T0, MediaService.StabilizeStamp(Snap(Unstamped), null, T0).PositionUpdatedAt);

    [Fact]
    public void UnchangedUnstampedSampleKeepsPreviousStampAndEqualsPrevious()
    {
        var first = MediaService.StabilizeStamp(Snap(Unstamped), null, T0);
        var again = MediaService.StabilizeStamp(Snap(Unstamped), first, T0.AddSeconds(30));
        Assert.Equal(T0, again.PositionUpdatedAt);
        Assert.Equal(first, again); // so no SnapshotChanged and no progress jump back
        Assert.Equal(TimeSpan.FromSeconds(40), ProgressClock.Estimate(again, T0.AddSeconds(30)));
    }

    [Fact]
    public void UnstampedSampleIsRestampedWhenItChanges()
    {
        var first = MediaService.StabilizeStamp(Snap(Unstamped), null, T0);
        var later = T0.AddSeconds(30);
        Assert.Equal(later, MediaService.StabilizeStamp(Snap(Unstamped, position: 40), first, later).PositionUpdatedAt);
        Assert.Equal(later, MediaService.StabilizeStamp(Snap(Unstamped, state: PlaybackState.Paused), first, later).PositionUpdatedAt);
        Assert.Equal(later, MediaService.StabilizeStamp(Snap(Unstamped, trackKey: "other"), first, later).PositionUpdatedAt);
        Assert.Equal(later, MediaService.StabilizeStamp(Snap(Unstamped, rate: 2), first, later).PositionUpdatedAt);
    }

    // ---- SnapshotChanged delivery ----

    [Fact]
    public async Task SnapshotChangedFiresOnlyOnRealChanges()
    {
        await using var service = new MediaService();
        var raised = new List<MediaSnapshot?>();
        service.SnapshotChanged += raised.Add;

        var a = Snap(T0);
        await Publish(service, a);
        await Publish(service, a with { }); // equal value, different instance
        await Publish(service, Snap(T0, position: 20));
        await Publish(service, null);

        Assert.Equal([a, Snap(T0, position: 20), null], raised);
        Assert.Same(a, raised[0]);
    }

    [Fact]
    public async Task SnapshotChangedRunsOutsideTheGate()
    {
        var service = new MediaService();
        var disposedInsideHandler = false;
        // A handler that blocks on the service (as a UI-thread handler waiting synchronously might) must not deadlock.
        service.SnapshotChanged += _ => disposedInsideHandler = service.DisposeAsync().AsTask().Wait(TimeSpan.FromSeconds(5));

        await Publish(service, Snap(T0)).WaitAsync(TimeSpan.FromSeconds(10));
        Assert.True(disposedInsideHandler);
    }

    [Fact]
    public async Task ThrowingHandlerDoesNotBreakTheService()
    {
        await using var service = new MediaService();
        var calls = 0;
        service.SnapshotChanged += _ => { calls++; throw new InvalidOperationException("boom"); };

        await Publish(service, Snap(T0));
        await Publish(service, Snap(T0, position: 20));
        Assert.Equal(2, calls);
        Assert.Equal(Snap(T0, position: 20), service.Current);
    }

    private static Task Publish(MediaService service, MediaSnapshot? snapshot) =>
        service.RunAsync("test", () =>
        {
            service.Commit(snapshot);
            return Task.CompletedTask;
        });

    // ---- thumbnails ----

    [Fact]
    public async Task ThumbnailIsRead()
    {
        using var stream = new InMemoryRandomAccessStream();
        await stream.WriteAsync(new byte[] { 1, 2, 3 }.AsBuffer());
        stream.Seek(0);
        var bytes = await MediaService.ReadThumbnailAsync(RandomAccessStreamReference.CreateFromStream(stream), TimeSpan.FromSeconds(5));
        Assert.Equal([1, 2, 3], bytes);
    }

    [Fact]
    public async Task HungThumbnailReadTimesOutToNull()
    {
        var bytes = await MediaService.ReadThumbnailAsync(new HangingReference(), TimeSpan.FromMilliseconds(100))
            .WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Null(bytes);
    }

    private sealed partial class HangingReference : IRandomAccessStreamReference
    {
        public IAsyncOperation<IRandomAccessStreamWithContentType> OpenReadAsync() =>
            AsyncInfo.Run(_ => new TaskCompletionSource<IRandomAccessStreamWithContentType>().Task);
    }
}
