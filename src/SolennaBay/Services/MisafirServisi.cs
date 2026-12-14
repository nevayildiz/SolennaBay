using Microsoft.EntityFrameworkCore;
using SolennaBay.Data;
using SolennaBay.Models;

namespace SolennaBay.Services;

public record KayitIstegi(
    string Ad, string Soyad, string Eposta, string? Telefon,
    bool TurkVatandasi, string? TcKimlikNo, string? PasaportNo, string? Uyruk, string Sifre);

/// <summary>Tarih kaydırınca daha uygun fiyat varsa misafire gösterilen öneri.</summary>
public record TarihOnerisi(DateOnly Giris, DateOnly Cikis, decimal GecelikOrtalama, int IndirimYuzde);

/// <summary>
/// Misafir uygulamasının işlemleri. Her işlemde rezervasyonun gerçekten o misafire ait olduğu
/// kontrol edilir; misafir başkasının rezervasyonunu göremez ve değiştiremez.
/// </summary>
public class MisafirServisi
{
    public const int UcretsizIptalGun = 2;

    private readonly RezervasyonServisi _rezervasyon = new();

    // ------------------------------------------------------------------ Kayıt

    public async Task KayitOlAsync(KayitIstegi k)
    {
        var eposta = k.Eposta.Trim().ToLowerInvariant();

        if (string.IsNullOrWhiteSpace(k.Ad) || string.IsNullOrWhiteSpace(k.Soyad))
            throw new IsKuraliHatasi(Dil.T("Ad ve soyad zorunludur."));
        if (!eposta.Contains('@') || !eposta.Contains('.'))
            throw new IsKuraliHatasi(Dil.T("Geçerli bir e-posta adresi girin."));
        if (k.Sifre.Length < 6)
            throw new IsKuraliHatasi(Dil.T("Şifre en az 6 karakter olmalı."));
        if (k.TurkVatandasi && !Misafir.TcKimlikGecerliMi(k.TcKimlikNo?.Trim()))
            throw new IsKuraliHatasi(Dil.T("T.C. kimlik numarası geçersiz."));
        if (!k.TurkVatandasi && (string.IsNullOrWhiteSpace(k.PasaportNo) || string.IsNullOrWhiteSpace(k.Uyruk)))
            throw new IsKuraliHatasi(Dil.T("Pasaport numarası ve uyruk zorunludur."));

        await using var db = new OtelDbContext();
        await using var islem = await db.Database.BeginTransactionAsync();

        if (await db.Kullanicilar.AnyAsync(x => x.Eposta == eposta))
            throw new IsKuraliHatasi(Dil.T("Bu e-posta adresiyle zaten bir hesap var. Giriş yapmayı deneyin."));

        // Daha önce resepsiyondan kaydedilmiş bir misafirse aynı kaydı hesaba bağla (geçmiş konaklamaları görünsün)
        var tc = k.TcKimlikNo?.Trim();
        var pasaport = k.PasaportNo?.Trim();
        Misafir? misafir = k.TurkVatandasi
            ? await db.Misafirler.FirstOrDefaultAsync(m => m.TcKimlikNo == tc)
            : await db.Misafirler.FirstOrDefaultAsync(m => m.PasaportNo == pasaport);

        if (misafir?.KullaniciId is not null)
            throw new IsKuraliHatasi(Dil.T("Bu kimlik bilgisiyle zaten bir hesap açılmış. Giriş yapmayı deneyin."));

        var kullanici = new Kullanici
        {
            Eposta = eposta,
            SifreHash = KimlikDogrulamaServisi.SifreHashle(k.Sifre),
            Rol = KullaniciRolu.Misafir
        };
        db.Kullanicilar.Add(kullanici);
        await db.SaveChangesAsync();

        if (misafir is null)
        {
            db.Misafirler.Add(new Misafir
            {
                KullaniciId = kullanici.Id,
                Ad = k.Ad.Trim(),
                Soyad = k.Soyad.Trim(),
                Eposta = eposta,
                Telefon = string.IsNullOrWhiteSpace(k.Telefon) ? null : k.Telefon.Trim(),
                TcKimlikNo = k.TurkVatandasi ? tc : null,
                PasaportNo = k.TurkVatandasi ? null : pasaport,
                Uyruk = k.TurkVatandasi ? "Türkiye" : k.Uyruk!.Trim()
            });
        }
        else
        {
            misafir.KullaniciId = kullanici.Id;
            misafir.Eposta ??= eposta;
            if (!string.IsNullOrWhiteSpace(k.Telefon)) misafir.Telefon = k.Telefon.Trim();
        }

        await db.SaveChangesAsync();
        await islem.CommitAsync();
    }

    // ------------------------------------------------------------------ Bilgiler

    public async Task<List<OdaTipi>> OdaTipleriAsync()
    {
        await using var db = new OtelDbContext();
        return await db.OdaTipleri.AsNoTracking().OrderBy(t => t.TabanFiyat).ToListAsync();
    }

    public async Task<List<Rezervasyon>> RezervasyonlarimAsync(int misafirId)
    {
        await using var db = new OtelDbContext();
        return await db.Rezervasyonlar.AsNoTracking()
            .Include(r => r.Oda).ThenInclude(o => o.OdaTipi)
            .Include(r => r.Odemeler)
            .Include(r => r.Fatura)
            .Include(r => r.Ekstralar).ThenInclude(e => e.EkstraHizmet)
            .Where(r => r.MisafirId == misafirId)
            .OrderByDescending(r => r.GirisTarihi)
            .AsSplitQuery()
            .ToListAsync();
    }

