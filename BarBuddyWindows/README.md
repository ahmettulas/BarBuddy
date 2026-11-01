# BarBuddy — Windows

macOS sürümünün (`../BarBuddy`) C# / WPF (.NET 10) portu. Karakter GIF ve sesleri
ortak: `../BarBuddy/BarBuddy/Characters/` klasörüne eklenen her GIF iki sürümde de çıkar.

| macOS | Windows |
|---|---|
| Menü çubuğu ikonu + panel | Sistem tepsisi ikonu (sağ alt) + panel. Sağ tık: Paneli Aç / Çıkış |
| Dock üstünde yürüme | Görev çubuğu üstünde yürüme |
| Menü çubuğunda yürüme | Ekranın üst kenarında yürüme |
| Kenar ışığı (çentikli) | Kenar ışığı (dört kenar) |

Ayarlar: `%LOCALAPPDATA%\BarBuddy\settings.json`.

## Derleme

**GitHub Actions (önerilen, Windows bilgisayar gerekmez):** repo GitHub'a
gönderilince `.github/workflows/windows.yml` her `main` push'unda çalışır.
Actions sekmesi → son çalıştırma → *Artifacts*:
- `BarBuddy-Store-msixbundle` → Store'a yüklenecek dosya
- `BarBuddy-portable-x64` → test: zip'i aç, `BarBuddy.exe`'yi çalıştır

**Windows'ta elle:** .NET 10 SDK + Windows SDK kurulu olmalı. Sonra:
`./build-msix.ps1 -Version 1.0.1.0`.

## Microsoft Store'da yayınlama

1. **Geliştirici hesabı:** <https://storedeveloper.microsoft.com> → bireysel
   hesap (ücretsiz). Kimlik doğrulaması birkaç gün sürebilir.
2. **Ad ayır:** Partner Center → *Apps and games* → *New product* → *MSIX or PWA app* → "BarBuddy"
   (alınmışsa başka bir ad, ör. "BarBuddy Kedi").
3. **Kimlik değerleri:** ürün → *Product management* → *Product identity*. Üç değeri kopyala:
   - `Package/Identity/Name` → `MSIX_IDENTITY_NAME`
   - `Package/Identity/Publisher` (`CN=...`) → `MSIX_PUBLISHER`
   - `Package/Properties/PublisherDisplayName` → `MSIX_PUBLISHER_DISPLAY_NAME`

   GitHub repo → Settings → Secrets and variables → Actions → **Variables**
   sekmesine bu adlarla ekle, sonra workflow'u yeniden çalıştır (Actions → Windows build → Run workflow).
4. **Gönderim (Submission):**
   - *Packages*: `.msixbundle` dosyasını yükle.
   - *Properties*: kategori "Entertainment" / "Personalization"; gizlilik:
     uygulama kişisel veri toplamıyor.
   - *Age ratings*: anketi doldur (şiddet vb. yok).
   - *Store listings* (Türkçe): açıklama, en az 1 ekran görüntüsü
     (1366×768 veya üstü), logo için `Package/Assets/StoreListing300.png`.
   - *Submission options* → `runFullTrust` gerekçesi istenirse:
     "Desktop overlay app: draws an animated character above the taskbar and an
     edge light; needs a classic Win32 (WPF) process."
5. **Submit** → inceleme genelde 1–3 gün.

Store paketi kendisi imzalıyor: ek sertifika veya ücret yok. Güncelleme için
workflow'u yeniden çalıştır (sürüm otomatik artar) ve yeni bir gönderim oluşturup yeni paketi yükle.

**Telif:** Store, içinde başkasına ait görsel veya ses (internetten alınmış
meme GIF'leri, dizi/film sesleri) olan uygulamaları reddedebilir. Yayınlamadan
önce `Characters/` içindekilerin kullanım hakkına sahip olduğundan emin ol.

## İkonlar

`python3 tools/make_icons.py` → `Resources/*.ico` ve `Package/Assets/*.png` yeniden üretir.
