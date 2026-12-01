<p align="center"><img src="docs/logo.png" alt="NexDisk" width="110"></p>

# NexDisk

**TR:** Windows için modern, taşınabilir (portable) bir disk ve depolama alanı analiz uygulaması.
**EN:** A modern, portable disk and storage analyzer for Windows.

> **Durum / Status:** Erken geliştirme aşaması (v0.x). Genel Bakış, Disk Analizi (treemap), Büyük Dosyalar, Yinelenen Dosyalar, Temizlik Merkezi, Klasör Karşılaştırma, Disk Sağlığı, Tarama Geçmişi ve Ayarlar çalışıyor.
> Early development (v0.x). Overview, Disk Analyzer (treemap), Large Files, Duplicate Finder, Cleanup Center, Folder Comparison, Disk Health, Scan History and Settings work.

[![CI](https://github.com/CasTiaL06/DiskScope/actions/workflows/ci.yml/badge.svg)](https://github.com/CasTiaL06/DiskScope/actions/workflows/ci.yml)

## Özellikler (şu an) / Features (current)

- **Genel Bakış:** toplam/kullanılan/boş alan, disk başına doluluk halkası, kategori dağılımı, en çok yer kaplayan klasörler, disk sağlığı özeti, son analizler ve son 7 günün doluluk grafiği
- **Disk Analizi:** disk veya klasörü arka planda tarar (iptal edilebilir, ilerleme gösterir); erişilemeyen klasörler raporlanır
- **Treemap:** klasör ve dosya boyutlarını iç içe ve dosya uzantısına göre renkli gösterir; üzerine gelince bilgi kartı, tıklayınca seçim, çift tıklayınca içeri girme, sağ tık menüsü. Sağ panelden bir dosya türüne tıklayınca treemap'te yalnızca o tür vurgulanır
- **Akıllı İpuçları:** analiz sonucundan çıkan bilgilendirmeler (örn. hiberfil.sys boyutu, en büyük dosya, alanın büyük kısmını kaplayan klasörler/türler). Hiçbir dosyaya dokunmaz
- **Klasör Karşılaştırma:** iki klasörü karşılaştırır: yalnızca birinde olanlar, ikisinde de olup farklı olanlar (boyut / tarih / isteğe bağlı SHA-256 içerik doğrulaması) ve aynı olanlar. Hiçbir şeyi değiştirmez
- **Favori klasörler** (Genel Bakış, analiz ekranındaki yıldız düğmesi ve Ctrl+K), **disk doluluk uyarısı** (eşik ayarlanabilir; uygulama açıkken üstte gösterilir)
- **Koyu / Açık / Sistem** görünüm modu
- **Temizlik Merkezi:** yalnızca geçici dosyaları ve önbellekleri (kullanıcı Temp klasörü, Chrome/Edge/Brave/Firefox önbelleği, shader/internet önbelleği, çökme dökümleri) listeler. Seçilenler yalnızca **onayınla** ve **Geri Dönüşüm Kutusu'na** gönderilir; kalıcı silme yoktur. Windows, Program Files, Belgeler, İndirilenler ve OneDrive klasörlerine ve sistem dosyalarına kodda kilitli olarak dokunulmaz; yönetici izni gerekmez
- **Yinelenen Dosyalar:** içeriği birebir aynı olan dosyaları bulur (boyut → ilk 64 KB özeti → tüm içerik SHA-256; yalnızca isme bakmaz). Hiçbir dosyayı silmez veya değiştirmez; gruplar listelenir, konum açılır, CSV olarak kaydedilir
- **Taramayı duraklat / devam ettir** ve **dışa aktarma** (CSV, JSON, kendi başına açılan HTML rapor)
- **Büyük Dosyalar:** son analizdeki en büyük 100 dosya; arama ve "Konumu aç"
- **Ctrl+K komut paleti:** sayfalara hızlı geçiş, klasör analizi başlatma ve analiz edilen klasör/dosyalar içinde arama
- **Disk Sağlığı:** Windows'un bildirdiği sağlık durumu; sıcaklık ve çalışma süresi okunabiliyorsa gösterilir (bazı disklerde yönetici izni gerekir, okunamazsa uydurulmaz)
- **Tarama Geçmişi:** tamamlanan analizler kalıcı saklanır, tek tıkla tekrar analiz edilebilir
- **Ayarlar:** Türkçe/İngilizce dil, vurgu rengi teması (Neon Mavi-Mor, Turkuaz, Gün Batımı), Genel Bakış arka planı (hazır görseller veya kendi görselin; seçimler kalıcıdır), veri klasörü
- Koyu, mavi-mor neon temalı modern tasarım ve yumuşak animasyonlar
- **Taşınabilir:** ayarlar, geçmiş ve günlükler uygulamanın yanındaki `Data` klasöründe tutulur

**Gerçek veri ilkesi:** Hiçbir ekranda örnek veri yoktur. Veri yoksa (örneğin henüz analiz yapılmadıysa) bunu açıkça söyleyen boş durum gösterilir. Doluluk grafiği, uygulamayı kullandıkça günlük kayıtla oluşur.

**Bilinen sınırlar:** boyutlar dosyaların mantıksal boyutudur (diskte kapladığı alan değil); klasör bağlantıları (junction/symlink) takip edilmez; 256 KB'den küçük dosyalar klasör başına tek blok olarak gösterilir (bellek kontrolü için).

## Yol haritası / Roadmap

Tarama profilleri · Hariç tutma kuralları · Dosya denetçisi · Tarihe göre büyük/eski dosyalar

Ayrıntılar: [`docs/DiskScope-Design-and-Plan.md`](docs/DiskScope-Design-and-Plan.md)

## Kurulum (kullanıcılar) / Install (users)

1. [Releases](../../releases) sayfasından en son `NexDisk-vX.Y.Z-win-x64-portable.zip` dosyasını indirin.
2. Zip'i bir klasöre çıkarın ve `NexDisk.exe` dosyasını çalıştırın. Kurulum ve .NET gerekmez.
3. Ayarlar ve günlükler aynı klasördeki `Data` klasörüne yazılır. Klasör yazılamıyorsa `%LOCALAPPDATA%\DiskScope\Data` kullanılır.

> Uygulama henüz imzalı değildir; Windows SmartScreen uyarı gösterebilir.

## Geliştirme / Development

Gereksinimler: Windows 10/11 (64-bit), [.NET 10 SDK](https://dotnet.microsoft.com/download) (sürüm `global.json` içinde).

```powershell
dotnet build DiskScope.sln
dotnet test DiskScope.sln
dotnet run --project src\DiskScope.App
```

Taşınabilir sürümü yerelde üretmek için:

```powershell
dotnet publish src\DiskScope.App\DiskScope.App.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o publish
```

## Proje yapısı / Structure

| Proje | Görev |
|---|---|
| `src/DiskScope.Core` | Temel modeller, treemap yerleşim algoritması, boyut biçimlendirme, geçmiş mantığı |
| `src/DiskScope.Scanning` | Disk algılama, SSD/HDD tespiti, disk sağlığı, klasör tarama motoru |
| `src/DiskScope.Storage` | Ayarlar, geçmiş kayıtları, taşınabilir yol çözümleme, günlükleme |
| `src/DiskScope.App` | WPF masaüstü uygulaması (NexDisk.exe) |
| `tests/` | Birim ve entegrasyon testleri |

> Proje ve ad alanı adları (`DiskScope.*`) mimariyi korumak için değiştirilmedi; ürün adı NexDisk'tir.

## Sürüm yayınlama / Releasing

`v0.6.0` gibi bir etiket gönderildiğinde GitHub Actions testleri çalıştırır, taşınabilir zip'i üretir ve Releases sayfasına ekler:

```powershell
git tag v0.6.0
git push origin v0.6.0
```

## Lisans / License

[MIT](LICENSE)
