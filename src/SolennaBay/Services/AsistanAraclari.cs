using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using SolennaBay.Data;
using SolennaBay.Models;

namespace SolennaBay.Services;

/// <summary>
/// Sole'nin kullanabildiği araçlar (fonksiyonlar). Hepsi sadece OKUMA yapar; veritabanında
/// hiçbir kaydı değiştirmez. Her aracın tanımı (JSON şema) modele gönderilir; model çağırdığında
/// ilgili C# metodu çalışır ve sonuç JSON olarak modele geri verilir.
/// </summary>
public class AsistanAraclari
{
    private static readonly JsonSerializerOptions JsonAyar = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping // Türkçe karakterler okunabilir kalsın
    };

    private readonly RezervasyonServisi _rezervasyon = new();
    private readonly int? _misafirId;

    /// <param name="misafirId">Konsiyerj modunda giriş yapmış misafirin id'si; personel modunda null.</param>
    public AsistanAraclari(int? misafirId = null) => _misafirId = misafirId;

    // ------------------------------------------------------------------ Tanımlar

    private static readonly string TanimJson = """
    [
      { "type": "function", "function": {
          "name": "bugunun_ozeti",
          "description": "Bugünün otel özeti: doluluk oranı, dolu oda sayısı, bugünkü giriş ve çıkış sayıları, bu geceki oda geliri.",
          "parameters": { "type": "object", "properties": {} } } },

      { "type": "function", "function": {
          "name": "uygun_odalari_bul",
          "description": "Verilen tarihlerde boş olan ve kişi sayısına uygun odaları oda tipine göre gruplayıp konaklama fiyatıyla döndürür. Müsaitlik sorularında kullan.",
          "parameters": { "type": "object",
            "properties": {
              "giris": { "type": "string", "description": "Giriş tarihi, YYYY-AA-GG" },
              "cikis": { "type": "string", "description": "Çıkış tarihi, YYYY-AA-GG (girişten sonra)" },
              "yetiskin": { "type": "integer", "description": "Yetişkin sayısı, varsayılan 2" },
              "cocuk": { "type": "integer", "description": "Çocuk sayısı, varsayılan 0" },
              "manzara": { "type": "string", "enum": ["Deniz", "Bahce", "Hepsi"], "description": "İstenen manzara" }
            },
            "required": ["giris", "cikis"] } } },

      { "type": "function", "function": {
          "name": "doluluk_getir",
          "description": "Belirli tarih aralığında (en fazla 92 gün) günlük doluluk oranlarını ve ortalamayı döndürür. Geçmiş veya gelecekteki kesin rezervasyonlara göre hesaplanır.",
          "parameters": { "type": "object",
            "properties": {
              "baslangic": { "type": "string", "description": "YYYY-AA-GG" },
              "bitis": { "type": "string", "description": "YYYY-AA-GG (dahil)" }
            },
            "required": ["baslangic", "bitis"] } } },

      { "type": "function", "function": {
          "name": "doluluk_tahmini",
          "description": "ML.NET modeliyle önümüzdeki günlerin doluluk tahmini (kesin rezervasyon + beklenen ek rezervasyonlar). Gelecekteki doluluk/yoğunluk sorularında kullan.",
          "parameters": { "type": "object",
            "properties": { "gun_sayisi": { "type": "integer", "description": "Kaç gün ileriye (1-60), varsayılan 7" } } } } },

      { "type": "function", "function": {
          "name": "gelir_ozeti",
          "description": "Belirli tarih aralığında kesilen faturalara göre gelir: toplam (KDV dahil/hariç), konaklama ve ekstra gelirleri, oda tipine göre dağılım, ortalama gecelik fiyat.",
          "parameters": { "type": "object",
            "properties": {
              "baslangic": { "type": "string", "description": "YYYY-AA-GG" },
              "bitis": { "type": "string", "description": "YYYY-AA-GG (dahil)" }
            },
            "required": ["baslangic", "bitis"] } } },

      { "type": "function", "function": {
          "name": "gunluk_hareketler",
          "description": "Belirli bir günde giriş yapacak ve çıkış yapacak misafirlerin listesi (oda, ad, durum).",
          "parameters": { "type": "object",
            "properties": { "tarih": { "type": "string", "description": "YYYY-AA-GG, varsayılan bugün" } } } } },

      { "type": "function", "function": {
          "name": "misafir_ara",
          "description": "Ad, soyad, telefon veya e-posta ile misafir arar; her misafirin son rezervasyonlarını da döndürür.",
          "parameters": { "type": "object",
            "properties": { "metin": { "type": "string", "description": "Aranacak metin (en az 2 karakter)" } },
            "required": ["metin"] } } },

      { "type": "function", "function": {
          "name": "rezervasyon_getir",
          "description": "Rezervasyon numarasıyla (ör. SB-2026-01234) rezervasyonun ayrıntılarını, hesabını ve ödemelerini getirir.",
          "parameters": { "type": "object",
            "properties": { "rezervasyon_no": { "type": "string" } },
            "required": ["rezervasyon_no"] } } }
    ]
    """;

    private static readonly JsonArray TanimListesi = (JsonArray)JsonNode.Parse(TanimJson)!;

    // Misafir (konsiyerj) modunda kullanılabilen araçlar: kişisel ve genel bilgiler, başka misafir verisi yok
    private static readonly string MisafirTanimJson = """
    [
      { "type": "function", "function": {
          "name": "otel_bilgisi",
          "description": "Otelin genel bilgileri: giriş/çıkış saatleri, geç çıkış, kahvaltı, restoran, spa, havuz ve plaj, transfer, otopark, Wi-Fi, evcil hayvan ve iptal kuralları, adres.",
          "parameters": { "type": "object", "properties": {} } } },

      { "type": "function", "function": {
          "name": "ekstra_hizmetler",
          "description": "Konaklamaya eklenebilecek ücretli hizmetlerin listesi ve fiyatları (transfer, spa, akşam yemeği, geç çıkış, tekne turu…).",
          "parameters": { "type": "object", "properties": {} } } },

      { "type": "function", "function": {
          "name": "uygun_odalari_bul",
          "description": "Verilen tarihlerde boş olan ve kişi sayısına uygun oda tiplerini fiyatlarıyla döndürür.",
          "parameters": { "type": "object",
            "properties": {
              "giris": { "type": "string", "description": "Giriş tarihi, YYYY-AA-GG" },
              "cikis": { "type": "string", "description": "Çıkış tarihi, YYYY-AA-GG" },
              "yetiskin": { "type": "integer", "description": "Yetişkin sayısı, varsayılan 2" },
              "cocuk": { "type": "integer", "description": "Çocuk sayısı, varsayılan 0" },
              "manzara": { "type": "string", "enum": ["Deniz", "Bahce", "Hepsi"] }
            },
            "required": ["giris", "cikis"] } } },

      { "type": "function", "function": {
          "name": "rezervasyonlarim",
          "description": "Konuştuğun misafirin kendi rezervasyonları: tarihler, oda, durum, tutar, ödenen ve eklenen hizmetler.",
          "parameters": { "type": "object", "properties": {} } } },

      { "type": "function", "function": {
          "name": "gec_cikis_kontrol",
          "description": "Misafirin rezervasyonu için geç çıkışın (16:00'ya kadar) mümkün olup olmadığını, odaya aynı gün yeni misafir gelip gelmediğine bakarak kontrol eder.",
          "parameters": { "type": "object",
            "properties": { "rezervasyon_no": { "type": "string", "description": "Boş bırakılırsa en yakın rezervasyon kullanılır" } } } } }
    ]
    """;

    private static readonly JsonArray MisafirTanimListesi = (JsonArray)JsonNode.Parse(MisafirTanimJson)!;

    public static JsonArray Tanimlar(bool misafirModu = false) =>
        (JsonArray)(misafirModu ? MisafirTanimListesi : TanimListesi).DeepClone();

    /// <summary>Sohbet panelinde "Sole ... bakıyor" yazısı için.</summary>
    public static string DurumMetni(string arac) => arac switch
    {
        "bugunun_ozeti" => "Bugünün otel özetine bakıyor…",
        "uygun_odalari_bul" => "Boş odaları arıyor…",
        "doluluk_getir" => "Doluluk verilerine bakıyor…",
        "doluluk_tahmini" => "ML.NET ile doluluk tahmini yapıyor…",
        "gelir_ozeti" => "Faturalardan geliri hesaplıyor…",
        "gunluk_hareketler" => "Giriş ve çıkış listesine bakıyor…",
        "misafir_ara" => "Misafir kayıtlarında arıyor…",
        "rezervasyon_getir" => "Rezervasyonu getiriyor…",
        "otel_bilgisi" => "Otel bilgilerine bakıyor…",
        "ekstra_hizmetler" => "Hizmet listesine bakıyor…",
        "rezervasyonlarim" => "Rezervasyonlarınıza bakıyor…",
        "gec_cikis_kontrol" => "Odanızın durumunu kontrol ediyor…",
        _ => "Veritabanına bakıyor…"
    };

    // ------------------------------------------------------------------ Çalıştırma

    public async Task<string> CalistirAsync(string ad, string argumanJson)
    {
        var a = (string.IsNullOrWhiteSpace(argumanJson) ? null : JsonNode.Parse(argumanJson)) as JsonObject ?? new JsonObject();
        var bugun = RezervasyonServisi.Bugun;

        if (_misafirId is 0 && ad is "rezervasyonlarim" or "gec_cikis_kontrol")
            return JsonSerializer.Serialize(new
            {
                hata = "Misafir giriş yapmamış. Rezervasyon bilgileri için sağ üstteki \"Giriş Yap\" düğmesiyle giriş yapması gerekiyor."
            }, JsonAyar);

        if (_misafirId is int misafirId)
        {
            // Konsiyerj modu: yalnızca misafir araçları
            object misafirSonucu = ad switch
            {
                "otel_bilgisi" => OtelBilgisi(),
                "ekstra_hizmetler" => await EkstraHizmetlerAsync(),
                "uygun_odalari_bul" => await UygunOdalarAsync(Tarih(a, "giris") ?? bugun, Tarih(a, "cikis") ?? bugun.AddDays(1),
                                           Sayi(a, "yetiskin", 2), Sayi(a, "cocuk", 0), Metin(a, "manzara"), odaNumaralari: false),
                "rezervasyonlarim" => await RezervasyonlarimAsync(misafirId),
                "gec_cikis_kontrol" => await GecCikisKontrolAsync(misafirId, Metin(a, "rezervasyon_no")),
                _ => new { hata = "Bu bilgiye erişim yetkim yok." }
            };
            return JsonSerializer.Serialize(misafirSonucu, JsonAyar);
        }

        object sonuc = ad switch
        {
            "bugunun_ozeti" => await BugununOzetiAsync(),
            "uygun_odalari_bul" => await UygunOdalarAsync(Tarih(a, "giris") ?? bugun, Tarih(a, "cikis") ?? bugun.AddDays(1),
                                       Sayi(a, "yetiskin", 2), Sayi(a, "cocuk", 0), Metin(a, "manzara")),
            "doluluk_getir" => await DolulukAsync(Tarih(a, "baslangic") ?? bugun, Tarih(a, "bitis") ?? bugun.AddDays(6)),
            "doluluk_tahmini" => await TahminAsync(Sayi(a, "gun_sayisi", 7)),
            "gelir_ozeti" => await GelirAsync(Tarih(a, "baslangic") ?? new DateOnly(bugun.Year, bugun.Month, 1), Tarih(a, "bitis") ?? bugun),
            "gunluk_hareketler" => await GunlukHareketlerAsync(Tarih(a, "tarih") ?? bugun),
            "misafir_ara" => await MisafirAraAsync(Metin(a, "metin") ?? ""),
            "rezervasyon_getir" => await RezervasyonGetirAsync(Metin(a, "rezervasyon_no") ?? ""),
            _ => new { hata = $"Bilinmeyen araç: {ad}" }
        };

        return JsonSerializer.Serialize(sonuc, JsonAyar);
    }

    // ------------------------------------------------------------------ Araçlar

    private static async Task<object> BugununOzetiAsync()
    {
        var o = await new GostergePaneliServisi().OzetGetirAsync(tahminDahil: false);
        return new
        {
            tarih = Gun(RezervasyonServisi.Bugun),
            toplam_oda = o.ToplamOda,
            dolu_oda = o.DoluOda,
            doluluk_yuzde = o.ToplamOda == 0 ? 0 : Math.Round(100.0 * o.DoluOda / o.ToplamOda),
            bugun_giris = o.BugunGiris,
            bugun_giris_yapilan = o.BugunGirisTamamlanan,
            bugun_cikis = o.BugunCikis,
            bugun_cikis_yapilan = o.BugunCikisTamamlanan,
            bu_gece_oda_geliri_tl = o.BuGeceOdaGeliri
        };
    }

    private async Task<object> UygunOdalarAsync(DateOnly giris, DateOnly cikis, int yetiskin, int cocuk, string? manzara,
        bool odaNumaralari = true)
    {
        if (cikis <= giris) return new { hata = "Çıkış tarihi girişten sonra olmalı." };
        if (giris < RezervasyonServisi.Bugun) return new { hata = "Giriş tarihi geçmişte olamaz." };

        var odalar = await _rezervasyon.UygunOdalarAsync(giris, cikis, yetiskin, cocuk);
        if (manzara is "Deniz" or "Bahce")
            odalar = odalar.Where(u => u.Oda.Manzara.ToString() == manzara).ToList();

        return new
        {
            giris = Gun(giris),
            cikis = Gun(cikis),
            gece = cikis.DayNumber - giris.DayNumber,
            kisi = $"{yetiskin} yetişkin, {cocuk} çocuk",
            toplam_musait_oda = odalar.Count,
            oda_tipleri = odalar
                .GroupBy(u => u.Oda.OdaTipi.Ad)
                .Select(g => new
                {
                    oda_tipi = g.Key,
                    manzara = g.First().Oda.Manzara == Manzara.Deniz ? "Deniz" : "Bahçe",
                    kapasite = g.First().Oda.OdaTipi.Kapasite,
                    musait_oda_sayisi = g.Count(),
                    ornek_oda_numaralari = odaNumaralari ? g.Take(6).Select(u => u.Oda.OdaNo).ToList() : null,
                    toplam_fiyat_tl_kdv_haric = g.First().Toplam,
                    gecelik_ortalama_tl = Math.Round(g.First().Toplam / g.First().Gece)
                })
                .OrderBy(x => x.toplam_fiyat_tl_kdv_haric)
                .ToList()
        };
    }

    private static async Task<object> DolulukAsync(DateOnly baslangic, DateOnly bitis)
    {
        if (bitis < baslangic) (baslangic, bitis) = (bitis, baslangic);
        if (bitis.DayNumber - baslangic.DayNumber > 91) bitis = baslangic.AddDays(91);
        var sonGun = bitis.AddDays(1);

        await using var db = new OtelDbContext();
        int toplamOda = await db.Odalar.CountAsync();
        var rez = await db.Rezervasyonlar.AsNoTracking()
            .Where(r => r.Durum != RezervasyonDurumu.Iptal && r.GirisTarihi < sonGun && r.CikisTarihi > baslangic)
            .Select(r => new { r.GirisTarihi, r.CikisTarihi })
            .ToListAsync();

        var gunler = new List<object>();
        double toplam = 0;
        int n = 0;
        for (var g = baslangic; g <= bitis; g = g.AddDays(1))
        {
            int dolu = rez.Count(r => r.GirisTarihi <= g && r.CikisTarihi > g);
            double yuzde = toplamOda == 0 ? 0 : Math.Round(100.0 * dolu / toplamOda, 1);
            toplam += yuzde; n++;
            gunler.Add(new { tarih = Gun(g), dolu_oda = dolu, doluluk_yuzde = yuzde });
        }

        return new
        {
            toplam_oda = toplamOda,
            ortalama_doluluk_yuzde = n == 0 ? 0 : Math.Round(toplam / n, 1),
            not = baslangic > RezervasyonServisi.Bugun ? "Gelecek tarihler yalnızca şu ana kadarki kesin rezervasyonları içerir; tahmin için doluluk_tahmini aracını kullan." : null,
            gunler
        };
    }

    private static async Task<object> TahminAsync(int gunSayisi)
    {
        var t = await TahminServisi.TahminEtAsync(gunSayisi);
        return new
        {
            model = "ML.NET SDCA regresyon (ay, haftanın günü ve şu ana kadarki rezervasyonlara göre)",
            son_45_gun_ortalama_hata_yuzde_puan = Math.Round(t.OrtalamaHataYuzde, 1),
            gunler = t.Gunler.Select(g => new
            {
                tarih = Gun(g.Tarih),
                kesin_rezervasyon_yuzde = Math.Round(g.RezerveOran * 100),
                tahmini_doluluk_yuzde = Math.Round(g.TahminOran * 100)
            }).ToList()
        };
    }

    private static async Task<object> GelirAsync(DateOnly baslangic, DateOnly bitis)
    {
        if (bitis < baslangic) (baslangic, bitis) = (bitis, baslangic);
        var bas = baslangic.ToDateTime(TimeOnly.MinValue, DateTimeKind.Local).ToUniversalTime();
        var bit = bitis.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Local).ToUniversalTime();

        await using var db = new OtelDbContext();
        var faturalar = await db.Faturalar.AsNoTracking()
            .Where(f => f.KesimTarihi >= bas && f.KesimTarihi < bit)
            .Select(f => new
            {
                f.AraToplam,
                f.Kdv,
                f.Toplam,
                Konaklama = f.Rezervasyon.ToplamTutar,
                f.Rezervasyon.GirisTarihi,
                f.Rezervasyon.CikisTarihi,
                Tip = f.Rezervasyon.Oda.OdaTipi.Ad
            })
            .ToListAsync();

        var konaklama = faturalar.Sum(f => f.Konaklama);
        var gece = faturalar.Sum(f => f.CikisTarihi.DayNumber - f.GirisTarihi.DayNumber);

        return new
        {
            baslangic = Gun(baslangic),
            bitis = Gun(bitis),
            fatura_sayisi = faturalar.Count,
            toplam_gelir_kdv_dahil_tl = faturalar.Sum(f => f.Toplam),
            toplam_gelir_kdv_haric_tl = faturalar.Sum(f => f.AraToplam),
            kdv_tl = faturalar.Sum(f => f.Kdv),
            konaklama_geliri_tl = konaklama,
            ekstra_hizmet_geliri_tl = faturalar.Sum(f => f.AraToplam) - konaklama,
            satilan_oda_gecesi = gece,
            ortalama_gecelik_fiyat_tl = gece == 0 ? 0 : Math.Round(konaklama / gece),
            oda_tipine_gore = faturalar
                .GroupBy(f => f.Tip)
                .Select(g => new { oda_tipi = g.Key, fatura = g.Count(), gelir_kdv_haric_tl = g.Sum(x => x.AraToplam) })
                .OrderByDescending(x => x.gelir_kdv_haric_tl)
                .ToList(),
            not = "Gelir, çıkışta kesilen faturalara göre hesaplanır; henüz çıkış yapmamış misafirler dahil değildir."
        };
    }

    private static async Task<object> GunlukHareketlerAsync(DateOnly tarih)
    {
        await using var db = new OtelDbContext();
        var liste = await db.Rezervasyonlar.AsNoTracking()
            .Include(r => r.Misafir)
            .Include(r => r.Oda)
            .Where(r => r.Durum != RezervasyonDurumu.Iptal && (r.GirisTarihi == tarih || r.CikisTarihi == tarih))
            .OrderBy(r => r.Oda.OdaNo)
            .ToListAsync();

        object Satir(Rezervasyon r) => new
        {
            oda = r.Oda.OdaNo,
            misafir = r.Misafir.AdSoyad,
            vip = r.Misafir.VipMi,
            rezervasyon_no = r.RezervasyonNo,
            durum = r.DurumAdi,
            gece = r.GeceSayisi
        };

        var girisler = liste.Where(r => r.GirisTarihi == tarih).Select(Satir).ToList();
        var cikislar = liste.Where(r => r.CikisTarihi == tarih).Select(Satir).ToList();

        return new { tarih = Gun(tarih), giris_sayisi = girisler.Count, cikis_sayisi = cikislar.Count, girisler, cikislar };
    }

    private async Task<object> MisafirAraAsync(string metin)
    {
        var misafirler = await _rezervasyon.MisafirAraAsync(metin);
        if (misafirler.Count == 0) return new { sonuc = "Misafir bulunamadı." };

        var idler = misafirler.Take(5).Select(m => m.Id).ToList();
        await using var db = new OtelDbContext();
        var rezler = await db.Rezervasyonlar.AsNoTracking()
            .Include(r => r.Oda)
            .Where(r => idler.Contains(r.MisafirId))
            .OrderByDescending(r => r.GirisTarihi)
            .ToListAsync();

        return new
        {
            bulunan = misafirler.Count,
            misafirler = misafirler.Take(5).Select(m => new
            {
                ad_soyad = m.AdSoyad,
                vip = m.VipMi,
                uyruk = m.Uyruk,
                telefon = m.Telefon,
                eposta = m.Eposta,
                konaklama_sayisi = rezler.Count(r => r.MisafirId == m.Id && r.Durum == RezervasyonDurumu.Tamamlandi),
                notlar = m.Notlar,
                son_rezervasyonlar = rezler.Where(r => r.MisafirId == m.Id).Take(5).Select(r => new
                {
                    rezervasyon_no = r.RezervasyonNo,
                    oda = r.Oda.OdaNo,
                    giris = Gun(r.GirisTarihi),
                    cikis = Gun(r.CikisTarihi),
                    durum = r.DurumAdi,
                    tutar_tl = r.ToplamTutar
                }).ToList()
            }).ToList()
        };
    }

    private async Task<object> RezervasyonGetirAsync(string no)
    {
        no = no.Trim().ToUpperInvariant();
        await using var db = new OtelDbContext();
        var id = await db.Rezervasyonlar.Where(r => r.RezervasyonNo == no).Select(r => (int?)r.Id).FirstOrDefaultAsync();
        if (id is null) return new { sonuc = $"{no} numaralı rezervasyon bulunamadı." };

        var r = await _rezervasyon.DetayGetirAsync(id.Value);
        return new
        {
            rezervasyon_no = r.RezervasyonNo,
            durum = r.DurumAdi,
            misafir = r.Misafir.AdSoyad,
            oda = $"{r.Oda.OdaNo} ({r.Oda.OdaTipi.Ad})",
            giris = Gun(r.GirisTarihi),
            cikis = Gun(r.CikisTarihi),
            gece = r.GeceSayisi,
            kisi = $"{r.Yetiskin} yetişkin, {r.Cocuk} çocuk",
            kanal = r.Kanal.ToString(),
            gecelik_fiyat_tl = r.GecelikFiyat,
            konaklama_tutari_tl = r.ToplamTutar,
            ekstralar = r.Ekstralar.Select(e => new { hizmet = e.EkstraHizmet.Ad, adet = e.Adet, tutar_tl = e.Tutar }).ToList(),
            odenen_tl = r.OdenenTutar,
            fatura_no = r.Fatura?.FaturaNo,
            notlar = r.Notlar
        };
    }

    // ------------------------------------------------------------------ Konsiyerj araçları

    private static object OtelBilgisi() => new
    {
        otel = "Solenna Bay Hotel & Spa",
        adres = "Gümbet Mah. Sahil Cad. No: 12, 48400 Bodrum / Muğla",
        giris_saati = "14:00 (erken giriş müsaitliğe bağlı, ücretsiz)",
        cikis_saati = "12:00",
        gec_cikis = "16:00'ya kadar, ₺900 (odaya aynı gün yeni misafir gelmiyorsa)",
        kahvalti = "07:30–10:30 açık büfe; Suit odalarda dahil, diğer odalarda kişi başı ₺650",
        restoran = "Gün Batımı İskelesi, akşam 19:00–23:00, Ege mutfağı; rezervasyon önerilir",
        spa = "09:00–21:00; Ege masajı, hamam, sauna; masaj için önceden randevu",
        havuz_ve_plaj = "Özel plaj ve açık havuz 08:00–19:00; şezlong ve havlu ücretsiz",
        transfer = "Milas-Bodrum Havalimanı yaklaşık 35 dakika; özel araçla transfer ₺1.400",
        otopark = "Ücretsiz açık otopark",
        wifi = "Tüm alanlarda ücretsiz Wi-Fi",
        evcil_hayvan = "Evcil hayvan kabul edilmemektedir",
        iptal_kurali = $"Girişe {MisafirServisi.UcretsizIptalGun} gün kalana kadar uygulamadan ücretsiz iptal; sonrasında resepsiyonla iletişim",
        iletisim = "Resepsiyon 7/24 · info@solennabay.com"
    };

    private static async Task<object> EkstraHizmetlerAsync()
    {
        await using var db = new OtelDbContext();
        var liste = await db.EkstraHizmetler.AsNoTracking().Where(h => h.AktifMi).OrderBy(h => h.Fiyat).ToListAsync();
        return new { hizmetler = liste.Select(h => new { hizmet = h.Ad, fiyat_tl = h.Fiyat }).ToList() };
    }

    private async Task<object> RezervasyonlarimAsync(int misafirId)
    {
        var liste = await new MisafirServisi().RezervasyonlarimAsync(misafirId);
        if (liste.Count == 0) return new { sonuc = "Henüz rezervasyonunuz yok." };
        return new
        {
            rezervasyonlar = liste.Take(10).Select(r => new
            {
                rezervasyon_no = r.RezervasyonNo,
                durum = r.DurumAdi,
                oda = $"{r.Oda.OdaNo} · {r.Oda.OdaTipi.Ad}",
                giris = Gun(r.GirisTarihi),
                cikis = Gun(r.CikisTarihi),
                gece = r.GeceSayisi,
                konaklama_tutari_tl = r.ToplamTutar,
                odenen_tl = r.OdenenTutar,
                ekstralar = r.Ekstralar.Select(e => e.EkstraHizmet.Ad).ToList()
            }).ToList()
        };
    }

    private static async Task<object> GecCikisKontrolAsync(int misafirId, string? no)
    {
        await using var db = new OtelDbContext();
        var bugun = RezervasyonServisi.Bugun;
        IQueryable<Rezervasyon> q = db.Rezervasyonlar.AsNoTracking()
            .Where(x => x.MisafirId == misafirId && x.Durum != RezervasyonDurumu.Iptal && x.Durum != RezervasyonDurumu.Tamamlandi);
        if (!string.IsNullOrWhiteSpace(no))
        {
            var n = no.Trim().ToUpperInvariant();
            q = q.Where(x => x.RezervasyonNo == n);
        }
        var r = await q.Where(x => x.CikisTarihi >= bugun).OrderBy(x => x.GirisTarihi).FirstOrDefaultAsync();
        if (r is null) return new { sonuc = "Aktif veya yaklaşan bir rezervasyonunuz bulunamadı." };

        // Aynı odaya çıkış günü giriş yapacak başka bir misafir var mı?
        bool yeniMisafirVar = await db.Rezervasyonlar.AnyAsync(x =>
            x.OdaId == r.OdaId && x.Id != r.Id && x.Durum != RezervasyonDurumu.Iptal && x.GirisTarihi == r.CikisTarihi);
        var ucret = await db.EkstraHizmetler.Where(h => h.Kategori == EkstraKategori.GecCikis).Select(h => (decimal?)h.Fiyat).FirstOrDefaultAsync();

        return new
        {
            rezervasyon_no = r.RezervasyonNo,
            cikis_tarihi = Gun(r.CikisTarihi),
            gec_cikis_mumkun = !yeniMisafirVar,
            saat = "16:00'ya kadar",
            ucret_tl = ucret ?? 900,
            aciklama = yeniMisafirVar
                ? "Odanıza aynı gün yeni misafir giriş yapacağı için geç çıkış mümkün değil; bagajlarınızı resepsiyonda ücretsiz saklayabiliriz."
                : "Geç çıkış mümkün; Rezervasyonlarım sayfasından 'Geç Çıkış' hizmetini ekleyebilirsiniz."
        };
    }

    // ------------------------------------------------------------------ Yardımcılar

    private static string Gun(DateOnly g) => $"{g:yyyy-MM-dd} {g.ToString("dddd", Bicimler.Tr)}";

    private static string? Metin(JsonObject a, string anahtar) =>
        a[anahtar] is JsonValue v ? v.ToString() : null;

    private static int Sayi(JsonObject a, string anahtar, int varsayilan)
    {
        if (a[anahtar] is not JsonValue v) return varsayilan;
        if (v.TryGetValue<int>(out var i)) return i;
        if (v.TryGetValue<double>(out var d)) return (int)d;
        return int.TryParse(v.ToString(), out var s) ? s : varsayilan;
    }

    private static DateOnly? Tarih(JsonObject a, string anahtar)
    {
        var metin = Metin(a, anahtar);
        if (string.IsNullOrWhiteSpace(metin)) return null;
        if (DateOnly.TryParseExact(metin.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var t)) return t;
        if (DateOnly.TryParse(metin, Bicimler.Tr, DateTimeStyles.None, out t)) return t;
        return null;
    }
}
