using System;
using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace StudioAmpEQ.Controls;

/// <summary>
/// Classic warm-amber backlit analog studio VU meter with needle physics & peak clip LED.
/// </summary>
public sealed class VuMeterControl : FrameworkElement
{
    public string ChannelLabel { get; set; } = "L";

    private double _displayVuDb = -20.0;
    private double _peakDb = -60.0;
    private bool _clip;
    private int _clipHoldFrames;

    public VuMeterControl()
    {
        MinWidth = 148;
        MinHeight = 84;
    }

    public void UpdateLevel(float rmsDb, float peakDb, bool clip)
    {
        // Map RMS (-48..0 dBFS) onto classic VU range (-20..+3 VU)
        double targetVu = Math.Clamp((rmsDb + 16.0), -20.0, 3.0);
        // Classic VU meter needle ballistics (~300ms integration)
        double coeff = targetVu > _displayVuDb ? 0.34 : 0.16;
        _displayVuDb += (targetVu - _displayVuDb) * coeff;
        _peakDb = peakDb;
        if (clip) _clipHoldFrames = 24;
        else if (_clipHoldFrames > 0) _clipHoldFrames--;
        _clip = _clipHoldFrames > 0;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        double w = ActualWidth;
        double h = ActualHeight;
        if (w < 40 || h < 40) return;

        // Recessed warm amber glass faceplate
        var bg = new RadialGradientBrush(
            Color.FromRgb(48, 36, 18),
            Color.FromRgb(18, 15, 11))
        {
            GradientOrigin = new Point(0.5, 0.25),
            RadiusX = 0.85,
            RadiusY = 0.85
        };
        var rect = new Rect(0, 0, w, h);
        dc.DrawRoundedRectangle(bg, new Pen(new SolidColorBrush(Color.FromRgb(58, 66, 86)), 1.3), rect, 6, 6);

        double cx = w * 0.5;
        double pivotY = h + 16;
        double arcR = Math.Min(w * 0.62, h * 0.92);

        const double minAngle = -44.0;
        const double zeroAngle = 22.0;
        const double maxAngle = 44.0;

        // Draw VU scale arc (normal amber + red overload zone)
        DrawArc(dc, cx, pivotY, arcR, minAngle, zeroAngle, new Pen(new SolidColorBrush(Color.FromRgb(217, 173, 92)), 2.0));
        DrawArc(dc, cx, pivotY, arcR, zeroAngle, maxAngle, new Pen(new SolidColorBrush(Color.FromRgb(239, 68, 68)), 3.0));

        // Ticks & labels
        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        (double db, string text)[] ticks =
        {
            (-20, "-20"), (-10, "-10"), (-5, "-5"), (-3, "-3"), (0, "0"), (3, "+3")
        };

        foreach (var (db, text) in ticks)
        {
            double ang = DbToAngle(db, minAngle, maxAngle);
            double rad = (ang - 90.0) * Math.PI / 180.0;
            bool red = db > 0;
            var tickColor = red ? Color.FromRgb(248, 113, 113) : Color.FromRgb(235, 200, 130);

            var p1 = new Point(cx + (arcR - 5) * Math.Cos(rad), pivotY + (arcR - 5) * Math.Sin(rad));
            var p2 = new Point(cx + (arcR + 4) * Math.Cos(rad), pivotY + (arcR + 4) * Math.Sin(rad));
            dc.DrawLine(new Pen(new SolidColorBrush(tickColor), 1.3), p1, p2);

            var ft = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                new Typeface("Consolas"), 8.5, new SolidColorBrush(tickColor), dpi);
            double lx = cx + (arcR + 11) * Math.Cos(rad) - ft.Width / 2.0;
            double ly = pivotY + (arcR + 11) * Math.Sin(rad) - ft.Height / 2.0;
            if (ly > 2 && lx > 2 && lx + ft.Width < w - 2)
                dc.DrawText(ft, new Point(lx, ly));
        }

        // "VU" & Channel watermark
        var vuFt = new FormattedText($"VU  {ChannelLabel}", CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal),
            10.5, new SolidColorBrush(Color.FromArgb(165, 245, 195, 110)), dpi);
        dc.DrawText(vuFt, new Point(cx - vuFt.Width / 2.0, h * 0.56));

        // Digital peak readout bottom-left
        string peakTxt = _peakDb <= -55 ? "-inf dB" : $"{_peakDb:0.0} dB";
        var pkFt = new FormattedText(peakTxt, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            new Typeface("Consolas"), 8.5, new SolidColorBrush(Color.FromArgb(185, 210, 195, 160)), dpi);
        dc.DrawText(pkFt, new Point(7, h - 14));

        // Clip LED top-right
        var ledCenter = new Point(w - 13, 12);
        var ledColor = _clip ? Color.FromRgb(239, 68, 68) : Color.FromRgb(52, 22, 22);
        if (_clip)
            dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(95, 239, 68, 68)), null, ledCenter, 7.5, 7.5);
        dc.DrawEllipse(new SolidColorBrush(ledColor), new Pen(new SolidColorBrush(Color.FromRgb(90, 45, 45)), 0.8), ledCenter, 3.8, 3.8);

        // Needle
        dc.PushClip(new RectangleGeometry(new Rect(2, 2, w - 4, h - 4), 5, 5));
        double needleAng = DbToAngle(_displayVuDb, minAngle, maxAngle);
        double nRad = (needleAng - 90.0) * Math.PI / 180.0;
        var tip = new Point(cx + (arcR + 3) * Math.Cos(nRad), pivotY + (arcR + 3) * Math.Sin(nRad));
        var pivot = new Point(cx, pivotY);

        // Subtle shadow + crisp needle
        dc.DrawLine(new Pen(new SolidColorBrush(Color.FromArgb(90, 0, 0, 0)), 3.0), new Point(pivot.X + 2, pivot.Y), new Point(tip.X + 2, tip.Y + 1));
        dc.DrawLine(new Pen(new SolidColorBrush(Color.FromRgb(251, 146, 60)), 1.8) { EndLineCap = PenLineCap.Round }, pivot, tip);
        dc.Pop();
    }

    private static double DbToAngle(double vuDb, double minA, double maxA)
    {
        double norm = Math.Clamp((vuDb + 20.0) / 23.0, 0.0, 1.0);
        // Non-linear VU ballistics expansion near 0 dB
        double curved = Math.Pow(norm, 1.35);
        return minA + curved * (maxA - minA);
    }

    private static void DrawArc(DrawingContext dc, double cx, double cy, double r, double startDeg, double endDeg, Pen pen)
    {
        double a1 = (startDeg - 90.0) * Math.PI / 180.0;
        double a2 = (endDeg - 90.0) * Math.PI / 180.0;
        var p1 = new Point(cx + r * Math.Cos(a1), cy + r * Math.Sin(a1));
        var p2 = new Point(cx + r * Math.Cos(a2), cy + r * Math.Sin(a2));
        var geom = new StreamGeometry();
        using (var ctx = geom.Open())
        {
            ctx.BeginFigure(p1, false, false);
            ctx.ArcTo(p2, new Size(r, r), 0, false, SweepDirection.Clockwise, true, false);
        }
        geom.Freeze();
        dc.DrawGeometry(null, pen, geom);
    }
}
