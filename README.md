# AuraWidgets — Dynamic Island for Windows

Windows 10/11 masaüstü için macOS Dynamic Island tarzında, hafif, yerel C# WPF ile geliştirilmiş cam efektli masaüstü kontrol ve bilgi adası. Harici SDK veya Visual Studio gerektirmez; Windows ile yerleşik gelen `.NET Framework 4.x` derleyicisi (`csc.exe`) ile tek komutla derlenir.

![Hava Durumu Önizleme](docs/preview-weather.png)

![Sistem İzleme Önizleme](docs/preview-system.png)

## Özellikler

- **Dynamic Island Etkileşimi:** Ekranın üst ortasında kompakt bir kapsül olarak durur; fare üzerine geldiğinde akıcı animasyonla genişleyerek tüm kontrol merkezini açar.
- **Masaüstü Katmanı & Tam Ekran Uyumu:** Varsayılan olarak yalnızca masaüstünde (pencerelerin arkasında) görünür ve `Win + D` sonrasında da kaybolmaz. İstenirse tepsi menüsünden *Her Zaman Üstte* ve *Tam Ekranda Otomatik Gizle* modları seçilebilir.
- **Canlı Hava Durumu (Open-Meteo):**
  - Anlık sıcaklık, hissedilen sıcaklık, nem ve rüzgâr hızı
  - Gün içi **18 saatlik kaydırılabilir saatlik tahmin** (ikon, sıcaklık ve yağmur ihtimali `%`)
  - **3 günlük tahmin** ve yağmur olasılık oranları
  - Şehir arama desteği (varsayılan konum: Safranbolu)
- **Dinamik 4K Hava Duvar Kağıdı (Wallhaven 4K SFW):**
  - Hava durumuna ve gün vaktine (*Gün Doğumu, Gündüz, Gün Batımı, Yıldızlı Gece, Yağmur, Kar, Sis, Fırtına*) göre otomatik `3840×2160+` (16:9) 4K duvar kağıdı indirir ve uygular.
  - Sistem tepsisinden 3 mod seçilebilir: **Saatlik (Hava + Gün Vakti)**, **Hava Değiştikçe**, **Günlük**.
  - İlk değişimden önce mevcut duvar kağıdını yedekler; tek tıkla **Eski Duvar Kağıdına Dön** seçeneği sunar.
- **Spotify & Medya Kontrolü (WinRT SMTC):**
  - Microsoft Store Spotify ve tarayıcı medyaları için albüm kapağı, etkileşimli ilerleme çubuğu, Karıştır / Önceki / Oynat-Duraklat / Sonraki / Tekrarla kontrolleri
  - **Spotify Dinamik Teması:** Spotify çalarken albüm kapağının baskın renginden otomatik cam tema üretir
  - Ada üzerinde fare tekerleği ile anlık sistem ses düzeyi kontrolü
- **Aura Asistan (`Alt + Shift + A` / `"Hey Google"` & `"Hey Aura"`):**
  - Sesli uyandırma veya `Alt + Shift + A` kısayolu / Hızlı Başlatıcı'daki **Asistan** düğmesiyle açılır.
  - **İzinli Ekran Tarama:** Onay verdiğinizde (veya *Ekran Taraması* açıkken) aktif ekranı bellekte tarar (`Windows.Media.Ocr` + görsel JPEG), *"ekranda ne var?"* ve açık pencere/hata sorularınızı yanıtlar.
  - **Windows Komut Yürütme & Türkçe Sesli Yanıt:** Ses düzeyi, medya, uygulama başlatma, Google/YouTube arama, OCR, QR köprüsü, hızlı not ve sistem optimizasyonu komutlarını yürütür; `Microsoft Tolga (tr-TR)` ile sesli yanıt verir.
- **Çevrimdışı Ekran OCR (`Alt + Shift + S`):**
  - Ekrandaki herhangi bir görsel, video slaytı veya seçilemeyen PDF üzerindeki metni sürükleyip seçin; Windows yerleşik çevrimdışı OCR (`Windows.Media.Ocr`, Türkçe & İngilizce) metni okuyup panoya kopyalar ve adada bildirim gösterir.
