using Microsoft.EntityFrameworkCore;
using SolennaBay.Data;
using SolennaBay.Models;

namespace SolennaBay.Services;

/// <summary>
/// Fiyat hesaplama sözleşmesi (ARAYÜZ). Farklı stratejiler takılıp çıkarılabilir:
///   SezonFiyatHesaplayici  → sezon çarpanlarına göre
///   (ileride) YapayZekaFiyatOnerici → doluluk tahminine göre
/// </summary>
public interface IFiyatHesaplayici
{
    decimal GecelikFiyat(OdaTipi tip, DateOnly gece, int yetiskin, int cocuk);

    /// <summary>Konaklamanın tamamı: her gece ayrı hesaplanıp toplanır.</summary>
    decimal ToplamFiyat(OdaTipi tip, DateOnly giris, DateOnly cikis, int yetiskin, int cocuk)
    {
        decimal toplam = 0;
        for (var gece = giris; gece < cikis; gece = gece.AddDays(1))
            toplam += GecelikFiyat(tip, gece, yetiskin, cocuk);
        return toplam;
    }
}

public class SezonFiyatHesaplayici : IFiyatHesaplayici
{
    private readonly IReadOnlyList<SezonFiyati> _sezonlar;

    public SezonFiyatHesaplayici(IReadOnlyList<SezonFiyati> sezonlar) => _sezonlar = sezonlar;

    public static async Task<SezonFiyatHesaplayici> OlusturAsync()
    {
        await using var db = new OtelDbContext();
        return new SezonFiyatHesaplayici(await db.SezonFiyatlari.AsNoTracking().ToListAsync());
    }

    public decimal SezonCarpani(DateOnly gun, int odaTipiId) =>
        _sezonlar.Where(s => s.KapsiyorMu(gun, odaTipiId))
                 .Select(s => s.Carpan)
                 .DefaultIfEmpty(1m)
                 .Max();

    // Asıl kural oda tipinin kendisinde (çok biçimlilik): Deluxe hafta sonu, Suit 3. kişi, Aile ek çocuk...
    public decimal GecelikFiyat(OdaTipi tip, DateOnly gece, int yetiskin, int cocuk) =>
        tip.GecelikFiyatHesapla(gece, SezonCarpani(gece, tip.Id), yetiskin, cocuk);
}
