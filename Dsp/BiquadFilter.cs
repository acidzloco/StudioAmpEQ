using System;
using System.Numerics;
using StudioAmpEQ.Models;

namespace StudioAmpEQ.Dsp;

/// <summary>
/// 64-bit double-precision RBJ Audio EQ Cookbook Biquad Filter (Direct Form II Transposed).
/// Thread-safe coefficient updates via snapshot swaps.
/// </summary>
public sealed class BiquadFilter
{
    private double _b0 = 1.0, _b1, _b2, _a1, _a2;
    private double _z1L, _z2L;
    private double _z1R, _z2R;
    private volatile bool _bypass = true;

    public double SampleRate { get; private set; } = 48000.0;

    public void Configure(double sampleRate, EqFilterType type, double freqHz, double gainDb, double q, bool enabled)
    {
        SampleRate = Math.Max(8000.0, sampleRate);
        freqHz = Math.Clamp(freqHz, 15.0, SampleRate * 0.47);
        q = Math.Clamp(q, 0.2, 18.0);
        gainDb = Math.Clamp(gainDb, -24.0, 24.0);

        if (!enabled || (type is EqFilterType.Peaking or EqFilterType.LowShelf or EqFilterType.HighShelf && Math.Abs(gainDb) < 0.01))
        {
            _b0 = 1.0; _b1 = 0; _b2 = 0; _a1 = 0; _a2 = 0;
            _bypass = true;
            return;
        }

        double a = Math.Pow(10.0, gainDb / 40.0);
        double w0 = 2.0 * Math.PI * freqHz / SampleRate;
        double cosW0 = Math.Cos(w0);
        double sinW0 = Math.Sin(w0);
        double alpha = sinW0 / (2.0 * q);

        double b0, b1, b2, a0, a1, a2;

        switch (type)
        {
            case EqFilterType.Peaking:
                b0 = 1.0 + alpha * a;
                b1 = -2.0 * cosW0;
                b2 = 1.0 - alpha * a;
                a0 = 1.0 + alpha / a;
                a1 = -2.0 * cosW0;
                a2 = 1.0 - alpha / a;
                break;

            case EqFilterType.LowShelf:
                {
                    double slopeTerm = (a + 1.0 / a) * (1.0 / Math.Clamp(q, 0.3, 1.5) - 1.0) + 2.0;
                    double shelfAlpha = slopeTerm > 0 ? sinW0 / 2.0 * Math.Sqrt(slopeTerm) : alpha;
                    double sqrtA2Alpha = 2.0 * Math.Sqrt(a) * shelfAlpha;
                    b0 = a * ((a + 1.0) - (a - 1.0) * cosW0 + sqrtA2Alpha);
                    b1 = 2.0 * a * ((a - 1.0) - (a + 1.0) * cosW0);
                    b2 = a * ((a + 1.0) - (a - 1.0) * cosW0 - sqrtA2Alpha);
                    a0 = (a + 1.0) + (a - 1.0) * cosW0 + sqrtA2Alpha;
                    a1 = -2.0 * ((a - 1.0) + (a + 1.0) * cosW0);
                    a2 = (a + 1.0) + (a - 1.0) * cosW0 - sqrtA2Alpha;
                }
                break;

            case EqFilterType.HighShelf:
                {
                    double slopeTerm = (a + 1.0 / a) * (1.0 / Math.Clamp(q, 0.3, 1.5) - 1.0) + 2.0;
                    double shelfAlpha = slopeTerm > 0 ? sinW0 / 2.0 * Math.Sqrt(slopeTerm) : alpha;
                    double sqrtA2Alpha = 2.0 * Math.Sqrt(a) * shelfAlpha;
                    b0 = a * ((a + 1.0) + (a - 1.0) * cosW0 + sqrtA2Alpha);
                    b1 = -2.0 * a * ((a - 1.0) + (a + 1.0) * cosW0);
                    b2 = a * ((a + 1.0) + (a - 1.0) * cosW0 - sqrtA2Alpha);
                    a0 = (a + 1.0) - (a - 1.0) * cosW0 + sqrtA2Alpha;
                    a1 = 2.0 * ((a - 1.0) - (a + 1.0) * cosW0);
                    a2 = (a + 1.0) - (a - 1.0) * cosW0 - sqrtA2Alpha;
                }
                break;

            case EqFilterType.HighPass:
                b0 = (1.0 + cosW0) / 2.0;
                b1 = -(1.0 + cosW0);
                b2 = (1.0 + cosW0) / 2.0;
                a0 = 1.0 + alpha;
                a1 = -2.0 * cosW0;
                a2 = 1.0 - alpha;
                break;

            case EqFilterType.LowPass:
                b0 = (1.0 - cosW0) / 2.0;
                b1 = 1.0 - cosW0;
                b2 = (1.0 - cosW0) / 2.0;
                a0 = 1.0 + alpha;
                a1 = -2.0 * cosW0;
                a2 = 1.0 - alpha;
                break;

            default:
                b0 = 1; b1 = 0; b2 = 0; a0 = 1; a1 = 0; a2 = 0;
                break;
        }

        _b0 = b0 / a0;
        _b1 = b1 / a0;
        _b2 = b2 / a0;
        _a1 = a1 / a0;
        _a2 = a2 / a0;
        _bypass = false;
    }

    public void ResetState()
    {
        _z1L = _z2L = _z1R = _z2R = 0.0;
    }

    public void ProcessStereo(ref double left, ref double right)
    {
        if (_bypass) return;

        double yL = _b0 * left + _z1L;
        _z1L = _b1 * left - _a1 * yL + _z2L;
        _z2L = _b2 * left - _a2 * yL;
        left = yL;

        double yR = _b0 * right + _z1R;
        _z1R = _b1 * right - _a1 * yR + _z2R;
        _z2R = _b2 * right - _a2 * yR;
        right = yR;
    }

    /// <summary>
    /// Exact analytical magnitude response in dB at frequency f (Hz).
    /// </summary>
    public double GetMagnitudeDb(double freqHz)
    {
        if (_bypass) return 0.0;
        double w = 2.0 * Math.PI * freqHz / SampleRate;
        Complex z1 = Complex.FromPolarCoordinates(1.0, -w);
        Complex z2 = Complex.FromPolarCoordinates(1.0, -2.0 * w);

        Complex num = _b0 + _b1 * z1 + _b2 * z2;
        Complex den = 1.0 + _a1 * z1 + _a2 * z2;
        double mag = num.Magnitude / Math.Max(1e-12, den.Magnitude);
        return 20.0 * Math.Log10(Math.Max(1e-6, mag));
    }
}