- **PC ↔ Telefon Anlık QR Köprüsü:**
  - Tek tıkla (veya Hızlı Not içindeki *QR Gönder* düğmesiyle) yerel Wi-Fi üzerinde geçici güvenli HTTP sunucusu ve anında taranabilir QR kod açar.
  - Telefon kamerasıyla okutarak PC'deki metni/notu kopyalayabilir, sürükle-bırak ile seçtiğiniz dosyayı doğrudan telefona indirebilir ve telefondan PC panosuna metin gönderebilirsiniz.
- **Sistem İzleme & Güvenli Bakım:**
  - Canlı CPU, RAM ve Disk C: göstergeleri, ağ hızı (`↓ / ↑`), boş RAM ve çalışma süresi
  - Yönetici yetkisi gerektirmeyen güvenli RAM çalışma alanı temizliği ve `%TEMP%` önbellek temizliği
  - Tek tıkla Görev Yöneticisi kısayolu
- **Microsoft To Do Eşitleme & Hızlı Not:**
  - Yüklü Microsoft To Do (`todosqlite.db`) veritabanından `winsqlite3.dll` üzerinden salt okunur canlı eşitleme (*Günüm / Tümü / Yerel*)
  - Son tarih ve önem yıldızı göstergeleri + kalıcı **Hızlı Not** alanı
- **4 Cam Tema + Saydamlık Ayarı:** *Açık Buzlu Cam*, *Koyu Cam*, *Minimal Şeffaf*, *Gece Neon* ve tepsiden ayarlanabilir saydamlık.

## Gereksinimler

- Windows 10 veya Windows 11 (64-bit)
- .NET Framework 4.x (`C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe` Windows ile yerleşik gelir)

## Kurulum ve Çalıştırma

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
```

Bu komut uygulamayı `%LOCALAPPDATA%\AuraWidgets\AuraWidgets.exe` konumuna derler, Başlat Menüsü kısayolu oluşturur, Windows ile otomatik başlatmayı kaydeder ve uygulamayı başlatır.

Sadece derlemek (başlatmadan) için:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1 -NoLaunch
```

## Proje Yapısı

| Dosya | Açıklama |
| --- | --- |
| `Program.cs` | Uygulama girişi, tek örnek kilidi, sistem tepsisi menüsü ve CLI önizleme/test modları |
| `DynamicIslandWindow.cs` | Dynamic Island arayüzü, animasyonlar, temalar ve kullanıcı etkileşimleri |
| `Services.cs` | Open-Meteo hava durumu, WinRT medya kontrolü, sistem izleyici, Microsoft To Do ve 4K duvar kağıdı servisi |
| `NativeDesktop.cs` | Masaüstü Z-sırası yönetimi, tam ekran algılama, Core Audio ses kontrolü, bellek/önbellek temizliği ve duvar kağıdı API'leri |
| `ThemeManager.cs` | 4 yerleşik cam tema paleti ve Spotify albüm kapağı dinamik tema üreticisi |
| `WidgetBase.cs` | Ortak WPF kontrolleri, dairesel göstergeler ve vektörel hava durumu ikonları |
| `ToolsAndShare.cs` | Çevrimdışı ekran OCR (`Windows.Media.Ocr`), saf C# QR kod üretici ve yerel HTTP PC ↔ Telefon aktarım penceresi |
| `Assistant.cs` | Sesli komut dinleyici (`Hey Google` / `Hey Aura`), Türkçe sesli yanıt (`tr-TR`), izinli ekran tarama ve AI Asistan penceresi |
| `Models.cs` | Ayarlar (`settings.json`), sürüm geçişi ve veri modelleri |
| `build.ps1` | Sıfır dış bağımlılıklı PowerShell + `csc.exe` derleme ve kurulum betiği |

## Lisans

[MIT](LICENSE)
