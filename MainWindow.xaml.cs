using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using StudioAmpEQ.Audio;
using StudioAmpEQ.Dsp;
using StudioAmpEQ.Models;
using StudioAmpEQ.Services;

namespace StudioAmpEQ;

public partial class MainWindow : Window
{
    private readonly PresetManager _presetManager = new();
    private readonly StudioDspEngine _dsp = new();
    private readonly FftAnalyzer _fft = new();
    private readonly EqualizerApoBridge _apo = new();
    private readonly WasapiLoopbackMonitor _loopback;
    private readonly StudioAudioEngine _audioEngine;
    private readonly TrayService _tray;
    private readonly DispatcherTimer _uiTimer;

    private AmpPreset _currentPreset = new();
    private AmpPreset _slotA = new();
    private AmpPreset _slotB = new();
    private bool _isSlotA = true;
    private bool _bypass = false;
    private int _selectedBand = 0;
    private bool _suppressEvents = true;
    private bool _allowExit = false;

    private readonly float[] _specBands = new float[FftAnalyzer.BandCount];
    private readonly float[] _specPeaks = new float[FftAnalyzer.BandCount];

    // References to the 10 generated vertical fader channel strips
    private sealed class BandStripUi
    {
        public Border Container = null!;
        public TextBlock GainText = null!;
        public Slider Fader = null!;
        public TextBlock FreqText = null!;
        public TextBlock QText = null!;
        public TextBlock BandNum = null!;
    }

    private readonly BandStripUi[] _strips = new BandStripUi[10];

    public MainWindow()
    {
        InitializeComponent();

        _loopback = new WasapiLoopbackMonitor(_fft);
        _audioEngine = new StudioAudioEngine(_dsp, _fft);
        _tray = new TrayService();
        _tray.RestoreRequested += () => Dispatcher.Invoke(RestoreFromTray);
        _tray.ExitRequested += () => Dispatcher.Invoke(ExitFromTray);
        _tray.ToggleBypassRequested += () => Dispatcher.Invoke(ToggleBypassFromTray);
        _tray.PresetSelected += name => Dispatcher.Invoke(() => SelectPresetFromTray(name));
        _tray.AutoStartToggled += enable => Dispatcher.Invoke(() =>
        {
            WindowsIntegration.SetAutoStart(enable, out string msg);
            TxtEngineFooter.Text = msg;
            RefreshTrayState();
        });

        BuildFaderBank();

        SpectrumCurve.BandSelected += (_, idx) => SelectBand(idx);
        SpectrumCurve.BandModified += (_, idx) =>
        {
            SyncBandUiFromModel(idx);
            if (idx == _selectedBand) SyncDetailPanelFromSelectedBand();
            ApplyDspAndApo();
        };

        LoadSessionAndPresets();
        UpdateEngineStatusBadge();

        // Start WASAPI Loopback capture for live Windows FFT & VU meters
        _loopback.Start();

        // 45 FPS smooth UI analyzer/meter refresh
        _uiTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(22) };
        _uiTimer.Tick += UiTimer_Tick;
        _uiTimer.Start();

