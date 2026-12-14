using Microsoft.EntityFrameworkCore;
using SolennaBay.Data;
using SolennaBay.Models;

namespace SolennaBay.Services;

public record FiyatDegisikligi(int Id, decimal YeniDeger);
public record EkstraDegisikligi(int Id, decimal Fiyat, bool Aktif);

/// <summary>Bir işlem geçmişi satırı, işlemi yapan kişinin adıyla birlikte.</summary>
public record GecmisSatiri(DateTime Zaman, string Kisi, string KisiAlt, IslemTuru Islem, string Aciklama, int? RezervasyonId);

public record GecmisFiltresi(int? KullaniciId, IslemTuru? Tur, string? Arama, int GunSayisi);

/// <summary>Ayarlar ekranı: fiyatlar (oda tipi, sezon, ekstra hizmet) ve işlem geçmişi sorguları.</summary>
public class AyarServisi
{
    // ------------------------------------------------------------------ Fiyatlar

    public async Task<(List<OdaTipi> Tipler, List<SezonFiyati> Sezonlar, List<EkstraHizmet> Ekstralar)> FiyatlarAsync()
    {
        await using var db = new OtelDbContext();
        var tipler = await db.OdaTipleri.AsNoTracking().Include(t => t.Odalar).OrderBy(t => t.TabanFiyat).ToListAsync();
        var sezonlar = await db.SezonFiyatlari.AsNoTracking().OrderBy(s => s.Baslangic).ToListAsync();
        var ekstralar = await db.EkstraHizmetler.AsNoTracking().OrderBy(e => e.Kategori).ThenBy(e => e.Ad).ToListAsync();
        return (tipler, sezonlar, ekstralar);
    }

    /// <summary>
    /// Değişen fiyatları tek seferde kaydeder ve her değişikliği işlem geçmişine yazar.
    /// Mevcut rezervasyonların fiyatı değişmez (rezervasyon anında sabitlenir); yeni fiyat yeni rezervasyonlara uygulanır.
    /// </summary>
    /// <returns>Kaydedilen değişiklik sayısı</returns>
    public async Task<int> FiyatlariKaydetAsync(
        List<FiyatDegisikligi> odaTipleri, List<FiyatDegisikligi> sezonlar, List<EkstraDegisikligi> ekstralar)
    {
        if (odaTipleri.Any(d => d.YeniDeger < 500 || d.YeniDeger > 200_000))
            throw new IsKuraliHatasi(Dil.T("Oda taban fiyatı ₺500 ile ₺200.000 arasında olmalı."));
        if (sezonlar.Any(d => d.YeniDeger < 0.5m || d.YeniDeger > 3m))
            throw new IsKuraliHatasi(Dil.T("Sezon katsayısı 0,50 ile 3,00 arasında olmalı."));
        if (ekstralar.Any(d => d.Fiyat < 0 || d.Fiyat > 100_000))
            throw new IsKuraliHatasi(Dil.T("Ekstra hizmet fiyatı ₺0 ile ₺100.000 arasında olmalı."));

        await using var db = new OtelDbContext();
        int sayi = 0;

        foreach (var d in odaTipleri)
        {
            var t = await db.OdaTipleri.FirstAsync(x => x.Id == d.Id);
            if (t.TabanFiyat == d.YeniDeger) continue;
            IslemGunlugu.Ekle(db, IslemTuru.Fiyat,
                $"{t.Ad} taban fiyatı güncellendi · {IslemGunlugu.TL(t.TabanFiyat)} → {IslemGunlugu.TL(d.YeniDeger)}");
            t.TabanFiyat = d.YeniDeger;
            sayi++;
        }

        foreach (var d in sezonlar)
        {
            var s = await db.SezonFiyatlari.FirstAsync(x => x.Id == d.Id);
            if (s.Carpan == d.YeniDeger) continue;
            IslemGunlugu.Ekle(db, IslemTuru.Fiyat,
                $"{s.Ad} sezon katsayısı güncellendi · ×{s.Carpan.ToString("0.00", Bicimler.Tr)} → ×{d.YeniDeger.ToString("0.00", Bicimler.Tr)}");
            s.Carpan = d.YeniDeger;
            sayi++;
        }

        foreach (var d in ekstralar)
        {
            var e = await db.EkstraHizmetler.FirstAsync(x => x.Id == d.Id);
            if (e.Fiyat != d.Fiyat)
            {
                IslemGunlugu.Ekle(db, IslemTuru.Fiyat,
                    $"{e.Ad} fiyatı güncellendi · {IslemGunlugu.TL(e.Fiyat)} → {IslemGunlugu.TL(d.Fiyat)}");
                e.Fiyat = d.Fiyat;
                sayi++;
            }
            if (e.AktifMi != d.Aktif)
            {
                IslemGunlugu.Ekle(db, IslemTuru.Fiyat, $"{e.Ad} {(d.Aktif ? "satışa açıldı" : "satıştan kaldırıldı")}");
                e.AktifMi = d.Aktif;
                sayi++;
            }
        }

        await db.SaveChangesAsync();
        return sayi;
    }

