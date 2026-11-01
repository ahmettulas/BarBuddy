//
//  MenuPanel.xaml.cs
//  BarBuddy (Windows)
//

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace BarBuddy;

// Tepsi ikonuna tıklayınca açılan panel (macOS'taki MenuBarExtra .window karşılığı).
// Dışarı tıklanınca kendiliğinden kapanıyor.
public partial class MenuPanel : Window
{
    private enum PanelSection { None, Character, Glow }

    private readonly AppState appState;
    private readonly Dictionary<string, (Border row, UIElement check)> characterRows = new();
    private readonly List<(Ellipse ring, Func<bool> isSelected)> swatches = new();
    private readonly HueSaturationPicker picker = new();
    private Ellipse? paletteFill;
    private TextBlock? palettePlus;
    private PanelSection expanded = PanelSection.None;
    private bool showsPalette;
    private bool refreshing; // kontrolleri state'ten güncellerken geri besleme olmasın
    private DateTime hiddenAt = DateTime.MinValue;

    internal MenuPanel(AppState appState)
    {
        this.appState = appState;
        InitializeComponent();

        BuildCharacterList();
        BuildSwatches();
        PickerHost.Child = picker;
        picker.ColorPicked += color =>
        {
            appState.GlowMode = GlowMode.Solid;
            appState.GlowColor = color;
        };

        // Switch kendi tıklamasını yutuyor; başlığın geri kalanı aç/kapa.
        CharacterHeader.MouseLeftButtonUp += (_, _) => ToggleSection(PanelSection.Character);
        GlowHeader.MouseLeftButtonUp += (_, _) => ToggleSection(PanelSection.Glow);
        CharacterToggle.Click += (_, _) => appState.CharacterEnabled = CharacterToggle.IsChecked == true;
        GlowToggle.Click += (_, _) => appState.GlowEnabled = GlowToggle.IsChecked == true;

        BarBottom.Checked += (_, _) => { if (!refreshing) appState.WalkBar = WalkBar.Bottom; };
        BarTop.Checked += (_, _) => { if (!refreshing) appState.WalkBar = WalkBar.Top; };

        WalkSpeedSlider.Minimum = AppState.WalkSpeedMin;
        WalkSpeedSlider.Maximum = AppState.WalkSpeedMax;
        WalkSpeedSlider.ValueChanged += (_, e) => { if (!refreshing) appState.WalkSpeed = e.NewValue; };
        GlowSpeedSlider.Minimum = AppState.GlowSpeedMin;
        GlowSpeedSlider.Maximum = AppState.GlowSpeedMax;
        GlowSpeedSlider.ValueChanged += (_, e) => { if (!refreshing) appState.GlowSpeed = e.NewValue; };
        GlowWidthSlider.Minimum = AppState.GlowWidthMin;
        GlowWidthSlider.Maximum = AppState.GlowWidthMax;
        GlowWidthSlider.ValueChanged += (_, e) => { if (!refreshing) appState.GlowWidth = e.NewValue; };

        EffectFlow.Checked += (_, _) => SetEffect(GlowEffect.Flow);
        EffectBreathe.Checked += (_, _) => SetEffect(GlowEffect.Breathe);
        EffectStill.Checked += (_, _) => SetEffect(GlowEffect.Still);

        QuitButton.Click += (_, _) => App.Quit();

        // Dışarı tıklanınca (başka pencere odak alınca) kapan.
        Deactivated += (_, _) => HidePanel();
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) HidePanel();
            if (e.Key == Key.Q && Keyboard.Modifiers == ModifierKeys.Control) App.Quit();
        };
        // Akordeon açılıp kapanınca alt kenar tepsiye yapışık kalsın.
        SizeChanged += (_, _) => { if (IsVisible) PlaceNearTray(); };

        appState.PropertyChanged += (_, _) => Refresh();
        Refresh();
    }

    // MARK: - Göster / gizle

    public void Toggle()
    {
        if (IsVisible)
        {
            HidePanel();
            return;
        }
        // Panel açıkken tepsi ikonuna tıklamak önce Deactivated (gizle), sonra
        // tıklama (aç) üretiyor; hemen yeniden açılmasın.
        if ((DateTime.Now - hiddenAt).TotalMilliseconds < 300) return;
        ShowNearTray();
    }

    public void ShowNearTray()
    {
        Show();
        UpdateLayout();
        PlaceNearTray();
        Activate();
    }

    private void HidePanel()
    {
        if (!IsVisible) return;
        hiddenAt = DateTime.Now;
        Hide();
    }

    // Görev çubuğu hangi kenardaysa o köşeye; varsayılan sağ alt.
    private void PlaceNearTray()
    {
        var work = SystemParameters.WorkArea;
        Left = work.Left > 0 ? work.Left : work.Right - ActualWidth;
        Top = work.Top > 0 ? work.Top : work.Bottom - ActualHeight;
    }

    // MARK: - Durumdan kontrolleri güncelle

    private void Refresh()
    {
        refreshing = true;
        try
        {
            CharacterToggle.IsChecked = appState.CharacterEnabled;
            GlowToggle.IsChecked = appState.GlowEnabled;
            CharacterSummary.Text = CharacterSummaryText();
            GlowSummary.Text = GlowSummaryText();

            SetEnabled(CharacterBody, appState.CharacterEnabled);
            SetEnabled(GlowBody, appState.GlowEnabled);

            foreach (var (id, (row, check)) in characterRows)
            {
                bool selected = id == appState.SelectedId;
                if (selected) row.SetResourceReference(Border.BackgroundProperty, "AccentSoftBrush");
                else row.Background = Brushes.Transparent;
                check.Visibility = selected ? Visibility.Visible : Visibility.Hidden;
            }

            BarBottom.IsChecked = appState.WalkBar == WalkBar.Bottom;
            BarTop.IsChecked = appState.WalkBar == WalkBar.Top;
            WalkSpeedSlider.Value = appState.WalkSpeed;
            GlowSpeedSlider.Value = appState.GlowSpeed;
            GlowWidthSlider.Value = appState.GlowWidth;

            EffectFlow.IsChecked = appState.GlowEffect == GlowEffect.Flow;
            EffectBreathe.IsChecked = appState.GlowEffect == GlowEffect.Breathe;
            EffectStill.IsChecked = appState.GlowEffect == GlowEffect.Still;
            GlowSpeedField.Visibility = appState.GlowEffect == GlowEffect.Still ? Visibility.Collapsed : Visibility.Visible;

            RefreshSwatches();
        }
        finally
        {
            refreshing = false;
        }
    }

    private static void SetEnabled(UIElement body, bool enabled)
    {
        body.IsEnabled = enabled;
        body.Opacity = enabled ? 1 : 0.45;
    }

    private void SetEffect(GlowEffect effect)
    {
        if (!refreshing) appState.GlowEffect = effect;
    }

    private void ToggleSection(PanelSection section)
    {
        expanded = expanded == section ? PanelSection.None : section;
        CharacterContent.Visibility = expanded == PanelSection.Character ? Visibility.Visible : Visibility.Collapsed;
        GlowContent.Visibility = expanded == PanelSection.Glow ? Visibility.Visible : Visibility.Collapsed;
        ((RotateTransform)CharacterChevron.RenderTransform).Angle = expanded == PanelSection.Character ? 90 : 0;
        ((RotateTransform)GlowChevron.RenderTransform).Angle = expanded == PanelSection.Glow ? 90 : 0;
    }

    // MARK: - Özetler (kapalı başlıkta görünen tek satır)

    private string CharacterSummaryText()
    {
        if (!appState.CharacterEnabled) return "Kapalı";
        var name = appState.CharacterFiles.FirstOrDefault(f => f.Id == appState.SelectedId)?.Name ?? "Yok";
        var bar = appState.WalkBar == WalkBar.Top ? "Ekran üstü" : "Görev çubuğu";
        return $"{name} · {bar}";
    }

    private string GlowSummaryText()
    {
        if (!appState.GlowEnabled) return "Kapalı";
        var color = appState.GlowMode == GlowMode.Rainbow ? "RGB" : "Sabit renk";
        return $"{color} · {appState.GlowEffect.Title()}";
    }

    // MARK: - Karakter listesi

    private void BuildCharacterList()
    {
        if (appState.CharacterFiles.Count == 0)
        {
            NoCharacters.Visibility = Visibility.Visible;
            CharacterScroll.Visibility = Visibility.Collapsed;
            return;
        }
        foreach (var file in appState.CharacterFiles)
        {
            var check = new Path
            {
                Data = Geometry.Parse("M0,4 L3.5,7.5 L10,0"),
                StrokeThickness = 1.8,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round,
                VerticalAlignment = VerticalAlignment.Center,
                Visibility = Visibility.Hidden,
            };
            check.SetResourceReference(Shape.StrokeProperty, "AccentBrush");
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.Children.Add(new TextBlock { Text = file.Name, TextTrimming = TextTrimming.CharacterEllipsis });
            Grid.SetColumn(check, 1);
            grid.Children.Add(check);

            var row = new Border
            {
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(8, 5, 8, 5),
                Margin = new Thickness(0, 1, 0, 1),
                Background = Brushes.Transparent,
                Child = grid,
            };
            var button = new Button { Style = (Style)FindResource("Plain"), Content = row };
            var id = file.Id;
            button.Click += (_, _) => appState.SelectedId = id;
            CharacterList.Children.Add(button);
            characterRows[id] = (row, check);
        }
    }

    // MARK: - Renk kutucukları

    private void BuildSwatches()
    {
        // Gökkuşağı: macOS'taki açısal degradenin yaklaşığı.
        var rainbow = new LinearGradientBrush(
            new GradientStopCollection(Enumerable.Range(0, 7)
                .Select(i => new GradientStop(GlowPalette.FromHsv(i / 6.0, 1, 1), i / 6.0))),
            new Point(0, 0), new Point(1, 1));
        AddSwatch(rainbow, () => appState.GlowMode == GlowMode.Rainbow, () => appState.GlowMode = GlowMode.Rainbow);

        foreach (var preset in GlowPalette.Presets)
        {
            AddSwatch(new SolidColorBrush(preset),
                () => appState.GlowMode == GlowMode.Solid && GlowPalette.IsSame(appState.GlowColor, preset),
                () =>
                {
                    appState.GlowMode = GlowMode.Solid;
                    appState.GlowColor = preset;
                });
        }

        // Paletten özel renk seçiliyken kutucuk o rengi gösteriyor; tıklayınca
        // panelin içinde renk alanı açılıp kapanıyor.
        var (_, fill, plus) = AddSwatch(Brushes.Transparent,
            () => IsCustomColor || showsPalette,
            () =>
            {
                showsPalette = !showsPalette;
                PickerHost.Visibility = showsPalette ? Visibility.Visible : Visibility.Collapsed;
                RefreshSwatches();
            },
            withPlus: true);
        paletteFill = fill;
        palettePlus = plus;
    }

    private bool IsCustomColor => appState.GlowMode == GlowMode.Solid && !GlowPalette.IsPreset(appState.GlowColor);

    // Seçili kutucuğun etrafında halka; kutucuklar satıra eşit yayılıyor.
    private (Ellipse ring, Ellipse fill, TextBlock? plus) AddSwatch(Brush brush, Func<bool> isSelected, Action action, bool withPlus = false)
    {
        var ring = new Ellipse { Width = 22, Height = 22, StrokeThickness = 1.5 };
        var fill = new Ellipse { Width = 16, Height = 16, Fill = brush, StrokeThickness = 0.5 };
        fill.SetResourceReference(Shape.StrokeProperty, "BorderBrush");
        var grid = new Grid { Width = 22, Height = 22, Background = Brushes.Transparent };
        grid.Children.Add(fill);
        grid.Children.Add(ring);
        TextBlock? plus = null;
        if (withPlus)
        {
            plus = new TextBlock
            {
                Text = "+",
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, -2, 0, 0),
                IsHitTestVisible = false,
            };
            grid.Children.Add(plus);
        }
        var button = new Button { Style = (Style)FindResource("Plain"), Content = grid, HorizontalAlignment = HorizontalAlignment.Center };
        button.Click += (_, _) => action();
        SwatchRow.Children.Add(button);
        swatches.Add((ring, isSelected));
        return (ring, fill, plus);
    }

    private void RefreshSwatches()
    {
        foreach (var (ring, isSelected) in swatches)
        {
            if (isSelected()) ring.SetResourceReference(Shape.StrokeProperty, "ForegroundBrush");
            else ring.Stroke = Brushes.Transparent;
        }
        if (paletteFill != null && palettePlus != null)
        {
            if (IsCustomColor)
            {
                paletteFill.Fill = new SolidColorBrush(appState.GlowColor);
                palettePlus.Foreground = Brushes.White;
            }
            else
            {
                paletteFill.SetResourceReference(Shape.FillProperty, "TrackBrush");
                palettePlus.SetResourceReference(TextBlock.ForegroundProperty, "SecondaryBrush");
            }
        }
        picker.Color = appState.GlowMode == GlowMode.Solid ? appState.GlowColor : GlowPalette.Presets[0];
    }
}
