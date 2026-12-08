namespace SolennaBay.Models;

/// <summary>
/// İşlem geçmişi (denetim kaydı): kim, ne zaman, hangi işlemi yaptı.
/// Gerçek otel sistemlerinde olduğu gibi kayıtlar silinmez veya değiştirilmez; yalnızca eklenir.
/// Personel hesabı pasifleştirilse de adı geçmiş kayıtlarda görünmeye devam eder.
/// </summary>
public class IslemKaydi
{
    public long Id { get; set; }
    public DateTime Zaman { get; set; } = DateTime.UtcNow;

    /// <summary>İşlemi yapan hesap. Boşsa sistem ya da hesabı olmayan online misafir.</summary>
    public int? KullaniciId { get; set; }
    public Kullanici? Kullanici { get; set; }

    public IslemTuru Islem { get; set; }

    public int? RezervasyonId { get; set; }
    public Rezervasyon? Rezervasyon { get; set; }

    public string Aciklama { get; set; } = string.Empty;

    public string IslemAdi => IslemAdiGetir(Islem);

    public static string IslemAdiGetir(IslemTuru tur) => tur switch
    {
        IslemTuru.Rezervasyon => "Rezervasyon",
        IslemTuru.CheckIn => "Giriş",
        IslemTuru.CheckOut => "Çıkış",
        IslemTuru.Iptal => "İptal",
        IslemTuru.Odeme => "Ödeme",
        IslemTuru.Ekstra => "Ekstra hizmet",
        IslemTuru.OdaDurumu => "Oda durumu",
        IslemTuru.Misafir => "Misafir kaydı",
        IslemTuru.Personel => "Personel",
        IslemTuru.Fiyat => "Fiyat",
        _ => tur.ToString()
    };
}
