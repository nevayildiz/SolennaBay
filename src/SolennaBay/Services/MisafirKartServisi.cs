using Microsoft.EntityFrameworkCore;
using SolennaBay.Data;
using SolennaBay.Models;

namespace SolennaBay.Services;

/// <summary>Misafir listesindeki bir satırın özeti (konaklama istatistikleriyle).</summary>
public record MisafirOzeti(
    int Id, string Ad, string Soyad, string Uyruk, bool Vip, string? Telefon, bool HesabiVar,
    int KonaklamaSayisi, DateOnly? SonKonaklama, decimal ToplamHarcama, bool SuAnKonakliyor);

public record MisafirSayilari(int Toplam, int Vip, int Konaklayan, int Yabanci);

/// <summary>Personelin "Misafirler" ekranı için: misafir kartları, konaklama geçmişi, iletişim bilgisi güncelleme.</summary>
public class MisafirKartServisi
{
    public const string FiltreTumu = "Tumu";
    public const string FiltreVip = "VIP";
    public const string FiltreKonaklayan = "Konaklayan";
    public const string FiltreYabanci = "Yabanci";

    public async Task<MisafirSayilari> SayilarAsync()
    {
        await using var db = new OtelDbContext();
        return new MisafirSayilari(
            await db.Misafirler.CountAsync(),
            await db.Misafirler.CountAsync(m => m.VipMi),
            await db.Misafirler.CountAsync(m => m.Rezervasyonlar.Any(r => r.Durum == RezervasyonDurumu.Konakliyor)),
            await db.Misafirler.CountAsync(m => m.Uyruk != "Türkiye"));
    }

    public async Task<List<MisafirOzeti>> ListeleAsync(string? arama, string filtre)
    {
        var bugun = RezervasyonServisi.Bugun;
        await using var db = new OtelDbContext();
        IQueryable<Misafir> q = db.Misafirler.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(arama))
        {
            var desen = $"%{arama.Trim()}%";
            q = q.Where(m => EF.Functions.ILike(m.Ad + " " + m.Soyad, desen)
                             || EF.Functions.ILike(m.TcKimlikNo ?? "", desen)
                             || EF.Functions.ILike(m.PasaportNo ?? "", desen)
                             || EF.Functions.ILike(m.Telefon ?? "", desen)
                             || EF.Functions.ILike(m.Eposta ?? "", desen));
        }

        q = filtre switch
        {
            FiltreVip => q.Where(m => m.VipMi),
            FiltreKonaklayan => q.Where(m => m.Rezervasyonlar.Any(r => r.Durum == RezervasyonDurumu.Konakliyor)),
            FiltreYabanci => q.Where(m => m.Uyruk != "Türkiye"),
            _ => q
        };

        var liste = await q
            .Select(m => new
            {
                m.Id, m.Ad, m.Soyad, m.Uyruk, m.VipMi, m.Telefon,
                HesabiVar = m.KullaniciId != null,
                Konaklama = m.Rezervasyonlar.Count(r => r.Durum == RezervasyonDurumu.Tamamlandi
                                                        || r.Durum == RezervasyonDurumu.Konakliyor),
                Son = m.Rezervasyonlar
                    .Where(r => r.Durum != RezervasyonDurumu.Iptal && r.GirisTarihi <= bugun)
                    .Max(r => (DateOnly?)r.GirisTarihi),
                Harcama = m.Rezervasyonlar.Where(r => r.Fatura != null).Sum(r => r.Fatura!.Toplam),
                Konakliyor = m.Rezervasyonlar.Any(r => r.Durum == RezervasyonDurumu.Konakliyor)
            })
            // Önce şu an oteldekiler, sonra en son gelenler; hiç konaklamamışlar en sonda
            .OrderByDescending(x => x.Konakliyor)
            .ThenBy(x => x.Son == null)
            .ThenByDescending(x => x.Son)
            .ThenBy(x => x.Ad)
            .Take(200)
            .ToListAsync();

