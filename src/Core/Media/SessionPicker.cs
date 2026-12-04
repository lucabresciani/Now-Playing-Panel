namespace NowPlayingPanel.Core.Media;

/// <summary>Chooses which media session the panel follows. Spotify first, then whatever is playing.</summary>
public static class SessionPicker
{
    /// <summary>
    /// Returns the index of the session to show, or -1 when <paramref name="sessions"/> is empty.
    /// Priority: playing Spotify; any playing session (the system current one first); paused Spotify;
    /// any Spotify; the system current session; the first session.
    /// </summary>
    public static int Pick(IReadOnlyList<SessionInfo> sessions, string? currentSystemSessionAppId)
    {
        if (sessions.Count == 0) return -1;

        bool IsCurrent(SessionInfo s) =>
            currentSystemSessionAppId is not null && string.Equals(s.AppId, currentSystemSessionAppId, StringComparison.OrdinalIgnoreCase);

        int i;
        if ((i = IndexOf(sessions, s => IsSpotify(s.AppId) && s.State == PlaybackState.Playing)) >= 0) return i;
        if ((i = IndexOf(sessions, s => IsCurrent(s) && s.State == PlaybackState.Playing)) >= 0) return i;
        if ((i = IndexOf(sessions, s => s.State == PlaybackState.Playing)) >= 0) return i;
        if ((i = IndexOf(sessions, s => IsSpotify(s.AppId) && s.State == PlaybackState.Paused)) >= 0) return i;
        if ((i = IndexOf(sessions, s => IsSpotify(s.AppId))) >= 0) return i;
        if ((i = IndexOf(sessions, IsCurrent)) >= 0) return i;
        return 0;
    }

    internal static bool IsSpotify(string? appId) =>
        appId is not null && appId.Contains("spotify", StringComparison.OrdinalIgnoreCase);

    private static int IndexOf(IReadOnlyList<SessionInfo> sessions, Func<SessionInfo, bool> match)
    {
        for (var i = 0; i < sessions.Count; i++)
            if (match(sessions[i])) return i;
        return -1;
    }
}