    /// <param name="odaTipiId">Yalnızca belirli bir oda tipine uygulanan sezon (silmeyi geri alırken korunur).</param>
    /// <param name="geriYukleme">Silinen sezon geri getiriliyorsa işlem geçmişine öyle yazılır.</param>
    public async Task SezonEkleAsync(string ad, DateOnly baslangic, DateOnly bitis, decimal carpan,
        int? odaTipiId = null, bool geriYukleme = false)
    {
        ad = ad.Trim();
        if (ad.Length < 2) throw new IsKuraliHatasi(Dil.T("Sezon adı girin. Ör: Bayram 2027"));
        if (bitis < baslangic) throw new IsKuraliHatasi(Dil.T("Sezonun bitiş tarihi başlangıçtan önce olamaz."));
        if (carpan < 0.5m || carpan > 3m) throw new IsKuraliHatasi(Dil.T("Sezon katsayısı 0,50 ile 3,00 arasında olmalı."));

        await using var db = new OtelDbContext();
        var cakisan = await db.SezonFiyatlari.FirstOrDefaultAsync(s => s.Baslangic <= bitis && s.Bitis >= baslangic);
        if (cakisan is not null)
            throw new IsKuraliHatasi(Dil.F("Bu tarihler \"{0}\" sezonuyla çakışıyor ", cakisan.Ad) +
                                     $"({cakisan.Baslangic:dd.MM.yyyy} – {cakisan.Bitis:dd.MM.yyyy}).");

        db.SezonFiyatlari.Add(new SezonFiyati
            { Ad = ad, Baslangic = baslangic, Bitis = bitis, Carpan = carpan, OdaTipiId = odaTipiId });
        IslemGunlugu.Ekle(db, IslemTuru.Fiyat,
            $"{(geriYukleme ? "Silinen sezon geri yüklendi" : "Yeni sezon eklendi")} · {ad} · " +
            $"{baslangic:dd.MM.yyyy} – {bitis:dd.MM.yyyy} · ×{carpan.ToString("0.00", Bicimler.Tr)}");
        await db.SaveChangesAsync();
    }

    /// <summary>Sezonu siler. Alınmış rezervasyonların fiyatı değişmez (rezervasyon anında sabitlenmişti).</summary>
    /// <returns>Silinen sezon (silmeyi geri almak için)</returns>
    public async Task<SezonFiyati> SezonSilAsync(int sezonId)
    {
        await using var db = new OtelDbContext();
        var s = await db.SezonFiyatlari.FirstAsync(x => x.Id == sezonId);
        db.SezonFiyatlari.Remove(s);
        IslemGunlugu.Ekle(db, IslemTuru.Fiyat, $"Sezon silindi · {s.Ad} · {s.Baslangic:dd.MM.yyyy} – {s.Bitis:dd.MM.yyyy}");
        await db.SaveChangesAsync();
        return s;
    }

    public async Task EkstraHizmetEkleAsync(string ad, EkstraKategori kategori, decimal fiyat,
        bool aktif = true, bool geriYukleme = false)
    {
        ad = ad.Trim();
        if (ad.Length < 2) throw new IsKuraliHatasi(Dil.T("Hizmet adı girin. Ör: Tekne turu (yarım gün)"));
        if (fiyat < 0 || fiyat > 100_000) throw new IsKuraliHatasi(Dil.T("Hizmet fiyatı ₺0 ile ₺100.000 arasında olmalı."));

        await using var db = new OtelDbContext();
        if (await db.EkstraHizmetler.AnyAsync(e => e.Ad.ToLower() == ad.ToLower()))
            throw new IsKuraliHatasi(Dil.T("Bu adla bir hizmet zaten var."));

        db.EkstraHizmetler.Add(new EkstraHizmet { Ad = ad, Kategori = kategori, Fiyat = fiyat, AktifMi = aktif });
        IslemGunlugu.Ekle(db, IslemTuru.Fiyat,
            $"{(geriYukleme ? "Silinen ekstra hizmet geri yüklendi" : "Yeni ekstra hizmet eklendi")} · {ad} · {IslemGunlugu.TL(fiyat)}");
        await db.SaveChangesAsync();
    }

