namespace CoolMediaPlayer.Core.Audio;

/// <summary>
/// Turns a live stream of audio samples into a handful of log-spaced band levels (0..1) for the visualizer.
/// Samples arrive on the capture thread (<see cref="AddSamples"/>); <see cref="Compute"/> runs on the UI thread.
/// Allocation-free after construction: no garbage per packet or per frame.
/// </summary>
public sealed class SpectrumAnalyzer
{
    public const int FftSize = 2048;
    private const float MinHz = 45f, MaxHz = 14000f;
    private const float TiltDbPerOctave = 3f;     // music falls off toward the treble; this levels the bars
    private const float FloorDb = -30f;           // a band this far below the running peak reads as 0
    private const float Curve = 2f;               // >1 keeps the average bar short so beats stand out
    private const float ShapeWeight = 0.6f;       // how much of a bar is the spectrum's shape (steady)...
    private const float PunchWeight = 0.7f;       // ...and how much is the band rising above its own recent level
    private const float PunchDb = 10f;            // this far above its recent level, a band punches fully
    private const float MeanSeconds = 1f;         // "recent": each band's level averaged over about a second
    private const float InitialPeakDb = -32f;     // the auto-gain starts here, then follows the music
    private const float PeakFallDbPerSecond = 9f; // the auto-gain reference relaxes this fast in quiet passages
    private static readonly long SilenceTicks = TimeSpan.FromMilliseconds(150).Ticks;

    private readonly Lock _lock = new();
    private readonly float[] _ring = new float[FftSize];
    private int _write;
    private long _lastWrite;

    private readonly float[] _re = new float[FftSize], _im = new float[FftSize];
    private readonly float[] _window = new float[FftSize];
    private readonly float[] _cos = new float[FftSize / 2], _sin = new float[FftSize / 2];
    private readonly int[] _reverse = new int[FftSize];
    private readonly int[] _bandLo, _bandHi;
    private readonly float[] _bandTilt;
    private readonly float[] _bandMean;
    private bool _meanPrimed;
    private float _peakDb = InitialPeakDb;
    private long _lastCompute;

    public int BandCount { get; }
    public int SampleRate { get; }

    public SpectrumAnalyzer(int bandCount, int sampleRate)
    {
        if (bandCount < 1) throw new ArgumentOutOfRangeException(nameof(bandCount));
        if (sampleRate < 8000) throw new ArgumentOutOfRangeException(nameof(sampleRate));
        BandCount = bandCount;
        SampleRate = sampleRate;

        for (int i = 0; i < FftSize; i++)
            _window[i] = 0.5f * (1 - MathF.Cos(2 * MathF.PI * i / (FftSize - 1)));
        for (int i = 0; i < FftSize / 2; i++)
        {
            _cos[i] = MathF.Cos(-2 * MathF.PI * i / FftSize);
            _sin[i] = MathF.Sin(-2 * MathF.PI * i / FftSize);
        }
        int bits = System.Numerics.BitOperations.Log2(FftSize);
        for (int i = 0; i < FftSize; i++)
        {
            int r = 0;
            for (int b = 0; b < bits; b++) r |= ((i >> b) & 1) << (bits - 1 - b);
            _reverse[i] = r;
        }

        // Log-spaced band edges; each band covers at least one FFT bin.
        _bandLo = new int[bandCount];
        _bandHi = new int[bandCount];
        _bandTilt = new float[bandCount];
        _bandMean = new float[bandCount];
        float binHz = (float)sampleRate / FftSize;
        float top = MathF.Min(MaxHz, sampleRate / 2f - binHz);
        for (int b = 0; b < bandCount; b++)
        {
            float lo = MinHz * MathF.Pow(top / MinHz, (float)b / bandCount);
            float hi = MinHz * MathF.Pow(top / MinHz, (float)(b + 1) / bandCount);
            int binLo = Math.Max(1, (int)MathF.Round(lo / binHz));
            int binHi = Math.Max(binLo, (int)MathF.Round(hi / binHz) - 1);
            _bandLo[b] = binLo;
            _bandHi[b] = Math.Min(binHi, FftSize / 2 - 1);
            float centre = MathF.Sqrt(lo * hi);
            _bandTilt[b] = TiltDbPerOctave * MathF.Log2(centre / 1000f);
        }
    }

    /// <summary>Adds interleaved samples (any channel count), mixed to mono. Called on the capture thread.</summary>
    public void AddSamples(ReadOnlySpan<float> interleaved, int channels, long nowTicks)
    {
        if (channels < 1) return;
        lock (_lock)
        {
            int frames = interleaved.Length / channels;
            for (int f = 0; f < frames; f++)
            {
                float sum = 0;
                int baseIndex = f * channels;
                for (int c = 0; c < channels; c++) sum += interleaved[baseIndex + c];
                _ring[_write] = sum / channels;
                _write = (_write + 1) & (FftSize - 1);
            }
            if (frames > 0) _lastWrite = nowTicks;
        }
    }

    /// <summary>16-bit PCM variant of <see cref="AddSamples(ReadOnlySpan{float}, int, long)"/>.</summary>
    public void AddSamples(ReadOnlySpan<short> interleaved, int channels, long nowTicks)
    {
        if (channels < 1) return;
        lock (_lock)
        {
            int frames = interleaved.Length / channels;
            for (int f = 0; f < frames; f++)
            {
                float sum = 0;
                int baseIndex = f * channels;
                for (int c = 0; c < channels; c++) sum += interleaved[baseIndex + c] / 32768f;
                _ring[_write] = sum / channels;
                _write = (_write + 1) & (FftSize - 1);
            }
            if (frames > 0) _lastWrite = nowTicks;
        }
    }

