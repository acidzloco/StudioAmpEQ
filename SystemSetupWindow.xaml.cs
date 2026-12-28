using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using StudioAmpEQ.Audio;
using StudioAmpEQ.Services;

namespace StudioAmpEQ;

public partial class SystemSetupWindow : Window
{
    private readonly EqualizerApoBridge _apo;
    private readonly StudioAudioEngine _audioEngine;
    private readonly Action _onStateChanged;

    private List<AudioEndpointInfo> _captureDevices = new();
    private List<AudioEndpointInfo> _renderDevices = new();

    public SystemSetupWindow(EqualizerApoBridge apo, StudioAudioEngine audioEngine, Action onStateChanged)
    {
        InitializeComponent();
        _apo = apo;
        _audioEngine = audioEngine;
        _onStateChanged = onStateChanged;

        RefreshApoUi();
        LoadAudioDevices();
        RefreshRouterUi();
        RefreshStartupUi();
    }

    private void RefreshStartupUi()
    {
        bool auto = WindowsIntegration.IsAutoStartEnabled();
        TglAutoStart.IsChecked = auto;
        TglAutoStart.Content = auto ? "● AUTO-START ON" : "Auto-Start With Windows";
        StartupStateText.Text = auto ? "AUTO-START ACTIVE" : "MANUAL";
        StartupStateText.Foreground = new SolidColorBrush(auto ? Color.FromRgb(52, 211, 153) : Color.FromRgb(100, 116, 139));
    }

    private void RefreshApoUi()
    {
        _apo.RefreshStatus();
        ApoStatusDetail.Text = _apo.StatusMessage;

        switch (_apo.Status)
        {
            case ApoStatus.Active:
                ApoBadgeText.Text = "APO ACTIVE";
                ApoBadgeText.Foreground = new SolidColorBrush(Color.FromRgb(52, 211, 153));
                ApoBadge.Background = new SolidColorBrush(Color.FromRgb(14, 46, 35));
                ApoBadge.BorderBrush = new SolidColorBrush(Color.FromRgb(16, 185, 129));
                break;
            case ApoStatus.InstalledNeedsHook:
                ApoBadgeText.Text = "READY TO HOOK";
                ApoBadgeText.Foreground = new SolidColorBrush(Color.FromRgb(252, 211, 77));
                ApoBadge.Background = new SolidColorBrush(Color.FromRgb(48, 34, 10));
                ApoBadge.BorderBrush = new SolidColorBrush(Color.FromRgb(245, 158, 11));
                break;
            case ApoStatus.PermissionDenied:
                ApoBadgeText.Text = "NEEDS ADMIN PERM";
                ApoBadgeText.Foreground = new SolidColorBrush(Color.FromRgb(248, 113, 113));
                ApoBadge.Background = new SolidColorBrush(Color.FromRgb(55, 18, 22));
                ApoBadge.BorderBrush = new SolidColorBrush(Color.FromRgb(239, 68, 68));
                break;
            default:
                ApoBadgeText.Text = "NOT INSTALLED";
                ApoBadgeText.Foreground = new SolidColorBrush(Color.FromRgb(148, 163, 184));
                ApoBadge.Background = new SolidColorBrush(Color.FromRgb(24, 29, 41));
                ApoBadge.BorderBrush = new SolidColorBrush(Color.FromRgb(71, 85, 105));
                break;
        }
        _onStateChanged();
    }

    private void LoadAudioDevices()
    {
        _captureDevices = WasapiInterop.ListEndpoints(WasapiInterop.EDataFlow.eCapture);
        _renderDevices = WasapiInterop.ListEndpoints(WasapiInterop.EDataFlow.eRender);

        CmbInputDevice.ItemsSource = _captureDevices;
        CmbInputDevice.DisplayMemberPath = nameof(AudioEndpointInfo.Name);
        if (_captureDevices.Count > 0) CmbInputDevice.SelectedIndex = 0;

        CmbOutputDevice.ItemsSource = _renderDevices;
        CmbOutputDevice.DisplayMemberPath = nameof(AudioEndpointInfo.Name);
        if (_renderDevices.Count > 0) CmbOutputDevice.SelectedIndex = 0;
    }

