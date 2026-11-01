//
//  EdgeGlow.cs
//  BarBuddy (Windows)
//

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using Microsoft.Win32;

namespace BarBuddy;

enum GlowMode
{
    Rainbow, // tam RGB halka
    Solid,   // seçili tek renk
}

// LED efektleri. Renk moduyla birleşiyor: kayan efektlerde RGB dönen
// gökkuşağı, sabit renk ise kuyruklu iki ışık süzmesi; duran efektlerde
// halkanın tamamı yanıyor.
enum GlowEffect
{
    Flow,    // kayma: ışık kenar boyunca akıyor
    Breathe, // nefes: tüm halka yavaşça sönüp parlıyor
    Still,   // statik: sabit halka
}

static class GlowEffectExtensions
{
    public static string Title(this GlowEffect effect) => effect switch
    {
        GlowEffect.Flow => "Kayma",
        GlowEffect.Breathe => "Nefes",
        _ => "Statik",
    };

    public static bool Moves(this GlowEffect effect) => effect == GlowEffect.Flow;
    public static bool Breathes(this GlowEffect effect) => effect == GlowEffect.Breathe;
}

// Menüdeki hazır renk kutucukları. Bunların dışındaki her renk paletten
// seçilmiş sayılıyor (palet kutucuğu seçili görünür).
static class GlowPalette
{
    public static readonly Color[] Presets =
    {
        Color.FromRgb(10, 115, 255), // mavi
        Color.FromRgb(255, 59, 48),  // kırmızı
        Color.FromRgb(51, 214, 74),  // yeşil
        Color.FromRgb(255, 214, 10), // sarı
    };

    public static bool IsSame(Color a, Color b) =>
        Math.Abs(a.R - b.R) <= 2 && Math.Abs(a.G - b.G) <= 2 && Math.Abs(a.B - b.B) <= 2;

    public static bool IsPreset(Color color) => Presets.Any(p => IsSame(p, color));

    // h, s, v: 0...1
    public static Color FromHsv(double h, double s, double v)
    {
        h = (h % 1 + 1) % 1 * 6;
        int i = (int)Math.Floor(h);
        double f = h - i, p = v * (1 - s), q = v * (1 - s * f), t = v * (1 - s * (1 - f));
        var (r, g, b) = i switch
        {
            0 => (v, t, p),
            1 => (q, v, p),
            2 => (p, v, t),
            3 => (p, q, v),
            4 => (t, p, v),
            _ => (v, p, q),
        };
        return Color.FromRgb((byte)Math.Round(r * 255), (byte)Math.Round(g * 255), (byte)Math.Round(b * 255));
    }

    public static (double h, double s, double v) ToHsv(Color c)
    {
        double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0;
        double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b)), d = max - min;
        double h = 0;
        if (d > 0)
        {
            if (max == r) h = (g - b) / d % 6;
            else if (max == g) h = (b - r) / d + 2;
            else h = (r - g) / d + 4;
            h = (h / 6 + 1) % 1;
        }
        return (h, max > 0 ? d / max : 0, max);
    }
}

// Ekran kenarı ışığı. Windows'ta conic gradient yok; renk, kenar boyunca
// saat yönünde ölçülen konumun (çevre parametresi s) fonksiyonu. Her kenar
// kendi LinearGradientBrush'ını kullanıyor (Repeat, mutlak koordinat);
// kayarken her karede sadece fırçaların başlangıç noktaları kaydırılıyor.
//
// Tam ekran şeffaf pencere her karede tüm ekranı yeniden çizdirdiği için
// pahalı: onun yerine dört ince şerit pencere var, her biri aynı sanal
// "tam ekran" çizimin kendi kenarına düşen kısmını gösteriyor.
sealed class EdgeGlowController
{
    private readonly AppState appState;
    private readonly List<GlowStrip> strips = new();
    private readonly LinearGradientBrush[] brushes = Enumerable.Range(0, 4).Select(_ => new LinearGradientBrush
    {
        MappingMode = BrushMappingMode.Absolute,
        SpreadMethod = GradientSpreadMethod.Repeat,
    }).ToArray();
    private readonly Stopwatch clock = new();
    private double lastTime;
    private double phase;     // 0...1, kaç tur döndüğü
    private double breathT;   // nefes animasyonunun zamanı (sn)
    private bool ticking;
    private double screenWidth, screenHeight;

