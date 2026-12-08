namespace SolennaBay.Models;

/// <summary>Uygulamaya giriş yapan hesap. Şifre asla düz metin tutulmaz, bcrypt hash'i saklanır.</summary>
public class Kullanici
{
    public int Id { get; set; }
    public string Eposta { get; set; } = string.Empty;
    public string SifreHash { get; set; } = string.Empty;
    public KullaniciRolu Rol { get; set; }
    public bool AktifMi { get; set; } = true;
    public DateTime OlusturmaTarihi { get; set; } = DateTime.UtcNow;

    /// <summary>Misafir dışındaki tüm roller personeldir.</summary>
    public bool PersonelMi => Rol != KullaniciRolu.Misafir;

    public string RolAdi => RolAdiGetir(Rol);

    public static string RolAdiGetir(KullaniciRolu rol) => rol switch
    {
        KullaniciRolu.Yonetici => "Yönetici",
        KullaniciRolu.Resepsiyon => "Resepsiyon",
        KullaniciRolu.KatHizmetleri => "Kat Hizmetleri",
        KullaniciRolu.Muhasebe => "Muhasebe",
        _ => "Misafir"
    };
}
