using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using StudioAmpEQ.Dsp;

namespace StudioAmpEQ.Audio;

public record AudioEndpointInfo(string Id, string Name, bool IsCapture);

public enum AuditionSourceType
{
    Off,
    StudioReferenceTrack,
    PinkNoise,
    WavFile
}

public static class WasapiInterop
{
    public const uint DEVICE_STATE_ACTIVE = 0x00000001;
    public const uint CLSCTX_ALL = 23;
    public const uint STGM_READ = 0;

    public const uint AUDCLNT_STREAMFLAGS_LOOPBACK = 0x00020000;
    public const uint AUDCLNT_STREAMFLAGS_AUTOCONVERTPCM = 0x80000000;
    public const uint AUDCLNT_STREAMFLAGS_SRC_DEFAULT_QUALITY = 0x08000000;
    public const uint AUDCLNT_BUFFERFLAGS_SILENT = 0x00000002;

    public static readonly Guid CLSID_MMDeviceEnumerator = new("BCDE0395-E52F-467C-8E3D-C4579291692E");
    public static readonly Guid IID_IAudioClient = new("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2");
    public static readonly Guid IID_IAudioCaptureClient = new("C8ADBD64-E71E-48a0-A4DE-185C395CD317");
    public static readonly Guid IID_IAudioRenderClient = new("F294ACFC-3146-4483-A7BF-ADDCA7C260E2");

    public static readonly Guid KSDATAFORMAT_SUBTYPE_IEEE_FLOAT = new("00000003-0000-0010-8000-00aa00389b71");
    public static readonly Guid KSDATAFORMAT_SUBTYPE_PCM = new("00000001-0000-0010-8000-00aa00389b71");

    public static readonly PROPERTYKEY PKEY_Device_FriendlyName = new()
    {
        fmtid = new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0"),
        pid = 14
    };

    public enum EDataFlow { eRender = 0, eCapture = 1, eAll = 2 }
    public enum ERole { eConsole = 0, eMultimedia = 1, eCommunications = 2 }
    public enum AudioClientShareMode { Shared = 0, Exclusive = 1 }

    [StructLayout(LayoutKind.Sequential)]
    public struct PROPERTYKEY
    {
        public Guid fmtid;
        public uint pid;
    }

