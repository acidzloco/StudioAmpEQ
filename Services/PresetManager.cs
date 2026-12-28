using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using StudioAmpEQ.Models;

namespace StudioAmpEQ.Services;

public class AppSessionState
{
    public string LastPresetName { get; set; } = "Warm Tube Amp (Class-A)";
    public bool Bypass { get; set; } = false;
    public AmpPreset? CurrentWorkingPreset { get; set; }
}

public sealed class PresetManager
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    public string DataDirectory { get; }
    public string UserPresetsFile => Path.Combine(DataDirectory, "user_presets.json");
    public string SessionFile => Path.Combine(DataDirectory, "session.json");

    public List<AmpPreset> FactoryPresets { get; }
    public List<AmpPreset> UserPresets { get; private set; } = new();

    public PresetManager()
    {
        string preferred = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "StudioAmpEQ");
        string fallback = Path.Combine(AppContext.BaseDirectory, "UserData");

        try
        {
            Directory.CreateDirectory(preferred);
            DataDirectory = preferred;
        }
        catch
        {
            Directory.CreateDirectory(fallback);
            DataDirectory = fallback;
        }

        FactoryPresets = BuildFactoryPresets();
        LoadUserPresets();
    }

    public IEnumerable<AmpPreset> AllPresets => FactoryPresets.Concat(UserPresets);

    public AmpPreset? FindByName(string name) =>
        AllPresets.FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));

    public void SaveUserPreset(AmpPreset preset)
    {
        var copy = preset.Clone(preset.Name.Trim(), isFactory: false);
        copy.Category = "My Presets";

        int idx = UserPresets.FindIndex(p => string.Equals(p.Name, copy.Name, StringComparison.OrdinalIgnoreCase));
        if (idx >= 0)
            UserPresets[idx] = copy;
        else
            UserPresets.Add(copy);

        PersistUserPresets();
    }

    public bool DeleteUserPreset(string name)
    {
        int removed = UserPresets.RemoveAll(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
        if (removed > 0)
        {
            PersistUserPresets();
            return true;
        }
        return false;
    }

    public void ExportPresetToJson(AmpPreset preset, string filePath)
    {
        File.WriteAllText(filePath, JsonSerializer.Serialize(preset, JsonOpts));
    }

    public AmpPreset? ImportPresetFromJson(string filePath)
    {
        var json = File.ReadAllText(filePath);
        var imported = JsonSerializer.Deserialize<AmpPreset>(json, JsonOpts);
        if (imported == null || imported.Bands == null || imported.Bands.Count < 10)
            return null;
        imported.IsFactory = false;
        imported.Category = "Imported";
        SaveUserPreset(imported);
        return imported;
    }

    public AppSessionState LoadSession()
    {
        try
        {
            if (File.Exists(SessionFile))
            {
                var state = JsonSerializer.Deserialize<AppSessionState>(File.ReadAllText(SessionFile), JsonOpts);
                if (state != null) return state;
            }
        }
        catch { }
        return new AppSessionState();
    }

    public void SaveSession(AppSessionState state)
    {
        try
        {
            File.WriteAllText(SessionFile, JsonSerializer.Serialize(state, JsonOpts));
        }
        catch { }
    }

    private void LoadUserPresets()
    {
        try
        {
            if (File.Exists(UserPresetsFile))
            {
                var loaded = JsonSerializer.Deserialize<List<AmpPreset>>(File.ReadAllText(UserPresetsFile), JsonOpts);
                if (loaded != null)
                {
                    UserPresets = loaded;
                    foreach (var p in UserPresets) p.IsFactory = false;
                }
            }
        }
        catch
        {
            UserPresets = new();
        }
    }

    private void PersistUserPresets()
    {
        File.WriteAllText(UserPresetsFile, JsonSerializer.Serialize(UserPresets, JsonOpts));
    }

    private static List<AmpPreset> BuildFactoryPresets()
    {
        return new List<AmpPreset>
        {
            // ==================== JBL & STUDIO AMPLIFIER ====================
            new()
            {
                Name = "JBL Signature Studio Balance",
                Category = "JBL",
                Description = "Khusus untuk speaker JBL PC — ketatkan sub-bass supaya tak boomy, mid & vokal super crisp.",
                IsFactory = true,
                PreampDb = -1.0, BassDb = -1.0, TrebleDb = 1.0, TubeWarmth = 22, StereoWidth = 114,
                LimiterEnabled = true, AutoGainEnabled = false,
                Bands = AmpPreset.CreateDefaultBands(new double[] { -2.5, -1.0, 0.5, 0.5, 0.5, 1.5, 2.0, 2.0, 1.5, 2.0 })
            },
            new()
            {
                Name = "JBL Clean Punch (No Mud)",
                Category = "JBL",
                Description = "Buang lumpur 125-250Hz pada JBL, bagi kick ketat & treble berkilau.",
                IsFactory = true,
                PreampDb = -1.5, BassDb = 0.5, TrebleDb = 1.5, TubeWarmth = 18, StereoWidth = 118,
                LimiterEnabled = true, AutoGainEnabled = false,
                Bands = AmpPreset.CreateDefaultBands(new double[] { 1.0, 2.0, -2.0, -2.5, 0.0, 1.0, 2.5, 2.5, 2.0, 2.5 })
            },

            // ==================== STUDIO & AMPLIFIER ====================
            new()
            {
                Name = "Flat Reference (Studio)",
                Category = "Studio",
                Description = "Pure uncolored studio reference monitoring (0 dB flat).",
                IsFactory = true,
                PreampDb = 0.0, BassDb = 0.0, TrebleDb = 0.0, TubeWarmth = 0, StereoWidth = 100,
                LimiterEnabled = true, AutoGainEnabled = false,
                Bands = AmpPreset.CreateDefaultBands(new double[] { 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 })
            },
            new()
            {
                Name = "Studio Monitor Mastering",
                Category = "Studio",
                Description = "Tight surgical sub control, forward upper-mid detail, and airy sheen.",
                IsFactory = true,
                PreampDb = -1.0, BassDb = 0.5, TrebleDb = 1.0, TubeWarmth = 10, StereoWidth = 104,
                LimiterEnabled = true, AutoGainEnabled = false,
                Bands = AmpPreset.CreateDefaultBands(new double[] { 1.0, 1.5, -0.5, -1.0, 0.0, 0.5, 1.5, 2.0, 2.5, 3.0 })
            },
            new()
            {
                Name = "Warm Tube Amp (Class-A)",
                Category = "Studio Amp",
                Description = "Lush analog vacuum-tube warmth with silky highs & rich low-end.",
                IsFactory = true,
                PreampDb = -1.5, BassDb = 2.0, TrebleDb = -0.5, TubeWarmth = 48, StereoWidth = 108,
                LimiterEnabled = true, AutoGainEnabled = false,
                Bands = AmpPreset.CreateDefaultBands(new double[] { 2.5, 3.2, 2.0, 1.0, -0.5, 0.0, 1.2, 0.8, 1.5, 0.5 })
            },
            new()
            {
                Name = "Vintage Marshall Stack",
                Category = "Studio Amp",
                Description = "Classic British guitar amp midrange roar, tight low-end, warm drive.",
                IsFactory = true,
                PreampDb = -2.0, BassDb = 1.5, TrebleDb = 1.5, TubeWarmth = 62, StereoWidth = 114,
                LimiterEnabled = true, AutoGainEnabled = false,
                Bands = AmpPreset.CreateDefaultBands(new double[] { -1.5, 2.5, 3.0, 1.5, 2.0, 3.5, 4.0, 2.5, 1.0, -0.5 })
            },
            new()
            {
                Name = "Hi-Fi Audiophile V-Shape",
                Category = "Studio Amp",
                Description = "Crisp hi-fi stereo polish with deep musical bass & crystal treble sparkle.",
                IsFactory = true,
                PreampDb = -2.5, BassDb = 2.0, TrebleDb = 2.0, TubeWarmth = 16, StereoWidth = 118,
                LimiterEnabled = true, AutoGainEnabled = false,
                Bands = AmpPreset.CreateDefaultBands(new double[] { 4.0, 3.5, 1.5, -0.5, -1.5, -1.0, 0.5, 2.5, 4.0, 4.5 })
            },

            // ==================== GAMING (GTA VI & COD) ====================
            new()
            {
                Name = "GTA VI Remote (Bass Tame)",
                Category = "Gaming",
                Description = "Kawal sub-bass GTA supaya tak gegar/tenggelam, vokal & enjin kekal padu.",
                IsFactory = true,
                PreampDb = 0.0, BassDb = -2.5, TrebleDb = 1.0, TubeWarmth = 12, StereoWidth = 112,
                LimiterEnabled = true, AutoGainEnabled = false,
                Bands = AmpPreset.CreateDefaultBands(new double[] { -5.0, -3.5, -1.5, 0.0, 0.5, 1.5, 2.0, 2.5, 2.0, 1.5 })
            },
            new()
            {
                Name = "COD Tactical (Footsteps + Punch)",
                Category = "Gaming",
                Description = "Tapak kaki 2k-8kHz super jelas + punch tembakan 62-125Hz mantap!",
                IsFactory = true,
                PreampDb = -2.0, BassDb = 1.5, TrebleDb = 2.0, TubeWarmth = 8, StereoWidth = 126,
                LimiterEnabled = true, AutoGainEnabled = false,
                Bands = AmpPreset.CreateDefaultBands(new double[] { -2.0, 2.5, 2.0, -0.5, 0.5, 1.5, 4.5, 5.5, 4.5, 2.5 })
            },
            new()
            {
                Name = "FPS Gaming (Pure Footsteps)",
                Category = "Gaming",
                Description = "Buang letupan bass berlebihan untuk fokus 100% arah tapak kaki & reload.",
                IsFactory = true,
                PreampDb = -2.0, BassDb = -2.5, TrebleDb = 2.0, TubeWarmth = 0, StereoWidth = 130,
                LimiterEnabled = true, AutoGainEnabled = false,
                Bands = AmpPreset.CreateDefaultBands(new double[] { -4.5, -3.0, -1.5, 0.0, 1.0, 2.0, 4.5, 5.5, 4.5, 2.5 })
            },

            // ==================== LIVE CONCERT & STAGE ====================
            new()
            {
                Name = "Live Concert Hall (Wide Stage)",
                Category = "Live",
                Description = "Bunyi pentas konsert luas, vokal bergema semula jadi, bass & simbal hidup.",
                IsFactory = true,
                PreampDb = -2.5, BassDb = 2.0, TrebleDb = 1.5, TubeWarmth = 28, StereoWidth = 152,
                LimiterEnabled = true, AutoGainEnabled = false,
                Bands = AmpPreset.CreateDefaultBands(new double[] { 3.0, 4.0, 2.5, 1.0, 0.0, 1.5, 2.5, 3.0, 3.5, 4.0 })
            },
            new()
            {
                Name = "Live Rock Stadium",
                Category = "Live",
                Description = "Tenaga stadium konsert besar — kick drum menghentam, gitar & crowd lebar!",
                IsFactory = true,
                PreampDb = -3.0, BassDb = 2.5, TrebleDb = 2.0, TubeWarmth = 38, StereoWidth = 148,
                LimiterEnabled = true, AutoGainEnabled = true,
                Bands = AmpPreset.CreateDefaultBands(new double[] { 4.5, 5.0, 3.0, -0.5, -1.0, 1.5, 3.5, 4.0, 3.5, 3.0 })
            },

            // ==================== RAP, HIP-HOP & R&B ====================
            new()
            {
                Name = "Hip-Hop & Rap (808 Sub Punch)",
                Category = "Rap / R&B",
                Description = "808 sub-bass padu bergegar, snare crisp, vokal rap jelas ke depan.",
                IsFactory = true,
                PreampDb = -3.5, BassDb = 3.0, TrebleDb = 1.5, TubeWarmth = 24, StereoWidth = 114,
                LimiterEnabled = true, AutoGainEnabled = true,
                Bands = AmpPreset.CreateDefaultBands(new double[] { 6.5, 5.5, 2.5, -0.5, -1.5, 0.5, 2.5, 3.0, 3.5, 2.5 })
            },
            new()
            {
                Name = "R&B & Soul (Silky Velvet)",
                Category = "Rap / R&B",
                Description = "Bass bulat lembut, vokal R&B lemak manis berkrim, treble halus tak bingit.",
                IsFactory = true,
                PreampDb = -2.0, BassDb = 2.5, TrebleDb = 0.5, TubeWarmth = 42, StereoWidth = 122,
                LimiterEnabled = true, AutoGainEnabled = false,
                Bands = AmpPreset.CreateDefaultBands(new double[] { 4.5, 4.0, 2.5, 1.5, 0.0, 1.0, 2.0, 1.5, 2.5, 2.0 })
            },
            new()
            {
                Name = "Deep Sub Bass Head",
                Category = "Bass",
                Description = "Heavy chest-thumping sub-bass and crisp top-end separation.",
                IsFactory = true,
                PreampDb = -4.0, BassDb = 3.5, TrebleDb = 1.5, TubeWarmth = 20, StereoWidth = 105,
                LimiterEnabled = true, AutoGainEnabled = true,
                Bands = AmpPreset.CreateDefaultBands(new double[] { 7.0, 6.0, 3.5, 0.5, -1.5, -1.0, 0.5, 2.0, 3.0, 2.5 })
            },

            // ==================== ROCK, METAL & GENRES ====================
            new()
            {
                Name = "Rock & Metal Crunch",
                Category = "Rock",
                Description = "Aggressive guitar bite, tight kick drum punch, and wide soundstage.",
                IsFactory = true,
                PreampDb = -2.5, BassDb = 2.0, TrebleDb = 2.0, TubeWarmth = 35, StereoWidth = 120,
                LimiterEnabled = true, AutoGainEnabled = false,
                Bands = AmpPreset.CreateDefaultBands(new double[] { 3.5, 4.5, 2.0, -1.5, -2.5, 0.5, 3.0, 4.0, 3.5, 2.0 })
            },
            new()
            {
                Name = "Classic Rock Arena",
                Category = "Rock",
                Description = "Warm 70s/80s analog rock punch — gitar solo menonjol, drum bertenaga.",
                IsFactory = true,
                PreampDb = -2.0, BassDb = 1.5, TrebleDb = 1.5, TubeWarmth = 44, StereoWidth = 124,
                LimiterEnabled = true, AutoGainEnabled = false,
                Bands = AmpPreset.CreateDefaultBands(new double[] { 2.5, 3.5, 2.5, 1.0, -0.5, 1.5, 3.0, 3.5, 2.5, 1.5 })
            },
            new()
            {
                Name = "Pop & Top 40 Sparkle",
                Category = "Genre",
                Description = "Vokal pop berkilat, bass moden kemas, bunyi radio-ready.",
                IsFactory = true,
                PreampDb = -2.0, BassDb = 1.5, TrebleDb = 2.0, TubeWarmth = 14, StereoWidth = 116,
                LimiterEnabled = true, AutoGainEnabled = false,
                Bands = AmpPreset.CreateDefaultBands(new double[] { 2.0, 3.0, 1.5, -0.5, 0.0, 1.5, 2.5, 3.0, 3.5, 3.0 })
            },
            new()
            {
                Name = "EDM & Club Punch",
                Category = "Genre",
                Description = "Massive club sub-drop, scooped muddy mids, sparkling synth highs.",
                IsFactory = true,
                PreampDb = -3.5, BassDb = 3.0, TrebleDb = 2.5, TubeWarmth = 18, StereoWidth = 132,
                LimiterEnabled = true, AutoGainEnabled = true,
                Bands = AmpPreset.CreateDefaultBands(new double[] { 6.0, 5.5, 2.5, -1.0, -2.0, -0.5, 1.5, 3.5, 4.5, 4.0 })
            },
            new()
            {
                Name = "Phonk & Drift Drive",
                Category = "Genre",
                Description = "Heavy distorted bassline, cowbell mid-cut punch, gritty analog saturation.",
                IsFactory = true,
                PreampDb = -3.5, BassDb = 3.5, TrebleDb = 1.0, TubeWarmth = 65, StereoWidth = 118,
                LimiterEnabled = true, AutoGainEnabled = true,
                Bands = AmpPreset.CreateDefaultBands(new double[] { 6.5, 6.0, 3.0, 0.0, -1.0, 2.0, 3.5, 2.5, 2.0, 1.0 })
            },
            new()
            {
                Name = "Acoustic & Jazz Lounge",
                Category = "Genre",
                Description = "Natural woody resonance, warm upright bass, delicate cymbal air.",
                IsFactory = true,
                PreampDb = -1.0, BassDb = 1.0, TrebleDb = 1.0, TubeWarmth = 30, StereoWidth = 115,
                LimiterEnabled = true, AutoGainEnabled = false,
                Bands = AmpPreset.CreateDefaultBands(new double[] { 1.5, 2.0, 2.5, 1.5, 0.0, 1.0, 2.0, 1.5, 2.5, 3.0 })
            },
            new()
            {
                Name = "Classical & Orchestra",
                Category = "Genre",
                Description = "Dynamic wide concert hall imaging with lush strings and airy brass.",
                IsFactory = true,
                PreampDb = -1.0, BassDb = 0.5, TrebleDb = 1.5, TubeWarmth = 12, StereoWidth = 138,
                LimiterEnabled = true, AutoGainEnabled = false,
                Bands = AmpPreset.CreateDefaultBands(new double[] { 2.0, 1.5, 0.5, 0.0, -0.5, 0.0, 1.0, 2.0, 3.0, 3.5 })
            },
            new()
            {
                Name = "Reggae & Dub Sub",
                Category = "Genre",
                Description = "Deep hypnotic sub-bass bounce with crisp off-beat guitar skank.",
                IsFactory = true,
                PreampDb = -3.0, BassDb = 3.0, TrebleDb = 1.0, TubeWarmth = 32, StereoWidth = 116,
                LimiterEnabled = true, AutoGainEnabled = true,
                Bands = AmpPreset.CreateDefaultBands(new double[] { 5.5, 5.0, 2.5, -1.0, -1.5, 0.5, 2.5, 3.0, 2.0, 1.5 })
            },
            new()
            {
                Name = "Lo-Fi Vintage Vinyl",
                Category = "Creative",
                Description = "Cozy tape/vinyl character with heavy tube warmth & rolled-off extremes.",
                IsFactory = true,
                PreampDb = -1.0, BassDb = 1.5, TrebleDb = -3.5, TubeWarmth = 78, StereoWidth = 82,
                LimiterEnabled = true, AutoGainEnabled = false,
                Bands = AmpPreset.CreateDefaultBands(new double[] { -3.5, 1.5, 3.5, 3.0, 2.0, 1.0, -1.5, -4.0, -6.0, -8.0 })
            },

            // ==================== VOICE, CINEMA & UTILITY ====================
            new()
            {
                Name = "Vocal Clarity & Podcast",
                Category = "Voice",
                Description = "Cuts low rumble & boxiness, brings vocals and dialogue crystal forward.",
                IsFactory = true,
                PreampDb = -1.5, BassDb = -1.5, TrebleDb = 1.0, TubeWarmth = 15, StereoWidth = 92,
                LimiterEnabled = true, AutoGainEnabled = false,
                Bands = AmpPreset.CreateDefaultBands(new double[] { -4.5, -2.5, -1.0, -1.5, 0.5, 2.5, 4.0, 3.5, 2.0, 0.5 })
            },
            new()
            {
                Name = "Cinema & Movie Theatre",
                Category = "Media",
                Description = "Sub-harmonic rumble with crisp center dialogue and immersive width.",
                IsFactory = true,
                PreampDb = -2.5, BassDb = 2.5, TrebleDb = 1.5, TubeWarmth = 22, StereoWidth = 135,
                LimiterEnabled = true, AutoGainEnabled = false,
                Bands = AmpPreset.CreateDefaultBands(new double[] { 5.0, 4.0, 1.5, -0.5, 0.5, 2.0, 3.0, 2.5, 2.0, 3.0 })
            },
            new()
            {
                Name = "Late Night Loudness",
                Category = "Utility",
                Description = "Fletcher-Munson loudness contour so quiet late-night listening still sounds full.",
                IsFactory = true,
                PreampDb = -2.0, BassDb = 2.5, TrebleDb = 2.0, TubeWarmth = 25, StereoWidth = 100,
                LimiterEnabled = true, AutoGainEnabled = false,
                Bands = AmpPreset.CreateDefaultBands(new double[] { 4.5, 3.5, 1.5, 0.0, -1.0, -0.5, 0.5, 2.0, 3.5, 3.5 })
            }
        };
    }
}