        if (App.StartMinimizedToTray)
        {
            ShowInTaskbar = false;
            WindowState = WindowState.Minimized;
            Loaded += (_, _) => Hide();
        }
    }

    public void RestoreFromTray()
    {
        ShowInTaskbar = true;
        if (!IsVisible) Show();
        if (WindowState == WindowState.Minimized)
            WindowState = WindowState.Normal;
        Activate();
        Topmost = true;
        Topmost = false;
        Focus();
    }

    public void ExitFromTray()
    {
        _allowExit = true;
        Close();
    }

    private void ToggleBypassFromTray()
    {
        _bypass = !_bypass;
        _suppressEvents = true;
        TglEqPower.IsChecked = !_bypass;
        TglEqPower.Content = _bypass ? "○ BYPASSED" : "● EQ ACTIVE";
        _suppressEvents = false;
        ApplyDspAndApo();
    }

    private void SelectPresetFromTray(string name)
    {
        var found = _presetManager.FindByName(name);
        if (found == null) return;
        _currentPreset = found.Clone();
        RefreshPresetCombo(found.Name);
        SyncAllUiFromPreset();
        ApplyDspAndApo();
    }

    private void RefreshTrayState()
    {
        _tray.UpdateState(_presetManager.AllPresets, _currentPreset.Name, _bypass);
    }

    private void BuildFaderBank()
    {
        FaderBankGrid.Children.Clear();
        for (int i = 0; i < 10; i++)
        {
            int idx = i;
            var container = new Border
            {
                Background = new SolidColorBrush(Color.FromRgb(18, 22, 32)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(35, 42, 60)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(5),
                Margin = new Thickness(3, 0, 3, 0),
                Padding = new Thickness(2, 6, 2, 6),
                Cursor = Cursors.Hand
            };
            container.MouseLeftButtonDown += (_, _) => SelectBand(idx);

            var grid = new Grid();
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Band #
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // dB readout
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); // Fader
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Freq
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Q

            var bandNum = new TextBlock
            {
                Text = $"B{i + 1}",
                FontSize = 9,
                FontWeight = FontWeights.Bold,
                Foreground = new SolidColorBrush(Color.FromRgb(100, 116, 139)),
                HorizontalAlignment = HorizontalAlignment.Center
            };
            Grid.SetRow(bandNum, 0);

            var gainText = new TextBlock
            {
                Text = "0.0",
                FontFamily = new FontFamily("Consolas"),
                FontSize = 11,
                FontWeight = FontWeights.Bold,
                Foreground = new SolidColorBrush(Color.FromRgb(226, 232, 240)),
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 2, 0, 2)
            };
            Grid.SetRow(gainText, 1);

            var fader = new Slider
            {
                Style = (Style)Application.Current.Resources["StudioVerticalFader"],
                Minimum = -15,
                Maximum = 15,
                Value = 0,
                VerticalAlignment = VerticalAlignment.Stretch,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            fader.ValueChanged += (_, e) =>
            {
                if (_suppressEvents) return;
                _currentPreset.Bands[idx].GainDb = Math.Round(e.NewValue, 1);
                SelectBand(idx);
                SyncBandUiFromModel(idx);
                SyncDetailPanelFromSelectedBand();
                ApplyDspAndApo();
            };
            fader.MouseDoubleClick += (_, e) =>
            {
                fader.Value = 0.0;
                e.Handled = true;
            };
            Grid.SetRow(fader, 2);

            var freqText = new TextBlock
            {
                Text = AmpPreset.FormatFreq(AmpPreset.IsoFrequencies[i]),
                FontFamily = new FontFamily("Consolas"),
                FontSize = 11,
                FontWeight = FontWeights.Bold,
                Foreground = new SolidColorBrush(Color.FromRgb(56, 189, 248)),
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 4, 0, 1)
            };
            Grid.SetRow(freqText, 3);

            var qText = new TextBlock
            {
                Text = "Q1.4",
                FontFamily = new FontFamily("Consolas"),
                FontSize = 9,
                Foreground = new SolidColorBrush(Color.FromRgb(120, 134, 158)),
                HorizontalAlignment = HorizontalAlignment.Center
            };
            Grid.SetRow(qText, 4);

            grid.Children.Add(bandNum);
            grid.Children.Add(gainText);
            grid.Children.Add(fader);
            grid.Children.Add(freqText);
            grid.Children.Add(qText);
            container.Child = grid;

            FaderBankGrid.Children.Add(container);
            _strips[i] = new BandStripUi
            {
                Container = container,
                GainText = gainText,
                Fader = fader,
                FreqText = freqText,
                QText = qText,
                BandNum = bandNum
            };
        }
    }

    private void LoadSessionAndPresets()
    {
        var session = _presetManager.LoadSession();
        _bypass = session.Bypass;

        RefreshPresetCombo(session.LastPresetName);

        if (session.CurrentWorkingPreset != null && session.CurrentWorkingPreset.Bands.Count == 10)
        {
            _currentPreset = session.CurrentWorkingPreset.Clone();
        }
        else
        {
            var found = _presetManager.FindByName(session.LastPresetName) ?? _presetManager.FactoryPresets[0];
            _currentPreset = found.Clone();
        }

        _slotA = _currentPreset.Clone();
        _slotB = _presetManager.FactoryPresets[0].Clone("Slot B (Flat)");

        _suppressEvents = true;
        TglEqPower.IsChecked = !_bypass;
        TglEqPower.Content = _bypass ? "○ BYPASSED" : "● EQ ACTIVE";
        _suppressEvents = false;

        SyncAllUiFromPreset();
        SelectBand(0);
        ApplyDspAndApo();
    }

    private sealed class PresetDisplayItem
    {
        public AmpPreset Preset { get; init; } = null!;
        public string Display => Preset.IsFactory
            ? $"[{Preset.Category}]  {Preset.Name}"
            : $"★ [Saved]  {Preset.Name}";
        public override string ToString() => Display;
    }

    private void RefreshPresetCombo(string? selectName = null)
    {
        _suppressEvents = true;
        var items = _presetManager.AllPresets.Select(p => new PresetDisplayItem { Preset = p }).ToList();
        CmbPresets.ItemsSource = items;

        var target = items.FirstOrDefault(x => string.Equals(x.Preset.Name, selectName, StringComparison.OrdinalIgnoreCase))
                     ?? items.FirstOrDefault();
        if (target != null)
            CmbPresets.SelectedItem = target;

        BtnDeletePreset.IsEnabled = target != null && !target.Preset.IsFactory;
        _suppressEvents = false;
        if (_tray != null) RefreshTrayState();
    }

    private void SyncAllUiFromPreset()
    {
        _suppressEvents = true;
        for (int i = 0; i < 10; i++)
            SyncBandUiFromModel(i);

        KnobPreamp.Value = _currentPreset.PreampDb;
        KnobBass.Value = _currentPreset.BassDb;
        KnobTreble.Value = _currentPreset.TrebleDb;
        KnobWarmth.Value = _currentPreset.TubeWarmth;
        KnobWidth.Value = _currentPreset.StereoWidth;
        TglAutoGain.IsChecked = _currentPreset.AutoGainEnabled;
        TglLimiter.IsChecked = _currentPreset.LimiterEnabled;
        TglLimiter.Content = _currentPreset.LimiterEnabled ? "LIMITER ON" : "LIMITER OFF";
        TxtPresetDesc.Text = _currentPreset.Description;
        _suppressEvents = false;

        SyncDetailPanelFromSelectedBand();
    }

    private void SyncBandUiFromModel(int idx)
    {
        if (idx < 0 || idx >= 10) return;
        var ui = _strips[idx];
        if (ui == null) return;
        var b = _currentPreset.Bands[idx];

        bool prev = _suppressEvents;
        _suppressEvents = true;
        ui.Fader.Value = b.GainDb;
        ui.GainText.Text = b.GainDb > 0.05 ? $"+{b.GainDb:0.0}" : $"{b.GainDb:0.0}";
        ui.GainText.Foreground = !b.Enabled
            ? new SolidColorBrush(Color.FromRgb(100, 116, 139))
            : b.GainDb > 0.1 ? new SolidColorBrush(Color.FromRgb(252, 211, 77))
            : b.GainDb < -0.1 ? new SolidColorBrush(Color.FromRgb(56, 189, 248))
            : new SolidColorBrush(Color.FromRgb(203, 213, 225));
        ui.FreqText.Text = AmpPreset.FormatFreq(b.Frequency);
        ui.QText.Text = $"Q{b.Q:0.0}";
        ui.Container.Opacity = b.Enabled ? 1.0 : 0.45;
        _suppressEvents = prev;
    }

    private void SelectBand(int idx)
    {
        _selectedBand = Math.Clamp(idx, 0, 9);
        SpectrumCurve.SelectedBandIndex = _selectedBand;

        for (int i = 0; i < 10; i++)
        {
            bool sel = i == _selectedBand;
            _strips[i].Container.BorderBrush = new SolidColorBrush(sel ? Color.FromRgb(245, 158, 11) : Color.FromRgb(35, 42, 60));
            _strips[i].Container.Background = new SolidColorBrush(sel ? Color.FromRgb(28, 30, 42) : Color.FromRgb(18, 22, 32));
            _strips[i].BandNum.Foreground = new SolidColorBrush(sel ? Color.FromRgb(245, 158, 11) : Color.FromRgb(100, 116, 139));
        }
        SyncDetailPanelFromSelectedBand();
    }

    private void SyncDetailPanelFromSelectedBand()
    {
        var b = _currentPreset.Bands[_selectedBand];
        bool prev = _suppressEvents;
        _suppressEvents = true;

        TxtSelectedBandTitle.Text = $"BAND {_selectedBand + 1} — {b.Label.ToUpperInvariant()}";
        TglBandEnabled.IsChecked = b.Enabled;
        TglBandEnabled.Content = b.Enabled ? "ON" : "OFF";
        CmbFilterType.SelectedIndex = (int)b.FilterType;

        // Log map 20Hz..20000Hz to 0..1000
        double logNorm = Math.Log10(Math.Clamp(b.Frequency, 20.0, 20000.0) / 20.0) / Math.Log10(1000.0);
        SldDetailFreq.Value = Math.Clamp(logNorm * 1000.0, 0.0, 1000.0);
        TxtDetailFreq.Text = b.Frequency >= 1000 ? $"{b.Frequency / 1000.0:0.00} kHz" : $"{b.Frequency:0} Hz";

        SldDetailGain.Value = b.GainDb;
        TxtDetailGain.Text = $"{(b.GainDb >= 0 ? "+" : "")}{b.GainDb:0.0} dB";

        SldDetailQ.Value = b.Q;
        TxtDetailQ.Text = $"{b.Q:0.00}";

        _suppressEvents = prev;
    }

    private void ApplyDspAndApo()
    {
        _dsp.UpdateFromPreset(_currentPreset, _bypass);
        SpectrumCurve.Bind(_dsp, _currentPreset.Bands, _bypass);

        double effPre = _dsp.EffectivePreampDb;
        TxtEffectivePreamp.Text = $"{(effPre >= 0 ? "+" : "")}{effPre:0.0} dB";
        TxtEffectivePreamp.Foreground = effPre < -0.5
            ? new SolidColorBrush(Color.FromRgb(252, 211, 77))
            : new SolidColorBrush(Color.FromRgb(56, 189, 248));

        if (_apo.Status == ApoStatus.Active)
            _apo.ApplyLive(_currentPreset, _dsp, _bypass);

        if (_isSlotA) _slotA = _currentPreset.Clone();
        else _slotB = _currentPreset.Clone();

        RefreshTrayState();
    }

    private void UpdateEngineStatusBadge()
    {
        _apo.RefreshStatus();
        if (_audioEngine.IsRouterActive)
        {
            EngineStatusLed.Fill = new SolidColorBrush(Color.FromRgb(16, 185, 129));
            EngineStatusBtnText.Text = "DSP ROUTER LIVE";
            TxtEngineFooter.Text = _audioEngine.StatusText;
        }
        else if (_apo.Status == ApoStatus.Active)
        {
            EngineStatusLed.Fill = new SolidColorBrush(Color.FromRgb(16, 185, 129));
            EngineStatusBtnText.Text = "SYSTEM-WIDE APO ON";
            TxtEngineFooter.Text = "System-Wide Equalizer APO Active (0ms Latency)";
            _apo.ApplyLive(_currentPreset, _dsp, _bypass);
        }
        else if (_audioEngine.CurrentAudition != AuditionSourceType.Off)
        {
            EngineStatusLed.Fill = new SolidColorBrush(Color.FromRgb(56, 189, 248));
            EngineStatusBtnText.Text = "AUDITION DSP LIVE";
            TxtEngineFooter.Text = _audioEngine.StatusText;
        }
        else
        {
            EngineStatusLed.Fill = new SolidColorBrush(Color.FromRgb(245, 158, 11));
            EngineStatusBtnText.Text = "SYSTEM-WIDE SETUP";
            TxtEngineFooter.Text = _apo.StatusMessage;
        }
    }

    private void UiTimer_Tick(object? sender, EventArgs e)
    {
        _fft.ComputeSpectrum(_specBands, _specPeaks);
        _fft.GetMeters(out float rmsL, out float rmsR, out float pkL, out float pkR, out bool clipL, out bool clipR);

        SpectrumCurve.UpdateSpectrum(_specBands, _specPeaks);
        VuLeft.UpdateLevel(rmsL, pkL, clipL);
        VuRight.UpdateLevel(rmsR, pkR, clipR);

        string dev = string.IsNullOrWhiteSpace(_loopback.ActiveDeviceName)
            ? WasapiInterop.GetDefaultEndpointName(WasapiInterop.EDataFlow.eRender)
            : _loopback.ActiveDeviceName;
        TxtDeviceStatus.Text = $"{dev}  ({(_loopback.SampleRate / 1000.0):0.#} kHz)";
    }

    // ==================== EVENT HANDLERS ====================

    private void TglEqPower_Click(object sender, RoutedEventArgs e)
    {
        _bypass = TglEqPower.IsChecked != true;
        TglEqPower.Content = _bypass ? "○ BYPASSED" : "● EQ ACTIVE";
        ApplyDspAndApo();
    }

    private void TglSlotA_Click(object sender, RoutedEventArgs e)
    {
        _isSlotA = true;
        TglSlotA.IsChecked = true;
        TglSlotB.IsChecked = false;
        _currentPreset = _slotA.Clone();
        SyncAllUiFromPreset();
        ApplyDspAndApo();
    }

    private void TglSlotB_Click(object sender, RoutedEventArgs e)
    {
        _isSlotA = false;
        TglSlotA.IsChecked = false;
        TglSlotB.IsChecked = true;
        _currentPreset = _slotB.Clone();
        SyncAllUiFromPreset();
        ApplyDspAndApo();
    }

    private void BtnCopyAB_Click(object sender, RoutedEventArgs e)
    {
        if (_isSlotA) _slotB = _currentPreset.Clone();
        else _slotA = _currentPreset.Clone();
        TxtEngineFooter.Text = _isSlotA ? "Copied Snapshot A -> B" : "Copied Snapshot B -> A";
    }

    private void CmbPresets_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressEvents) return;
        if (CmbPresets.SelectedItem is PresetDisplayItem item)
        {
            _currentPreset = item.Preset.Clone();
            BtnDeletePreset.IsEnabled = !item.Preset.IsFactory;
            SyncAllUiFromPreset();
            ApplyDspAndApo();
        }
    }

    private void BtnSavePreset_Click(object sender, RoutedEventArgs e)
    {
        if (_currentPreset.IsFactory)
        {
            BtnSaveAsPreset_Click(sender, e);
            return;
        }
        _presetManager.SaveUserPreset(_currentPreset);
        RefreshPresetCombo(_currentPreset.Name);
        TxtEngineFooter.Text = $"Saved preset '{_currentPreset.Name}'!";
    }

    private void BtnSaveAsPreset_Click(object sender, RoutedEventArgs e)
    {
        string suggested = _currentPreset.IsFactory ? $"{_currentPreset.Name} Custom" : _currentPreset.Name;
        var (ok, name, desc) = PromptSavePresetDialog(suggested, _currentPreset.Description);
        if (!ok || string.IsNullOrWhiteSpace(name)) return;

        _currentPreset.Name = name.Trim();
        _currentPreset.Description = string.IsNullOrWhiteSpace(desc) ? "Custom StudioAmp EQ Preset" : desc.Trim();
        _currentPreset.IsFactory = false;
        _presetManager.SaveUserPreset(_currentPreset);
        RefreshPresetCombo(_currentPreset.Name);
        TxtPresetDesc.Text = _currentPreset.Description;
        TxtEngineFooter.Text = $"Preset '{_currentPreset.Name}' disimpan!";
    }

    private void BtnDeletePreset_Click(object sender, RoutedEventArgs e)
    {
        if (CmbPresets.SelectedItem is not PresetDisplayItem item || item.Preset.IsFactory) return;
        if (MessageBox.Show($"Padam custom preset '{item.Preset.Name}'?", "Delete Preset",
                MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
        {
            _presetManager.DeleteUserPreset(item.Preset.Name);
            RefreshPresetCombo("Flat Reference (Studio)");
            _currentPreset = _presetManager.FactoryPresets[0].Clone();
            SyncAllUiFromPreset();
            ApplyDspAndApo();
        }
    }

    private void BtnResetFlat_Click(object sender, RoutedEventArgs e)
    {
        for (int i = 0; i < 10; i++)
        {
            _currentPreset.Bands[i].Frequency = AmpPreset.IsoFrequencies[i];
            _currentPreset.Bands[i].GainDb = 0.0;
            _currentPreset.Bands[i].Q = 1.41;
            _currentPreset.Bands[i].FilterType = EqFilterType.Peaking;
            _currentPreset.Bands[i].Enabled = true;
        }
        _currentPreset.PreampDb = 0;
        _currentPreset.BassDb = 0;
        _currentPreset.TrebleDb = 0;
        _currentPreset.TubeWarmth = 0;
        _currentPreset.StereoWidth = 100;
        SyncAllUiFromPreset();
        ApplyDspAndApo();
    }

    private void BtnImportPreset_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog { Filter = "StudioAmp Preset (*.json)|*.json|All Files (*.*)|*.*" };
        if (dlg.ShowDialog() == true)
        {
            var imported = _presetManager.ImportPresetFromJson(dlg.FileName);
            if (imported != null)
            {
                _currentPreset = imported.Clone();
                RefreshPresetCombo(imported.Name);
                SyncAllUiFromPreset();
                ApplyDspAndApo();
                TxtEngineFooter.Text = $"Imported preset '{imported.Name}'!";
            }
            else
            {
                MessageBox.Show("Fail JSON preset tidak sah.", "Import Error", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }
    }

    private void BtnExportPreset_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new SaveFileDialog
        {
            Filter = "StudioAmp Preset (*.json)|*.json",
            FileName = SanitizeFileName(_currentPreset.Name) + ".json"
        };
        if (dlg.ShowDialog() == true)
        {
            _presetManager.ExportPresetToJson(_currentPreset, dlg.FileName);
            TxtEngineFooter.Text = $"Exported JSON -> {Path.GetFileName(dlg.FileName)}";
        }
    }

    private void BtnExportApo_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new SaveFileDialog
        {
            Filter = "Equalizer APO Config (*.txt)|*.txt",
            FileName = SanitizeFileName(_currentPreset.Name) + "_APO.txt"
        };
        if (dlg.ShowDialog() == true)
        {
            File.WriteAllText(dlg.FileName, _apo.BuildApoConfigText(_currentPreset, _dsp, _bypass));
            TxtEngineFooter.Text = $"Exported Equalizer APO config -> {Path.GetFileName(dlg.FileName)}";
        }
    }

    private void TglBandEnabled_Click(object sender, RoutedEventArgs e)
    {
        if (_suppressEvents) return;
        var b = _currentPreset.Bands[_selectedBand];
        b.Enabled = TglBandEnabled.IsChecked == true;
        TglBandEnabled.Content = b.Enabled ? "ON" : "OFF";
        SyncBandUiFromModel(_selectedBand);
        ApplyDspAndApo();
    }

    private void CmbFilterType_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressEvents || CmbFilterType.SelectedIndex < 0) return;
        _currentPreset.Bands[_selectedBand].FilterType = (EqFilterType)CmbFilterType.SelectedIndex;
        ApplyDspAndApo();
    }

    private void SldDetailFreq_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_suppressEvents) return;
        double hz = Math.Round(20.0 * Math.Pow(1000.0, e.NewValue / 1000.0), 0);
        _currentPreset.Bands[_selectedBand].Frequency = hz;
        TxtDetailFreq.Text = hz >= 1000 ? $"{hz / 1000.0:0.00} kHz" : $"{hz:0} Hz";
        SyncBandUiFromModel(_selectedBand);
        ApplyDspAndApo();
    }

    private void SldDetailGain_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_suppressEvents) return;
        double g = Math.Round(e.NewValue, 1);
        _currentPreset.Bands[_selectedBand].GainDb = g;
        TxtDetailGain.Text = $"{(g >= 0 ? "+" : "")}{g:0.0} dB";
        SyncBandUiFromModel(_selectedBand);
        ApplyDspAndApo();
    }

    private void SldDetailQ_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_suppressEvents) return;
        double q = Math.Round(e.NewValue, 2);
        _currentPreset.Bands[_selectedBand].Q = q;
        TxtDetailQ.Text = $"{q:0.00}";
        SyncBandUiFromModel(_selectedBand);
        ApplyDspAndApo();
    }

    private void BtnResetBand_Click(object sender, RoutedEventArgs e)
    {
        var b = _currentPreset.Bands[_selectedBand];
        b.Frequency = AmpPreset.IsoFrequencies[_selectedBand];
        b.GainDb = 0.0;
        b.Q = 1.41;
        b.FilterType = EqFilterType.Peaking;
        b.Enabled = true;
        SyncBandUiFromModel(_selectedBand);
        SyncDetailPanelFromSelectedBand();
        ApplyDspAndApo();
    }

    private void AmpKnob_ValueChanged(object? sender, double val)
    {
        if (_suppressEvents) return;
        _currentPreset.PreampDb = KnobPreamp.Value;
        _currentPreset.BassDb = KnobBass.Value;
        _currentPreset.TrebleDb = KnobTreble.Value;
        _currentPreset.TubeWarmth = KnobWarmth.Value;
        _currentPreset.StereoWidth = KnobWidth.Value;
        ApplyDspAndApo();
    }

    private void AmpToggle_Click(object sender, RoutedEventArgs e)
    {
        if (_suppressEvents) return;
        _currentPreset.AutoGainEnabled = TglAutoGain.IsChecked == true;
        _currentPreset.LimiterEnabled = TglLimiter.IsChecked == true;
        TglLimiter.Content = _currentPreset.LimiterEnabled ? "LIMITER ON" : "LIMITER OFF";
        ApplyDspAndApo();
    }

    private void CmbAudition_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressEvents || !IsLoaded) return;
        int idx = CmbAudition.SelectedIndex;
        if (idx == 0)
        {
            _audioEngine.Stop();
            _loopback.SetPaused(false);
        }
        else if (idx == 1)
        {
            _loopback.SetPaused(true);
            _audioEngine.StartAudition(AuditionSourceType.StudioReferenceTrack);
        }
        else if (idx == 2)
        {
            _loopback.SetPaused(true);
            _audioEngine.StartAudition(AuditionSourceType.PinkNoise);
        }
        else if (idx == 3)
        {
            var dlg = new OpenFileDialog { Filter = "WAV Audio (*.wav)|*.wav" };
            string err = "";
            if (dlg.ShowDialog() == true && _audioEngine.LoadWavFile(dlg.FileName, out err))
            {
                _loopback.SetPaused(true);
                _audioEngine.StartAudition(AuditionSourceType.WavFile);
            }
            else
            {
                if (!string.IsNullOrEmpty(err))
                    MessageBox.Show(err, "WAV Load Error", MessageBoxButton.OK, MessageBoxImage.Warning);
                _suppressEvents = true;
                CmbAudition.SelectedIndex = 0;
                _suppressEvents = false;
                _audioEngine.Stop();
                _loopback.SetPaused(false);
            }
        }
        UpdateEngineStatusBadge();
    }

    private void BtnSystemSetup_Click(object sender, RoutedEventArgs e)
    {
        var win = new SystemSetupWindow(_apo, _audioEngine, () =>
        {
            _loopback.SetPaused(_audioEngine.IsRouterActive);
            UpdateEngineStatusBadge();
        })
        {
            Owner = this
        };
        win.ShowDialog();
        UpdateEngineStatusBadge();
    }

    private (bool ok, string name, string desc) PromptSavePresetDialog(string defaultName, string defaultDesc)
    {
        var dialog = new Window
        {
            Title = "Save Studio Preset",
            Width = 400,
            Height = 230,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Owner = this,
            ResizeMode = ResizeMode.NoResize,
            Background = new SolidColorBrush(Color.FromRgb(14, 16, 21)),
            Foreground = new SolidColorBrush(Color.FromRgb(241, 245, 249))
        };

        var root = new StackPanel { Margin = new Thickness(16) };
        root.Children.Add(new TextBlock { Text = "PRESET NAME", FontSize = 10.5, FontWeight = FontWeights.Bold, Foreground = new SolidColorBrush(Color.FromRgb(245, 158, 11)) });
        var txtName = new TextBox
        {
            Text = defaultName,
            Margin = new Thickness(0, 4, 0, 10),
            Padding = new Thickness(8, 5, 8, 5),
            Background = new SolidColorBrush(Color.FromRgb(24, 28, 39)),
            Foreground = Brushes.White,
            CaretBrush = Brushes.White,
            BorderBrush = new SolidColorBrush(Color.FromRgb(58, 69, 94))
        };
        root.Children.Add(txtName);

        root.Children.Add(new TextBlock { Text = "NOTES / DESCRIPTION (OPTIONAL)", FontSize = 10.5, FontWeight = FontWeights.Bold, Foreground = new SolidColorBrush(Color.FromRgb(148, 163, 184)) });
        var txtDesc = new TextBox
        {
            Text = defaultDesc,
            Margin = new Thickness(0, 4, 0, 14),
            Padding = new Thickness(8, 5, 8, 5),
            Background = new SolidColorBrush(Color.FromRgb(24, 28, 39)),
            Foreground = Brushes.White,
            CaretBrush = Brushes.White,
            BorderBrush = new SolidColorBrush(Color.FromRgb(58, 69, 94))
        };
        root.Children.Add(txtDesc);

        var btnRow = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var btnCancel = new Button { Content = "Cancel", Style = (Style)Application.Current.Resources["StudioButton"], Width = 80, Margin = new Thickness(0, 0, 8, 0) };
        var btnOk = new Button { Content = "Save Preset", Style = (Style)Application.Current.Resources["AmberButton"], Width = 105, IsDefault = true };
        btnCancel.Click += (_, _) => dialog.DialogResult = false;
        btnOk.Click += (_, _) => dialog.DialogResult = true;
        btnRow.Children.Add(btnCancel);
        btnRow.Children.Add(btnOk);
        root.Children.Add(btnRow);

        dialog.Content = root;
        txtName.SelectAll();
        txtName.Focus();

        bool res = dialog.ShowDialog() == true;
        return (res, txtName.Text, txtDesc.Text);
    }

    private static string SanitizeFileName(string name)
    {
        foreach (char c in Path.GetInvalidFileNameChars())
            name = name.Replace(c, '_');
        return string.IsNullOrWhiteSpace(name) ? "StudioAmp_Preset" : name;
    }

    private void Window_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        _presetManager.SaveSession(new AppSessionState
        {
            LastPresetName = _currentPreset.Name,
            Bypass = _bypass,
            CurrentWorkingPreset = _currentPreset
        });

        if (!_allowExit)
        {
            e.Cancel = true;
            ShowInTaskbar = false;
            Hide();
            _tray.ShowMinimizedTipOnce();
            return;
        }

        _uiTimer.Stop();
        _tray.Dispose();
        _audioEngine.Dispose();
        _loopback.Dispose();
    }
}
