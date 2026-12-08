using Microsoft.EntityFrameworkCore;
using SolennaBay.Data;
using SolennaBay.Models;

namespace SolennaBay.Services;

/// <summary>Oda planı ekranı için tek seferde yüklenen veriler.</summary>
public record OdaPlaniVerisi(
    List<Oda> Odalar,
    Dictionary<int, Rezervasyon> SuAnkiKonaklamalar,     // oda id → bu gece kalan misafirin rezervasyonu
    Dictionary<int, Rezervasyon> SiradakiRezervasyonlar); // oda id → bugünden sonraki ilk rezervasyon

public class OdaServisi
{
    public async Task<OdaPlaniVerisi> OdaPlaniGetirAsync()
    {
        var bugun = DateOnly.FromDateTime(DateTime.Today);
        var sinir = bugun.AddDays(90);
        await using var db = new OtelDbContext();

        var odalar = await db.Odalar.AsNoTracking()
            .Include(o => o.OdaTipi)
            .OrderBy(o => o.Kat).ThenBy(o => o.OdaNo)
            .ToListAsync();

        var suAn = await db.Rezervasyonlar.AsNoTracking()
            .Include(r => r.Misafir)
            .Include(r => r.Ekstralar)
            // İçeride olan (check-in yapılmış) ya da bugün gelmesi beklenen misafirler
            .Where(r => r.Durum == RezervasyonDurumu.Konakliyor
                        || ((r.Durum == RezervasyonDurumu.Onayli || r.Durum == RezervasyonDurumu.Opsiyonlu)
                            && r.GirisTarihi <= bugun && r.CikisTarihi > bugun))
            .ToListAsync();

        var gelecek = await db.Rezervasyonlar.AsNoTracking()
            .Include(r => r.Misafir)
            .Where(r => r.Durum != RezervasyonDurumu.Iptal && r.GirisTarihi > bugun && r.GirisTarihi < sinir)
            .ToListAsync();

        return new OdaPlaniVerisi(
            odalar,
            suAn.GroupBy(r => r.OdaId).ToDictionary(g => g.Key, g => g.First()),
            gelecek.GroupBy(r => r.OdaId).ToDictionary(g => g.Key, g => g.OrderBy(r => r.GirisTarihi).First()));
    }

    /// <summary>Odanın temizlik / arıza durumunu değiştirir.</summary>
    public async Task DurumGuncelleAsync(int odaId, OdaDurumu yeniDurum)
    {
        await using var db = new OtelDbContext();
        var oda = await db.Odalar.FirstAsync(o => o.Id == odaId);
        if (oda.Durum == yeniDurum) return;

        var eski = oda.DurumAdi;
        oda.Durum = yeniDurum;
        var olay = (eski, yeniDurum) switch
        {
            ("Temizlikte", OdaDurumu.Bos) => "temizlendi",
            ("Arızalı", OdaDurumu.Bos) => "arızası giderildi",
            (_, OdaDurumu.Arizali) => "arızalı olarak işaretlendi",
            (_, OdaDurumu.Temizlikte) => "temizliğe gönderildi",
            _ => "durumu değiştirildi"
        };
        IslemGunlugu.Ekle(db, IslemTuru.OdaDurumu, $"Oda {oda.OdaNo} {olay} · {eski} → {oda.DurumAdi}");
        await db.SaveChangesAsync();
    }

    public async Task<List<Oda>> TumOdalarAsync()
    {
        await using var db = new OtelDbContext();
        return await db.Odalar.AsNoTracking()
            .Include(o => o.OdaTipi)
            .OrderBy(o => o.Kat).ThenBy(o => o.OdaNo)
            .ToListAsync();
    }

    /// <summary>Takvim için: verilen aralıkla kesişen, iptal edilmemiş rezervasyonlar (misafir adıyla).</summary>
    public async Task<List<Rezervasyon>> AraliktakiRezervasyonlarAsync(DateOnly baslangic, DateOnly bitis)
    {
        await using var db = new OtelDbContext();
        return await db.Rezervasyonlar.AsNoTracking()
            .Include(r => r.Misafir)
            .Where(r => r.Durum != RezervasyonDurumu.Iptal && r.GirisTarihi < bitis && r.CikisTarihi > baslangic)
            .ToListAsync();
    }
}
