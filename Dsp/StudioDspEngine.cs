using System;
using StudioAmpEQ.Models;

namespace StudioAmpEQ.Dsp;

/// <summary>
/// Full real-time Studio Amplifier DSP chain:
/// Preamp -> 10-Band Parametric Biquads -> Bass/Treble Tone Shelves -> Tube Warmth -> M/S Stereo Width -> Soft Limiter.
/// Also provides exact composite frequency response curve evaluation for the analyzer UI.
/// </summary>
public sealed class StudioDspEngine
{
    private readonly BiquadFilter[] _bands = new BiquadFilter[10];
    private readonly BiquadFilter _bassShelf = new();
    private readonly BiquadFilter _trebleShelf = new();
    private readonly object _lock = new();

    private double _sampleRate = 48000.0;
    private double _preampLinear = 1.0;
    private double _preampDb = 0.0;
    private double _tubeWarmth = 0.0;
    private double _stereoWidth = 1.0;
    private bool _limiterEnabled = true;
    private bool _bypass = false;

    // DC blocker state for asymmetric tube warmth
    private double _dcPrevInL, _dcPrevOutL, _dcPrevInR, _dcPrevOutR;
    // Soft limiter envelope
    private double _limiterEnv = 1.0;

    public StudioDspEngine()
    {
        for (int i = 0; i < 10; i++)
            _bands[i] = new BiquadFilter();
    }

    public double EffectivePreampDb => _preampDb;

    public void SetSampleRate(double sampleRate)
    {
        lock (_lock)
        {
            _sampleRate = Math.Max(8000.0, sampleRate);
        }
    }

    public void UpdateFromPreset(AmpPreset preset, bool bypass, double? sampleRate = null)
    {
        lock (_lock)
        {
            if (sampleRate.HasValue)
                _sampleRate = Math.Max(8000.0, sampleRate.Value);

            _bypass = bypass;
            _tubeWarmth = Math.Clamp(preset.TubeWarmth / 100.0, 0.0, 1.0);
            _stereoWidth = Math.Clamp(preset.StereoWidth / 100.0, 0.0, 1.8);
            _limiterEnabled = preset.LimiterEnabled;

            for (int i = 0; i < 10 && i < preset.Bands.Count; i++)
            {
                var b = preset.Bands[i];
                _bands[i].Configure(_sampleRate, b.FilterType, b.Frequency, b.GainDb, b.Q, b.Enabled);
            }

            _bassShelf.Configure(_sampleRate, EqFilterType.LowShelf, 100.0, preset.BassDb, 0.71, Math.Abs(preset.BassDb) > 0.01);
            _trebleShelf.Configure(_sampleRate, EqFilterType.HighShelf, 8000.0, preset.TrebleDb, 0.71, Math.Abs(preset.TrebleDb) > 0.01);

            double autoTrim = 0.0;
            if (preset.AutoGainEnabled)
            {
                // Compute peak boost across audible spectrum and pull preamp down to prevent clipping
                double maxBoost = 0.0;
                for (int k = 0; k < 60; k++)
                {
                    double f = 20.0 * Math.Pow(1000.0, k / 59.0);
                    double resp = EvaluateEqOnlyDbNoLock(f);
                    if (resp > maxBoost) maxBoost = resp;
                }
                autoTrim = -Math.Max(0.0, maxBoost);
            }

            _preampDb = Math.Clamp(preset.PreampDb + autoTrim, -24.0, 18.0);
            _preampLinear = Math.Pow(10.0, _preampDb / 20.0);
        }
    }

    public void ResetStates()
    {
        lock (_lock)
        {
            foreach (var b in _bands) b.ResetState();
            _bassShelf.ResetState();
            _trebleShelf.ResetState();
            _dcPrevInL = _dcPrevOutL = _dcPrevInR = _dcPrevOutR = 0.0;
            _limiterEnv = 1.0;
        }
    }

    public void ProcessBuffer(float[] interleavedStereo, int sampleCount)
    {
        if (_bypass) return;

        lock (_lock)
        {
            double preamp = _preampLinear;
            double warmth = _tubeWarmth;
            double width = _stereoWidth;
            bool limiter = _limiterEnabled;

            for (int i = 0; i + 1 < sampleCount; i += 2)
            {
                double l = interleavedStereo[i] * preamp;
                double r = interleavedStereo[i + 1] * preamp;

                for (int b = 0; b < 10; b++)
                    _bands[b].ProcessStereo(ref l, ref r);

                _bassShelf.ProcessStereo(ref l, ref r);
                _trebleShelf.ProcessStereo(ref l, ref r);

                // Analog Class-A Tube Warmth (gentle 2nd/3rd harmonic saturation)
                if (warmth > 0.005)
                {
                    double drive = 1.0 + warmth * 2.4;
                    double bias = warmth * 0.06;
                    double satL = Math.Tanh((l + bias) * drive) / Math.Tanh(drive);
                    double satR = Math.Tanh((r + bias) * drive) / Math.Tanh(drive);

                    // High-pass DC blocker (R = 0.995)
                    double dcL = satL - _dcPrevInL + 0.995 * _dcPrevOutL;
                    _dcPrevInL = satL; _dcPrevOutL = dcL;
                    double dcR = satR - _dcPrevInR + 0.995 * _dcPrevOutR;
                    _dcPrevInR = satR; _dcPrevOutR = dcR;

                    l = l * (1.0 - warmth * 0.65) + dcL * (warmth * 0.65);
                    r = r * (1.0 - warmth * 0.65) + dcR * (warmth * 0.65);
                }

                // Mid/Side Stereo Width
                if (Math.Abs(width - 1.0) > 0.005)
                {
                    double mid = 0.5 * (l + r);
                    double side = 0.5 * (l - r) * width;
                    l = mid + side;
                    r = mid - side;
                }

                // Soft-knee Studio Limiter (-0.3 dBFS ceiling)
                if (limiter)
                {
                    double peak = Math.Max(Math.Abs(l), Math.Abs(r));
                    const double ceiling = 0.965;
                    double targetGain = peak > ceiling ? ceiling / peak : 1.0;
                    double coeff = targetGain < _limiterEnv ? 0.35 : 0.0015;
                    _limiterEnv += (targetGain - _limiterEnv) * coeff;
                    l *= _limiterEnv;
                    r *= _limiterEnv;
                }

                interleavedStereo[i] = (float)Math.Clamp(l, -1.0, 1.0);
                interleavedStereo[i + 1] = (float)Math.Clamp(r, -1.0, 1.0);
            }
        }
    }

    public double GetTotalResponseDb(double freqHz, bool includePreamp = true)
    {
        lock (_lock)
        {
            if (_bypass) return 0.0;
            double db = EvaluateEqOnlyDbNoLock(freqHz);
            if (includePreamp) db += _preampDb;
            return db;
        }
    }

    public double GetSingleBandResponseDb(int bandIndex, double freqHz)
    {
        lock (_lock)
        {
            if (_bypass || bandIndex < 0 || bandIndex >= 10) return 0.0;
            return _bands[bandIndex].GetMagnitudeDb(freqHz);
        }
    }

    private double EvaluateEqOnlyDbNoLock(double freqHz)
    {
        double sum = 0.0;
        for (int i = 0; i < 10; i++)
            sum += _bands[i].GetMagnitudeDb(freqHz);
        sum += _bassShelf.GetMagnitudeDb(freqHz);
        sum += _trebleShelf.GetMagnitudeDb(freqHz);
        return sum;
    }
}
