# DiskLens

**macOS (SwiftUI)** ve **Windows (WPF / .NET 8)** için hızlı, modern ve tamamen native disk kullanım analizcisi. Diskinizi çok çekirdekli olarak tarar ve klasör boyutlarını **etkileşimli katmanlı pasta grafik (Sunburst)** ile görselleştirerek derine inmenizi sağlar.

![macOS](https://img.shields.io/badge/macOS-14.0%2B-blue?logo=apple)
![Windows](https://img.shields.io/badge/Windows-10%20%2F%2011%20(x64)-0078D6?logo=windows)
![Architecture](https://img.shields.io/badge/macOS-Apple%20Silicon%20%2B%20Intel-black?logo=apple)
![License](https://img.shields.io/badge/License-MIT-green)

## İndir ve Kullan (Hazır Paketler)

Derleme yapmadan doğrudan kullanmak için **[Releases](https://github.com/alpay35/DiskLens/releases/latest)** sayfasından işletim sisteminize uygun paketi indirebilirsiniz:

### macOS (Apple Silicon & Intel Universal)
1. `DiskLens-1.1.0-macOS-universal.dmg` dosyasını indirin ve açın.
2. `DiskLens.app` uygulamasını **Applications** klasörüne sürükleyin.
3. **İlk açılış notu (macOS Gatekeeper):** Uygulama Apple Developer ID noter onayı olmadan paketlendiği için ilk açılışta macOS uyarı verirse `DiskLens.app` üzerine **sağ tıklayıp → Aç (Open)** deyin veya Terminal'de tek seferlik `xattr -cr /Applications/DiskLens.app` çalıştırın.

### Windows 10 / 11 (x64 — Tek Dosya `.exe`)
1. `DiskLens-1.1.0-Windows-x64.exe` (veya `.zip`) dosyasını indirin.
2. Ek bir kurulum veya .NET runtime gerektirmez — doğrudan çift tıklayıp çalıştırabilirsiniz.
3. **İlk açılış notu (Windows SmartScreen):** İmzasız açık kaynak uygulama olduğu için SmartScreen uyarısı çıkarsa **Ek bilgi → Yine de çalıştır** seçeneğini kullanın.

## Özellikler

- **Tek Tıkla 3 Görünüm (`⌘1`/`⌘2`/`⌘3` · Windows `Ctrl+1`/`2`/`3`):**
  - **Pasta (Sunburst):** Bulunduğunuz klasörden 5 katman derine kadar eş merkezli halka grafik.
  - **Kutu (Treemap):** Her klasör/dosyayı boyutuyla orantılı dikdörtgen kutular olarak gösterir.
  - **Çubuk Liste:** Büyükten küçüğe sıralı, yüzde çubuklu ve arama filtreli tam ekran liste.
  - Görünüm değiştirildiğinde tarama tekrarlanmaz; bulunulan klasör ve breadcrumb korunur, son kullanılan görünüm hatırlanır.
- **Sağ Tıkla Silme & Taşıma (Tüm Görünümlerde):** Pasta diliminde, Kutu bloklarında veya Listede sağ tıklayarak *Finder/Explorer'da Göster*, *Yolu Kopyala*, *Başka Klasöre Taşı...* ve **Çöp Kutusuna / Geri Dönüşüm Kutusuna Taşı (Sil)** işlemlerini yapabilirsiniz; grafik yeniden tarama gerekmeden anında güncellenir.
- **Kalıcı Son Tarama Önbelleği:** Ana ekrana döndüğünüzde veya uygulamayı tamamen kapatsanız bile son tarama başlangıç ekranında görünür; tek tıkla kaldığınız yerden devam edebilirsiniz.
- **Bulut Klasörlerini Akıllıca Hariç Tutma:** Varsayılan olarak iCloud Drive, Google Drive, OneDrive ve Dropbox sanal klasörleri ile indirilmemiş (*dataless / online-only*) dosyalar atlanır; yalnızca gerçek yerel disk kullanımı ölçülür.
- **Hızlı Çok Çekirdekli Tarayıcı & Açılır/Kapanır Yan Panel:** macOS'ta APFS uyumlu gerçek tahsis edilen boyut, Windows'ta ReparsePoint güvenli çok çekirdekli tarama; `⌘⌥S` / `Ctrl+Alt+S` ile açılıp kapatılabilen yan panel.

## Gereksinimler

- **macOS 14.0 (Sonoma)** veya üzeri
- **Swift 5.10+** (Xcode veya yalnızca Apple Command Line Tools yeterlidir)

## Kurulum ve Derleme

Projeyi klonlayın ve paketleme betiğini çalıştırın:

```bash
git clone https://github.com/alpay35/DiskLens.git
cd DiskLens
./build_app.sh
```

`build_app.sh` betiği:
1. Uygulamayı `release` modunda derler (`swift build -c release`),
2. Vektörel uygulama ikonunu (`AppIcon.icns`) otomatik oluşturur,
3. Çift tıklanabilir **`DiskLens.app`** paketini hazırlar ve imzalar.

Uygulamayı başlatmak için:

```bash
open DiskLens.app
```

> İsterseniz `DiskLens.app` dosyasını `/Applications` klasörüne taşıyarak Spotlight ve Launchpad üzerinden de kullanabilirsiniz.

## Tam Disk Erişimi (İsteğe Bağlı)

Kullanıcı klasörünüzü (`~`) ek izin gerektirmeden doğrudan tarayabilirsiniz. Tüm diski (`/`) tararken macOS'un koruduğu sistem ve uygulama verilerinin de dahil edilmesi için:

**Sistem Ayarları → Gizlilik ve Güvenlik → Tam Disk Erişimi** bölümünden `DiskLens.app` uygulamasına izin verebilirsiniz.

## Proje Yapısı

```text
DiskLens/
├── Package.swift
├── build_app.sh
└── Sources/DiskLens/
    ├── DiskLensApp.swift              # Uygulama giriş noktası
    ├── Models/
    │   ├── DiskNode.swift             # Dizin ağacı ve disk hacmi modelleri
    │   └── DiskLensViewModel.swift    # Uygulama durumu ve Sunburst geometri üretici
    ├── Scanner/
    │   └── DiskScanner.swift          # Çok çekirdekli APFS uyumlu disk tarayıcı
    └── Views/
        ├── ContentView.swift          # Ana pencere, tarama ekranı ve breadcrumb çubuğu
        ├── HomeView.swift             # Bağlı diskler ve hızlı başlangıç ekranı
        ├── SunburstView.swift         # Canvas tabanlı etkileşimli katmanlı pasta grafik
        ├── SidebarListView.swift      # Boyut sıralı yan panel ve arama filtresi
        └── ColorPalette.swift         # Hiyerarşik HSB renk paleti
```

## Lisans

Bu proje MIT Lisansı ile lisanslanmıştır.