    /// <summary>Aynı uzunlukta konaklama 1-2 gün önce/sonra daha ucuz mu? (sezon ve hafta sonu fiyatlarına göre)</summary>
    public async Task<TarihOnerisi?> DahaUygunTarihAsync(OdaTipi tip, DateOnly giris, DateOnly cikis, int yetiskin, int cocuk)
    {
        IFiyatHesaplayici fiyat = await SezonFiyatHesaplayici.OlusturAsync();
        int gece = cikis.DayNumber - giris.DayNumber;
        var simdiki = fiyat.ToplamFiyat(tip, giris, cikis, yetiskin, cocuk);

        TarihOnerisi? enIyi = null;
        foreach (var kaydir in new[] { -2, -1, 1, 2 })
        {
            var g = giris.AddDays(kaydir);
            if (g <= RezervasyonServisi.Bugun) continue;
            var t = fiyat.ToplamFiyat(tip, g, g.AddDays(gece), yetiskin, cocuk);
            int indirim = (int)Math.Round((1 - t / simdiki) * 100);
            if (indirim >= 5 && (enIyi is null || indirim > enIyi.IndirimYuzde))
                enIyi = new TarihOnerisi(g, g.AddDays(gece), Math.Round(t / gece), indirim);
        }
        return enIyi;
    }

    // ------------------------------------------------------------------ Online rezervasyon

    /// <summary>
    /// Seçilen oda tipinden boş bir oda atayıp online rezervasyon oluşturur. Bu arada oda başkası
    /// tarafından alınırsa aynı tipteki bir sonraki boş odayı dener.
    /// </summary>
    public async Task<Rezervasyon> OnlineRezervasyonAsync(int misafirId, int odaTipiId, DateOnly giris, DateOnly cikis,
        int yetiskin, int cocuk, decimal odeme, string? notlar)
    {
        var bosOdalar = (await _rezervasyon.UygunOdalarAsync(giris, cikis, yetiskin, cocuk))
            .Where(u => u.Oda.OdaTipiId == odaTipiId)
            .ToList();

        if (bosOdalar.Count == 0)
            throw new IsKuraliHatasi(Dil.T("Üzgünüz, bu oda tipinde seçtiğiniz tarihlerde boş oda kalmadı."));

        foreach (var u in bosOdalar.Take(5))
        {
            try
            {
                return await _rezervasyon.RezervasyonOlusturAsync(new YeniRezervasyonIstegi(
                    misafirId, u.Oda.Id, giris, cikis, yetiskin, cocuk,
                    Opsiyonlu: false, OnOdeme: odeme, Yontem: OdemeYontemi.Online, Notlar: notlar,
                    Kanal: RezervasyonKanali.Online));
            }
            catch (IsKuraliHatasi) when (u != bosOdalar.Last())
            {
                // Çakışma: sıradaki boş odayı dene
            }
        }
        throw new IsKuraliHatasi(Dil.T("Oda ayrılamadı, lütfen tekrar deneyin."));
    }

    // ------------------------------------------------------------------ Rezervasyon işlemleri (sahiplik kontrollü)

    private static async Task<Rezervasyon> SahipKontroluAsync(int misafirId, int rezervasyonId)
    {
        await using var db = new OtelDbContext();
        var r = await db.Rezervasyonlar.AsNoTracking().FirstOrDefaultAsync(x => x.Id == rezervasyonId);
        if (r is null || r.MisafirId != misafirId)
            throw new IsKuraliHatasi(Dil.T("Bu rezervasyon size ait değil."));
        return r;
    }

    public async Task IptalEtAsync(int misafirId, int rezervasyonId)
    {
        var r = await SahipKontroluAsync(misafirId, rezervasyonId);
        int kalanGun = r.GirisTarihi.DayNumber - RezervasyonServisi.Bugun.DayNumber;
        if (kalanGun < UcretsizIptalGun)
            throw new IsKuraliHatasi(Dil.F("Girişe {0} günden az kaldığı için online iptal yapılamıyor. Lütfen resepsiyonla iletişime geçin.", UcretsizIptalGun));

        await _rezervasyon.IptalEtAsync(rezervasyonId);
    }

    public async Task EkstraTalepEtAsync(int misafirId, int rezervasyonId, int hizmetId, int adet)
    {
        await SahipKontroluAsync(misafirId, rezervasyonId);
        await _rezervasyon.EkstraEkleAsync(rezervasyonId, hizmetId, adet, girisOncesiIzinli: true);
    }

    public async Task OnlineOdemeAsync(int misafirId, int rezervasyonId, decimal tutar)
    {
        await SahipKontroluAsync(misafirId, rezervasyonId);
        await _rezervasyon.OdemeAlAsync(rezervasyonId, tutar, OdemeYontemi.Online);
    }

    /// <summary>Online check-in: giriş günü geldiyse misafir resepsiyona uğramadan girişini yapar.</summary>
    public async Task OnlineCheckInAsync(int misafirId, int rezervasyonId)
    {
        await SahipKontroluAsync(misafirId, rezervasyonId);
        await _rezervasyon.CheckInAsync(rezervasyonId);
    }
}
