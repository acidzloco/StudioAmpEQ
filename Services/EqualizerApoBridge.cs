using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using StudioAmpEQ.Dsp;
using StudioAmpEQ.Models;

namespace StudioAmpEQ.Services;

public enum ApoStatus
{
    NotInstalled,
    InstalledNeedsHook,
    PermissionDenied,
    Active
}

/// <summary>
/// Real-time bridge to Equalizer APO (zero-latency system-wide Windows audio engine).
/// Writes atomic filter configs to studio_amp_eq.txt included by Equalizer APO's config.txt.
/// </summary>
public sealed class EqualizerApoBridge
{
    public const string IncludeFileName = "studio_amp_eq.txt";
    public string ConfigDir { get; private set; }
    public string MainConfigPath => Path.Combine(ConfigDir, "config.txt");
    public string StudioConfigPath => Path.Combine(ConfigDir, IncludeFileName);
    public string ConfiguratorExePath
    {
        get
        {
            string root = Directory.GetParent(ConfigDir)?.FullName ?? @"C:\Program Files\EqualizerAPO";
            string deviceSelector = Path.Combine(root, "DeviceSelector.exe");
            if (File.Exists(deviceSelector)) return deviceSelector;
            return Path.Combine(root, "Configurator.exe");
        }
    }

    public ApoStatus Status { get; private set; } = ApoStatus.NotInstalled;
    public string StatusMessage { get; private set; } = "Checking Equalizer APO...";

    public EqualizerApoBridge()
    {
        ConfigDir = DetectConfigDir();
        RefreshStatus();
    }

    private static string DetectConfigDir()
    {
        string[] candidates =
        {
            @"C:\Program Files\EqualizerAPO\config",
            @"C:\Program Files (x86)\EqualizerAPO\config"
        };
        foreach (var dir in candidates)
        {
            if (Directory.Exists(dir)) return dir;
        }
        return candidates[0];
    }

    public void RefreshStatus()
    {
        ConfigDir = DetectConfigDir();
        if (!Directory.Exists(ConfigDir) || !File.Exists(MainConfigPath))
        {
            Status = ApoStatus.NotInstalled;
            StatusMessage = "Equalizer APO belum di-install (Preview/DSP mode sedia)";
            return;
        }

        try
        {
            string mainText = File.ReadAllText(MainConfigPath);
            bool hooked = mainText.Contains(IncludeFileName, StringComparison.OrdinalIgnoreCase);

            // Check write permission
            using (var fs = File.Open(StudioConfigPath, FileMode.OpenOrCreate, FileAccess.Write, FileShare.ReadWrite)) { }

            if (hooked)
            {
                Status = ApoStatus.Active;
                StatusMessage = "System-Wide Equalizer APO ACTIVE (0ms latency)";
            }
            else
            {
                Status = ApoStatus.InstalledNeedsHook;
                StatusMessage = "Equalizer APO dikesan — klik 'Connect APO' untuk aktifkan";
            }
        }
        catch (UnauthorizedAccessException)
        {
            Status = ApoStatus.PermissionDenied;
            StatusMessage = "Perlu permission tulis ke folder EqualizerAPO\\config (Run as Admin sekali)";
        }
        catch (Exception ex)
        {
            Status = ApoStatus.PermissionDenied;
            StatusMessage = $"APO check error: {ex.Message}";
        }
    }

    public bool EnsureHooked(out string message)
    {
        RefreshStatus();
        if (Status == ApoStatus.NotInstalled)
        {
            message = "Equalizer APO belum dipasang di C:\\Program Files\\EqualizerAPO.";
            return false;
        }

        try
        {
            string mainText = File.ReadAllText(MainConfigPath);
            if (!mainText.Contains(IncludeFileName, StringComparison.OrdinalIgnoreCase))
            {
                string backup = MainConfigPath + ".studioamp.bak";
                if (!File.Exists(backup))
                    File.Copy(MainConfigPath, backup, overwrite: false);

                string updated = mainText.TrimEnd() + Environment.NewLine + Environment.NewLine +
                                 "# Managed by StudioAmp PRO-10 Equalizer" + Environment.NewLine +
                                 $"Include: {IncludeFileName}" + Environment.NewLine;
                File.WriteAllText(MainConfigPath, updated, new UTF8Encoding(false));
            }
            RefreshStatus();
            message = "Equalizer APO berjaya disambung! Semua bunyi Windows kini melalui StudioAmp PRO-10.";
            return true;
        }
        catch (UnauthorizedAccessException)
        {
            Status = ApoStatus.PermissionDenied;
            message = "Akses ditolak untuk ubah Program Files\\EqualizerAPO\\config. Klik 'Grant Folder Access (Admin)'.";
            return false;
        }
        catch (Exception ex)
        {
            message = $"Gagal sambung APO: {ex.Message}";
            return false;
        }
    }

