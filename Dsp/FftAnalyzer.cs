using System;

namespace StudioAmpEQ.Dsp;

/// <summary>
/// Fast Radix-2 Cooley-Tukey FFT + 64-band logarithmic spectrum analyzer with smooth decay & peak hold.
/// </summary>
public sealed class FftAnalyzer
{
    public const int FftSize = 2048;
    public const int BandCount = 64;

    private readonly float[] _ringBuffer = new float[FftSize];
    private readonly double[] _window = new double[FftSize];
    private readonly double[] _re = new double[FftSize];
    private readonly double[] _im = new double[FftSize];
    private readonly float[] _smoothedBands = new float[BandCount];
    private readonly float[] _peakHold = new float[BandCount];
    private readonly object _lock = new();

    private int _writePos;
    private double _sampleRate = 48000.0;

    // VU meter levels (linear RMS & Peak)
    private float _rmsL, _rmsR, _peakL, _peakR;
    private bool _clipL, _clipR;

    public FftAnalyzer()
    {
        // Hann window
        for (int i = 0; i < FftSize; i++)
            _window[i] = 0.5 * (1.0 - Math.Cos(2.0 * Math.PI * i / (FftSize - 1)));
    }

    public void SetSampleRate(double sampleRate)
    {
        if (sampleRate >= 8000) _sampleRate = sampleRate;
    }

    public void PushStereoSamples(float[] interleaved, int sampleCount)
    {
        if (sampleCount < 2) return;

        double sumSqL = 0, sumSqR = 0;
        float maxL = 0, maxR = 0;
        int frames = sampleCount / 2;

        lock (_lock)
        {
            for (int i = 0; i + 1 < sampleCount; i += 2)
            {
                float l = interleaved[i];
                float r = interleaved[i + 1];

                float al = MathF.Abs(l);
                float ar = MathF.Abs(r);
                if (al > maxL) maxL = al;
                if (ar > maxR) maxR = ar;
                sumSqL += l * l;
                sumSqR += r * r;

                _ringBuffer[_writePos] = 0.5f * (l + r);
                _writePos = (_writePos + 1) & (FftSize - 1);
            }

            float rmsL = (float)Math.Sqrt(sumSqL / Math.Max(1, frames));
            float rmsR = (float)Math.Sqrt(sumSqR / Math.Max(1, frames));

            _rmsL = _rmsL * 0.55f + rmsL * 0.45f;
            _rmsR = _rmsR * 0.55f + rmsR * 0.45f;
            _peakL = MathF.Max(maxL, _peakL * 0.92f);
            _peakR = MathF.Max(maxR, _peakR * 0.92f);
            _clipL = maxL >= 0.985f;
            _clipR = maxR >= 0.985f;
        }
    }

    public void DecaySilence()
    {
        lock (_lock)
        {
            _rmsL *= 0.80f;
            _rmsR *= 0.80f;
            _peakL *= 0.85f;
            _peakR *= 0.85f;
            _clipL = false;
            _clipR = false;
            for (int i = 0; i < BandCount; i++)
            {
                _smoothedBands[i] *= 0.82f;
                _peakHold[i] = MathF.Max(0f, _peakHold[i] - 0.015f);
            }
        }
    }

    public void GetMeters(out float rmsDbL, out float rmsDbR, out float peakDbL, out float peakDbR, out bool clipL, out bool clipR)
    {
        lock (_lock)
        {
            rmsDbL = LinearToDb(_rmsL);
            rmsDbR = LinearToDb(_rmsR);
            peakDbL = LinearToDb(_peakL);
            peakDbR = LinearToDb(_peakR);
            clipL = _clipL;
            clipR = _clipR;
        }
    }

    public void ComputeSpectrum(float[] outBands, float[] outPeaks)
    {
        lock (_lock)
        {
            int idx = _writePos;
            for (int i = 0; i < FftSize; i++)
            {
                _re[i] = _ringBuffer[idx] * _window[i];
                _im[i] = 0.0;
                idx = (idx + 1) & (FftSize - 1);
            }
        }

        RunFft(_re, _im);

        double binHz = _sampleRate / FftSize;
        int maxBin = FftSize / 2 - 1;
        double minFreq = 20.0;
        double maxFreq = Math.Min(20000.0, _sampleRate * 0.48);

        for (int b = 0; b < BandCount; b++)
        {
            double f0 = minFreq * Math.Pow(maxFreq / minFreq, (double)b / BandCount);
            double f1 = minFreq * Math.Pow(maxFreq / minFreq, (double)(b + 1) / BandCount);

            int bin0 = Math.Clamp((int)Math.Floor(f0 / binHz), 1, maxBin);
            int bin1 = Math.Clamp((int)Math.Ceiling(f1 / binHz), bin0, maxBin);

            double maxMag = 0.0;
            for (int k = bin0; k <= bin1; k++)
            {
                double mag = Math.Sqrt(_re[k] * _re[k] + _im[k] * _im[k]) / (FftSize * 0.25);
                if (mag > maxMag) maxMag = mag;
            }

            // Slight pink-noise tilt compensation (+3 dB/octave visual balance)
            double tiltDb = 2.0 * Math.Log2(Math.Max(20.0, (f0 + f1) * 0.5) / 200.0);
            double db = 20.0 * Math.Log10(Math.Max(1e-6, maxMag)) + tiltDb;
            float norm = (float)Math.Clamp((db + 64.0) / 64.0, 0.0, 1.0);

            // Fast attack, smooth studio release
            float prev = _smoothedBands[b];
            float next = norm > prev ? prev + (norm - prev) * 0.55f : prev * 0.84f + norm * 0.16f;
            _smoothedBands[b] = next;

            if (next >= _peakHold[b])
                _peakHold[b] = next;
            else
                _peakHold[b] = MathF.Max(next, _peakHold[b] - 0.008f);

            outBands[b] = next;
            outPeaks[b] = _peakHold[b];
        }
    }

    private static float LinearToDb(float lin)
    {
        if (lin <= 1e-5f) return -60f;
        return Math.Clamp(20f * MathF.Log10(lin), -60f, 3f);
    }

    private static void RunFft(double[] re, double[] im)
    {
        int n = re.Length;
        int j = 0;
        for (int i = 0; i < n; i++)
        {
            if (i < j)
            {
                (re[i], re[j]) = (re[j], re[i]);
                (im[i], im[j]) = (im[j], im[i]);
            }
            int m = n >> 1;
            while (m >= 1 && j >= m)
            {
                j -= m;
                m >>= 1;
            }
            j += m;
        }

        for (int len = 2; len <= n; len <<= 1)
        {
            double ang = -2.0 * Math.PI / len;
            double wlenRe = Math.Cos(ang);
            double wlenIm = Math.Sin(ang);
            int half = len >> 1;

            for (int i = 0; i < n; i += len)
            {
                double wRe = 1.0, wIm = 0.0;
                for (int k = 0; k < half; k++)
                {
                    int u = i + k;
                    int v = u + half;
                    double tRe = re[v] * wRe - im[v] * wIm;
                    double tIm = re[v] * wIm + im[v] * wRe;

                    re[v] = re[u] - tRe;
                    im[v] = im[u] - tIm;
                    re[u] += tRe;
                    im[u] += tIm;

                    double nextWRe = wRe * wlenRe - wIm * wlenIm;
                    wIm = wRe * wlenIm + wIm * wlenRe;
                    wRe = nextWRe;
                }
            }
        }
    }
}
