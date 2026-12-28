using System;
using System.Collections.Generic;
using System.Linq;

namespace StudioAmpEQ.Models;

public enum EqFilterType
{
    Peaking,
    LowShelf,
    HighShelf,
    HighPass,
    LowPass
}

public class EqBandSettings
{
    public int Index { get; set; }
    public string Label { get; set; } = "";
    public double Frequency { get; set; } = 1000.0;
    public double GainDb { get; set; } = 0.0;
    public double Q { get; set; } = 1.41;
    public EqFilterType FilterType { get; set; } = EqFilterType.Peaking;
    public bool Enabled { get; set; } = true;

    public EqBandSettings Clone() => new()
    {
        Index = Index,
        Label = Label,
        Frequency = Frequency,
        GainDb = GainDb,
        Q = Q,
        FilterType = FilterType,
        Enabled = Enabled
    };
}

public class AmpPreset
{
    public string Name { get; set; } = "Flat Reference";
    public string Category { get; set; } = "Studio";
    public string Description { get; set; } = "";
    public bool IsFactory { get; set; } = false;

    public double PreampDb { get; set; } = 0.0;
    public double BassDb { get; set; } = 0.0;
    public double TrebleDb { get; set; } = 0.0;
    public double TubeWarmth { get; set; } = 0.0;     // 0.0 .. 100.0
    public double StereoWidth { get; set; } = 100.0;  // 0.0 .. 180.0
    public bool LimiterEnabled { get; set; } = true;
    public bool AutoGainEnabled { get; set; } = false;

    public List<EqBandSettings> Bands { get; set; } = CreateDefaultBands();

    public AmpPreset Clone(string? newName = null, bool? isFactory = null) => new()
    {
        Name = newName ?? Name,
        Category = Category,
        Description = Description,
        IsFactory = isFactory ?? IsFactory,
        PreampDb = PreampDb,
        BassDb = BassDb,
        TrebleDb = TrebleDb,
        TubeWarmth = TubeWarmth,
        StereoWidth = StereoWidth,
        LimiterEnabled = LimiterEnabled,
        AutoGainEnabled = AutoGainEnabled,
        Bands = Bands.Select(b => b.Clone()).ToList()
    };

    public static readonly double[] IsoFrequencies =
        { 31, 62, 125, 250, 500, 1000, 2000, 4000, 8000, 16000 };

    public static readonly string[] BandRoles =
        { "Sub Bass", "Punch Bass", "Warmth", "Body", "Low Mid", "Midrange", "Presence", "Clarity", "Brilliance", "Air" };

    public static List<EqBandSettings> CreateDefaultBands(double[]? gains = null, double[]? qs = null)
    {
        var list = new List<EqBandSettings>(10);
        for (int i = 0; i < 10; i++)
        {
            list.Add(new EqBandSettings
            {
                Index = i,
                Label = BandRoles[i],
                Frequency = IsoFrequencies[i],
                GainDb = gains != null && i < gains.Length ? gains[i] : 0.0,
                Q = qs != null && i < qs.Length ? qs[i] : 1.41,
                FilterType = EqFilterType.Peaking,
                Enabled = true
            });
        }
        return list;
    }

    public static string FormatFreq(double hz)
    {
        if (hz >= 1000)
        {
            double khz = hz / 1000.0;
            return khz >= 10 ? $"{khz:0.#}k" : $"{khz:0.##}k";
        }
        return $"{hz:0}";
    }
}
