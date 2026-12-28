using System;
using System.IO;
using Microsoft.Win32;

namespace StudioAmpEQ.Services;

/// <summary>
/// Manages Windows Start Menu shortcut, Desktop shortcut, and Run-at-Windows-Startup registry entry (HKCU).
/// </summary>
public static class WindowsIntegration
{
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string AppRegName = "StudioAmpPRO10";

    public static string ExePath => Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "StudioAmpEQ.exe");

    public static string StartMenuShortcutPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.Programs),
        "StudioAmp PRO-10.lnk");

    public static string DesktopShortcutPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
        "StudioAmp PRO-10.lnk");

    public static bool IsStartMenuShortcutInstalled => File.Exists(StartMenuShortcutPath);

    public static bool IsAutoStartEnabled()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: false);
            var val = key?.GetValue(AppRegName) as string;
            return !string.IsNullOrWhiteSpace(val);
        }
        catch
        {
            return false;
        }
    }

    public static bool SetAutoStart(bool enabled, out string message)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true)
                            ?? Registry.CurrentUser.CreateSubKey(RunKeyPath);
            if (enabled)
            {
                key.SetValue(AppRegName, $"\"{ExePath}\" --minimized");
                message = "Auto-Start ON: StudioAmp PRO-10 akan jalan automatik bila Windows start.";
            }
            else
            {
                key.DeleteValue(AppRegName, throwOnMissingValue: false);
                message = "Auto-Start OFF: StudioAmp PRO-10 tidak lagi auto-run masa startup.";
            }
            return true;
        }
        catch (Exception ex)
        {
            message = $"Gagal ubah Auto-Start: {ex.Message}";
            return false;
        }
    }

    public static bool CreateStartMenuShortcut(out string message) =>
        CreateShortcut(StartMenuShortcutPath, "StudioAmp PRO-10 Parametric Equalizer & Studio Amp", out message);

    public static bool CreateDesktopShortcut(out string message) =>
        CreateShortcut(DesktopShortcutPath, "StudioAmp PRO-10 Parametric Equalizer & Studio Amp", out message);

    private static bool CreateShortcut(string shortcutPath, string description, out string message)
    {
        try
        {
            var shellType = Type.GetTypeFromProgID("WScript.Shell")
                ?? throw new InvalidOperationException("WScript.Shell COM object unavailable.");
            dynamic shell = Activator.CreateInstance(shellType)!;
            dynamic shortcut = shell.CreateShortcut(shortcutPath);
            shortcut.TargetPath = ExePath;
            shortcut.WorkingDirectory = AppContext.BaseDirectory;
            shortcut.Description = description;
            shortcut.Save();
            message = $"Shortcut berjaya ditambah: {shortcutPath}";
            return true;
        }
        catch (Exception ex)
        {
            message = $"Gagal buat shortcut: {ex.Message}";
            return false;
        }
    }
}
