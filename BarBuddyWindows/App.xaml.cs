//
//  App.xaml.cs
//  BarBuddy (Windows)
//

using System;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace BarBuddy;

// Ana pencere yok: sadece sistem tepsisi ikonu (macOS'taki menü çubuğu
// ikonunun karşılığı), yürüyen karakter ve kenar ışığı.
public partial class App : Application
{
    private Mutex? singleInstance;
    private AppState? state;
    private CharacterWindow? characterWindow;
    private EdgeGlowController? edgeGlow;
    private MenuPanel? panel;
    private Forms.NotifyIcon? tray;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // İkinci kopya açılırsa iki karakter yürümesin.
        singleInstance = new Mutex(true, @"Local\BarBuddy.SingleInstance", out bool isFirst);
        if (!isFirst)
        {
            Shutdown();
            return;
        }
        ShutdownMode = ShutdownMode.OnExplicitShutdown;

        Theme.Apply(Native.UsesLightTheme(apps: true));
        state = new AppState();
        characterWindow = new CharacterWindow(state);
        edgeGlow = new EdgeGlowController(state);
        panel = new MenuPanel(state);
        SetupTray();

        // Windows teması değişince panel ve tepsi ikonu uyum sağlasın.
        SystemEvents.UserPreferenceChanged += (_, args) =>
        {
            if (args.Category != UserPreferenceCategory.General) return;
            Dispatcher.BeginInvoke(() =>
            {
                Theme.Apply(Native.UsesLightTheme(apps: true));
                if (tray != null) tray.Icon = LoadTrayIcon();
            });
        };

        // Windows 11 yeni tepsi ikonlarını ^ taşma menüsüne saklıyor: ilk
        // açılışta panel kendiliğinden açılsın ki kullanıcı uygulamayı bulsun.
        if (state.IsFirstRun)
            panel.ShowNearTray();
    }

    private void SetupTray()
    {
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("Paneli Aç", null, (_, _) => panel?.ShowNearTray());
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("Çıkış", null, (_, _) => Quit());

        tray = new Forms.NotifyIcon
        {
            Icon = LoadTrayIcon(),
            Text = "BarBuddy",
            ContextMenuStrip = menu,
            Visible = true,
        };
        tray.MouseClick += (_, args) =>
        {
            if (args.Button == Forms.MouseButtons.Left) panel?.Toggle();
        };
    }

    // Açık görev çubuğunda koyu, koyu görev çubuğunda beyaz pati.
    private static System.Drawing.Icon LoadTrayIcon()
    {
        var name = Native.UsesLightTheme(apps: false) ? "TrayLight.ico" : "TrayDark.ico";
        var path = Path.Combine(AppContext.BaseDirectory, "Resources", name);
        try
        {
            return new System.Drawing.Icon(path, Forms.SystemInformation.SmallIconSize);
        }
        catch
        {
            return System.Drawing.SystemIcons.Application;
        }
    }

    public static void Quit() => Current.Shutdown();

    protected override void OnExit(ExitEventArgs e)
    {
        state?.SaveSettings();
        if (tray != null)
        {
            tray.Visible = false; // yoksa ikon fare üstünden geçene kadar tepside kalıyor
            tray.Dispose();
        }
        singleInstance?.Dispose();
        base.OnExit(e);
    }
}

// Panel renkleri, Windows açık/koyu temasına göre.
static class Theme
{
    public static void Apply(bool light)
    {
        Set("PanelBrush", light ? "#F7F7F7" : "#2B2B2B");
        Set("CardBrush", light ? "#0D000000" : "#12FFFFFF");
        Set("ForegroundBrush", light ? "#1B1B1B" : "#F2F2F2");
        Set("SecondaryBrush", light ? "#8C000000" : "#A6FFFFFF");
        Set("TertiaryBrush", light ? "#59000000" : "#66FFFFFF");
        Set("DividerBrush", light ? "#14000000" : "#1AFFFFFF");
        Set("BorderBrush", light ? "#26000000" : "#33FFFFFF");
        Set("TrackBrush", light ? "#1F000000" : "#29FFFFFF");
        Set("SwitchOffBrush", light ? "#40000000" : "#4DFFFFFF");
        Set("SegmentSelectedBrush", light ? "#FFFFFF" : "#4A4A4A");
        Set("AccentBrush", light ? "#0F6CBD" : "#4CC2FF");
        Set("AccentSoftBrush", light ? "#1F0F6CBD" : "#2E4CC2FF");
    }

    private static void Set(string key, string hex)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        brush.Freeze();
        Application.Current.Resources[key] = brush;
    }
}
