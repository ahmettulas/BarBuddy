//
//  CharacterWindow.cs
//  BarBuddy (Windows)
//

using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Media;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Microsoft.Win32;

namespace BarBuddy;

// Görev çubuğu (veya ekranın üstü) boyunca yürüyen karakter.
//
// macOS sürümündeki tam ekran overlay + hover polling yerine pencere sadece
// karakter boyunda ve her karede kendisi kayıyor: şeffaf tam ekran pencere
// Windows'ta her karede tüm ekranı yeniden çizdiriyor (pahalı), ayrıca
// tıklama geçirgenliğini elle aç/kapa yapmaya gerek kalmıyor — pencerenin
// dışındaki tıklamalar zaten alttaki uygulamaya gidiyor.
sealed class CharacterWindow : Window
{
    private const double BottomCharacterSize = 80;
    private const double TopCharacterSize = 80; // Windows'ta üstte menü çubuğu yok, alttakiyle aynı boy
    // Görev çubuğu otomatik gizliyse / yandaysa alt hizada kullanılan yükseklik.
    private const double FallbackTaskbarHeight = 48;

    private readonly AppState appState;
    private readonly Image image = new();
    private readonly ScaleTransform facing = new(1, 1);
    private readonly ScaleTransform bounce = new(1, 1);
    private readonly MediaPlayer audioPlayer = new();
    private readonly Stopwatch clock = new();
    private readonly DispatcherTimer topmostTimer;

    private double xPosition = 100;
    private double characterY;
    private bool facingRight = true;
    private bool isPressed;
    private double animationTime; // GIF karesi seçimi için, basılıyken durur
    private double lastTime;
    private int shownFrame = -1;
    private bool walking;
    private IntPtr hwnd;

    private double CharacterSize =>
        (appState.WalkBar == WalkBar.Top ? TopCharacterSize : BottomCharacterSize) * (appState.SelectedCustom?.File.Scale ?? 1);

    // GIF'ler kare olmayabilir: yükseklik sabit, genişlik en-boy oranından.
    private double CharacterWidth => CharacterSize * (appState.SelectedCustom?.AspectRatio ?? 1);