    private double LineWidth => appState.GlowWidth;
    // Halo kalınlıkla büyüyor ama ince çizgide de görünür kalsın diye tabanı var.
    private double GlowRadius => 8 + LineWidth * 3.5;
    private double Period => 60 / Math.Max(appState.GlowSpeed, 1);

    public EdgeGlowController(AppState appState)
    {
        this.appState = appState;
        appState.PropertyChanged += OnStateChanged;
        // Çözünürlük / görev çubuğu değişince şeritler yeni ekrana otursun.
        SystemEvents.DisplaySettingsChanged += (_, _) =>
            Application.Current.Dispatcher.BeginInvoke(() => { if (appState.GlowEnabled) Rebuild(); });
        Update(rebuild: true);
    }

    private void OnStateChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(AppState.GlowEnabled):
            case nameof(AppState.GlowWidth):
                Update(rebuild: true);
                break;
            case nameof(AppState.GlowMode):
            case nameof(AppState.GlowColor):
            case nameof(AppState.GlowEffect):
            case nameof(AppState.GlowSpeed):
                Update(rebuild: false);
                break;
        }
    }

    private void Update(bool rebuild)
    {
        if (!appState.GlowEnabled)
        {
            foreach (var s in strips) s.Close();
            strips.Clear();
            SetTicking(false);
            return;
        }
        if (rebuild || strips.Count == 0) Rebuild();
        ApplyColors();
        if (!appState.GlowEffect.Breathes())
            foreach (var s in strips) s.Root.Opacity = 1;
        UpdateBrushPositions();
        SetTicking(appState.GlowEffect != GlowEffect.Still);
    }

    private void Rebuild()
    {
        foreach (var s in strips) s.Close();
        strips.Clear();

        screenWidth = SystemParameters.PrimaryScreenWidth;
        screenHeight = SystemParameters.PrimaryScreenHeight;
        double w = screenWidth, h = screenHeight, lw = LineWidth;
        double t = Math.Ceiling(lw + GlowRadius * 2);

        // Kenar çizgileri, sanal tam ekran koordinatlarında: üst, sağ, alt, sol.
        var edges = new[]
        {
            new Rect(0, 0, w, lw),
            new Rect(w - lw, 0, lw, h),
            new Rect(0, h - lw, w, lw),
            new Rect(0, 0, lw, h),
        };
        var stripRects = new[]
        {
            new Rect(0, 0, w, t),
            new Rect(w - t, t, t, Math.Max(0, h - 2 * t)),
            new Rect(0, h - t, w, t),
            new Rect(0, t, t, Math.Max(0, h - 2 * t)),
        };
        foreach (var rect in stripRects)
        {
            if (rect.Width <= 0 || rect.Height <= 0) continue;
            var strip = new GlowStrip(rect, edges, brushes, lw, GlowRadius);
            strip.Show();
            strips.Add(strip);
        }
    }

    private void ApplyColors()
    {
        GradientStopCollection stops;
        var color = appState.GlowColor;
        if (appState.GlowMode == GlowMode.Rainbow)
        {
            const int steps = 12;
            stops = new GradientStopCollection(Enumerable.Range(0, steps + 1)
                .Select(i => new GradientStop(GlowPalette.FromHsv((double)i / steps, 1, 1), (double)i / steps)));
        }
        else if (appState.GlowEffect.Moves())
        {
            // Halka boyunca karşılıklı iki "kuyruklu yıldız": kuyruk soluk tabandan
            // başlayıp başa doğru parlaklaşıyor, baştan sonra keskin kesiliyor.
            // Taban tamamen sıfır değil ki kenar hep hafifçe belli olsun.
            Color A(double a) => Color.FromArgb((byte)(a * 255), color.R, color.G, color.B);
            stops = new GradientStopCollection
            {
                new(A(0.12), 0), new(A(0.35), 0.3), new(A(1), 0.495),
                new(A(0.12), 0.5), new(A(0.35), 0.8), new(A(1), 0.995), new(A(0.12), 1),
            };
        }
        else
        {
            stops = new GradientStopCollection { new(color, 0), new(color, 1) };
        }
        foreach (var b in brushes) b.GradientStops = stops.Clone();
    }

    // Çevre parametresi: üst kenarda s = x, sağda s = W + y, altta
    // s = 2W + H - x, solda s = 2W + 2H - y. Renk = f(s/P - phase);
    // phase artınca desen saat yönünde akıyor.
    private void UpdateBrushPositions()
    {
        double w = screenWidth, h = screenHeight, p = 2 * (w + h), o = phase * p;
        brushes[0].StartPoint = new Point(o, 0);
        brushes[0].EndPoint = new Point(o + p, 0);
        brushes[1].StartPoint = new Point(0, o - w);
        brushes[1].EndPoint = new Point(0, o - w + p);
        brushes[2].StartPoint = new Point(2 * w + h - o, 0);
        brushes[2].EndPoint = new Point(2 * w + h - o - p, 0);
        brushes[3].StartPoint = new Point(0, p - o);
        brushes[3].EndPoint = new Point(0, -o);
    }

    private void SetTicking(bool on)
    {
        if (on == ticking) return;
        ticking = on;
        if (on)
        {
            clock.Restart();
            lastTime = 0;
            CompositionTarget.Rendering += OnFrame;
        }
        else
        {
            CompositionTarget.Rendering -= OnFrame;
        }
    }

    private void OnFrame(object? sender, EventArgs e)
    {
        double now = clock.Elapsed.TotalSeconds;
        double dt = Math.Min(now - lastTime, 1.0 / 15);
        lastTime = now;

        if (appState.GlowEffect.Moves())
        {
            // Hız değişince ışık zıplamasın: faz sürekli, sadece artış hızı değişiyor.
            phase = (phase + dt / Period) % 1;
            UpdateBrushPositions();
        }
        else if (appState.GlowEffect.Breathes())
        {
            // Bir nefes (sönüp parlama) = bir tur süresi.
            breathT = (breathT + dt) % Period;
            double k = 0.5 + 0.5 * Math.Cos(2 * Math.PI * breathT / Period);
            double opacity = 0.12 + 0.88 * k;
            foreach (var s in strips) s.Root.Opacity = opacity;
        }
    }
}

