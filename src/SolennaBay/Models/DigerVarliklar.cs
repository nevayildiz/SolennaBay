namespace SolennaBay.Models;

/// <summary>Belirli tarih aralığında taban fiyata uygulanan çarpan (Yaz 1.40, Kış 0.85 ...).</summary>
public class SezonFiyati
{
    public int Id { get; set; }
    public int? OdaTipiId { get; set; }  // null = tüm oda tipleri
    public string Ad { get; set; } = string.Empty;
    public DateOnly Baslangic { get; set; }
    public DateOnly Bitis { get; set; }
    public decimal Carpan { get; set; } = 1m;

    public bool KapsiyorMu(DateOnly gun, int odaTipiId) =>
        gun >= Baslangic && gun <= Bitis && (OdaTipiId is null || OdaTipiId == odaTipiId);
}

public class EkstraHizmet
{
    public int Id { get; set; }
    public string Ad { get; set; } = string.Empty;
    public EkstraKategori Kategori { get; set; }
    public decimal Fiyat { get; set; }
    public bool AktifMi { get; set; } = true;
}

public class RezervasyonEkstrasi
{
    public int Id { get; set; }
    public int RezervasyonId { get; set; }
    public Rezervasyon Rezervasyon { get; set; } = null!;
    public int EkstraHizmetId { get; set; }
    public EkstraHizmet EkstraHizmet { get; set; } = null!;
    public short Adet { get; set; } = 1;
    public decimal BirimFiyat { get; set; }
    public DateTime Tarih { get; set; } = DateTime.UtcNow;

    public decimal Tutar => Adet * BirimFiyat;
}

public class Odeme
{
    public int Id { get; set; }
    public int RezervasyonId { get; set; }
    public Rezervasyon Rezervasyon { get; set; } = null!;
    public decimal Tutar { get; set; }
    public OdemeYontemi Yontem { get; set; }
    public DateTime Tarih { get; set; } = DateTime.UtcNow;
}

public class Fatura
{
    public const decimal VarsayilanKdvOrani = 0.10m;  // konaklama KDV'si %10

    public int Id { get; set; }
    public int RezervasyonId { get; set; }
    public Rezervasyon Rezervasyon { get; set; } = null!;

    /// <summary>Veritabanı otomatik üretir (FT-2026-000123).</summary>
    public string FaturaNo { get; set; } = null!;
    public decimal AraToplam { get; set; }
    public decimal KdvOrani { get; set; } = VarsayilanKdvOrani;
    public decimal Kdv { get; set; }
    public decimal Toplam { get; set; }
    public DateTime KesimTarihi { get; set; } = DateTime.UtcNow;

    /// <summary>Ara toplamdan KDV ve genel toplamı hesaplayan fabrika metodu.</summary>
    public static Fatura Olustur(Rezervasyon rezervasyon, decimal kdvOrani = VarsayilanKdvOrani)
    {
        var ara = rezervasyon.ToplamTutar + rezervasyon.EkstraToplami;
        var kdv = Math.Round(ara * kdvOrani, 2);
        return new Fatura
        {
            RezervasyonId = rezervasyon.Id,
            AraToplam = ara,
            KdvOrani = kdvOrani,
            Kdv = kdv,
            Toplam = ara + kdv
        };
    }
}