    [StructLayout(LayoutKind.Explicit)]
    public struct PROPVARIANT
    {
        [FieldOffset(0)] public ushort vt;
        [FieldOffset(8)] public IntPtr pointerValue;
        [FieldOffset(16)] public ulong padding;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public struct WAVEFORMATEX
    {
        public ushort wFormatTag;
        public ushort nChannels;
        public uint nSamplesPerSec;
        public uint nAvgBytesPerSec;
        public ushort nBlockAlign;
        public ushort wBitsPerSample;
        public ushort cbSize;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public struct WAVEFORMATEXTENSIBLE
    {
        public WAVEFORMATEX Format;
        public ushort wValidBitsPerSample;
        public uint dwChannelMask;
        public Guid SubFormat;
    }

    [DllImport("ole32.dll")]
    public static extern int PropVariantClear(ref PROPVARIANT pvar);

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IMMDeviceEnumerator
    {
        int EnumAudioEndpoints(EDataFlow dataFlow, uint dwStateMask, out IMMDeviceCollection ppDevices);
        int GetDefaultAudioEndpoint(EDataFlow dataFlow, ERole role, out IMMDevice ppEndpoint);
        int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string pwstrId, out IMMDevice ppDevice);
        int RegisterEndpointNotificationCallback(IntPtr pClient);
        int UnregisterEndpointNotificationCallback(IntPtr pClient);
    }

    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IMMDeviceCollection
    {
        int GetCount(out uint pcDevices);
        int Item(uint nDevice, out IMMDevice ppDevice);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IMMDevice
    {
        int Activate(ref Guid iid, uint dwClsCtx, IntPtr pActivationParams, [MarshalAs(UnmanagedType.IUnknown)] out object ppInterface);
        int OpenPropertyStore(uint stgmAccess, out IPropertyStore ppProperties);
        int GetId([MarshalAs(UnmanagedType.LPWStr)] out string ppstrId);
        int GetState(out uint pdwState);
    }

    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IPropertyStore
    {
        int GetCount(out uint cProps);
        int GetAt(uint iProp, out PROPERTYKEY pkey);
        int GetValue(ref PROPERTYKEY key, out PROPVARIANT pv);
        int SetValue(ref PROPERTYKEY key, ref PROPVARIANT pv);
        int Commit();
    }

    [ComImport, Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IAudioClient
    {
        int Initialize(AudioClientShareMode shareMode, uint streamFlags, long hnsBufferDuration, long hnsPeriodicity, IntPtr pFormat, IntPtr audioSessionGuid);
        int GetBufferSize(out uint pNumBufferFrames);
        int GetStreamLatency(out long phnsLatency);
        int GetCurrentPadding(out uint pNumPaddingFrames);
        int IsFormatSupported(AudioClientShareMode shareMode, IntPtr pFormat, out IntPtr ppClosestMatch);
        int GetMixFormat(out IntPtr ppDeviceFormat);
        int GetDevicePeriod(out long phnsDefaultDevicePeriod, out long phnsMinimumDevicePeriod);
        int Start();
        int Stop();
        int Reset();
        int SetEventHandle(IntPtr eventHandle);
        int GetService(ref Guid riid, [MarshalAs(UnmanagedType.IUnknown)] out object ppv);
    }

    [ComImport, Guid("C8ADBD64-E71E-48a0-A4DE-185C395CD317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IAudioCaptureClient
    {
        int GetBuffer(out IntPtr ppData, out uint pNumFramesToRead, out uint pdwFlags, out ulong pu64DevicePosition, out ulong pu64QPCPosition);
        int ReleaseBuffer(uint numFramesRead);
        int GetNextPacketSize(out uint pNumFramesInNextPacket);
    }

    [ComImport, Guid("F294ACFC-3146-4483-A7BF-ADDCA7C260E2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IAudioRenderClient
    {
        int GetBuffer(uint numFramesRequested, out IntPtr ppData);
        int ReleaseBuffer(uint numFramesWritten, uint dwFlags);
    }

    public static IMMDeviceEnumerator CreateEnumerator()
    {
        var type = Type.GetTypeFromCLSID(CLSID_MMDeviceEnumerator)
            ?? throw new InvalidOperationException("Cannot resolve MMDeviceEnumerator COM class.");
        return (IMMDeviceEnumerator)(Activator.CreateInstance(type)
            ?? throw new InvalidOperationException("Failed to create MMDeviceEnumerator."));
    }

    public static List<AudioEndpointInfo> ListEndpoints(EDataFlow flow)
    {
        var list = new List<AudioEndpointInfo>();
        try
        {
            var enumerator = CreateEnumerator();
            if (enumerator.EnumAudioEndpoints(flow, DEVICE_STATE_ACTIVE, out var collection) != 0 || collection == null)
                return list;

            collection.GetCount(out uint count);
            for (uint i = 0; i < count; i++)
            {
                if (collection.Item(i, out var dev) != 0 || dev == null) continue;
                dev.GetId(out string id);
                string name = GetDeviceFriendlyName(dev);
                list.Add(new AudioEndpointInfo(id, name, flow == EDataFlow.eCapture));
            }
        }
        catch { /* Gracefully return empty if audio service unavailable */ }
        return list;
    }

    public static string GetDefaultEndpointName(EDataFlow flow)
    {
        try
        {
            var enumerator = CreateEnumerator();
            if (enumerator.GetDefaultAudioEndpoint(flow, ERole.eMultimedia, out var dev) == 0 && dev != null)
                return GetDeviceFriendlyName(dev);
        }
        catch { }
        return "Default Windows Audio Device";
    }

    public static string GetDeviceFriendlyName(IMMDevice dev)
    {
        try
        {
            if (dev.OpenPropertyStore(STGM_READ, out var store) == 0 && store != null)
            {
                var key = PKEY_Device_FriendlyName;
                if (store.GetValue(ref key, out var pv) == 0)
                {
                    try
                    {
                        if (pv.vt == 31 && pv.pointerValue != IntPtr.Zero) // VT_LPWSTR
                            return Marshal.PtrToStringUni(pv.pointerValue) ?? "Audio Device";
                    }
                    finally
                    {
                        PropVariantClear(ref pv);
                    }
                }
            }
        }
        catch { }
        return "Windows Audio Endpoint";
    }

    public static WAVEFORMATEX CreateStereoFloatFormat(uint sampleRate = 48000)
    {
        return new WAVEFORMATEX
        {
            wFormatTag = 3, // WAVE_FORMAT_IEEE_FLOAT
            nChannels = 2,
            nSamplesPerSec = sampleRate,
            wBitsPerSample = 32,
            nBlockAlign = 8,
            nAvgBytesPerSec = sampleRate * 8,
            cbSize = 0
        };
    }

    public static unsafe void ConvertToStereoFloat(IntPtr dataPtr, int frames, WAVEFORMATEX fmt, bool isFloat, float[] destStereo)
    {
        int ch = Math.Max(1, (int)fmt.nChannels);
        if (isFloat && fmt.wBitsPerSample == 32)
        {
            float* src = (float*)dataPtr;
            for (int f = 0; f < frames; f++)
            {
                int baseIdx = f * ch;
                destStereo[f * 2] = src[baseIdx];
                destStereo[f * 2 + 1] = ch > 1 ? src[baseIdx + 1] : src[baseIdx];
            }
        }
        else if (fmt.wBitsPerSample == 16)
        {
            short* src = (short*)dataPtr;
            const float scale = 1.0f / 32768f;
            for (int f = 0; f < frames; f++)
            {
                int baseIdx = f * ch;
                destStereo[f * 2] = src[baseIdx] * scale;
                destStereo[f * 2 + 1] = (ch > 1 ? src[baseIdx + 1] : src[baseIdx]) * scale;
            }
        }
        else if (fmt.wBitsPerSample == 32)
        {
            int* src = (int*)dataPtr;
            const float scale = 1.0f / 2147483648f;
            for (int f = 0; f < frames; f++)
            {
                int baseIdx = f * ch;
                destStereo[f * 2] = src[baseIdx] * scale;
                destStereo[f * 2 + 1] = (ch > 1 ? src[baseIdx + 1] : src[baseIdx]) * scale;
            }
        }
        else
        {
            Array.Clear(destStereo, 0, frames * 2);
        }
    }

    public static bool IsFloatFormat(IntPtr fmtPtr, out WAVEFORMATEX wfx)
    {
        wfx = Marshal.PtrToStructure<WAVEFORMATEX>(fmtPtr);
        if (wfx.wFormatTag == 3) return true;
        if (wfx.wFormatTag == 0xFFFE && wfx.cbSize >= 22)
        {
            var ext = Marshal.PtrToStructure<WAVEFORMATEXTENSIBLE>(fmtPtr);
            return ext.SubFormat == KSDATAFORMAT_SUBTYPE_IEEE_FLOAT;
        }
        return false;
    }
}

/// <summary>
/// Captures Windows default playback via WASAPI Loopback to drive the real-time FFT spectrum & VU meters.
/// </summary>
public sealed class WasapiLoopbackMonitor : IDisposable
{
    private readonly FftAnalyzer _analyzer;
    private Thread? _thread;
    private volatile bool _running;
    private volatile bool _paused;

    public bool IsCapturing { get; private set; }
    public double SampleRate { get; private set; } = 48000;
    public string ActiveDeviceName { get; private set; } = "";
    public string LastError { get; private set; } = "";

    public WasapiLoopbackMonitor(FftAnalyzer analyzer)
    {
        _analyzer = analyzer;
    }

    public void SetPaused(bool paused) => _paused = paused;

    public void Start()
    {
        if (_running) return;
        _running = true;
        _thread = new Thread(CaptureLoop)
        {
            IsBackground = true,
            Name = "WASAPI-Loopback-Monitor",
            Priority = ThreadPriority.AboveNormal
        };
        _thread.SetApartmentState(ApartmentState.MTA);
        _thread.Start();
    }

    public void Stop()
    {
        _running = false;
        _thread?.Join(600);
        _thread = null;
        IsCapturing = false;
    }

    private void CaptureLoop()
    {
        float[] stereoBuf = new float[16384];

        while (_running)
        {
            WasapiInterop.IAudioClient? audioClient = null;
            WasapiInterop.IAudioCaptureClient? captureClient = null;
            IntPtr fmtPtr = IntPtr.Zero;

            try
            {
                var enumerator = WasapiInterop.CreateEnumerator();
                int hr = enumerator.GetDefaultAudioEndpoint(WasapiInterop.EDataFlow.eRender, WasapiInterop.ERole.eMultimedia, out var device);
                if (hr != 0 || device == null)
                {
                    LastError = "No active playback device found.";
                    Thread.Sleep(1500);
                    continue;
                }

                ActiveDeviceName = WasapiInterop.GetDeviceFriendlyName(device);
                var iidClient = WasapiInterop.IID_IAudioClient;
                Marshal.ThrowExceptionForHR(device.Activate(ref iidClient, WasapiInterop.CLSCTX_ALL, IntPtr.Zero, out var clientObj));
                audioClient = (WasapiInterop.IAudioClient)clientObj;

                Marshal.ThrowExceptionForHR(audioClient.GetMixFormat(out fmtPtr));
                bool isFloat = WasapiInterop.IsFloatFormat(fmtPtr, out var wfx);
                SampleRate = wfx.nSamplesPerSec;
                _analyzer.SetSampleRate(SampleRate);

                // 50ms buffer duration (in 100ns units)
                Marshal.ThrowExceptionForHR(audioClient.Initialize(
                    WasapiInterop.AudioClientShareMode.Shared,
                    WasapiInterop.AUDCLNT_STREAMFLAGS_LOOPBACK,
                    500_000,
                    0,
                    fmtPtr,
                    IntPtr.Zero));

                var iidCapture = WasapiInterop.IID_IAudioCaptureClient;
                Marshal.ThrowExceptionForHR(audioClient.GetService(ref iidCapture, out var capObj));
                captureClient = (WasapiInterop.IAudioCaptureClient)capObj;

                Marshal.ThrowExceptionForHR(audioClient.Start());
                IsCapturing = true;
                LastError = "";

                int silentTicks = 0;
                while (_running)
                {
                    hr = captureClient.GetNextPacketSize(out uint packetFrames);
                    if (hr < 0) break; // Device changed or invalidated -> re-init

                    if (packetFrames == 0)
                    {
                        if (++silentTicks > 5 && !_paused)
                            _analyzer.DecaySilence();
                        Thread.Sleep(10);
                        continue;
                    }

                    silentTicks = 0;
                    while (packetFrames > 0 && _running)
                    {
                        hr = captureClient.GetBuffer(out IntPtr dataPtr, out uint framesRead, out uint flags, out _, out _);
                        if (hr < 0) break;

                        try
                        {
                            if (!_paused && framesRead > 0)
                            {
                                int samples = (int)framesRead * 2;
                                if (stereoBuf.Length < samples)
                                    stereoBuf = new float[samples * 2];

                                if ((flags & WasapiInterop.AUDCLNT_BUFFERFLAGS_SILENT) != 0)
                                {
                                    Array.Clear(stereoBuf, 0, samples);
                                }
                                else
                                {
                                    WasapiInterop.ConvertToStereoFloat(dataPtr, (int)framesRead, wfx, isFloat, stereoBuf);
                                }
                                _analyzer.PushStereoSamples(stereoBuf, samples);
                            }
                        }
                        finally
                        {
                            captureClient.ReleaseBuffer(framesRead);
                        }

                        if (captureClient.GetNextPacketSize(out packetFrames) < 0)
                            break;
                    }
                }
            }
            catch (Exception ex)
            {
                LastError = ex.Message;
                IsCapturing = false;
                Thread.Sleep(1200);
            }
            finally
            {
                IsCapturing = false;
                try { audioClient?.Stop(); } catch { }
                if (fmtPtr != IntPtr.Zero) Marshal.FreeCoTaskMem(fmtPtr);
                if (captureClient != null) Marshal.ReleaseComObject(captureClient);
                if (audioClient != null) Marshal.ReleaseComObject(audioClient);
            }
        }
    }

    public void Dispose() => Stop();
}

/// <summary>
/// Built-in Studio Audition & WAV Player + Live Input DSP Router.
/// Runs audio through StudioDspEngine directly to WASAPI output so users can test every preset/band immediately
/// or route a virtual cable (e.g., VB-Cable) / line-in through our 64-bit DSP engine!
/// </summary>
public sealed class StudioAudioEngine : IDisposable
{
    private readonly StudioDspEngine _dsp;
    private readonly FftAnalyzer _analyzer;

    private Thread? _worker;
    private volatile bool _running;
    private volatile AuditionSourceType _auditionSource = AuditionSourceType.Off;
    private volatile bool _routerActive;
    private string? _captureDeviceId;
    private string? _renderDeviceId;

    // Loaded WAV data (interleaved stereo float)
    private float[]? _wavSamples;
    private int _wavSampleRate = 48000;
    private int _wavPos;
    private string _loadedWavName = "";

    public bool IsActive => _running && (_auditionSource != AuditionSourceType.Off || _routerActive);
    public AuditionSourceType CurrentAudition => _auditionSource;
    public bool IsRouterActive => _routerActive;
    public string LoadedWavName => _loadedWavName;
    public string StatusText { get; private set; } = "Idle";

    public StudioAudioEngine(StudioDspEngine dsp, FftAnalyzer analyzer)
    {
        _dsp = dsp;
        _analyzer = analyzer;
    }

    public bool LoadWavFile(string path, out string error)
    {
        error = "";
        try
        {
            using var fs = File.OpenRead(path);
            using var br = new BinaryReader(fs);
            string riff = new(br.ReadChars(4));
            if (riff != "RIFF") { error = "Not a valid RIFF WAV file."; return false; }
            br.ReadInt32();
            string wave = new(br.ReadChars(4));
            if (wave != "WAVE") { error = "Not a valid WAVE file."; return false; }

            ushort formatTag = 1, channels = 2, bits = 16;
            int sampleRate = 48000;
            byte[]? rawData = null;

            while (fs.Position + 8 <= fs.Length)
            {
                string chunkId = new(br.ReadChars(4));
                int chunkSize = br.ReadInt32();
                if (chunkSize < 0 || fs.Position + chunkSize > fs.Length) break;

                if (chunkId == "fmt ")
                {
                    long nextPos = fs.Position + chunkSize;
                    formatTag = br.ReadUInt16();
                    channels = br.ReadUInt16();
                    sampleRate = br.ReadInt32();
                    br.ReadInt32(); // byte rate
                    br.ReadUInt16(); // block align
                    bits = br.ReadUInt16();
                    fs.Position = nextPos;
                }
                else if (chunkId == "data")
                {
                    rawData = br.ReadBytes(chunkSize);
                    break;
                }
                else
                {
                    fs.Position += chunkSize + (chunkSize & 1);
                }
            }

            if (rawData == null || channels == 0) { error = "WAV file missing PCM audio data."; return false; }

            int bytesPerSample = bits / 8;
            int totalFrames = rawData.Length / (bytesPerSample * channels);
            float[] stereo = new float[totalFrames * 2];

            for (int f = 0; f < totalFrames; f++)
            {
                float l = ReadWavSample(rawData, f * channels, formatTag, bits);
                float r = channels > 1 ? ReadWavSample(rawData, f * channels + 1, formatTag, bits) : l;
                stereo[f * 2] = l;
                stereo[f * 2 + 1] = r;
            }

            _wavSamples = stereo;
            _wavSampleRate = sampleRate;
            _wavPos = 0;
            _loadedWavName = Path.GetFileName(path);
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }

    private static float ReadWavSample(byte[] raw, int sampleIdx, ushort formatTag, ushort bits)
    {
        if (formatTag == 3 && bits == 32)
            return BitConverter.ToSingle(raw, sampleIdx * 4);
        if (bits == 16)
            return BitConverter.ToInt16(raw, sampleIdx * 2) / 32768f;
        if (bits == 24)
        {
            int o = sampleIdx * 3;
            int val = raw[o] | (raw[o + 1] << 8) | ((sbyte)raw[o + 2] << 16);
            return val / 8388608f;
        }
        if (bits == 32)
            return BitConverter.ToInt32(raw, sampleIdx * 4) / 2147483648f;
        return 0f;
    }

    public void StartAudition(AuditionSourceType source)
    {
        Stop();
        if (source == AuditionSourceType.Off) return;
        _auditionSource = source;
        _routerActive = false;
        _running = true;
        _dsp.ResetStates();

        _worker = new Thread(AuditionRenderLoop)
        {
            IsBackground = true,
            Name = "StudioAmp-Audition-DSP",
            Priority = ThreadPriority.Highest
        };
        _worker.SetApartmentState(ApartmentState.MTA);
        _worker.Start();
    }

    public void StartLiveRouter(string? captureDeviceId, string? renderDeviceId)
    {
        Stop();
        _captureDeviceId = captureDeviceId;
        _renderDeviceId = renderDeviceId;
        _auditionSource = AuditionSourceType.Off;
        _routerActive = true;
        _running = true;
        _dsp.ResetStates();

        _worker = new Thread(LiveRouterLoop)
        {
            IsBackground = true,
            Name = "StudioAmp-Live-DSP-Router",
            Priority = ThreadPriority.Highest
        };
        _worker.SetApartmentState(ApartmentState.MTA);
        _worker.Start();
    }

    public void Stop()
    {
        _running = false;
        _auditionSource = AuditionSourceType.Off;
        _routerActive = false;
        _worker?.Join(700);
        _worker = null;
        StatusText = "Idle";
    }

    private void AuditionRenderLoop()
    {
        WasapiInterop.IAudioClient? renderClient = null;
        WasapiInterop.IAudioRenderClient? renderSvc = null;
        IntPtr fmtPtr = IntPtr.Zero;

        try
        {
            var enumerator = WasapiInterop.CreateEnumerator();
            Marshal.ThrowExceptionForHR(enumerator.GetDefaultAudioEndpoint(
                WasapiInterop.EDataFlow.eRender, WasapiInterop.ERole.eMultimedia, out var device));

            var iidClient = WasapiInterop.IID_IAudioClient;
            Marshal.ThrowExceptionForHR(device.Activate(ref iidClient, WasapiInterop.CLSCTX_ALL, IntPtr.Zero, out var clientObj));
            renderClient = (WasapiInterop.IAudioClient)clientObj;

            var wfx = WasapiInterop.CreateStereoFloatFormat(48000);
            fmtPtr = Marshal.AllocCoTaskMem(Marshal.SizeOf<WasapiInterop.WAVEFORMATEX>());
            Marshal.StructureToPtr(wfx, fmtPtr, false);

            uint flags = WasapiInterop.AUDCLNT_STREAMFLAGS_AUTOCONVERTPCM | WasapiInterop.AUDCLNT_STREAMFLAGS_SRC_DEFAULT_QUALITY;
            Marshal.ThrowExceptionForHR(renderClient.Initialize(
                WasapiInterop.AudioClientShareMode.Shared, flags, 600_000, 0, fmtPtr, IntPtr.Zero));

            Marshal.ThrowExceptionForHR(renderClient.GetBufferSize(out uint bufferFrames));
            var iidRender = WasapiInterop.IID_IAudioRenderClient;
            Marshal.ThrowExceptionForHR(renderClient.GetService(ref iidRender, out var svcObj));
            renderSvc = (WasapiInterop.IAudioRenderClient)svcObj;

            _dsp.SetSampleRate(48000.0);
            _analyzer.SetSampleRate(48000.0);
            Marshal.ThrowExceptionForHR(renderClient.Start());
            StatusText = $"Auditioning: {_auditionSource}";

            float[] buf = new float[bufferFrames * 2];
            long sampleClock = 0;
            var rng = new Random(1337);
            // Pink noise Voss-McCartney / Paul Kellet filter state
            double b0 = 0, b1 = 0, b2 = 0, b3 = 0, b4 = 0, b5 = 0, b6 = 0;
            double wavReadPos = _wavPos;

            while (_running)
            {
                renderClient.GetCurrentPadding(out uint padding);
                uint available = bufferFrames - padding;
                if (available < 240)
                {
                    Thread.Sleep(4);
                    continue;
                }

                int frames = (int)Math.Min(available, 1024);
                int samples = frames * 2;
                if (buf.Length < samples) buf = new float[samples];

                if (_auditionSource == AuditionSourceType.PinkNoise)
                {
                    for (int f = 0; f < frames; f++)
                    {
                        double white = rng.NextDouble() * 2.0 - 1.0;
                        b0 = 0.99886 * b0 + white * 0.0555179;
                        b1 = 0.99332 * b1 + white * 0.0750759;
                        b2 = 0.96900 * b2 + white * 0.1538520;
                        b3 = 0.86650 * b3 + white * 0.3104856;
                        b4 = 0.55000 * b4 + white * 0.5329522;
                        b5 = -0.7616 * b5 - white * 0.0168980;
                        double pink = (b0 + b1 + b2 + b3 + b4 + b5 + b6 + white * 0.5362) * 0.045;
                        b6 = white * 0.115926;
                        buf[f * 2] = (float)pink;
                        buf[f * 2 + 1] = (float)(pink * 0.98);
                    }
                }
                else if (_auditionSource == AuditionSourceType.WavFile && _wavSamples != null && _wavSamples.Length >= 2)
                {
                    int wavFrames = _wavSamples.Length / 2;
                    double step = _wavSampleRate / 48000.0;
                    for (int f = 0; f < frames; f++)
                    {
                        int idx0 = (int)wavReadPos % wavFrames;
                        int idx1 = (idx0 + 1) % wavFrames;
                        float frac = (float)(wavReadPos - Math.Floor(wavReadPos));
                        buf[f * 2] = _wavSamples[idx0 * 2] * (1f - frac) + _wavSamples[idx1 * 2] * frac;
                        buf[f * 2 + 1] = _wavSamples[idx0 * 2 + 1] * (1f - frac) + _wavSamples[idx1 * 2 + 1] * frac;
                        wavReadPos += step;
                        if (wavReadPos >= wavFrames) wavReadPos -= wavFrames;
                    }
                    _wavPos = (int)wavReadPos;
                }
                else
                {
                    // Rich full-spectrum Studio Reference Groove (sub bass 55/65Hz + warm Rhodes chord + crisp hi-hat ticks)
                    GenerateStudioGroove(buf, frames, ref sampleClock, rng);
                }

                // Process through our live Studio Amp DSP engine!
                _dsp.ProcessBuffer(buf, samples);
                _analyzer.PushStereoSamples(buf, samples);

                Marshal.ThrowExceptionForHR(renderSvc.GetBuffer((uint)frames, out IntPtr dst));
                Marshal.Copy(buf, 0, dst, samples);
                Marshal.ThrowExceptionForHR(renderSvc.ReleaseBuffer((uint)frames, 0));
            }
        }
        catch (Exception ex)
        {
            StatusText = $"Audio Error: {ex.Message}";
        }
        finally
        {
            try { renderClient?.Stop(); } catch { }
            if (fmtPtr != IntPtr.Zero) Marshal.FreeCoTaskMem(fmtPtr);
            if (renderSvc != null) Marshal.ReleaseComObject(renderSvc);
            if (renderClient != null) Marshal.ReleaseComObject(renderClient);
        }
    }

    private static void GenerateStudioGroove(float[] buf, int frames, ref long clock, Random rng)
    {
        const double sr = 48000.0;
        const double bpm = 104.0;
        double samplesPerBeat = sr * 60.0 / bpm;

        // 4-bar chord roots (Am7 - Fmaj7 - Cmaj7 - G6) covering 45Hz..12kHz cleanly
        double[][] chords =
        {
            new[] { 55.0, 220.0, 261.63, 329.63, 392.00 },
            new[] { 43.65, 174.61, 220.0, 261.63, 329.63 },
            new[] { 65.41, 261.63, 329.63, 392.00, 493.88 },
            new[] { 49.00, 196.00, 246.94, 293.66, 329.63 }
        };

        for (int f = 0; f < frames; f++)
        {
            double t = clock / sr;
            double beatPos = (clock / samplesPerBeat);
            int bar = ((int)(beatPos / 4.0)) & 3;
            double beatFrac = beatPos - Math.Floor(beatPos);
            double eighthFrac = (beatPos * 2.0) - Math.Floor(beatPos * 2.0);
            var chord = chords[bar];

            // Punchy studio kick on every beat (sweep 125Hz -> 44Hz)
            double kickEnv = Math.Exp(-beatFrac * 9.5);
            double kickFreq = 44.0 + 82.0 * Math.Exp(-beatFrac * 24.0);
            double kick = Math.Sin(2.0 * Math.PI * kickFreq * (beatFrac * (60.0 / bpm))) * kickEnv * 0.30;

            // Warm sub bass
            double sub = (Math.Sin(2.0 * Math.PI * chord[0] * t) + 0.35 * Math.Sin(4.0 * Math.PI * chord[0] * t)) * 0.16;

            // Stereo Rhodes-like electric piano pad (slight L/R chorus detune)
            double padL = 0, padR = 0;
            double padEnv = 0.65 + 0.35 * Math.Sin(2.0 * Math.PI * 0.25 * t);
            for (int n = 1; n < chord.Length; n++)
            {
                double hz = chord[n];
                double toneL = Math.Sin(2.0 * Math.PI * (hz * 1.0015) * t) + 0.22 * Math.Sin(4.0 * Math.PI * hz * t) + 0.08 * Math.Sin(6.0 * Math.PI * hz * t);
                double toneR = Math.Sin(2.0 * Math.PI * (hz * 0.9985) * t) + 0.22 * Math.Sin(4.0 * Math.PI * hz * t) + 0.08 * Math.Sin(6.0 * Math.PI * hz * t);
                padL += toneL;
                padR += toneR;
            }
            padL *= 0.055 * padEnv;
            padR *= 0.055 * padEnv;

            // Crisp hi-hat shimmer on 8th notes (tests 6kHz-16kHz sparkle!)
            double hatEnv = Math.Exp(-eighthFrac * 34.0);
            double noise = (rng.NextDouble() * 2.0 - 1.0) * hatEnv * 0.11;
            double shimmer = Math.Sin(2.0 * Math.PI * 9600.0 * t) * hatEnv * 0.03;

            buf[f * 2] = (float)(kick + sub + padL + noise * 0.8 + shimmer);
            buf[f * 2 + 1] = (float)(kick + sub + padR + noise * 1.0 - shimmer);
            clock++;
        }
    }

    private void LiveRouterLoop()
    {
        WasapiInterop.IAudioClient? capClient = null;
        WasapiInterop.IAudioCaptureClient? capSvc = null;
        WasapiInterop.IAudioClient? renClient = null;
        WasapiInterop.IAudioRenderClient? renSvc = null;
        IntPtr fmtPtr = IntPtr.Zero;

        try
        {
            var enumerator = WasapiInterop.CreateEnumerator();

            WasapiInterop.IMMDevice capDev;
            if (!string.IsNullOrEmpty(_captureDeviceId))
                Marshal.ThrowExceptionForHR(enumerator.GetDevice(_captureDeviceId, out capDev));
            else
                Marshal.ThrowExceptionForHR(enumerator.GetDefaultAudioEndpoint(WasapiInterop.EDataFlow.eCapture, WasapiInterop.ERole.eMultimedia, out capDev));

            WasapiInterop.IMMDevice renDev;
            if (!string.IsNullOrEmpty(_renderDeviceId))
                Marshal.ThrowExceptionForHR(enumerator.GetDevice(_renderDeviceId, out renDev));
            else
                Marshal.ThrowExceptionForHR(enumerator.GetDefaultAudioEndpoint(WasapiInterop.EDataFlow.eRender, WasapiInterop.ERole.eMultimedia, out renDev));

            var iidClient = WasapiInterop.IID_IAudioClient;
            Marshal.ThrowExceptionForHR(capDev.Activate(ref iidClient, WasapiInterop.CLSCTX_ALL, IntPtr.Zero, out var capObj));
            capClient = (WasapiInterop.IAudioClient)capObj;
            Marshal.ThrowExceptionForHR(renDev.Activate(ref iidClient, WasapiInterop.CLSCTX_ALL, IntPtr.Zero, out var renObj));
            renClient = (WasapiInterop.IAudioClient)renObj;

            var wfx = WasapiInterop.CreateStereoFloatFormat(48000);
            fmtPtr = Marshal.AllocCoTaskMem(Marshal.SizeOf<WasapiInterop.WAVEFORMATEX>());
            Marshal.StructureToPtr(wfx, fmtPtr, false);

            uint flags = WasapiInterop.AUDCLNT_STREAMFLAGS_AUTOCONVERTPCM | WasapiInterop.AUDCLNT_STREAMFLAGS_SRC_DEFAULT_QUALITY;
            Marshal.ThrowExceptionForHR(capClient.Initialize(WasapiInterop.AudioClientShareMode.Shared, flags, 400_000, 0, fmtPtr, IntPtr.Zero));
            Marshal.ThrowExceptionForHR(renClient.Initialize(WasapiInterop.AudioClientShareMode.Shared, flags, 600_000, 0, fmtPtr, IntPtr.Zero));

            var iidCap = WasapiInterop.IID_IAudioCaptureClient;
            var iidRen = WasapiInterop.IID_IAudioRenderClient;
            Marshal.ThrowExceptionForHR(capClient.GetService(ref iidCap, out var capSvcObj));
            capSvc = (WasapiInterop.IAudioCaptureClient)capSvcObj;
            Marshal.ThrowExceptionForHR(renClient.GetService(ref iidRen, out var renSvcObj));
            renSvc = (WasapiInterop.IAudioRenderClient)renSvcObj;

            Marshal.ThrowExceptionForHR(renClient.GetBufferSize(out uint renBufFrames));
            _dsp.SetSampleRate(48000.0);
            _analyzer.SetSampleRate(48000.0);

            Marshal.ThrowExceptionForHR(capClient.Start());
            Marshal.ThrowExceptionForHR(renClient.Start());
            StatusText = $"Routing: {WasapiInterop.GetDeviceFriendlyName(capDev)} -> {WasapiInterop.GetDeviceFriendlyName(renDev)}";

            float[] buf = new float[16384];
            while (_running)
            {
                if (capSvc.GetNextPacketSize(out uint pkt) < 0) break;
                if (pkt == 0)
                {
                    Thread.Sleep(3);
                    continue;
                }

                while (pkt > 0 && _running)
                {
                    if (capSvc.GetBuffer(out IntPtr src, out uint frames, out uint bflags, out _, out _) < 0) break;
                    try
                    {
                        int samples = (int)frames * 2;
                        if (buf.Length < samples) buf = new float[samples * 2];

                        if ((bflags & WasapiInterop.AUDCLNT_BUFFERFLAGS_SILENT) != 0)
                            Array.Clear(buf, 0, samples);
                        else
                            Marshal.Copy(src, buf, 0, samples);

                        _dsp.ProcessBuffer(buf, samples);
                        _analyzer.PushStereoSamples(buf, samples);

                        renClient.GetCurrentPadding(out uint pad);
                        uint avail = renBufFrames - pad;
                        uint writeFrames = Math.Min(avail, frames);
                        if (writeFrames > 0)
                        {
                            if (renSvc.GetBuffer(writeFrames, out IntPtr dst) == 0)
                            {
                                Marshal.Copy(buf, 0, dst, (int)writeFrames * 2);
                                renSvc.ReleaseBuffer(writeFrames, 0);
                            }
                        }
                    }
                    finally
                    {
                        capSvc.ReleaseBuffer(frames);
                    }
                    if (capSvc.GetNextPacketSize(out pkt) < 0) break;
                }
            }
        }
        catch (Exception ex)
        {
            StatusText = $"Router Error: {ex.Message}";
        }
        finally
        {
            try { capClient?.Stop(); } catch { }
            try { renClient?.Stop(); } catch { }
            if (fmtPtr != IntPtr.Zero) Marshal.FreeCoTaskMem(fmtPtr);
            if (capSvc != null) Marshal.ReleaseComObject(capSvc);
            if (renSvc != null) Marshal.ReleaseComObject(renSvc);
            if (capClient != null) Marshal.ReleaseComObject(capClient);
            if (renClient != null) Marshal.ReleaseComObject(renClient);
        }
    }

    public void Dispose() => Stop();
}
