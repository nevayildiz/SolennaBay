namespace SolennaBay.Models;

public class Personel : Kisi
{
    public int KullaniciId { get; set; }
    public Kullanici Kullanici { get; set; } = null!;

    public string Gorev { get; set; } = string.Empty;
    public DateOnly IseBaslamaTarihi { get; set; }

    public override string Unvan => Gorev;

    public int KidemYili => (DateOnly.FromDateTime(DateTime.Today).DayNumber - IseBaslamaTarihi.DayNumber) / 365;
}
