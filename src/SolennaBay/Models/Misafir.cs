namespace SolennaBay.Models;

public class Misafir : Kisi
{
    /// <summary>Misafirin uygulamaya giriş hesabı. Resepsiyondan kaydedilenlerde boştur.</summary>
    public int? KullaniciId { get; set; }
    public Kullanici? Kullanici { get; set; }

    public string? TcKimlikNo { get; set; }
    public string? PasaportNo { get; set; }
    public string Uyruk { get; set; } = "Türkiye";
    public DateOnly? DogumTarihi { get; set; }
    public bool VipMi { get; set; }
    public string? Notlar { get; set; }

    public ICollection<Rezervasyon> Rezervasyonlar { get; set; } = new List<Rezervasyon>();

    public override string Unvan => VipMi ? "VIP Misafir" : "Misafir";

    public string KimlikBilgisi => TcKimlikNo ?? PasaportNo ?? "-";

    /// <summary>
    /// T.C. kimlik numarasının resmi algoritmaya göre geçerli olup olmadığını kontrol eder.
    /// Yeni misafir kaydında kullanılır.
    /// </summary>
    public static bool TcKimlikGecerliMi(string? tc)
    {
        if (tc is null || tc.Length != 11 || tc[0] == '0' || !tc.All(char.IsDigit))
            return false;

        var d = tc.Select(c => c - '0').ToArray();
        int tekler = d[0] + d[2] + d[4] + d[6] + d[8];
        int ciftler = d[1] + d[3] + d[5] + d[7];

        int onuncu = ((tekler * 7) - ciftler) % 10;
        if (onuncu < 0) onuncu += 10;
        int onBirinci = d.Take(10).Sum() % 10;

        return d[9] == onuncu && d[10] == onBirinci;
    }
}
