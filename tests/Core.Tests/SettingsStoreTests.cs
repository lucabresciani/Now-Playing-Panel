using CoolMediaPlayer.Core;

public class SettingsStoreTests
{
    [Fact]
    public void RoundTripsAllFields()
    {
        var path = Path.Combine(Path.GetTempPath(), $"cmp-{Guid.NewGuid():N}", "settings.json");
        var store = new SettingsStore(path);
        var s = new Settings { Locked = true, StartAtLogin = false, DwellMs = 123, HideDelayMs = 456, GlassMode = GlassMode.Refraction };
        store.Save(s);
        Assert.Equal(s, store.Load());
        Assert.Contains("\"refraction\"", File.ReadAllText(path), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void MissingOrCorruptFileGivesDefaults()
    {
        var path = Path.Combine(Path.GetTempPath(), $"cmp-{Guid.NewGuid():N}.json");
        Assert.Equal(new Settings(), new SettingsStore(path).Load());
        File.WriteAllText(path, "{ not json");
        Assert.Equal(new Settings(), new SettingsStore(path).Load());
    }
}
