using Microsoft.EntityFrameworkCore;
using SolennaBay.Data;
using SolennaBay.Models;
using SolennaBay.Repositories;

namespace SolennaBay.Services;

public record GunlukDolulukVerisi(DateOnly Gun, int DoluOda, int ToplamOda, bool Gelecek, double? TahminOran = null)
{
    public double Oran => ToplamOda == 0 ? 0 : (double)DoluOda / ToplamOda;
}

public record GostergeOzeti(
    int ToplamOda,
    int DoluOda,
    int BugunGiris,
    int BugunGirisTamamlanan,
    int BugunCikis,
    int BugunCikisTamamlanan,
    decimal BuGeceOdaGeliri,
    IReadOnlyList<GunlukDolulukVerisi> Doluluk14Gun,
    IReadOnlyList<Rezervasyon> BugunkuGirisler,
    string TahminNotu);

public class GostergePaneliServisi
{
    public async Task<GostergeOzeti> OzetGetirAsync(bool tahminDahil = true)
    {
        var bugun = DateOnly.FromDateTime(DateTime.Today);
        await using var db = new OtelDbContext();
        var rezervasyonlar = new RezervasyonRepository(db);

        int toplamOda = await db.Odalar.CountAsync();

        // Bu gece konaklayan rezervasyonlar
        var buGece = await db.Rezervasyonlar.AsNoTracking()
            .Where(r => r.Durum != RezervasyonDurumu.Iptal && r.GirisTarihi <= bugun && r.CikisTarihi > bugun)
            .Select(r => r.GecelikFiyat)
            .ToListAsync();

        var girisler = await rezervasyonlar.GunlukGirisleriGetirAsync(bugun);

        var cikislar = await db.Rezervasyonlar.AsNoTracking()
            .Where(r => r.CikisTarihi == bugun && r.Durum != RezervasyonDurumu.Iptal)
            .Select(r => r.Durum)
            .ToListAsync();

        // Son 7 gün + önümüzdeki 7 gün doluluğu
        var baslangic = bugun.AddDays(-6);
        var bitis = bugun.AddDays(8);
        var aralik = await rezervasyonlar.AraliktakileriGetirAsync(baslangic, bitis);

        var doluluk = Enumerable.Range(0, 14)
            .Select(i => baslangic.AddDays(i))
            .Select(gun => new GunlukDolulukVerisi(
                gun,
                aralik.Count(r => r.GirisTarihi <= gun && r.CikisTarihi > gun),
                toplamOda,
                gun > bugun))
            .ToList();

        // Gelecek günler için ML.NET doluluk tahmini
        string tahminNotu = "";
        if (tahminDahil)
        try
        {
            var tahmin = await TahminServisi.TahminEtAsync(7);
            var sozluk = tahmin.Gunler.ToDictionary(t => t.Tarih, t => t.TahminOran);
            doluluk = doluluk
                .Select(d => d.Gelecek && sozluk.TryGetValue(d.Gun, out var o) ? d with { TahminOran = o } : d)
                .ToList();
            tahminNotu = Dil.F("Tahmin: ML.NET (SDCA regresyon), {0:N0} örnekle eğitildi · son 45 günde ortalama hata ±%{1:0.0}", tahmin.EgitimOrnekSayisi, tahmin.OrtalamaHataYuzde);
        }
        catch (Exception ex)
        {
            tahminNotu = Dil.T("Tahmin modeli çalıştırılamadı: ") + ex.Message;
        }

        return new GostergeOzeti(
            toplamOda,
            buGece.Count,
            girisler.Count,
            girisler.Count(r => r.Durum is RezervasyonDurumu.Konakliyor or RezervasyonDurumu.Tamamlandi),
            cikislar.Count,
            cikislar.Count(d => d == RezervasyonDurumu.Tamamlandi),
            buGece.Sum(),
            doluluk,
            girisler,
            tahminNotu);
    }
}
