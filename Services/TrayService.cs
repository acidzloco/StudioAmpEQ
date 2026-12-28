using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows;
using StudioAmpEQ.Models;
using WinForms = System.Windows.Forms;

namespace StudioAmpEQ.Services;

/// <summary>
/// Manages the Windows System Tray (NotifyIcon) with quick preset switching, EQ bypass toggle,
/// auto-start toggle, restore on double-click, and clean exit.
/// </summary>
public sealed class TrayService : IDisposable
{
    private readonly WinForms.NotifyIcon _notifyIcon;
    private readonly WinForms.ContextMenuStrip _menu;
    private readonly WinForms.ToolStripMenuItem _eqToggleItem;
    private readonly WinForms.ToolStripMenuItem _presetsMenu;
    private readonly WinForms.ToolStripMenuItem _autoStartItem;
    private readonly Icon? _appIcon;

    private bool _balloonShownOnce;

    public event Action? RestoreRequested;
    public event Action? ExitRequested;
    public event Action? ToggleBypassRequested;
    public event Action<string>? PresetSelected;
    public event Action<bool>? AutoStartToggled;

    public TrayService()
    {
        _appIcon = LoadEmbeddedIcon();
        _menu = new WinForms.ContextMenuStrip
        {
            BackColor = Color.FromArgb(20, 24, 34),
            ForeColor = Color.FromArgb(241, 245, 249),
            ShowImageMargin = true,
            Renderer = new WinForms.ToolStripProfessionalRenderer(new DarkTrayColorTable())
        };

        var openItem = new WinForms.ToolStripMenuItem("Open StudioAmp PRO-10")
        {
            Font = new Font("Segoe UI", 9.5f, System.Drawing.FontStyle.Bold),
            ForeColor = Color.FromArgb(252, 211, 77)
        };
        openItem.Click += (_, _) => RestoreRequested?.Invoke();

        _eqToggleItem = new WinForms.ToolStripMenuItem("EQ Active")
        {
            Checked = true,
            ForeColor = Color.FromArgb(241, 245, 249)
        };
        _eqToggleItem.Click += (_, _) => ToggleBypassRequested?.Invoke();

        _presetsMenu = new WinForms.ToolStripMenuItem("Switch Preset")
        {
            ForeColor = Color.FromArgb(241, 245, 249)
        };

        _autoStartItem = new WinForms.ToolStripMenuItem("Auto-Start With Windows")
        {
            Checked = WindowsIntegration.IsAutoStartEnabled(),
            ForeColor = Color.FromArgb(241, 245, 249)
        };
        _autoStartItem.Click += (_, _) =>
        {
            bool next = !WindowsIntegration.IsAutoStartEnabled();
            AutoStartToggled?.Invoke(next);
            _autoStartItem.Checked = WindowsIntegration.IsAutoStartEnabled();
        };

        var exitItem = new WinForms.ToolStripMenuItem("Exit StudioAmp PRO-10")
        {
            ForeColor = Color.FromArgb(248, 113, 113)
        };
        exitItem.Click += (_, _) => ExitRequested?.Invoke();

        _menu.Items.Add(openItem);
        _menu.Items.Add(new WinForms.ToolStripSeparator());
        _menu.Items.Add(_eqToggleItem);
        _menu.Items.Add(_presetsMenu);
        _menu.Items.Add(new WinForms.ToolStripSeparator());
        _menu.Items.Add(_autoStartItem);
        _menu.Items.Add(new WinForms.ToolStripSeparator());
        _menu.Items.Add(exitItem);

        _notifyIcon = new WinForms.NotifyIcon
        {
            Icon = _appIcon ?? SystemIcons.Application,
            Text = "StudioAmp PRO-10 — Equalizer & Studio Amp",
            ContextMenuStrip = _menu,
            Visible = true
        };
        _notifyIcon.DoubleClick += (_, _) => RestoreRequested?.Invoke();
    }

    public void UpdateState(IEnumerable<AmpPreset> presets, string activePresetName, bool bypass)
    {
        _eqToggleItem.Checked = !bypass;
        _eqToggleItem.Text = bypass ? "EQ Bypassed (Click to Enable)" : "EQ Active";
        _autoStartItem.Checked = WindowsIntegration.IsAutoStartEnabled();

        string tip = $"StudioAmp PRO-10 | {(bypass ? "BYPASS" : activePresetName)}";
        _notifyIcon.Text = tip.Length > 63 ? tip[..63] : tip;

        _presetsMenu.DropDownItems.Clear();
        foreach (var p in presets)
        {
            string label = p.IsFactory ? $"[{p.Category}] {p.Name}" : $"★ {p.Name}";
            var item = new WinForms.ToolStripMenuItem(label)
            {
                Checked = string.Equals(p.Name, activePresetName, StringComparison.OrdinalIgnoreCase),
                BackColor = Color.FromArgb(20, 24, 34),
                ForeColor = string.Equals(p.Name, activePresetName, StringComparison.OrdinalIgnoreCase)
                    ? Color.FromArgb(252, 211, 77)
                    : Color.FromArgb(226, 232, 240)
            };
            string nameCopy = p.Name;
            item.Click += (_, _) => PresetSelected?.Invoke(nameCopy);
            _presetsMenu.DropDownItems.Add(item);
        }
    }

    public void ShowMinimizedTipOnce()
    {
        if (_balloonShownOnce) return;
        _balloonShownOnce = true;
        _notifyIcon.ShowBalloonTip(
            2600,
            "StudioAmp PRO-10",
            "Running in System Tray. Double-click to open or right-click to switch presets / exit.",
            WinForms.ToolTipIcon.Info);
    }

    private static Icon? LoadEmbeddedIcon()
    {
        try
        {
            var info = Application.GetResourceStream(new Uri("pack://application:,,,/Assets/studioamp.ico"));
            if (info?.Stream != null)
            {
                using var s = info.Stream;
                return new Icon(s);
            }
        }
        catch { }
        return null;
    }

    public void Dispose()
    {
        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
        _menu.Dispose();
        _appIcon?.Dispose();
    }

    private sealed class DarkTrayColorTable : WinForms.ProfessionalColorTable
    {
        public override Color MenuItemSelected => Color.FromArgb(42, 51, 74);
        public override Color MenuItemBorder => Color.FromArgb(245, 158, 11);
        public override Color MenuBorder => Color.FromArgb(52, 61, 84);
        public override Color ToolStripDropDownBackground => Color.FromArgb(20, 24, 34);
        public override Color ImageMarginGradientBegin => Color.FromArgb(16, 20, 29);
        public override Color ImageMarginGradientMiddle => Color.FromArgb(16, 20, 29);
        public override Color ImageMarginGradientEnd => Color.FromArgb(16, 20, 29);
        public override Color SeparatorDark => Color.FromArgb(46, 54, 74);
        public override Color SeparatorLight => Color.FromArgb(46, 54, 74);
        public override Color CheckBackground => Color.FromArgb(18, 56, 43);
        public override Color CheckSelectedBackground => Color.FromArgb(22, 78, 59);
    }
}
