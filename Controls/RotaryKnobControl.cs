using System;
using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace StudioAmpEQ.Controls;

/// <summary>
/// Studio hardware rotary amplifier knob with glowing LED arc, vertical drag, scroll wheel, and double-click reset.
/// </summary>
public sealed class RotaryKnobControl : FrameworkElement
{
    public static readonly DependencyProperty ValueProperty =
        DependencyProperty.Register(nameof(Value), typeof(double), typeof(RotaryKnobControl),
            new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender | FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, OnValueChanged));

    public static readonly DependencyProperty MinimumProperty =
        DependencyProperty.Register(nameof(Minimum), typeof(double), typeof(RotaryKnobControl),
            new FrameworkPropertyMetadata(-12.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty MaximumProperty =
        DependencyProperty.Register(nameof(Maximum), typeof(double), typeof(RotaryKnobControl),
            new FrameworkPropertyMetadata(12.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty DefaultValueProperty =
        DependencyProperty.Register(nameof(DefaultValue), typeof(double), typeof(RotaryKnobControl),
            new FrameworkPropertyMetadata(0.0));

    public static readonly DependencyProperty LabelProperty =
        DependencyProperty.Register(nameof(Label), typeof(string), typeof(RotaryKnobControl),
            new FrameworkPropertyMetadata("GAIN", FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty UnitSuffixProperty =
        DependencyProperty.Register(nameof(UnitSuffix), typeof(string), typeof(RotaryKnobControl),
            new FrameworkPropertyMetadata(" dB", FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty AccentColorProperty =
        DependencyProperty.Register(nameof(AccentColor), typeof(Color), typeof(RotaryKnobControl),
            new FrameworkPropertyMetadata(Color.FromRgb(245, 158, 11), FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty IsBipolarProperty =
        DependencyProperty.Register(nameof(IsBipolar), typeof(bool), typeof(RotaryKnobControl),
            new FrameworkPropertyMetadata(true, FrameworkPropertyMetadataOptions.AffectsRender));

    public event EventHandler<double>? ValueChanged;

    public double Value { get => (double)GetValue(ValueProperty); set => SetValue(ValueProperty, Math.Clamp(value, Minimum, Maximum)); }
    public double Minimum { get => (double)GetValue(MinimumProperty); set => SetValue(MinimumProperty, value); }
    public double Maximum { get => (double)GetValue(MaximumProperty); set => SetValue(MaximumProperty, value); }
    public double DefaultValue { get => (double)GetValue(DefaultValueProperty); set => SetValue(DefaultValueProperty, value); }
    public string Label { get => (string)GetValue(LabelProperty); set => SetValue(LabelProperty, value); }
    public string UnitSuffix { get => (string)GetValue(UnitSuffixProperty); set => SetValue(UnitSuffixProperty, value); }
    public Color AccentColor { get => (Color)GetValue(AccentColorProperty); set => SetValue(AccentColorProperty, value); }
    public bool IsBipolar { get => (bool)GetValue(IsBipolarProperty); set => SetValue(IsBipolarProperty, value); }

    private bool _dragging;
    private double _dragStartY;
    private double _dragStartValue;

    public RotaryKnobControl()
    {
        Width = 78;
        Height = 96;
        Cursor = Cursors.Hand;
        ToolTip = "Drag up/down or scroll to adjust. Double-click to reset.";
    }

    private static void OnValueChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is RotaryKnobControl ctrl)
            ctrl.ValueChanged?.Invoke(ctrl, (double)e.NewValue);
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        if (e.ClickCount == 2)
        {
            Value = DefaultValue;
            e.Handled = true;
            return;
        }
        _dragging = true;
        _dragStartY = e.GetPosition(this).Y;
        _dragStartValue = Value;
        CaptureMouse();
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (!_dragging) return;
        double dy = _dragStartY - e.GetPosition(this).Y;
        double range = Maximum - Minimum;
        double sensitivity = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? 450.0 : 150.0;
        double next = Math.Clamp(_dragStartValue + (dy / sensitivity) * range, Minimum, Maximum);
        Value = Math.Round(next, 1);
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (_dragging)
        {
            _dragging = false;
            ReleaseMouseCapture();
        }
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        base.OnMouseWheel(e);
        double step = (Maximum - Minimum) / (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? 120.0 : 40.0);
        double next = Math.Clamp(Value + Math.Sign(e.Delta) * step, Minimum, Maximum);
        Value = Math.Round(next, 1);
        e.Handled = true;
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        double w = ActualWidth;
        double cx = w / 2.0;
        double cy = 38.0;
        double outerR = 26.0;
        double knobR = 20.0;

        // Angle sweep: -135 deg to +135 deg (0 deg = straight up)
        const double minAngle = -135.0;
        const double maxAngle = 135.0;
        double norm = (Value - Minimum) / Math.Max(1e-6, Maximum - Minimum);
        double valAngle = minAngle + norm * (maxAngle - minAngle);

        // Background track arc
        DrawArc(dc, cx, cy, outerR, minAngle, maxAngle, new Pen(new SolidColorBrush(Color.FromRgb(35, 42, 58)), 3.2)
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round
        });

        // Active glowing LED arc
        double startA = IsBipolar ? minAngle + ((DefaultValue - Minimum) / Math.Max(1e-6, Maximum - Minimum)) * (maxAngle - minAngle) : minAngle;
        if (Math.Abs(valAngle - startA) > 1.0)
        {
            var glowPen = new Pen(new SolidColorBrush(Color.FromArgb(80, AccentColor.R, AccentColor.G, AccentColor.B)), 6.0)
            {
                StartLineCap = PenLineCap.Round,
                EndLineCap = PenLineCap.Round
            };
            var activePen = new Pen(new SolidColorBrush(AccentColor), 3.2)
            {
                StartLineCap = PenLineCap.Round,
                EndLineCap = PenLineCap.Round
            };
            DrawArc(dc, cx, cy, outerR, Math.Min(startA, valAngle), Math.Max(startA, valAngle), glowPen);
            DrawArc(dc, cx, cy, outerR, Math.Min(startA, valAngle), Math.Max(startA, valAngle), activePen);
        }

        // Machined metal knob body
        var bodyBrush = new RadialGradientBrush(
            Color.FromRgb(68, 76, 94),
            Color.FromRgb(20, 24, 33))
        {
            GradientOrigin = new Point(0.35, 0.30)
        };
        dc.DrawEllipse(bodyBrush, new Pen(new SolidColorBrush(Color.FromRgb(82, 92, 114)), 1.2), new Point(cx, cy), knobR, knobR);

        // Inner bevel cap
        var capBrush = new LinearGradientBrush(
            Color.FromRgb(42, 48, 62),
            Color.FromRgb(16, 19, 27), 90);
        dc.DrawEllipse(capBrush, new Pen(new SolidColorBrush(Color.FromRgb(14, 17, 24)), 1.0), new Point(cx, cy), knobR - 4.5, knobR - 4.5);

        // Indicator pointer line
        double rad = (valAngle - 90.0) * Math.PI / 180.0;
        var p1 = new Point(cx + Math.Cos(rad) * 5.0, cy + Math.Sin(rad) * 5.0);
        var p2 = new Point(cx + Math.Cos(rad) * (knobR - 2.5), cy + Math.Sin(rad) * (knobR - 2.5));
        dc.DrawLine(new Pen(new SolidColorBrush(AccentColor), 2.5) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, p1, p2);

        // Value readout
        string valText = IsBipolar && Value > 0.05
            ? $"+{Value:0.0}{UnitSuffix}"
            : $"{Value:0.0}{UnitSuffix}";
        if (UnitSuffix == "%") valText = $"{Value:0}%";

        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var valFt = new FormattedText(valText, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            new Typeface(new FontFamily("Consolas"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal),
            11.0, new SolidColorBrush(Color.FromRgb(226, 232, 240)), dpi);
        dc.DrawText(valFt, new Point(cx - valFt.Width / 2.0, 67));

        // Knob label
        var lblFt = new FormattedText(Label, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal),
            9.5, new SolidColorBrush(Color.FromRgb(148, 163, 184)), dpi);
        dc.DrawText(lblFt, new Point(cx - lblFt.Width / 2.0, 81));
    }

    private static void DrawArc(DrawingContext dc, double cx, double cy, double r, double startDeg, double endDeg, Pen pen)
    {
        double a1 = (startDeg - 90.0) * Math.PI / 180.0;
        double a2 = (endDeg - 90.0) * Math.PI / 180.0;
        var p1 = new Point(cx + r * Math.Cos(a1), cy + r * Math.Sin(a1));
        var p2 = new Point(cx + r * Math.Cos(a2), cy + r * Math.Sin(a2));
        bool isLarge = (endDeg - startDeg) > 180.0;

        var geom = new StreamGeometry();
        using (var ctx = geom.Open())
        {
            ctx.BeginFigure(p1, false, false);
            ctx.ArcTo(p2, new Size(r, r), 0, isLarge, SweepDirection.Clockwise, true, false);
        }
        geom.Freeze();
        dc.DrawGeometry(null, pen, geom);
    }
}