    /// <summary>
    /// Hiç satılmamış hizmeti siler. Satılmış hizmet folyo ve faturalarda geçtiği için silinemez;
    /// onun yerine satıştan kaldırılır ("Satışta" kutusu).
    /// </summary>
    /// <returns>Silinen hizmet (silmeyi geri almak için)</returns>
    public async Task<EkstraHizmet> EkstraHizmetSilAsync(int hizmetId)
    {
        await using var db = new OtelDbContext();
        var e = await db.EkstraHizmetler.FirstAsync(x => x.Id == hizmetId);
        if (await db.RezervasyonEkstralari.AnyAsync(x => x.EkstraHizmetId == hizmetId))
            throw new IsKuraliHatasi(Dil.F("\"{0}\" daha önce satıldığı için geçmiş folyo ve faturalarda yer alıyor, silinemez. ", e.Ad) +
                                     Dil.T("\"Satışta\" kutusunun işaretini kaldırıp kaydederek satıştan kaldırabilirsiniz."));

        db.EkstraHizmetler.Remove(e);
        IslemGunlugu.Ekle(db, IslemTuru.Fiyat, $"Ekstra hizmet silindi · {e.Ad}");
        await db.SaveChangesAsync();
        return e;
    }

    // ------------------------------------------------------------------ İşlem geçmişi

    public async Task<List<GecmisSatiri>> GecmisAsync(GecmisFiltresi f, int enFazla = 400)
    {
        await using var db = new OtelDbContext();
        IQueryable<IslemKaydi> q = db.IslemGecmisi.AsNoTracking();

        if (f.GunSayisi > 0)
        {
            var sinir = DateTime.Today.AddDays(-(f.GunSayisi - 1)).ToUniversalTime();
            q = q.Where(i => i.Zaman >= sinir);
        }
        if (f.KullaniciId is not null) q = q.Where(i => i.KullaniciId == f.KullaniciId);
        if (f.Tur is not null) q = q.Where(i => i.Islem == f.Tur);
        if (!string.IsNullOrWhiteSpace(f.Arama))
        {
            var desen = $"%{f.Arama.Trim()}%";
            q = q.Where(i => EF.Functions.ILike(i.Aciklama, desen));
        }

        var kayitlar = await q.OrderByDescending(i => i.Zaman).ThenByDescending(i => i.Id).Take(enFazla).ToListAsync();
        return await AdlandirAsync(db, kayitlar);
    }

    /// <summary>Folyodaki "İşlem geçmişi" bölümü için: bir rezervasyonun tüm kayıtları (eskiden yeniye).</summary>
    public async Task<List<GecmisSatiri>> RezervasyonGecmisiAsync(int rezervasyonId)
    {
        await using var db = new OtelDbContext();
        var kayitlar = await db.IslemGecmisi.AsNoTracking()
            .Where(i => i.RezervasyonId == rezervasyonId)
            .OrderBy(i => i.Zaman).ThenBy(i => i.Id)
            .ToListAsync();
        return await AdlandirAsync(db, kayitlar);
    }

    /// <summary>Kayıtlardaki kullanıcı numaralarını kişi adlarına çevirir (personel ya da online misafir).</summary>
    private static async Task<List<GecmisSatiri>> AdlandirAsync(OtelDbContext db, List<IslemKaydi> kayitlar)
    {
        var idler = kayitlar.Where(k => k.KullaniciId != null).Select(k => k.KullaniciId!.Value).Distinct().ToList();

        var personel = await db.Personel.AsNoTracking()
            .Where(p => idler.Contains(p.KullaniciId))
            .Select(p => new { p.KullaniciId, p.Ad, p.Soyad, p.Gorev, p.Kullanici.AktifMi })
            .ToDictionaryAsync(p => p.KullaniciId);
        var misafirler = await db.Misafirler.AsNoTracking()
            .Where(m => m.KullaniciId != null && idler.Contains(m.KullaniciId.Value))
            .Select(m => new { KullaniciId = m.KullaniciId!.Value, m.Ad, m.Soyad })
            .ToDictionaryAsync(m => m.KullaniciId);

        return kayitlar.Select(k =>
        {
            string kisi, alt;
            if (k.KullaniciId is int id && personel.TryGetValue(id, out var p))
            {
                kisi = $"{p.Ad} {p.Soyad}";
                alt = p.AktifMi ? p.Gorev : $"{p.Gorev} · ayrıldı";
            }
            else if (k.KullaniciId is int mid && misafirler.TryGetValue(mid, out var m))
            {
                kisi = $"{m.Ad} {m.Soyad}";
                alt = "Misafir · online";
            }
            else
            {
                kisi = k.Islem is IslemTuru.Rezervasyon or IslemTuru.Iptal ? "Online misafir" : "Sistem";
                alt = k.Islem is IslemTuru.Rezervasyon or IslemTuru.Iptal ? "Web sitesi" : "";
            }
            return new GecmisSatiri(k.Zaman, kisi, alt, k.Islem, k.Aciklama, k.RezervasyonId);
        }).ToList();
    }
}
