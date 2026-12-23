# Solenna Bay Hotel & Spa — Otel Rezervasyon Otomasyonu

Bodrum'da denize sıfır, 120 odalı kurgusal bir butik otel için yapay zeka destekli otel yönetim ve rezervasyon uygulaması.
Aynı uygulamada iki arayüz var:

- **Personel paneli:** gösterge paneli, oda planı, rezervasyon takvimi, rezervasyonlar, giriş/çıkış (check-in/out), folyo ve fatura, misafirler, raporlar, ayarlar (personel, fiyatlar, işlem geçmişi).
- **Misafir uygulaması:** giriş yapmadan oda ve fiyat inceleme, hesap oluşturma, online rezervasyon ve ödeme (simülasyon), Rezervasyonlarım, online check-in, ekstra hizmet talebi.

Nesne Tabanlı Programlama dersi dönem projesi.

## Kullanılan teknolojiler

| Alan | Teknoloji |
|---|---|
| Dil / platform | C# · .NET 8 (macOS, Windows, Linux) |
| Geliştirme ortamı | JetBrains Rider (macOS) |
| Arayüz | Avalonia UI 11 (MVVM, CommunityToolkit.Mvvm) |
| Veritabanı | PostgreSQL 16 (Docker Compose) |
| Veri erişimi | Entity Framework Core 8 + Npgsql |
| Yapay zeka | Google Gemini API (sohbet asistanı "Sole", araç çağırma) · Ollama (yerel model, isteğe bağlı) · ML.NET (doluluk tahmini) |
| PDF | QuestPDF (fatura ve yönetim raporu) |
| Güvenlik | BCrypt (şifre hash'leme) |

> Hocanın izniyle Visual Studio / Windows Forms / DevExpress yerine, macOS'ta çalışan Rider ve Avalonia kullanıldı.

## Hazır kurulum paketi (macOS .dmg)

Kaynak kodu derlemeden denemek için [Releases](https://github.com/nevayildiz/SolennaBay/releases) sayfasındaki `SolennaBay-1.0.0-osx-arm64.dmg` dosyası indirilir (Intel Mac için `osx-x64`). Gerekli olan tek şey Docker Desktop'tır.

1. `.dmg` açılır, **Solenna Bay** simgesi **Applications** klasörüne sürüklenir.
2. **Veritabanı Kurulumu** klasörü kullanıcının ana klasörüne (ev simgeli klasör) kopyalanır; içindeki `kurulum.command` sağ tık → **Aç** ile çalıştırılır. Betik bu bilgisayara özel bir veritabanı şifresi üretir, PostgreSQL'i Docker'da başlatır, örnek veriyi yükler ve ayar dosyasını `~/Library/Application Support/SolennaBay/appsettings.json` konumuna yazar.
3. Uygulama ilk seferde sağ tık → **Aç** ile açılır (Apple geliştirici imzası olmadığı için macOS bunu bir kez ister).

Paketi kaynaktan üretmek için (macOS'ta, .NET SDK kurulu):

```bash
./packaging/macos/build-dmg.sh            # Apple Silicon
./packaging/macos/build-dmg.sh osx-x64    # Intel Mac
```

Çıktı `dist/` klasörüne yazılır. Gizli bilgiler (`appsettings.json`, `.env`) pakete konmaz; betik bunu ayrıca kontrol eder.

## Kaynaktan kurulum ve çalıştırma

### 1. Veritabanı (Docker ile, önerilen)
Projeye ait PostgreSQL konteyneri tek komutla kurulur; tablolar ve örnek veri otomatik yüklenir.

```
cp .env.example .env          # .env içindeki DB_SIFRE'yi değiştirin
docker compose up -d
```

- İlk çalıştırmada `database/` klasöründeki `01_sema.sql`, `02_ornek_veri.sql`, `03_personel_ve_gecmis.sql` sırayla çalışır (yaklaşık 30 saniye).
- Veritabanı **5433** portunda yayın yapar (5432'yi kullanan başka konteynerlerle çakışmaz) ve Docker açılınca kendiliğinden başlar.
- Örnek veriyi baştan kurmak için: `docker compose down -v` ardından `docker compose up -d`.

**Docker olmadan:** PostgreSQL'de `solennabay` adında boş bir veritabanı oluşturup `database` klasöründeki üç betiği sırayla çalıştırın (`psql -d solennabay -f database/01_sema.sql` …). Bu durumda bağlantı cümlesindeki portu kendi sunucunuza göre değiştirin.

Örnek veri **betiğin çalıştırıldığı güne göre** üretilir: 120 oda, 351 misafir, 4 oda tipi, 5 sezon, yaklaşık 18 aylık geçmiş ve 2,5 aylık gelecek rezervasyon (~14.500 kayıt), faturalar, ödemeler ve son 90 günün işlem geçmişi. Geçmiş veri ML.NET modelinin eğitimi için gerekli.

### 2. Ayar dosyası (gizli bilgiler)
Veritabanı şifresi ve API anahtarı **repoda yoktur**. Örnek dosyayı kopyalayıp kendi bilgilerinizi girin:

```
cp src/SolennaBay/appsettings.example.json src/SolennaBay/appsettings.json
```

```json
{
  "ConnectionStrings": {
    "OtelDb": "Host=localhost;Port=5433;Database=solennabay;Username=solenna;Password=.env_DOSYASINDAKI_SIFRE"
  },
  "YapayZeka": {
    "Saglayici": "Gemini",
    "ApiAnahtari": "GOOGLE_AI_STUDIO_API_ANAHTARI",
    "Model": "gemini-flash-lite-latest"
  }
}
```

- Gemini anahtarı [Google AI Studio](https://aistudio.google.com/apikey) üzerinden ücretsiz alınır.
- İnternetsiz çalışmak için `"Saglayici": "Ollama"` yazıp bilgisayarda [Ollama](https://ollama.com) ile bir model (ör. `qwen2.5:7b`) çalıştırılabilir.
- `appsettings.json` `.gitignore` içindedir; repoya yüklenmez.

### 3. Çalıştırma
`SolennaBay.sln` dosyasını Rider (ya da Visual Studio / VS Code) ile açıp çalıştırın veya:

```
dotnet run --project src/SolennaBay
```

Proje `net8.0` hedefler; `RollForward` ayarı sayesinde yalnızca .NET 9 veya 10 kurulu makinelerde de çalışır.

## Demo hesaplar

Tüm demo hesapların şifresi `123456`.

| E-posta | Rol | Gördüğü ekranlar |
|---|---|---|
| yonetici@solennabay.com | Yönetici | Hepsi (Raporlar ve Ayarlar dahil) |
| neva.yildiz@solennabay.com | Resepsiyon (Ön Büro Şefi) | Ön büro ekranları, misafirler, faturalar |
| emre.aydin@solennabay.com | Resepsiyon (Gece) | Ön büro ekranları, misafirler, faturalar |
| ayten.koc@solennabay.com | Kat Hizmetleri | Yalnızca oda planı (temizlik / arıza) |
| burcu.sahin@solennabay.com | Muhasebe | Gösterge paneli, faturalar, raporlar |
| okan.yalcin@solennabay.com | (pasif hesap) | Giriş yapamaz: işten ayrılmış personel örneği |
| deniz.kaya@mail.com | Misafir | Misafir uygulaması |

Giriş ekranındaki **"Giriş yapmadan odalara ve fiyatlara göz atın"** bağlantısıyla hesapsız da gezilebilir.

## Özellikler

**Ön büro**
- Gösterge paneli: doluluk, günün giriş/çıkışları, gelir, son 7 gün + ML.NET tahmin grafiği, hızlı arama
- Oda planı (120 oda, kat kat, durum renkleri) ve kat hizmetleri için oda durumu güncelleme
- Rezervasyon takvimi (oda × gün)
- 4 adımlı yeni rezervasyon sihirbazı: tarih → uygun oda → misafir (ara / yeni kayıt) → ödeme
- Giriş/çıkış, folyo (ekstra hizmet ekle/sil, ödeme al), erken çıkışta yeniden hesaplama, otomatik fatura (KDV %10) ve PDF
- Misafir kartları: konaklama geçmişi, harcama istatistikleri, iletişim/VIP/not düzenleme, kayıt silme

**Yönetim**
- Raporlar: gelir, doluluk, ADR, RevPAR, geçen yılla karşılaştırma, son 12 ay, oda tipi / kanal / hizmet / uyruk kırılımları, 30 günlük ML.NET tahmini, PDF dışa aktarma
- Ayarlar: personel ekle / düzenle / rol değiştir / pasifleştir / şifre sıfırla; oda fiyatları, sezon ve ekstra hizmet ekle / güncelle / sil; işlem geçmişi (kim, ne zaman, ne yaptı)
- Rol tabanlı yetki: Yönetici, Resepsiyon, Kat Hizmetleri, Muhasebe

**Misafir uygulaması**
- Giriş yapmadan oda/fiyat/müsaitlik inceleme; rezervasyonda girişe yönlendirme, girişten sonra seçimle devam
- Hesap oluşturma (T.C. kimlik algoritması doğrulaması, KVKK onayı), kimlik doğrulamalı şifre yenileme
- Online rezervasyon (otomatik oda atama, daha uygun tarih önerisi), kart doğrulama (Luhn; ödeme simülasyondur, kart bilgisi saklanmaz)
- Rezervasyonlarım: online check-in, kalan ödeme, ekstra hizmet talebi, iptal (girişe 2 gün kalana kadar), fatura PDF

**Dil desteği (Türkçe / İngilizce)**
- Giriş ekranında, misafir uygulamasının üst çubuğunda ve personel menüsünde TR | EN seçici; seçim bilgisayarda saklanır
- Tüm ekranlar, hata mesajları, tarih ve sayı biçimleri, oda / hizmet adları, fatura ve rapor PDF'leri seçilen dile göre gösterilir
- Sole, uygulama İngilizceyken İngilizce yanıt verir
- Altyapı: `Services/Dil.cs` (dil seçimi, kültür), `Services/Sozluk.cs` (Türkçe → İngilizce sözlük), AXAML'de `{c:T 'Metin'}` işaretleme uzantısı
- İşlem geçmişi kayıtları veritabanında Türkçe saklanır, İngilizce ekranda gösterilirken çevrilir (`Services/DilKayit.cs`); misafir notları yazıldıkları dilde kalır

## Yapay zeka

1. **Sole — sohbet asistanı (Gemini / Ollama).** Personel Türkçe soru sorar ("Bu hafta sonu deniz manzaralı boş oda var mı?", "Geçen ay gelirimiz ne kadardı?"). Model, yanıt uydurmak yerine **araç çağırma (function calling)** ile uygulamanın veritabanı sorgularını kullanır: boş odalar, doluluk, gelir, günün hareketleri, misafir ve rezervasyon arama, ML.NET tahmini. Araçlar **yalnızca okuma** yapar.
2. **Sole — dijital konsiyerj (misafir modu).** Misafir otel kurallarını, hizmetleri, boş odaları ve kendi rezervasyonlarını sorar. Başka misafirlerin ve otelin gelir verilerine erişimi **kod düzeyinde** yoktur (o araçlar misafir moduna hiç verilmez).
3. **ML.NET doluluk tahmini.** SDCA regresyon modeli geçmiş rezervasyonlardan "pickup" mantığıyla öğrenir: ay, haftanın günü, kalan gün ve o güne kadar alınmış rezervasyon oranından nihai doluluğu tahmin eder. Test verisinde ortalama hata yaklaşık ±%3 (yalnızca alınmış rezervasyonlara bakan basit yöntemde ±%12).

## Veritabanı

12 tablo: `kullanicilar`, `personel`, `misafirler`, `oda_tipleri`, `odalar`, `sezon_fiyatlari`, `rezervasyonlar`, `ekstra_hizmetler`, `rezervasyon_ekstralari`, `odemeler`, `faturalar`, `islem_gecmisi`.

- **Çakışan rezervasyon engeli:** `EXCLUDE USING gist` kısıtı aynı odaya çakışan tarihlerle iki rezervasyonu veritabanı düzeyinde engeller.
- **Kalıtımın tabloya eşlenmesi:** `oda_tipleri.kategori` ayırıcı sütunu → EF Core TPH (Standart / Deluxe / Suit / Aile).
- Fiyat sabitleme (rezervasyon anındaki gecelik fiyat saklanır), CHECK kısıtları (T.C. kimlik biçimi, kimlik zorunluluğu, tarih sırası), rezervasyon ve fatura numaralarının (`SB-2026-01234`, `FT-2026-000123`) veritabanında üretilmesi.
- Şifreler bcrypt ile hash'lenir.

## Proje yapısı (katmanlı mimari)

```
packaging/macos/               .dmg kurulum paketi: build-dmg.sh, kurulum.command, ikon
docker-compose.yml             Projeye ait PostgreSQL konteyneri (ilk açılışta betikleri çalıştırır)
database/
  01_sema.sql                  Tablolar, ilişkiler, kısıtlar
  02_ornek_veri.sql            Gerçekçi örnek veri
  03_personel_ve_gecmis.sql    Personel rolleri, işlem geçmişi
src/SolennaBay/
  Models/        Varlık sınıfları (Kisi, Misafir, Personel, OdaTipi ve alt sınıfları, Rezervasyon …)
  Data/          OtelDbContext (EF Core eşlemesi), Ayarlar
  Repositories/  IRepository<T>, Repository<T>, RezervasyonRepository
  Services/      İş mantığı: rezervasyon, fiyat, misafir, rapor, personel, PDF, yapay zeka, ML.NET
  ViewModels/    Ekran mantığı (MVVM)
  Views/         Avalonia XAML ekranları
  Styles/        Renk paleti ve ortak stiller
```

## Nesne tabanlı programlama kavramları

| Kavram | Nerede |
|---|---|
| Soyut sınıf + kalıtım | `Kisi` → `Misafir`, `Personel`; `OdaTipi` → `StandartOda`, `DeluxeOda`, `SuitOda`, `AileOdasi` |
| Çok biçimlilik | `OdaTipi.GecelikFiyatHesapla` (override): Deluxe cuma-cumartesi +%10, Suit 3. kişi ücreti, Aile 2'den fazla çocuk ücreti |
| Arayüz | `IRepository<T>`, `IFiyatHesaplayici` (varsayılan arayüz metodu), `INavigasyon`, `IMisafirNavigasyon` |
| Generic yapılar | `Repository<T>` → `RezervasyonRepository`; `List`, `Dictionary`, `ObservableCollection` |
| Kapsülleme ve doğrulama | Salt okunur hesaplanan özellikler (`GeceSayisi`, `AdSoyad`, `OdenenTutar`), `Misafir.TcKimlikGecerliMi`, servislerdeki iş kuralları |
| Fabrika metodu | `Fatura.Olustur` |
| İstisna yönetimi | Özel `IsKuraliHatasi`; veritabanı hatalarının (çakışma, tekrar eden kayıt) anlamlı Türkçe mesajlara çevrilmesi |
| Katmanlı yapı | Arayüz (Views/ViewModels) — iş mantığı (Services) — veri erişimi (Data/Repositories) |

## Yapay zeka araçlarının kullanımı

Geliştirme sürecinde kod yazımı, hata ayıklama ve tasarım için yapay zeka asistanından (Claude) yararlanılmıştır. Ayrıntılar proje raporundadır.
