//
//  AppState.cs
//  BarBuddy (Windows)
//

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Threading;

namespace BarBuddy;

enum WalkBar
{
    Bottom, // görev çubuğu hizası, büyük boy
    Top,    // ekranın üst kenarı, küçük boy
}

sealed class AppState : INotifyPropertyChanged
{
    // Yürüme hızı, DIP/sn. Menü panelindeki slider bu aralıkta.
    public const double WalkSpeedMin = 20, WalkSpeedMax = 500, DefaultWalkSpeed = 120;

    // Ekran kenarı ışığı (bkz. EdgeGlow.cs). Hız: dakikadaki tur sayısı.
    public const double GlowSpeedMin = 2, GlowSpeedMax = 40, DefaultGlowSpeed = 10;
    // Şerit kalınlığı, DIP. Üst sınır düşük tutuldu: kalın şerit ekranı yiyor.
    public const double GlowWidthMin = 1, GlowWidthMax = 6, DefaultGlowWidth = 3;

    public event PropertyChangedEventHandler? PropertyChanged;

    // Characters/ klasöründeki GIF'ler build sırasında exe'nin yanına
    // kopyalanıyor. Liste açılışta hemen hazır; kareler ise arka planda
    // decode ediliyor (büyük GIF saniyeler sürebiliyor).
    public IReadOnlyList<CharacterFile> CharacterFiles { get; }
    private readonly Dictionary<string, CustomCharacter> loadedCharacters = new();

    private string? selectedId;
    private bool characterEnabled;
    private WalkBar walkBar;
    private double walkSpeed;
    private bool glowEnabled;
    private GlowMode glowMode;
    private Color glowColor;
    private double glowSpeed;
    private GlowEffect glowEffect;
    private double glowWidth;

    // Seçili GIF'in dosya adı (CharacterFile.Id).
    public string? SelectedId { get => selectedId; set => Set(ref selectedId, value); }
    public bool CharacterEnabled { get => characterEnabled; set => Set(ref characterEnabled, value); }
    public WalkBar WalkBar { get => walkBar; set => Set(ref walkBar, value); }
    public double WalkSpeed { get => walkSpeed; set => Set(ref walkSpeed, Math.Clamp(value, WalkSpeedMin, WalkSpeedMax)); }

    public bool GlowEnabled { get => glowEnabled; set => Set(ref glowEnabled, value); }
    public GlowMode GlowMode { get => glowMode; set => Set(ref glowMode, value); }
    // Sabit renk modunun rengi: hazır renklerden biri ya da paletten seçilen.
    public Color GlowColor { get => glowColor; set => Set(ref glowColor, value); }
    public double GlowSpeed { get => glowSpeed; set => Set(ref glowSpeed, Math.Clamp(value, GlowSpeedMin, GlowSpeedMax)); }
    public GlowEffect GlowEffect { get => glowEffect; set => Set(ref glowEffect, value); }
    public double GlowWidth { get => glowWidth; set => Set(ref glowWidth, Math.Clamp(value, GlowWidthMin, GlowWidthMax)); }

    // Ayar dosyası yoktu: uygulama bu kullanıcıda ilk kez açılıyor.
    public bool IsFirstRun { get; } = !File.Exists(SettingsPath);

    public CustomCharacter? SelectedCustom =>
        selectedId != null && loadedCharacters.TryGetValue(selectedId, out var c) ? c : null; // henüz yüklenmediyse null → boş

    private readonly DispatcherTimer saveTimer;
    private static readonly string SettingsPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BarBuddy", "settings.json");

