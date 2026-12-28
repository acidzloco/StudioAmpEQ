# StudioAmp PRO-10 — Windows Parametric Equalizer & Studio Amplifier

A native Windows (.NET 10 WPF) rackmount studio amplifier & 10-band parametric equalizer with real-time 64-bit DSP, live 64-band FFT spectrum analyzer, dual analog VU meters, 27 studio/genre/gaming presets, custom preset saving, and zero-latency system-wide Windows audio via Equalizer APO.

## Features
- **10-Band Parametric & Graphic Equalizer** (`31 Hz – 16 kHz` default ISO bands, fully sweepable `20 Hz – 20 kHz`)
  - Per-band **Filter Type** (`Peaking`, `Low Shelf`, `High Shelf`, `High Pass`, `Low Pass`), **Frequency**, **Gain (-15 to +15 dB)**, **Q-Factor (0.30 – 10.00)**, and **On/Off** toggle
  - Interactive logarithmic frequency response graph — drag control nodes directly, scroll wheel to adjust Q, double-click to flatten
- **Real-Time Visualizers**
  - **64-Band Live FFT Spectrum Analyzer** with peak-hold caps (WASAPI Loopback monitors all Windows audio)
  - **Dual Backlit Analog VU Meters (L / R)** with damped needle physics, digital Peak dBFS readout, and Clip LEDs
- **Studio Amp Analog Stage**
  - Machined rotary knobs: **Preamp**, **Bass**, **Treble**, **Tube Warmth (Class-A drive)**, and **Stereo Width (0%–180% M/S)**
  - **Auto-Headroom** (anti-clipping), **Soft-Knee Studio Limiter**, **EQ Active / Bypass**, and **A / B Snapshot Compare**
- **27 Built-in Studio, JBL, Gaming & Music Presets + Custom Preset Bank**
  - Includes *JBL Signature Studio Balance*, *GTA VI Remote (Bass Tame)*, *COD Tactical (Footsteps + Punch)*, *Warm Tube Amp (Class-A)*, *Rock & Metal*, *Hip-Hop & Rap (808)*, *R&B & Soul*, *Live Concert Hall*, *EDM*, *Acoustic & Jazz*, *Lo-Fi Vinyl*, and more
  - Save / Save As / Delete custom presets, Import/Export JSON, and Export Equalizer APO `.txt`
- **System-Wide Windows Audio + Built-in Audition & Live DSP Router**
  - Zero-latency system-wide EQ via **Equalizer APO** auto-hook (`studio_amp_eq.txt`)
  - Built-in **Live DSP Router** (route Virtual Audio Cable / Line-In -> 64-bit DSP -> Speakers)
  - Built-in **Studio Audition** (`Studio Groove`, `Pink Noise`, or local `.wav` files) to audition presets immediately
  - One-click **Windows Start Menu shortcut**, **Minimize to System Tray on Close (`X`)** with dark quick-preset tray menu, **Single-Instance window restore**, custom StudioAmp app logo, and **Auto-Start With Windows (`--minimized`)**

## Quick Start
1. Download `StudioAmpEQ.exe` from **Releases** (requires Windows 10/11 & [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/en-us/download/dotnet/10.0)).
2. Launch `StudioAmpEQ.exe`.
3. For system-wide Windows EQ (Spotify, YouTube, Games, Browser):
   - Click **`SYSTEM-WIDE SETUP`** (top-right)
   - Install **Equalizer APO** and select your playback device in its Device Selector/Configurator
   - Click **`Connect APO (Auto-Hook)`** — the LED turns green (`SYSTEM-WIDE APO ON`)!

## Build From Source
```powershell
dotnet build StudioAmpEQ.csproj -c Release
# Single-file publish:
dotnet publish StudioAmpEQ.csproj -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -p:DebugType=None -p:DebugSymbols=false -o release
```
