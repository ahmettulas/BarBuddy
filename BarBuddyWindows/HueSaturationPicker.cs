//
//  HueSaturationPicker.cs
//  BarBuddy (Windows)
//

using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;

namespace BarBuddy;

// Panelin içinde renk alanı: yatay = renk tonu, dikey = doygunluk (altta
// beyaza gidiyor). Parlaklık hep tam: koyu renk kenar ışığında görünmüyor.
sealed class HueSaturationPicker : Grid
{
    public event Action<Color>? ColorPicked;

    private readonly Canvas overlay = new() { ClipToBounds = false };
    private readonly Ellipse knob = new()
    {
        Width = 14,
        Height = 14,
        Stroke = Brushes.White,
        StrokeThickness = 2,
        Effect = new DropShadowEffect { BlurRadius = 3, ShadowDepth = 0, Opacity = 0.45 },
        IsHitTestVisible = false,
    };
    private Color color = Colors.White;

    public HueSaturationPicker()
    {
        Height = 80;
        Cursor = Cursors.Cross;
        var hueStops = new GradientStopCollection(Enumerable.Range(0, 13)
            .Select(i => new GradientStop(GlowPalette.FromHsv(i / 12.0, 1, 1), i / 12.0)));
        Children.Add(new Border
        {
            CornerRadius = new CornerRadius(8),
            Background = new LinearGradientBrush(hueStops, new Point(0, 0), new Point(1, 0)),
        });
        Children.Add(new Border
        {
            CornerRadius = new CornerRadius(8),
            Background = new LinearGradientBrush(Color.FromArgb(0, 255, 255, 255), Colors.White, 90),
            BorderBrush = new SolidColorBrush(Color.FromArgb(38, 128, 128, 128)),
            BorderThickness = new Thickness(0.5),
        });
        overlay.Children.Add(knob);
        Children.Add(overlay);

        MouseLeftButtonDown += (_, e) => { CaptureMouse(); Pick(e.GetPosition(this)); e.Handled = true; };
        MouseMove += (_, e) => { if (IsMouseCaptured) Pick(e.GetPosition(this)); };
        MouseLeftButtonUp += (_, _) => ReleaseMouseCapture();
        SizeChanged += (_, _) => PlaceKnob();
    }

    public Color Color
    {
        get => color;
        set
        {
            color = value;
            PlaceKnob();
        }
    }

    private void Pick(Point p)
    {
        // Uçlar kırpılıyor: ton 1 = 0'a, doygunluk 0 tonu kaybettiriyor;
        // ikisinde de gösterge yerinden zıplıyordu.
        double hue = Math.Clamp(p.X / Math.Max(ActualWidth, 1), 0, 0.999);
        double saturation = Math.Clamp(1 - p.Y / Math.Max(ActualHeight, 1), 0.03, 1);
        color = GlowPalette.FromHsv(hue, saturation, 1);
        PlaceKnob();
        ColorPicked?.Invoke(color);
    }

    private void PlaceKnob()
    {
        var (h, s, _) = GlowPalette.ToHsv(color);
        knob.Fill = new SolidColorBrush(color);
        Canvas.SetLeft(knob, h * ActualWidth - knob.Width / 2);
        Canvas.SetTop(knob, (1 - s) * ActualHeight - knob.Height / 2);
    }
}