    public AppState()
    {
        var files = CharacterFile.Bundled();
        CharacterFiles = files;

        var s = LoadSettings();
        // Kayıtlı GIF klasörden çıkarılmışsa ilk GIF'e düş.
        selectedId = files.Any(f => f.Id == s.SelectedId) ? s.SelectedId : files.FirstOrDefault()?.Id;
        characterEnabled = s.CharacterEnabled;
        walkBar = s.WalkBarTop ? WalkBar.Top : WalkBar.Bottom;
        walkSpeed = Math.Clamp(s.WalkSpeed, WalkSpeedMin, WalkSpeedMax);
        glowEnabled = s.GlowEnabled;
        glowMode = s.GlowSolid ? GlowMode.Solid : GlowMode.Rainbow;
        glowColor = s.GlowColor is { Length: 3 } rgb
            ? Color.FromRgb(rgb[0], rgb[1], rgb[2])
            : GlowPalette.Presets[0];
        glowSpeed = Math.Clamp(s.GlowSpeed, GlowSpeedMin, GlowSpeedMax);
        glowEffect = Enum.TryParse<GlowEffect>(s.GlowEffect, out var effect) ? effect : GlowEffect.Flow;
        glowWidth = Math.Clamp(s.GlowWidth, GlowWidthMin, GlowWidthMax);

        // Slider sürüklerken her değişimde diske yazmasın.
        saveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        saveTimer.Tick += (_, _) => { saveTimer.Stop(); SaveSettings(); };

        // Seçili GIF önce yüklensin ki ekranda bir an önce görünsün.
        var ordered = files.OrderBy(f => f.Id == selectedId ? 0 : 1).ToList();
        var dispatcher = Dispatcher.CurrentDispatcher;
        Task.Run(() =>
        {
            foreach (var file in ordered)
            {
                CustomCharacter? character;
                try { character = CustomCharacter.Load(file); }
                catch { character = null; } // bozuk GIF tüm listeyi durdurmasın
                if (character == null) continue;
                dispatcher.BeginInvoke(() => Store(character));
            }
        });
    }

    private void Store(CustomCharacter character)
    {
        loadedCharacters[character.File.Id] = character;
        if (character.File.Id == selectedId)
            OnPropertyChanged(nameof(SelectedCustom));
    }

    private void Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return;
        field = value;
        OnPropertyChanged(name);
        if (name == nameof(SelectedId))
            OnPropertyChanged(nameof(SelectedCustom));
        saveTimer.Stop();
        saveTimer.Start();
    }

    private void OnPropertyChanged(string? name) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    // MARK: - Ayarlar (%LOCALAPPDATA%\BarBuddy\settings.json)

    private sealed class Settings
    {
        public string? SelectedId { get; set; }
        public bool CharacterEnabled { get; set; } = true;
        public bool WalkBarTop { get; set; }
        public double WalkSpeed { get; set; } = DefaultWalkSpeed;
        public bool GlowEnabled { get; set; }
        public bool GlowSolid { get; set; }
        public byte[]? GlowColor { get; set; }
        public double GlowSpeed { get; set; } = DefaultGlowSpeed;
        public string? GlowEffect { get; set; }
        public double GlowWidth { get; set; } = DefaultGlowWidth;
    }

    private static Settings LoadSettings()
    {
        try
        {
            if (File.Exists(SettingsPath))
                return JsonSerializer.Deserialize<Settings>(File.ReadAllText(SettingsPath)) ?? new Settings();
        }
        catch { } // bozuk dosya: varsayılanlarla devam
        return new Settings();
    }

    public void SaveSettings()
    {
        var s = new Settings
        {
            SelectedId = selectedId,
            CharacterEnabled = characterEnabled,
            WalkBarTop = walkBar == WalkBar.Top,
            WalkSpeed = walkSpeed,
            GlowEnabled = glowEnabled,
            GlowSolid = glowMode == GlowMode.Solid,
            GlowColor = new[] { glowColor.R, glowColor.G, glowColor.B },
            GlowSpeed = glowSpeed,
            GlowEffect = glowEffect.ToString(),
            GlowWidth = glowWidth,
        };
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
            File.WriteAllText(SettingsPath, JsonSerializer.Serialize(s));
        }
        catch { } // ayar kaydedilemedi diye uygulama çökmesin
    }
}