// Tek kenar şeridi: her zaman tıklama geçirgen, odak almayan, görev
// çubuğu düğmesi olmayan şeffaf pencere.
sealed class GlowStrip : Window
{
    public Canvas Root { get; }

    public GlowStrip(Rect stripRect, Rect[] edges, LinearGradientBrush[] brushes, double lineWidth, double glowRadius)
    {
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        ResizeMode = ResizeMode.NoResize;
        Left = stripRect.X;
        Top = stripRect.Y;
        Width = stripRect.Width;
        Height = stripRect.Height;

        // Sanal tam ekran çizim, şerit penceresine göre kaydırılmış.
        Root = new Canvas { RenderTransform = new TranslateTransform(-stripRect.X, -stripRect.Y), IsHitTestVisible = false };
        var halo = new Canvas { Effect = new BlurEffect { Radius = glowRadius * 1.6, KernelType = KernelType.Gaussian } };
        var sharp = new Canvas();

        // Sadece bu şeride (blur payı dahil) düşen parçalar: efekt alanı küçük kalsın.
        var area = stripRect;
        area.Inflate(glowRadius * 2, glowRadius * 2);
        for (int i = 0; i < edges.Length; i++)
        {
            var piece = Rect.Intersect(edges[i], area);
            if (piece.IsEmpty || piece.Width <= 0 || piece.Height <= 0) continue;
            var haloPiece = piece;
            // Halo daha kalın çizgiden: ince çizgide de yoğun görünsün.
            if (i % 2 == 0) haloPiece.Height = Math.Min(haloPiece.Height * 2.5, haloPiece.Height + 8);
            else haloPiece.Width = Math.Min(haloPiece.Width * 2.5, haloPiece.Width + 8);
            if (i == 1) haloPiece.X = piece.Right - haloPiece.Width;
            if (i == 2) haloPiece.Y = piece.Bottom - haloPiece.Height;
            halo.Children.Add(new Path { Data = new RectangleGeometry(haloPiece), Fill = brushes[i] });
            sharp.Children.Add(new Path { Data = new RectangleGeometry(piece), Fill = brushes[i] });
        }
        Root.Children.Add(halo);
        Root.Children.Add(sharp);
        Content = Root;

        SourceInitialized += (_, _) =>
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            Native.AddExStyle(hwnd, Native.WS_EX_TRANSPARENT | Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE);
        };
    }
}
