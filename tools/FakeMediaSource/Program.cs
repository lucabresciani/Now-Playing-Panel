// Usage: FakeMediaSource [title] [artist] [hexColor1] [hexColor2] [--cycle=SECONDS] [--no-art]
// Plays a silent loop through Windows.Media.Playback so it shows up as a real GSMTC session
// (title, artist, cover, timeline, play/pause/next/prev). Runs until the process is killed.
// --cycle=N changes title and cover every N seconds (soak test for track changes).
using System.Runtime.InteropServices.WindowsRuntime;
using Windows.Graphics.Imaging;
using Windows.Media;
using Windows.Media.Core;
using Windows.Media.Playback;
using Windows.Storage;
using Windows.Storage.Streams;

var cycleArg = args.FirstOrDefault(a => a.StartsWith("--cycle="));
bool noArt = args.Contains("--no-art"); // a track without a cover, as some sources publish
double cycleSeconds = cycleArg is null ? 0 : double.Parse(cycleArg["--cycle=".Length..], System.Globalization.CultureInfo.InvariantCulture);
args = args.Where(a => !a.StartsWith("--")).ToArray();

var title = args.ElementAtOrDefault(0) ?? "Midnight Glass";
var artist = args.ElementAtOrDefault(1) ?? "The Test Signals";
var c1 = Hex(args.ElementAtOrDefault(2) ?? "#FF6A3D");
var c2 = Hex(args.ElementAtOrDefault(3) ?? "#7B2FF7");

var dir = Path.Combine(Path.GetTempPath(), "npp-fake-media");
Directory.CreateDirectory(dir);
var wav = Path.Combine(dir, "silence.wav");
WriteSilentWav(wav, seconds: 213);

var player = new MediaPlayer { IsLoopingEnabled = true, Volume = 0 };
var smtc = player.SystemMediaTransportControls;
player.CommandManager.IsEnabled = true;
player.CommandManager.NextBehavior.EnablingRule = MediaCommandEnablingRule.Always;
player.CommandManager.PreviousBehavior.EnablingRule = MediaCommandEnablingRule.Always;
player.CommandManager.ShuffleBehavior.EnablingRule = MediaCommandEnablingRule.Always;
player.CommandManager.AutoRepeatModeBehavior.EnablingRule = MediaCommandEnablingRule.Always;
player.CommandManager.NextReceived += (_, e) => { Console.WriteLine("NEXT"); e.Handled = true; };
player.CommandManager.PreviousReceived += (_, e) => { Console.WriteLine("PREVIOUS"); player.PlaybackSession.Position = TimeSpan.Zero; e.Handled = true; };
player.CommandManager.PlayReceived += (_, _) => Console.WriteLine("PLAY");
player.CommandManager.PauseReceived += (_, _) => Console.WriteLine("PAUSE");
player.CommandManager.ShuffleReceived += (_, e) => { Console.WriteLine($"SHUFFLE {e.IsShuffleRequested}"); smtc.ShuffleEnabled = e.IsShuffleRequested; e.Handled = true; };
player.CommandManager.AutoRepeatModeReceived += (_, e) => { Console.WriteLine($"REPEAT {e.AutoRepeatMode}"); smtc.AutoRepeatMode = e.AutoRepeatMode; e.Handled = true; };
player.CommandManager.PositionReceived += (_, e) => { Console.WriteLine($"SEEK {e.Position}"); player.PlaybackSession.Position = e.Position; e.Handled = true; };

var cover = Path.Combine(dir, $"cover-{c1:X6}-{c2:X6}.png");
await WriteGradientPng(cover, c1, c2);

// With the CommandManager on, Windows reads metadata from the playback item, not the DisplayUpdater.
var item = new MediaPlaybackItem(MediaSource.CreateFromStorageFile(await StorageFile.GetFileFromPathAsync(wav)));
var props = item.GetDisplayProperties();
props.Type = MediaPlaybackType.Music;
props.MusicProperties.Title = title;
props.MusicProperties.Artist = artist;
props.MusicProperties.AlbumTitle = "Fake Album";
if (!noArt) props.Thumbnail = RandomAccessStreamReference.CreateFromFile(await StorageFile.GetFileFromPathAsync(cover));
item.ApplyDisplayProperties(props);
player.Source = item;

player.Play();
Console.WriteLine($"Playing silent session: {title} — {artist}. Ctrl+C to stop.");
if (cycleSeconds <= 0) await Task.Delay(Timeout.Infinite);

// Soak mode: a new title and a new cover every cycleSeconds, from a fixed palette of 8 covers.
uint[] palette = [0xFF6A3D, 0x7B2FF7, 0x1DB954, 0x2F80ED, 0xF2C94C, 0xEB5757, 0x56CCF2, 0xBB6BD9];
for (int n = 1; ; n++)
{
    await Task.Delay(TimeSpan.FromSeconds(cycleSeconds));
    uint a = palette[n % palette.Length], b = palette[(n * 3 + 1) % palette.Length];
    var path = Path.Combine(dir, $"cover-{a:X6}-{b:X6}.png");
    if (!File.Exists(path)) await WriteGradientPng(path, a, b);
    props.MusicProperties.Title = $"Soak track {n}";
    props.Thumbnail = RandomAccessStreamReference.CreateFromFile(await StorageFile.GetFileFromPathAsync(path));
    item.ApplyDisplayProperties(props);
    Console.WriteLine($"TRACK {n}");
}

static uint Hex(string s) => Convert.ToUInt32(s.TrimStart('#'), 16);

static void WriteSilentWav(string path, int seconds)
{
    const int rate = 8000;
    int samples = rate * seconds;
    using var w = new BinaryWriter(File.Create(path));
    w.Write("RIFF"u8); w.Write(36 + samples * 2); w.Write("WAVEfmt "u8);
    w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(rate); w.Write(rate * 2); w.Write((short)2); w.Write((short)16);
    w.Write("data"u8); w.Write(samples * 2); w.Write(new byte[samples * 2]);
}

static async Task WriteGradientPng(string path, uint a, uint b)
{
    const int n = 300;
    var px = new byte[n * n * 4];
    for (int y = 0; y < n; y++)
    for (int x = 0; x < n; x++)
    {
        double t = (x + y) / (2.0 * n);
        int i = (y * n + x) * 4;
        px[i] = Mix(a, b, t, 0); px[i + 1] = Mix(a, b, t, 8); px[i + 2] = Mix(a, b, t, 16); px[i + 3] = 255;
    }
    using var stream = new InMemoryRandomAccessStream();
    var enc = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, stream);
    enc.SetPixelData(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Ignore, n, n, 96, 96, px);
    await enc.FlushAsync();
    var bytes = new byte[stream.Size];
    stream.Seek(0);
    await stream.ReadAsync(bytes.AsBuffer(), (uint)stream.Size, InputStreamOptions.None);
    await File.WriteAllBytesAsync(path, bytes);
}

static byte Mix(uint a, uint b, double t, int shift) =>
    (byte)Math.Round(((a >> shift) & 0xFF) * (1 - t) + ((b >> shift) & 0xFF) * t);
