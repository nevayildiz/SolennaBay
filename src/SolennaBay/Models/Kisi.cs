namespace SolennaBay.Models;

/// <summary>
/// Misafir ve Personel'in ortak atası (KALITIM + SOYUTLAMA).
/// Doğrudan nesnesi oluşturulamaz; her alt sınıf Unvan'ı kendine göre tanımlar (ÇOK BİÇİMLİLİK).
/// </summary>
public abstract class Kisi
{
    public int Id { get; set; }
    public string Ad { get; set; } = string.Empty;
    public string Soyad { get; set; } = string.Empty;
    public string? Telefon { get; set; }
    public string? Eposta { get; set; }

    // Yalnızca "get" olan özellikler veritabanına yazılmaz, hesaplanır.
    public string AdSoyad => $"{Ad} {Soyad}";

    public string BasHarfler =>
        $"{(Ad.Length > 0 ? Ad[0] : ' ')}{(Soyad.Length > 0 ? Soyad[0] : ' ')}".Trim().ToUpperInvariant();

    /// <summary>Ekranlarda kişinin adının altında görünen açıklama.</summary>
    public abstract string Unvan { get; }

    public override string ToString() => AdSoyad;
}
