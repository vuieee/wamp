using Wamp.Models;

namespace Wamp.Services;

public sealed class SpectrumAnalyzer
{
    public const int FftSize = 2048;
    private const int HalfSize = FftSize / 2;
    private const float MinFreqHz = 32f;
    private const float MaxFreqHz = 16500f;

    private readonly float[] _window = new float[FftSize];
    private readonly int[] _bitReverse = new int[FftSize];
    private readonly float[] _cosTable = new float[HalfSize];
    private readonly float[] _sinTable = new float[HalfSize];

    private readonly float[] _real = new float[FftSize];
    private readonly float[] _imag = new float[FftSize];
    private readonly float[] _magnitudes = new float[HalfSize];

    private float[] _bars = [];
    private float[] _ghostBars = [];
    private float[] _targets = [];
    private int[] _binStart = [];
    private int[] _binEnd = [];
    private float[] _tiltGain = [];

    private int _barCount;
    private int _sampleRate = 48000;
    private float _sensitivityGain = 1.0f;

    public int BarCount => _barCount;
    public ReadOnlySpan<float> Bars => _bars;
    public ReadOnlySpan<float> GhostBars => _ghostBars;
    public bool IsSettled { get; private set; } = true;

    public SpectrumAnalyzer(int barCount = 48, int sampleRate = 48000)
    {
        InitFftTables();
        Configure(barCount, sampleRate);
    }

    public void SetSensitivity(VisualizerSensitivity sensitivity)
    {
        _sensitivityGain = sensitivity switch
        {
            VisualizerSensitivity.Low => 0.72f,
            VisualizerSensitivity.High => 1.38f,
            _ => 1.0f
        };
    }

    public void Configure(int barCount, int sampleRate)
    {
        barCount = Math.Clamp(barCount, 16, 128);
        sampleRate = sampleRate > 8000 ? sampleRate : 48000;

        bool sizeChanged = barCount != _barCount;
        bool rateChanged = sampleRate != _sampleRate;
        if (!sizeChanged && !rateChanged && _bars.Length == barCount) return;

        _barCount = barCount;
        _sampleRate = sampleRate;

        if (sizeChanged || _bars.Length != barCount)
        {
            _bars = new float[barCount];
            _ghostBars = new float[barCount];
            _targets = new float[barCount];
            _binStart = new int[barCount];
            _binEnd = new int[barCount];
            _tiltGain = new float[barCount];
        }

        float nyquist = sampleRate * 0.5f;
        float maxFreq = MathF.Min(MaxFreqHz, nyquist * 0.94f);
        float minFreq = MathF.Min(MinFreqHz, maxFreq * 0.1f);
        float logRatio = MathF.Log(maxFreq / minFreq);

        for (int i = 0; i < barCount; i++)
        {
            float t0 = (float)i / barCount;
            float t1 = (float)(i + 1) / barCount;
            float f0 = minFreq * MathF.Exp(logRatio * t0);
            float f1 = minFreq * MathF.Exp(logRatio * t1);

            int b0 = (int)MathF.Floor(f0 * FftSize / sampleRate);
            int b1 = (int)MathF.Ceiling(f1 * FftSize / sampleRate);

            b0 = Math.Clamp(b0, 1, HalfSize - 2);
            b1 = Math.Clamp(Math.Max(b1, b0 + 1), b0 + 1, HalfSize - 1);

            _binStart[i] = b0;
            _binEnd[i] = b1;

            // Gentle perceptual high-frequency tilt so treble stays expressive.
            float centerNorm = (t0 + t1) * 0.5f;
            _tiltGain[i] = 0.85f + 0.72f * centerNorm;
        }
    }

    public void Reset()
    {
        Array.Clear(_bars);
        Array.Clear(_ghostBars);
        Array.Clear(_targets);
        IsSettled = true;
    }

