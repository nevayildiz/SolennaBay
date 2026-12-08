namespace SolennaBay.Models;

public class Oda
{
    public int Id { get; set; }
    public string OdaNo { get; set; } = string.Empty;
    public short Kat { get; set; }
    public int OdaTipiId { get; set; }
    public OdaTipi OdaTipi { get; set; } = null!;
    public Manzara Manzara { get; set; }
    public OdaDurumu Durum { get; set; } = OdaDurumu.Bos;

    public ICollection<Rezervasyon> Rezervasyonlar { get; set; } = new List<Rezervasyon>();

    public string ManzaraAdi => Manzara == Manzara.Deniz ? "Deniz manzaralı" : "Bahçe manzaralı";

    public string DurumAdi => Durum switch
    {
        OdaDurumu.Bos => "Boş",
        OdaDurumu.Dolu => "Dolu",
        OdaDurumu.Temizlikte => "Temizlikte",
        OdaDurumu.Arizali => "Arızalı",
        _ => Durum.ToString()
    };
}
