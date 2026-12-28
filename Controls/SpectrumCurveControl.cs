using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using StudioAmpEQ.Dsp;
using StudioAmpEQ.Models;

namespace StudioAmpEQ.Controls;

/// <summary>
/// Interactive Parametric Frequency Response Graph + Live 64-Band FFT Spectrum Analyzer.
/// Supports dragging any of the 10 EQ nodes (Freq/Gain), MouseWheel for Q-factor, and Double-Click to flatten gain.
/// </summary>
public sealed class SpectrumCurveControl : FrameworkElement
{
    private const double MinFreq = 20.0;
    private const double MaxFreq = 20000.0;
    private const double MinDb = -15.0;
    private const double MaxDb = 15.0;
    private const double PadLeft = 36.0;
    private const double PadRight = 14.0;
    private const double PadTop = 14.0;
    private const double PadBottom = 24.0;

    private StudioDspEngine? _dsp;
    private List<EqBandSettings>? _bands;
    private readonly float[] _specBands = new float[FftAnalyzer.BandCount];
    private readonly float[] _specPeaks = new float[FftAnalyzer.BandCount];

    private int _selectedBand = 0;
    private int _draggingBand = -1;
    private int _hoveredBand = -1;
    private bool _bypass = false;

    public event EventHandler<int>? BandSelected;
    public event EventHandler<int>? BandModified;

    public int SelectedBandIndex
    {
        get => _selectedBand;
        set { _selectedBand = Math.Clamp(value, 0, 9); InvalidateVisual(); }
    }

    public SpectrumCurveControl()
    {
        MinHeight = 195;
        ClipToBounds = true;
        Cursor = Cursors.Cross;
        ToolTip = "Drag EQ nodes (Left/Right = Freq, Up/Down = Gain) • Scroll on node = Q Bandwidth • Double-click node = Reset 0 dB";
    }

    public void Bind(StudioDspEngine dsp, List<EqBandSettings> bands, bool bypass)
    {
        _dsp = dsp;
        _bands = bands;
        _bypass = bypass;
        InvalidateVisual();
    }

    public void UpdateSpectrum(float[] bands, float[] peaks)
    {
        Array.Copy(bands, _specBands, Math.Min(bands.Length, _specBands.Length));
        Array.Copy(peaks, _specPeaks, Math.Min(peaks.Length, _specPeaks.Length));
        InvalidateVisual();
    }

    private Rect PlotRect => new(PadLeft, PadTop, Math.Max(10, ActualWidth - PadLeft - PadRight), Math.Max(10, ActualHeight - PadTop - PadBottom));

    private double FreqToX(double hz, Rect r)
    {
        double logNorm = Math.Log10(Math.Clamp(hz, MinFreq, MaxFreq) / MinFreq) / Math.Log10(MaxFreq / MinFreq);
        return r.Left + logNorm * r.Width;
    }

    private double XToFreq(double x, Rect r)
    {
        double norm = Math.Clamp((x - r.Left) / Math.Max(1.0, r.Width), 0.0, 1.0);
        return MinFreq * Math.Pow(MaxFreq / MinFreq, norm);
    }

    private double DbToY(double db, Rect r)
    {
        double norm = (Math.Clamp(db, MinDb, MaxDb) - MinDb) / (MaxDb - MinDb);
        return r.Bottom - norm * r.Height;
    }

    private double YToDb(double y, Rect r)
    {
        double norm = Math.Clamp((r.Bottom - y) / Math.Max(1.0, r.Height), 0.0, 1.0);
        return MinDb + norm * (MaxDb - MinDb);
    }

