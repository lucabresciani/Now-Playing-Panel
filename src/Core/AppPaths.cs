namespace CoolMediaPlayer.Core;

/// <summary>Where the app keeps its per-user files (%LOCALAPPDATA%\CoolMediaPlayer).</summary>
public static class AppPaths
{
    /// <summary>CMP_DATA_DIR overrides the location (tests use it so they never touch the real log/settings).</summary>
    public static string DataDir { get; } = Environment.GetEnvironmentVariable("CMP_DATA_DIR") is { Length: > 0 } dir
        ? dir
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CoolMediaPlayer");

    public static string SettingsFile => Path.Combine(DataDir, "settings.json");
    public static string LogFile => Path.Combine(DataDir, "log.txt");
}