    public CharacterWindow(AppState appState)
    {
        this.appState = appState;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        ResizeMode = ResizeMode.NoResize;
        Title = "BarBuddy";

        var transforms = new TransformGroup();
        transforms.Children.Add(facing);
        transforms.Children.Add(bounce);
        image.RenderTransformOrigin = new Point(0.5, 0.5);
        image.RenderTransform = transforms;
        image.Stretch = Stretch.Uniform;
        // Neredeyse görünmez zemin: GIF'in şeffaf boşluklarına tıklayınca da
        // karaktere gitsin (alfa 0 piksel Windows'ta tıklamayı geçiriyor).
        Content = new Grid
        {
            Background = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0)),
            Children = { image },
            Cursor = Cursors.Hand,
        };

        // Basılı tutma süresince yürüme duruyor; bırakınca ses + zıplama.
        MouseLeftButtonDown += (_, e) =>
        {
            isPressed = true;
            CaptureMouse();
            e.Handled = true;
        };
        MouseLeftButtonUp += (_, e) =>
        {
            if (!isPressed) return;
            isPressed = false;
            ReleaseMouseCapture();
            PlaySound();
            Bounce();
            e.Handled = true;
        };

        SourceInitialized += (_, _) =>
        {
            hwnd = new WindowInteropHelper(this).Handle;
            // Alt+Tab'da görünmesin, tıklayınca odağı çalmasın.
            Native.AddExStyle(hwnd, Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE);
        };

        // Ses açılamazsa (bozuk dosya, Windows N sürümünde medya bileşeni yok) sistem sesi.
        audioPlayer.MediaFailed += (_, _) => SystemSounds.Asterisk.Play();

        topmostTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        topmostTimer.Tick += (_, _) => { if (hwnd != IntPtr.Zero) Native.BringToTopmost(hwnd); };

        appState.PropertyChanged += OnStateChanged;
        // Çözünürlük / görev çubuğu değişince hizayı yeniden hesapla.
        SystemEvents.DisplaySettingsChanged += (_, _) => Dispatcher.BeginInvoke(Reposition);
        SystemParameters.StaticPropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(SystemParameters.WorkArea)) Dispatcher.BeginInvoke(Reposition);
        };

        Reposition();
        SetActive(appState.CharacterEnabled);
    }

    private void OnStateChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(AppState.CharacterEnabled):
                if (!appState.CharacterEnabled) StopSound();
                SetActive(appState.CharacterEnabled);
                break;
            case nameof(AppState.SelectedId):
                // Önceki karakterin şarkısı yeni karakterde çalmaya devam etmesin.
                StopSound();
                animationTime = 0;
                Bounce();
                break;
            // GIF seçilince veya kareleri sonradan yüklenince genişlik
            // değişiyor; boyut ve kenar sınırlarını yeniden hesapla.
            case nameof(AppState.SelectedCustom):
            case nameof(AppState.WalkBar):
                Reposition();
                break;
        }
    }

    // Alt hiza: görev çubuğunun ortası (karakter ikonların üstünden geçiyor).
    // Üst hiza: ekranın üst kenarı (Windows'ta menü çubuğu yok).
    private double YPosition(WalkBar bar)
    {
        double screenHeight = SystemParameters.PrimaryScreenHeight;
        if (bar == WalkBar.Top)
            return Math.Max(CharacterSize / 2 + 2, 12);
        double taskbar = screenHeight - SystemParameters.WorkArea.Bottom;
        if (taskbar < 1) taskbar = FallbackTaskbarHeight;
        return screenHeight - taskbar / 2;
    }

    private void Reposition()
    {
        shownFrame = -1;
        Width = CharacterWidth;
        Height = CharacterSize;
        characterY = YPosition(appState.WalkBar);
        ClampX();
        MoveWindow();
        UpdateFrame();
    }

    private void ClampX()
    {
        double half = CharacterWidth / 2;
        xPosition = Math.Clamp(xPosition, half, Math.Max(half, SystemParameters.PrimaryScreenWidth - half));
    }

    private void MoveWindow()
    {
        Left = xPosition - Width / 2;
        Top = characterY - Height / 2;
    }

    // Karakter kapalıyken pencere gizleniyor, döngüler duruyor — boşta CPU harcamasın.
    private void SetActive(bool active)
    {
        if (active)
        {
            Show();
            if (hwnd != IntPtr.Zero) Native.BringToTopmost(hwnd);
            topmostTimer.Start();
            if (!walking)
            {
                walking = true;
                clock.Restart();
                lastTime = 0;
                CompositionTarget.Rendering += OnFrame;
            }
        }
        else
        {
            if (walking)
            {
                walking = false;
                CompositionTarget.Rendering -= OnFrame;
            }
            topmostTimer.Stop();
            Hide();
        }
    }

    // Konum her karede gerçek zamanlı elle ilerletiliyor (ekran yenilemesine bağlı).
    private void OnFrame(object? sender, EventArgs e)
    {
        double now = clock.Elapsed.TotalSeconds;
        // Herhangi bir nedenle kare gecikirse (sistem yükü vb.) biriken
        // dt figürü ileri zıplatmasın diye sınırlıyoruz.
        double dt = Math.Min(now - lastTime, 1.0 / 30);
        lastTime = now;

        // Fare pencere dışında bırakılır ya da yakalama kaybolursa basılı
        // durum takılı kalıp karakteri sonsuza dek dondurmasın.
        if (isPressed && Mouse.LeftButton == MouseButtonState.Released)
            isPressed = false;
        if (isPressed) return;
        animationTime += dt;

        // Menüden anlık değişebilsin diye her karede appState'ten okunuyor.
        double half = CharacterWidth / 2;
        double leftBound = half, rightBound = Math.Max(half, SystemParameters.PrimaryScreenWidth - half);
        double next = xPosition + (facingRight ? 1 : -1) * appState.WalkSpeed * dt;
        if (next >= rightBound)
        {
            next = rightBound;
            facingRight = false;
        }
        else if (next <= leftBound)
        {
            next = leftBound;
            facingRight = true;
        }
        xPosition = next;
        MoveWindow();
        UpdateFrame();
    }

    private void UpdateFrame()
    {
        var custom = appState.SelectedCustom;
        bool right = facingRight ^ (custom?.FacesLeft == true);
        facing.ScaleX = right ? 1 : -1;
        if (custom == null)
        {
            // GIF henüz yükleniyor (1-2 sn) veya hiç GIF yok.
            image.Source = null;
            return;
        }
        int index = custom.FrameIndexAt(animationTime);
        if (index == shownFrame) return;
        shownFrame = index;
        var frame = custom.Frames[index];
        // Küçük (pixel-art) GIF'ler büyütülünce bulanıklaşmasın.
        double dpi = VisualTreeHelper.GetDpi(this).DpiScaleY;
        RenderOptions.SetBitmapScalingMode(image,
            frame.PixelHeight < CharacterSize * dpi ? BitmapScalingMode.NearestNeighbor : BitmapScalingMode.HighQuality);
        image.Source = frame;
    }

    private void Bounce()
    {
        var animation = new DoubleAnimation(0.9, TimeSpan.FromSeconds(0.1))
        {
            AutoReverse = true,
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut },
        };
        bounce.BeginAnimation(ScaleTransform.ScaleXProperty, animation);
        bounce.BeginAnimation(ScaleTransform.ScaleYProperty, animation);
    }

    private void StopSound()
    {
        audioPlayer.Stop();
        audioPlayer.Close();
    }

    private void PlaySound()
    {
        // Ses dosyası adlandırması: bkz. CharacterFile.FindSound.
        var path = FindSelectedSound();
        if (path == null)
        {
            SystemSounds.Asterisk.Play();
            return;
        }
        try
        {
            audioPlayer.Open(new Uri(path, UriKind.Absolute));
            audioPlayer.Play();
        }
        catch
        {
            SystemSounds.Asterisk.Play();
        }
    }

    // Kareler henüz yüklenmemiş olsa da ses çalabilsin.
    private string? FindSelectedSound()
    {
        foreach (var file in appState.CharacterFiles)
            if (file.Id == appState.SelectedId) return file.SoundPath;
        return null;
    }
}