    /// <summary>Clears the history, e.g. when capture restarts on another device.</summary>
    public void Reset()
    {
        lock (_lock)
        {
            Array.Clear(_ring);
            _write = 0;
            _lastWrite = 0;
        }
        _peakDb = InitialPeakDb;
        _meanPrimed = false;
    }

    /// <summary>
    /// Writes one level (0..1) per band into <paramref name="bands"/>. All zeros when no audio arrived in the
    /// last 150 ms: WASAPI loopback delivers nothing while the system is silent.
    /// </summary>
    public void Compute(Span<float> bands, long nowTicks)
    {
        if (bands.Length < BandCount) throw new ArgumentException("too short", nameof(bands));
        bool silent;
        lock (_lock)
        {
            silent = _lastWrite == 0 || nowTicks - _lastWrite > SilenceTicks;
            if (!silent)
            {
                // Oldest sample first, windowed, in bit-reversed order (ready for the in-place FFT).
                for (int i = 0; i < FftSize; i++)
                {
                    int j = _reverse[i];
                    _re[j] = _ring[(_write + i) & (FftSize - 1)] * _window[i];
                    _im[j] = 0;
                }
            }
        }
        if (silent)
        {
            bands[..BandCount].Clear();
            _meanPrimed = false; // after a pause the music blooms back in
            _lastCompute = nowTicks;
            return;
        }

        Fft();

        // Band level = loudest bin in the band, in dB, tilted, then normalised against a slowly relaxing peak.
        const float norm = 2f / (FftSize * 0.5f); // Hann coherent gain is 0.5
        float frameMax = float.MinValue;
        for (int b = 0; b < BandCount; b++)
        {
            float max = 0;
            for (int k = _bandLo[b]; k <= _bandHi[b]; k++)
            {
                float m = _re[k] * _re[k] + _im[k] * _im[k];
                if (m > max) max = m;
            }
            float db = 10f * MathF.Log10(max * norm * norm + 1e-12f) + _bandTilt[b];
            bands[b] = db;
            if (db > frameMax) frameMax = db;
        }

        float dt = _lastCompute == 0 ? 0 : (float)TimeSpan.FromTicks(Math.Max(0, nowTicks - _lastCompute)).TotalSeconds;
        _lastCompute = nowTicks;
        _peakDb = MathF.Max(frameMax, _peakDb - PeakFallDbPerSecond * MathF.Min(dt, 0.25f));
        float reference = MathF.Max(_peakDb, -40f); // near-silence must not be blown up to full bars
        float floor = reference + FloorDb;
        float follow = 1 - MathF.Exp(-dt / MeanSeconds);
        for (int b = 0; b < BandCount; b++)
        {
            // Shape: where the band sits against the loudest one. Punch: how far it just jumped above its own
            // recent level, so a kick or a snare lifts its bars even in a band that is always busy.
            float db = MathF.Max(bands[b], floor);
            float shape = MathF.Pow((db - floor) / -FloorDb, Curve);
            if (!_meanPrimed) _bandMean[b] = floor; // music starting from silence blooms in
            float punch = Math.Clamp((db - _bandMean[b]) / PunchDb, 0f, 1f);
            _bandMean[b] += (db - _bandMean[b]) * follow;
            bands[b] = Math.Clamp(ShapeWeight * shape + PunchWeight * punch, 0f, 1f);
        }
        _meanPrimed = true;
    }

    private void Fft()
    {
        for (int size = 2; size <= FftSize; size <<= 1)
        {
            int half = size >> 1, step = FftSize / size;
            for (int start = 0; start < FftSize; start += size)
            {
                for (int k = 0; k < half; k++)
                {
                    float wr = _cos[k * step], wi = _sin[k * step];
                    int a = start + k, b = a + half;
                    float tr = _re[b] * wr - _im[b] * wi;
                    float ti = _re[b] * wi + _im[b] * wr;
                    _re[b] = _re[a] - tr; _im[b] = _im[a] - ti;
                    _re[a] += tr; _im[a] += ti;
                }
            }
        }
    }
}

/// <summary>
/// Gives the bars their feel: a fast attack so they hit with the beat, a slower release so they don't flicker.
/// Frame-rate independent (exponential smoothing on real elapsed time).
/// </summary>
public sealed class SpectrumSmoother(int count, double attackSeconds = 0.04, double releaseSeconds = 0.25)
{
    private readonly float[] _values = new float[count];

    public ReadOnlySpan<float> Values => _values;

    public void Update(ReadOnlySpan<float> targets, double dtSeconds)
    {
        dtSeconds = Math.Clamp(dtSeconds, 0, 0.1);
        float up = (float)(1 - Math.Exp(-dtSeconds / attackSeconds));
        float down = (float)(1 - Math.Exp(-dtSeconds / releaseSeconds));
        for (int i = 0; i < _values.Length; i++)
        {
            float t = i < targets.Length ? targets[i] : 0;
            float v = _values[i];
            _values[i] = v + (t - v) * (t > v ? up : down);
        }
    }

    public void Reset() => Array.Clear(_values);
}
