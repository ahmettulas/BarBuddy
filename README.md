# BarBuddy

Görev çubuğunun / Dock'un üstünde yürüyen, tıklayınca ses çıkaran küçük bir karakter.

## Windows'a indirme

1. [Releases](https://github.com/ahmettulas/BarBuddy/releases/latest) sayfasına git.
2. Bilgisayarına uygun zip'i indir:
   - `BarBuddy-portable-x64.zip` → çoğu Windows bilgisayar (Intel / AMD)
   - `BarBuddy-portable-arm64.zip` → ARM işlemcili cihazlar (ör. Snapdragon'lu Surface)
3. Zip'e sağ tıkla → **Tümünü ayıkla**.
4. Klasördeki `BarBuddy.exe`'yi çalıştır. Kurulum ya da .NET gerekmez.

> Uygulama imzalı olmadığı için ilk açılışta **"Windows bilgisayarınızı korudu"**
> uyarısı çıkabilir. **Ek bilgi → Yine de çalıştır**'a tıkla.

Karakter sistem tepsisinde (sağ alttaki ikonlar) görünür. Sağ tık: Paneli Aç / Çıkış.

Gereksinim: Windows 10 veya 11 (64-bit).

## Mac'e indirme

1. [Releases](https://github.com/ahmettulas/BarBuddy/releases/latest) sayfasından `BarBuddy-macOS.zip`'i indir (Intel ve Apple Silicon).
2. Zip'e çift tıkla, çıkan `BarBuddy.app`'i **Uygulamalar** klasörüne sürükle.
3. Uygulamayı aç. "Apple doğrulayamadı" uyarısı çıkarsa **Bitti**'ye bas, sonra
   **Sistem Ayarları → Gizlilik ve Güvenlik**'e git, en altta **Yine de Aç**'a tıkla.

Karakter menü çubuğunda (sağ üst) ikon olarak görünür.

Gereksinim: macOS 14 (Sonoma) veya üstü.

## Kaynak kod

- [`BarBuddy/`](BarBuddy/) — macOS (SwiftUI)
- [`BarBuddyWindows/`](BarBuddyWindows/) — Windows (WPF, .NET 10). Derleme ve Store notları: [README](BarBuddyWindows/README.md)