    private void RefreshRouterUi()
    {
        if (_audioEngine.IsRouterActive)
        {
            RouterStateText.Text = "ROUTING LIVE";
            RouterStateText.Foreground = new SolidColorBrush(Color.FromRgb(52, 211, 153));
        }
        else
        {
            RouterStateText.Text = "STOPPED";
            RouterStateText.Foreground = new SolidColorBrush(Color.FromRgb(100, 116, 139));
        }
        _onStateChanged();
    }

    private void BtnDownloadApo_Click(object sender, RoutedEventArgs e)
    {
        _apo.OpenApoDownloadPage();
        TxtFeedback.Text = "Membuka halaman download rasmi Equalizer APO di browser...";
    }

    private void BtnConnectApo_Click(object sender, RoutedEventArgs e)
    {
        bool ok = _apo.EnsureHooked(out string msg);
        TxtFeedback.Text = msg;
        RefreshApoUi();
        if (ok) MessageBox.Show(msg, "StudioAmp PRO-10", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void BtnGrantPerm_Click(object sender, RoutedEventArgs e)
    {
        if (_apo.GrantConfigPermissionsElevated(out string err))
        {
            _apo.EnsureHooked(out string msg);
            TxtFeedback.Text = msg;
        }
        else
        {
            TxtFeedback.Text = err;
        }
        RefreshApoUi();
    }

    private void BtnOpenConfigurator_Click(object sender, RoutedEventArgs e)
    {
        if (!_apo.LaunchApoConfigurator())
            TxtFeedback.Text = "Configurator.exe tidak dijumpai — sila install Equalizer APO dahulu.";
        else
            TxtFeedback.Text = "APO Configurator dibuka. Tick Playback Device anda & reboot jika diminta.";
    }

    private void BtnRefreshApo_Click(object sender, RoutedEventArgs e)
    {
        RefreshApoUi();
        TxtFeedback.Text = "Status Equalizer APO dikemaskini.";
    }

    private void BtnStartRouter_Click(object sender, RoutedEventArgs e)
    {
        var cap = CmbInputDevice.SelectedItem as AudioEndpointInfo;
        var ren = CmbOutputDevice.SelectedItem as AudioEndpointInfo;
        if (cap == null || ren == null)
        {
            TxtFeedback.Text = "Sila pilih Input dan Output audio device dahulu.";
            return;
        }
        _audioEngine.StartLiveRouter(cap.Id, ren.Id);
        TxtFeedback.Text = $"Live DSP Router aktif: {cap.Name} -> {ren.Name}";
        RefreshRouterUi();
    }

    private void BtnStopRouter_Click(object sender, RoutedEventArgs e)
    {
        _audioEngine.Stop();
        TxtFeedback.Text = "Live DSP Router dihentikan.";
        RefreshRouterUi();
    }

    private void BtnReloadDevices_Click(object sender, RoutedEventArgs e)
    {
        LoadAudioDevices();
        TxtFeedback.Text = $"Dijumpai {_captureDevices.Count} input & {_renderDevices.Count} output devices.";
    }

    private void TglAutoStart_Click(object sender, RoutedEventArgs e)
    {
        bool want = TglAutoStart.IsChecked == true;
        WindowsIntegration.SetAutoStart(want, out string msg);
        TxtFeedback.Text = msg;
        RefreshStartupUi();
    }

    private void BtnAddStartMenu_Click(object sender, RoutedEventArgs e)
    {
        WindowsIntegration.CreateStartMenuShortcut(out string msg);
        TxtFeedback.Text = msg;
    }

    private void BtnAddDesktop_Click(object sender, RoutedEventArgs e)
    {
        WindowsIntegration.CreateDesktopShortcut(out string msg);
        TxtFeedback.Text = msg;
    }

    private void BtnClose_Click(object sender, RoutedEventArgs e) => Close();
}
