namespace CoolMediaPlayer.Core.Media;

/// <summary>
/// Track identity and album-art retention. Apps (Spotify especially) often publish a track's text first and its
/// thumbnail a moment later, or re-publish without one; this keeps the last art for the same track meanwhile.
/// Not thread-safe; the caller serializes access.
/// </summary>
internal sealed class TrackArt
{
    private string? _key;
    private byte[]? _art;

    public static string KeyFor(string appId, string title, string artist, string album) =>
        string.Join('\u001F', appId.Trim(), title.Trim(), artist.Trim(), album.Trim());

    /// <summary>Returns the art to show for <paramref name="trackKey"/> given a freshly delivered (possibly null) thumbnail.</summary>
    public byte[]? Resolve(string trackKey, byte[]? incoming)
    {
        if (trackKey != _key)
        {
            _key = trackKey;
            _art = incoming;
        }
        else if (incoming is not null && (_art is null || !incoming.AsSpan().SequenceEqual(_art)))
        {
            _art = incoming;
        }
        return _art;
    }

    public void Reset() => (_key, _art) = (null, null);
}
