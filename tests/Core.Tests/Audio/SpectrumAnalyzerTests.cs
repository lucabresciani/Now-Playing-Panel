using CoolMediaPlayer.Core.Audio;

public class SpectrumAnalyzerTests
{
    private const int Rate = 48000, Bands = 30;
    private static readonly long Second = TimeSpan.TicksPerSecond;

    private static float[] Sine(double hz, int frames, int channels = 2, float amplitude = 0.5f)
    {
        var data = new float[frames * channels];
        for (int f = 0; f < frames; f++)
        for (int c = 0; c < channels; c++)
            data[f * channels + c] = amplitude * (float)Math.Sin(2 * Math.PI * hz * f / Rate);
        return data;
    }

    private static float[] Run(SpectrumAnalyzer a, float[] interleaved, int channels = 2)
    {
        long t = Second;
        a.AddSamples(interleaved, channels, t);
        var bands = new float[Bands];
        a.Compute(bands, t + 1);
        return bands;
    }

    [Theory]
    [InlineData(100)]
    [InlineData(1000)]
    [InlineData(6000)]
    public void A_pure_tone_lights_its_own_band_most(double hz)
    {
        var bands = Run(new SpectrumAnalyzer(Bands, Rate), Sine(hz, SpectrumAnalyzer.FftSize * 2));
        int loudest = Array.IndexOf(bands, bands.Max());

        // The band whose log-spaced range contains the tone (45 Hz .. 14 kHz over 30 bands).
        int expected = (int)Math.Floor(Bands * Math.Log(hz / 45.0) / Math.Log(14000.0 / 45.0));
        Assert.InRange(loudest, expected - 1, expected + 1);
        Assert.Equal(1f, bands[loudest], 3);
        Assert.True(bands.Where((_, i) => Math.Abs(i - loudest) > 3).All(v => v < 0.5f), "energy leaked far from the tone");
    }

    [Fact]
    public void A_held_note_settles_below_its_onset_so_beats_stand_out()
    {
        var a = new SpectrumAnalyzer(Bands, Rate);
        var tone = Sine(1000, SpectrumAnalyzer.FftSize);
        var bands = new float[Bands];
        long t = Second;
        a.AddSamples(tone, 2, t);
        a.Compute(bands, t);
        float onset = bands.Max();
        for (int i = 0; i < 180; i++) // three seconds of the same note at 60 fps
        {
            t += Second / 60;
            a.AddSamples(tone, 2, t);
            a.Compute(bands, t);
        }
        float held = bands.Max();
        Assert.Equal(1f, onset, 3);
        Assert.InRange(held, 0.5f, 0.75f); // still clearly there (the shape), but the punch has gone
    }

    [Fact]
    public void Nothing_captured_reads_as_zero()
    {
        var bands = new float[Bands];
        new SpectrumAnalyzer(Bands, Rate).Compute(bands, Second);
        Assert.All(bands, v => Assert.Equal(0f, v));
    }

    [Fact]
    public void Stale_audio_falls_to_zero_after_150ms()
    {
        var a = new SpectrumAnalyzer(Bands, Rate);
        a.AddSamples(Sine(1000, SpectrumAnalyzer.FftSize), 2, Second);
        var bands = new float[Bands];
        a.Compute(bands, Second + TimeSpan.FromMilliseconds(100).Ticks);
        Assert.Contains(bands, v => v > 0.5f);
        a.Compute(bands, Second + TimeSpan.FromMilliseconds(200).Ticks);
        Assert.All(bands, v => Assert.Equal(0f, v));
    }

    [Fact]
    public void Near_silence_is_not_amplified_into_full_bars()
    {
        var bands = Run(new SpectrumAnalyzer(Bands, Rate), Sine(1000, SpectrumAnalyzer.FftSize * 2, amplitude: 1e-5f));
        Assert.All(bands, v => Assert.True(v < 0.2f, $"{v}"));
    }

    [Fact]
    public void Pcm16_input_matches_float_input()
    {
        var f = Sine(1000, SpectrumAnalyzer.FftSize * 2);
        var s = f.Select(x => (short)Math.Round(x * 32767)).ToArray();
        var fromFloat = Run(new SpectrumAnalyzer(Bands, Rate), f);
        var a = new SpectrumAnalyzer(Bands, Rate);
        a.AddSamples(s, 2, Second);
        var fromShort = new float[Bands];
        a.Compute(fromShort, Second + 1);
        for (int i = 0; i < Bands; i++) Assert.Equal(fromFloat[i], fromShort[i], 2);
    }

    [Fact]
    public void Smoother_rises_faster_than_it_falls_and_is_frame_rate_independent()
    {
        var target = new float[] { 1f };
        var s60 = new SpectrumSmoother(1);
        for (int i = 0; i < 3; i++) s60.Update(target, 1 / 60.0);       // 50 ms at 60 Hz
        var s120 = new SpectrumSmoother(1);
        for (int i = 0; i < 6; i++) s120.Update(target, 1 / 120.0);     // 50 ms at 120 Hz
        Assert.Equal(s60.Values[0], s120.Values[0], 4);
        float afterRise = s60.Values[0];
        Assert.True(afterRise > 0.7f, $"attack too slow: {afterRise}");

        var zero = new float[] { 0f };
        for (int i = 0; i < 3; i++) s60.Update(zero, 1 / 60.0);         // 50 ms of release
        Assert.True(s60.Values[0] > afterRise * 0.75f, "release should be slower than attack");
    }
}