    private int HitTestBand(Point pt)
    {
        if (_bands == null) return -1;
        var r = PlotRect;
        int best = -1;
        double bestDist = 16.0;
        for (int i = 0; i < _bands.Count; i++)
        {
            var b = _bands[i];
            double bx = FreqToX(b.Frequency, r);
            double by = DbToY(b.GainDb, r);
            double dx = pt.X - bx;
            double dy = pt.Y - by;
            double dist = Math.Sqrt(dx * dx + dy * dy);
            if (dist < bestDist)
            {
                bestDist = dist;
                best = i;
            }
        }
        return best;
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        if (_bands == null) return;
        var pt = e.GetPosition(this);
        int hit = HitTestBand(pt);
        if (hit >= 0)
        {
            _selectedBand = hit;
            BandSelected?.Invoke(this, hit);

            if (e.ClickCount == 2)
            {
                _bands[hit].GainDb = 0.0;
                BandModified?.Invoke(this, hit);
                InvalidateVisual();
                e.Handled = true;
                return;
            }

            _draggingBand = hit;
            CaptureMouse();
            InvalidateVisual();
            e.Handled = true;
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_bands == null) return;
        var pt = e.GetPosition(this);
        var r = PlotRect;

        if (_draggingBand >= 0 && _draggingBand < _bands.Count)
        {
            var b = _bands[_draggingBand];
            b.Frequency = Math.Round(Math.Clamp(XToFreq(pt.X, r), 20.0, 20000.0), 0);
            b.GainDb = Math.Round(Math.Clamp(YToDb(pt.Y, r), MinDb, MaxDb), 1);
            BandModified?.Invoke(this, _draggingBand);
            InvalidateVisual();
            return;
        }

        int hover = HitTestBand(pt);
        if (hover != _hoveredBand)
        {
            _hoveredBand = hover;
            Cursor = hover >= 0 ? Cursors.SizeAll : Cursors.Cross;
            InvalidateVisual();
        }
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (_draggingBand >= 0)
        {
            _draggingBand = -1;
            ReleaseMouseCapture();
        }
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        base.OnMouseWheel(e);
        if (_bands == null) return;
        int target = _hoveredBand >= 0 ? _hoveredBand : _selectedBand;
        if (target >= 0 && target < _bands.Count)
        {
            var b = _bands[target];
            double delta = Math.Sign(e.Delta) * (b.Q < 2.0 ? 0.12 : 0.35);
            b.Q = Math.Round(Math.Clamp(b.Q + delta, 0.3, 10.0), 2);
            BandSelected?.Invoke(this, target);
            BandModified?.Invoke(this, target);
            InvalidateVisual();
            e.Handled = true;
        }
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        double w = ActualWidth;
        double h = ActualHeight;
        if (w < 60 || h < 60) return;

        var r = PlotRect;
        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;

        // Recessed studio LCD screen background
        var screenBg = new LinearGradientBrush(
            Color.FromRgb(10, 14, 21),
            Color.FromRgb(15, 20, 30), 90);
        dc.DrawRoundedRectangle(screenBg, new Pen(new SolidColorBrush(Color.FromRgb(42, 50, 70)), 1.2), new Rect(0, 0, w, h), 6, 6);

        // Grid lines (Frequency)
        var gridPen = new Pen(new SolidColorBrush(Color.FromArgb(45, 148, 163, 184)), 1.0);
        var zeroPen = new Pen(new SolidColorBrush(Color.FromArgb(110, 148, 163, 184)), 1.2);
        double[] freqGrid = { 20, 31, 62, 125, 250, 500, 1000, 2000, 4000, 8000, 16000, 20000 };

        foreach (double f in freqGrid)
        {
            double x = FreqToX(f, r);
            dc.DrawLine(gridPen, new Point(x, r.Top), new Point(x, r.Bottom));

            if (f is 31 or 62 or 125 or 250 or 500 or 1000 or 2000 or 4000 or 8000 or 16000)
            {
                var ft = new FormattedText(AmpPreset.FormatFreq(f), CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                    new Typeface("Consolas"), 9.5, new SolidColorBrush(Color.FromRgb(120, 134, 158)), dpi);
                dc.DrawText(ft, new Point(x - ft.Width / 2.0, r.Bottom + 5));
            }
        }

        // Grid lines (dB)
        double[] dbGrid = { 12, 6, 0, -6, -12 };
        foreach (double db in dbGrid)
        {
            double y = DbToY(db, r);
            dc.DrawLine(db == 0 ? zeroPen : gridPen, new Point(r.Left, y), new Point(r.Right, y));
            string txt = db > 0 ? $"+{db:0}" : $"{db:0}";
            var ft = new FormattedText(txt, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                new Typeface("Consolas"), 9.0, new SolidColorBrush(Color.FromRgb(120, 134, 158)), dpi);
            dc.DrawText(ft, new Point(r.Left - ft.Width - 6, y - ft.Height / 2.0));
        }

        // Clip inside plot area for spectrum & curve
        dc.PushClip(new RectangleGeometry(r));

        // 1. Live 64-band FFT Spectrum Bars
        double barStep = r.Width / FftAnalyzer.BandCount;
        double barW = Math.Max(2.0, barStep - 1.5);
        var barBrush = new LinearGradientBrush(
            Color.FromArgb(165, 245, 158, 11),
            Color.FromArgb(40, 16, 185, 129), 90);
        var peakBrush = new SolidColorBrush(Color.FromArgb(180, 251, 191, 36));

        for (int i = 0; i < FftAnalyzer.BandCount; i++)
        {
            float val = _specBands[i];
            float pk = _specPeaks[i];
            double x = r.Left + i * barStep + 0.5;
            if (val > 0.005f)
            {
                double bh = val * r.Height * 0.92;
                dc.DrawRectangle(barBrush, null, new Rect(x, r.Bottom - bh, barW, bh));
            }
            if (pk > 0.01f)
            {
                double py = r.Bottom - pk * r.Height * 0.92;
                dc.DrawRectangle(peakBrush, null, new Rect(x, py - 1.5, barW, 1.8));
            }
        }

        // 2. Selected Band Individual Response Bell (subtle amber highlight)
        if (_dsp != null && !_bypass && _bands != null && _selectedBand >= 0 && _selectedBand < _bands.Count)
        {
            const int steps = 160;
            var bandGeom = new StreamGeometry();
            using (var ctx = bandGeom.Open())
            {
                double y0 = DbToY(0, r);
                ctx.BeginFigure(new Point(r.Left, y0), true, true);
                for (int i = 0; i <= steps; i++)
                {
                    double norm = (double)i / steps;
                    double f = MinFreq * Math.Pow(MaxFreq / MinFreq, norm);
                    double db = _dsp.GetSingleBandResponseDb(_selectedBand, f);
                    ctx.LineTo(new Point(r.Left + norm * r.Width, DbToY(db, r)), true, false);
                }
                ctx.LineTo(new Point(r.Right, y0), true, false);
            }
            bandGeom.Freeze();
            dc.DrawGeometry(new SolidColorBrush(Color.FromArgb(35, 245, 158, 11)),
                new Pen(new SolidColorBrush(Color.FromArgb(130, 245, 158, 11)), 1.2) { DashStyle = DashStyles.Dash }, bandGeom);
        }

        // 3. Composite Parametric EQ Frequency Response Curve
        if (_dsp != null)
        {
            const int steps = 220;
            var lineGeom = new StreamGeometry();
            var fillGeom = new StreamGeometry();
            double zeroY = DbToY(0, r);

            using (var lctx = lineGeom.Open())
            using (var fctx = fillGeom.Open())
            {
                fctx.BeginFigure(new Point(r.Left, zeroY), true, true);
                for (int i = 0; i <= steps; i++)
                {
                    double norm = (double)i / steps;
                    double f = MinFreq * Math.Pow(MaxFreq / MinFreq, norm);
                    double db = _dsp.GetTotalResponseDb(f, includePreamp: false);
                    var pt = new Point(r.Left + norm * r.Width, DbToY(db, r));
                    if (i == 0) lctx.BeginFigure(pt, false, false);
                    else lctx.LineTo(pt, true, false);
                    fctx.LineTo(pt, true, false);
                }
                fctx.LineTo(new Point(r.Right, zeroY), true, false);
            }
            lineGeom.Freeze();
            fillGeom.Freeze();

            var curveColor = _bypass ? Color.FromRgb(100, 116, 139) : Color.FromRgb(56, 189, 248);
            dc.DrawGeometry(new SolidColorBrush(Color.FromArgb(38, curveColor.R, curveColor.G, curveColor.B)), null, fillGeom);
            dc.DrawGeometry(null, new Pen(new SolidColorBrush(Color.FromArgb(75, curveColor.R, curveColor.G, curveColor.B)), 6.0), lineGeom);
            dc.DrawGeometry(null, new Pen(new SolidColorBrush(curveColor), 2.3), lineGeom);
        }

        dc.Pop();

        // 4. Draggable 10-Band Control Nodes
        if (_bands != null)
        {
            for (int i = 0; i < _bands.Count; i++)
            {
                var b = _bands[i];
                double x = FreqToX(b.Frequency, r);
                double y = DbToY(b.GainDb, r);
                bool sel = i == _selectedBand;
                bool hov = i == _hoveredBand || i == _draggingBand;

                Color nodeColor = !b.Enabled || _bypass
                    ? Color.FromRgb(100, 116, 139)
                    : sel ? Color.FromRgb(245, 158, 11) : Color.FromRgb(56, 189, 248);

                double radius = sel || hov ? 8.5 : 6.5;
                if (sel || hov)
                    dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(75, nodeColor.R, nodeColor.G, nodeColor.B)), null, new Point(x, y), radius + 5, radius + 5);

                dc.DrawEllipse(new SolidColorBrush(Color.FromRgb(15, 20, 30)), new Pen(new SolidColorBrush(nodeColor), 2.2), new Point(x, y), radius, radius);

                var numFt = new FormattedText((i + 1).ToString(), CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                    new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal),
                    8.5, new SolidColorBrush(Color.FromRgb(241, 245, 249)), dpi);
                dc.DrawText(numFt, new Point(x - numFt.Width / 2.0, y - numFt.Height / 2.0));
            }
        }

        // Top-right badge showing active band readout
        if (_bands != null && _selectedBand >= 0 && _selectedBand < _bands.Count)
        {
            var sb = _bands[_selectedBand];
            string info = $"BAND {_selectedBand + 1} ({sb.Label})  •  {sb.Frequency:0} Hz  •  {(sb.GainDb >= 0 ? "+" : "")}{sb.GainDb:0.0} dB  •  Q {sb.Q:0.00}";
            var infoFt = new FormattedText(info, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                new Typeface("Consolas"), 10.0, new SolidColorBrush(Color.FromRgb(252, 211, 77)), dpi);
            dc.DrawText(infoFt, new Point(r.Right - infoFt.Width - 6, r.Top + 4));
        }
    }
}
