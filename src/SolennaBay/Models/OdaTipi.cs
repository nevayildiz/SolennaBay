namespace SolennaBay.Models;

/// <summary>
/// Oda tiplerinin soyut atası. Veritabanında tek tablo (oda_tipleri) olarak durur;
/// "kategori" sütunu hangi alt sınıfın oluşturulacağını belirler (EF Core TPH kalıtımı).
/// Her alt sınıf gecelik fiyatı kendi kuralıyla hesaplar (ÇOK BİÇİMLİLİK — override).
/// </summary>
public abstract class OdaTipi
{
    public int Id { get; set; }
    public string Ad { get; set; } = string.Empty;
    public short Kapasite { get; set; }
    public short Metrekare { get; set; }
    public decimal TabanFiyat { get; set; }
    public string? Aciklama { get; set; }
    public List<string> Ozellikler { get; set; } = new();

    public ICollection<Oda> Odalar { get; set; } = new List<Oda>();

    public abstract string KategoriAdi { get; }

    /// <summary>Bir gecelik fiyat. Temel kural: taban fiyat × sezon çarpanı.</summary>
    public virtual decimal GecelikFiyatHesapla(DateOnly gece, decimal sezonCarpani, int yetiskin, int cocuk)
        => Yuvarla(TabanFiyat * sezonCarpani);

    public virtual bool KapasiteyeUygunMu(int yetiskin, int cocuk) => yetiskin + cocuk <= Kapasite;

    /// <summary>Fiyatları 50 TL'ye yuvarlar (₺6.837 → ₺6.850).</summary>
    protected static decimal Yuvarla(decimal tutar) => Math.Round(tutar / 50m, MidpointRounding.AwayFromZero) * 50m;
}

public class StandartOda : OdaTipi
{
    public override string KategoriAdi => "Standart";
}

public class DeluxeOda : OdaTipi
{
    public override string KategoriAdi => "Deluxe";

    /// <summary>Deniz manzaralı Deluxe odalarda Cuma ve Cumartesi geceleri %10 fazladır.</summary>
    public override decimal GecelikFiyatHesapla(DateOnly gece, decimal sezonCarpani, int yetiskin, int cocuk)
    {
        var fiyat = base.GecelikFiyatHesapla(gece, sezonCarpani, yetiskin, cocuk);
        return gece.DayOfWeek is DayOfWeek.Friday or DayOfWeek.Saturday ? Yuvarla(fiyat * 1.10m) : fiyat;
    }
}

public class SuitOda : OdaTipi
{
    public const decimal UcuncuKisiUcreti = 1500m;

    public override string KategoriAdi => "Suit";

    /// <summary>Suit fiyatı 2 kişiliktir; 3. kişi için gecelik ek ücret alınır.</summary>
    public override decimal GecelikFiyatHesapla(DateOnly gece, decimal sezonCarpani, int yetiskin, int cocuk)
    {
        var fiyat = base.GecelikFiyatHesapla(gece, sezonCarpani, yetiskin, cocuk);
        return yetiskin + cocuk > 2 ? fiyat + UcuncuKisiUcreti : fiyat;
    }
}

public class AileOdasi : OdaTipi
{
    public const decimal EkCocukUcreti = 750m;

    public override string KategoriAdi => "Aile";

    /// <summary>2 çocuğa kadar ücretsizdir; sonraki her çocuk için gecelik ek ücret alınır.</summary>
    public override decimal GecelikFiyatHesapla(DateOnly gece, decimal sezonCarpani, int yetiskin, int cocuk)
    {
        var fiyat = base.GecelikFiyatHesapla(gece, sezonCarpani, yetiskin, cocuk);
        return fiyat + Math.Max(0, cocuk - 2) * EkCocukUcreti;
    }
}
