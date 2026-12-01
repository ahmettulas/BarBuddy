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

## Kaynak kod

- [`BarBuddy/`](BarBuddy/) — macOS (SwiftUI)
- [`BarBuddyWindows/`](BarBuddyWindows/) — Windows (WPF, .NET 10). Derleme ve Store notları: [README](BarBuddyWindows/README.md)
