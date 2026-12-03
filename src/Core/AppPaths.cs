namespace CoolMediaPlayer.Core;

/// <summary>Where the app keeps its per-user files (%LOCALAPPDATA%\CoolMediaPlayer).</summary>
public static class AppPaths
{
    public static string DataDir { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CoolMediaPlayer");

    public static string SettingsFile => Path.Combine(DataDir, "settings.json");
    public static string LogFile => Path.Combine(DataDir, "log.txt");
}