        return liste.Select(x => new MisafirOzeti(x.Id, x.Ad, x.Soyad, x.Uyruk, x.VipMi, x.Telefon, x.HesabiVar,
            x.Konaklama, x.Son, x.Harcama, x.Konakliyor)).ToList();
    }

    /// <summary>Misafir kartı: kişisel bilgiler ve tüm rezervasyonları (en yeni önce).</summary>
    public async Task<Misafir> DetayAsync(int misafirId)
    {
        await using var db = new OtelDbContext();
        var misafir = await db.Misafirler.AsNoTracking()
            .Include(m => m.Kullanici)
            .Include(m => m.Rezervasyonlar).ThenInclude(r => r.Oda).ThenInclude(o => o.OdaTipi)
            .Include(m => m.Rezervasyonlar).ThenInclude(r => r.Fatura)
            .Include(m => m.Rezervasyonlar).ThenInclude(r => r.Ekstralar)
            .AsSplitQuery()
            .FirstAsync(m => m.Id == misafirId);

        misafir.Rezervasyonlar = misafir.Rezervasyonlar.OrderByDescending(r => r.GirisTarihi).ToList();
        return misafir;
    }

    /// <summary>
    /// Misafir kaydını (ve varsa online hesabını) siler. Konaklama ya da rezervasyon geçmişi olan misafir,
    /// fatura ve konaklama kayıtlarının yasal olarak saklanması gerektiği için silinemez.
    /// </summary>
    public async Task SilAsync(int misafirId)
    {
        await using var db = new OtelDbContext();
        var m = await db.Misafirler.Include(x => x.Kullanici).FirstAsync(x => x.Id == misafirId);

        if (await db.Rezervasyonlar.AnyAsync(r => r.MisafirId == misafirId))
            throw new IsKuraliHatasi(Dil.T("Bu misafirin rezervasyon kaydı var. Fatura ve konaklama kayıtları yasal olarak ") +
                                     Dil.T("saklanmak zorunda olduğu için silinemez; yalnızca hiç rezervasyonu olmayan kayıtlar silinebilir."));

        var ad = m.AdSoyad;
        db.Misafirler.Remove(m);
        if (m.Kullanici is not null) db.Kullanicilar.Remove(m.Kullanici); // online hesabı da kapat
        IslemGunlugu.Ekle(db, IslemTuru.Misafir,
            $"Misafir kaydı silindi · {ad}{(m.Kullanici is not null ? " · online hesabı da kapatıldı" : "")}");
        await db.SaveChangesAsync();
    }

    /// <summary>Resepsiyonun değiştirebildiği bilgiler. Kimlik ve ad-soyad resmi belge olduğu için değiştirilmez.</summary>
    public async Task GuncelleAsync(int misafirId, string? telefon, string? eposta, string? notlar, bool vip)
    {
        telefon = string.IsNullOrWhiteSpace(telefon) ? null : telefon.Trim();
        eposta = string.IsNullOrWhiteSpace(eposta) ? null : eposta.Trim().ToLowerInvariant();
        notlar = string.IsNullOrWhiteSpace(notlar) ? null : notlar.Trim();

        if (eposta is not null && (!eposta.Contains('@') || !eposta.Contains('.') || eposta.Length < 6))
            throw new IsKuraliHatasi(Dil.T("Geçerli bir e-posta adresi girin."));
        if (telefon is not null && telefon.Count(char.IsDigit) < 10)
            throw new IsKuraliHatasi(Dil.T("Telefon numarası en az 10 haneli olmalı."));

        await using var db = new OtelDbContext();
        var m = await db.Misafirler.FirstAsync(x => x.Id == misafirId);

        var degisenler = new List<string>();
        if (m.Telefon != telefon) degisenler.Add("telefon");
        if (m.Eposta != eposta) degisenler.Add("e-posta");
        if (m.Notlar != notlar) degisenler.Add("notlar");
        if (m.VipMi != vip) degisenler.Add(vip ? "VIP yapıldı" : "VIP kaldırıldı");
        if (degisenler.Count == 0) return;

        m.Telefon = telefon;
        m.Eposta = eposta;
        m.Notlar = notlar;
        m.VipMi = vip;

        IslemGunlugu.Ekle(db, IslemTuru.Misafir, $"Misafir bilgileri güncellendi · {m.AdSoyad} · {string.Join(", ", degisenler)}");
        await db.SaveChangesAsync();
    }
}