    /// <summary>
    /// Computes FFT magnitudes and advances smoothed bar + ghost-bar values.
    /// Zero heap allocations.
    /// </summary>
    public void Update(ReadOnlySpan<float> samples, int sampleRate, float deltaSeconds, bool isActive)
    {
        if (sampleRate > 8000 && sampleRate != _sampleRate)
        {
            Configure(_barCount, sampleRate);
        }

        deltaSeconds = Math.Clamp(deltaSeconds, 0.001f, 0.1f);

        if (!isActive || samples.Length < FftSize)
        {
            Array.Clear(_targets);
        }
        else
        {
            ComputeFft(samples);
            MapToBars();
        }

        // Frame-rate independent exponential smoothing for 60–240 Hz fluidity.
        float attackFactor = 1f - MathF.Exp(-28f * deltaSeconds);
        float decayFactor = 1f - MathF.Exp(-9f * deltaSeconds);
        float ghostAttackFactor = 1f - MathF.Exp(-18f * deltaSeconds);
        float ghostDecayFactor = 1f - MathF.Exp(-2.4f * deltaSeconds);

        bool anyNonZero = false;
        for (int i = 0; i < _barCount; i++)
        {
            float target = float.IsFinite(_targets[i]) ? _targets[i] : 0f;
            float current = float.IsFinite(_bars[i]) ? _bars[i] : 0f;
            current += (target - current) * (target > current ? attackFactor : decayFactor);
            if (!float.IsFinite(current) || current < 0.002f) current = 0f;
            _bars[i] = current;

            // Ghost envelope sits slightly higher than active bar and decays slower.
            float ghostTarget = MathF.Min(1f, target * 1.25f);
            float ghost = float.IsFinite(_ghostBars[i]) ? _ghostBars[i] : 0f;
            if (ghostTarget > ghost)
            {
                ghost += (ghostTarget - ghost) * ghostAttackFactor;
            }
            else
            {
                ghost += (MathF.Max(current, ghostTarget) - ghost) * ghostDecayFactor;
            }
            if (!float.IsFinite(ghost) || ghost < 0.002f) ghost = 0f;
            _ghostBars[i] = ghost;

            if (current > 0f || ghost > 0f) anyNonZero = true;
        }
        IsSettled = !isActive && !anyNonZero;
    }

    private void ComputeFft(ReadOnlySpan<float> samples)
    {
        for (int i = 0; i < FftSize; i++)
        {
            int j = _bitReverse[i];
            float s = samples[i];
            _real[j] = float.IsFinite(s) ? s * _window[i] : 0f;
            _imag[j] = 0f;
        }

        for (int size = 2; size <= FftSize; size <<= 1)
        {
            int half = size >> 1;
            int tableStep = FftSize / size;

            for (int start = 0; start < FftSize; start += size)
            {
                for (int k = 0; k < half; k++)
                {
                    int twIdx = k * tableStep;
                    float wr = _cosTable[twIdx];
                    float wi = _sinTable[twIdx];

                    int idx1 = start + k;
                    int idx2 = idx1 + half;

                    float r2 = _real[idx2];
                    float i2 = _imag[idx2];

                    float tr = wr * r2 - wi * i2;
                    float ti = wr * i2 + wi * r2;

                    _real[idx2] = _real[idx1] - tr;
                    _imag[idx2] = _imag[idx1] - ti;
                    _real[idx1] += tr;
                    _imag[idx1] += ti;
                }
            }
        }

        const float invNorm = 2.0f / (FftSize * 0.5f); // Compensates Hann window coherent gain.
        for (int i = 0; i < HalfSize; i++)
        {
            float re = _real[i];
            float im = _imag[i];
            _magnitudes[i] = MathF.Sqrt(re * re + im * im) * invNorm;
        }
    }

    private void MapToBars()
    {
        const float minDb = -62f;
        const float maxDb = -4f;
        const float invDbRange = 1f / (maxDb - minDb);

        for (int i = 0; i < _barCount; i++)
        {
            int b0 = _binStart[i];
            int b1 = _binEnd[i];

            float peak = 0f;
            float sum = 0f;
            int count = b1 - b0;

            for (int b = b0; b < b1; b++)
            {
                float mag = _magnitudes[b];
                if (mag > peak) peak = mag;
                sum += mag;
            }

            float avg = count > 0 ? sum / count : peak;
            float combined = (peak * 0.65f + avg * 0.35f) * _tiltGain[i] * _sensitivityGain;
            float db = 20f * MathF.Log10(MathF.Max(combined, 1e-6f));
            float norm = (db - minDb) * invDbRange;
            norm = Math.Clamp(norm, 0f, 1f);

            // Slight curve for crisp visual separation between quiet and loud transients.
            _targets[i] = MathF.Pow(norm, 1.18f);
        }

        // Light 3-tap spatial smoothing so adjacent bars form organic waves.
        float prev = _targets[0];
        for (int i = 0; i < _barCount; i++)
        {
            float curr = _targets[i];
            float next = i + 1 < _barCount ? _targets[i + 1] : curr;
            _targets[i] = prev * 0.14f + curr * 0.72f + next * 0.14f;
            prev = curr;
        }
    }

    private void InitFftTables()
    {
        int logN = 0;
        for (int n = FftSize; n > 1; n >>= 1) logN++;

        for (int i = 0; i < FftSize; i++)
        {
            // Periodic Hann window.
            _window[i] = 0.5f * (1f - MathF.Cos(2f * MathF.PI * i / FftSize));

            int x = i;
            int rev = 0;
            for (int b = 0; b < logN; b++)
            {
                rev = (rev << 1) | (x & 1);
                x >>= 1;
            }
            _bitReverse[i] = rev;
        }

        for (int i = 0; i < HalfSize; i++)
        {
            float angle = -2f * MathF.PI * i / FftSize;
            _cosTable[i] = MathF.Cos(angle);
            _sinTable[i] = MathF.Sin(angle);
        }
    }
}
