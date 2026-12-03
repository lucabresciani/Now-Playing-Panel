using System.Text.Json;
using System.Text.Json.Serialization;

namespace CoolMediaPlayer.Core;

public sealed record Settings
{
    /// <summary>When true the panel never reveals from the screen edge.</summary>
    public bool Locked { get; init; }
    public bool StartAtLogin { get; init; } = true;
    /// <summary>How long the cursor must rest on the edge before the panel reveals.</summary>
    public int DwellMs { get; init; } = 200;
    /// <summary>How long the cursor must be away from the panel before it hides.</summary>
    public int HideDelayMs { get; init; } = 400;
    public GlassMode GlassMode { get; init; } = GlassMode.Acrylic;
}

[JsonConverter(typeof(JsonStringEnumConverter<GlassMode>))]
public enum GlassMode { Acrylic, Refraction, Solid }

[JsonSourceGenerationOptions(WriteIndented = true, PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(Settings))]
internal sealed partial class SettingsJsonContext : JsonSerializerContext;

/// <summary>Loads and atomically saves <see cref="Settings"/> as JSON.</summary>
public sealed class SettingsStore(string path)
{
    public SettingsStore() : this(AppPaths.SettingsFile) { }

    public Settings Load()
    {
        try
        {
            if (File.Exists(path))
                return JsonSerializer.Deserialize(File.ReadAllText(path), SettingsJsonContext.Default.Settings) ?? new Settings();
        }
        catch (Exception ex)
        {
            Log.Warn($"Settings unreadable, using defaults: {ex.Message}");
        }
        return new Settings();
    }

    public void Save(Settings settings)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var tmp = path + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(settings, SettingsJsonContext.Default.Settings));
            File.Move(tmp, path, overwrite: true);
        }
        catch (Exception ex)
        {
            Log.Error("Saving settings failed", ex);
        }
    }
}