    public bool GrantConfigPermissionsElevated(out string error)
    {
        error = "";
        try
        {
            if (!Directory.Exists(ConfigDir))
            {
                error = "Folder EqualizerAPO\\config tidak wujud lagi. Pasang Equalizer APO dahulu.";
                return false;
            }
            var psi = new ProcessStartInfo
            {
                FileName = "icacls",
                Arguments = $"\"{ConfigDir}\" /grant *S-1-5-32-545:(OI)(CI)M /T",
                UseShellExecute = true,
                Verb = "runas",
                WindowStyle = ProcessWindowStyle.Hidden
            };
            using var proc = Process.Start(psi);
            proc?.WaitForExit(10000);
            RefreshStatus();
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }

    public string BuildApoConfigText(AmpPreset preset, StudioDspEngine dsp, bool bypass)
    {
        var inv = CultureInfo.InvariantCulture;
        var sb = new StringBuilder();
        sb.AppendLine("# ========================================================");
        sb.AppendLine("# StudioAmp PRO-10 Parametric Equalizer (Auto-Generated)");
        sb.AppendLine($"# Preset: {preset.Name}");
        sb.AppendLine($"# Updated: {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
        sb.AppendLine("# ========================================================");

        if (bypass)
        {
            sb.AppendLine("# EQ BYPASSED — Flat unity signal");
            return sb.ToString();
        }

        sb.AppendLine(string.Format(inv, "Preamp: {0:0.00} dB", dsp.EffectivePreampDb));

        int filterNum = 1;
        foreach (var b in preset.Bands)
        {
            if (!b.Enabled) continue;
            if (b.FilterType is EqFilterType.Peaking or EqFilterType.LowShelf or EqFilterType.HighShelf && Math.Abs(b.GainDb) < 0.05)
                continue;

            string apoType = b.FilterType switch
            {
                EqFilterType.Peaking => "PK",
                EqFilterType.LowShelf => "LSC",
                EqFilterType.HighShelf => "HSC",
                EqFilterType.HighPass => "HPQ",
                EqFilterType.LowPass => "LPQ",
                _ => "PK"
            };

            if (b.FilterType is EqFilterType.HighPass or EqFilterType.LowPass)
                sb.AppendLine(string.Format(inv, "Filter {0}: ON {1} Fc {2:0.#} Hz Q {3:0.00}", filterNum++, apoType, b.Frequency, b.Q));
            else
                sb.AppendLine(string.Format(inv, "Filter {0}: ON {1} Fc {2:0.#} Hz Gain {3:0.00} dB Q {4:0.00}", filterNum++, apoType, b.Frequency, b.GainDb, b.Q));
        }

        // Studio Amp Bass & Treble Tone Controls
        if (Math.Abs(preset.BassDb) >= 0.05)
            sb.AppendLine(string.Format(inv, "Filter {0}: ON LSC Fc 100 Hz Gain {1:0.00} dB Q 0.71", filterNum++, preset.BassDb));

        if (Math.Abs(preset.TrebleDb) >= 0.05)
            sb.AppendLine(string.Format(inv, "Filter {0}: ON HSC Fc 8000 Hz Gain {1:0.00} dB Q 0.71", filterNum++, preset.TrebleDb));

        // Analog Warmth psychoacoustic contour (subtle warm low-mid bloom + silky top roll) in APO mode
        if (preset.TubeWarmth >= 2.0)
        {
            double w = preset.TubeWarmth / 100.0;
            sb.AppendLine(string.Format(inv, "Filter {0}: ON PK Fc 160 Hz Gain {1:0.00} dB Q 0.75", filterNum++, w * 2.2));
            sb.AppendLine(string.Format(inv, "Filter {0}: ON PK Fc 3200 Hz Gain {1:0.00} dB Q 1.10", filterNum++, -w * 1.1));
        }

        // M/S Stereo Width via APO Copy matrix
        double width = Math.Clamp(preset.StereoWidth / 100.0, 0.0, 1.8);
        if (Math.Abs(width - 1.0) > 0.02)
        {
            double same = 0.5 * (1.0 + width);
            double cross = 0.5 * (1.0 - width);
            // Normalize gain slightly so widening doesn't clip
            double norm = 1.0 / Math.Max(1.0, Math.Abs(same) + Math.Abs(cross));
            same *= norm;
            cross *= norm;
            sb.AppendLine(string.Format(inv, "Copy: L={0:0.000}*L+{1:0.000}*R R={1:0.000}*L+{0:0.000}*R", same, cross));
        }

        return sb.ToString();
    }

    public bool ApplyLive(AmpPreset preset, StudioDspEngine dsp, bool bypass)
    {
        if (Status != ApoStatus.Active) return false;
        try
        {
            string content = BuildApoConfigText(preset, dsp, bypass);
            File.WriteAllText(StudioConfigPath, content, new UTF8Encoding(false));
            return true;
        }
        catch (UnauthorizedAccessException)
        {
            Status = ApoStatus.PermissionDenied;
            StatusMessage = "Perlu permission tulis ke EqualizerAPO\\config";
            return false;
        }
        catch
        {
            return false;
        }
    }

    public void OpenApoDownloadPage()
    {
        Process.Start(new ProcessStartInfo
        {
            FileName = "https://sourceforge.net/projects/equalizerapo/files/latest/download",
            UseShellExecute = true
        });
    }

    public bool LaunchApoConfigurator()
    {
        if (!File.Exists(ConfiguratorExePath)) return false;
        Process.Start(new ProcessStartInfo
        {
            FileName = ConfiguratorExePath,
            UseShellExecute = true,
            Verb = "runas"
        });
        return true;
    }
}
