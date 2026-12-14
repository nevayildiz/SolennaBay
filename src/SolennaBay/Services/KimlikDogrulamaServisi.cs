using Microsoft.EntityFrameworkCore;
using SolennaBay.Data;
using SolennaBay.Models;

namespace SolennaBay.Services;

/// <summary>Giriş yapmış kullanıcının bilgilerini uygulama boyunca tutar.</summary>
public static class Oturum
{
    public static Kullanici? Kullanici { get; private set; }

    /// <summary>Giriş yapan kişi: personel ise Personel, misafir ise Misafir nesnesi.</summary>
    public static Kisi? Kisi { get; private set; }

    public static bool YoneticiMi => Kullanici?.Rol == KullaniciRolu.Yonetici;

    // ----- Rol tabanlı yetkiler (menü ve düğmeler bunlara göre gösterilir) -----
    private static bool RolBiri(params KullaniciRolu[] roller) => Kullanici is not null && roller.Contains(Kullanici.Rol);

    /// <summary>Rezervasyon, giriş/çıkış, misafir işlemleri.</summary>
    public static bool OnBuroYetkisi => RolBiri(KullaniciRolu.Yonetici, KullaniciRolu.Resepsiyon);

    /// <summary>Faturaları görme ve PDF alma.</summary>
    public static bool FaturaYetkisi => RolBiri(KullaniciRolu.Yonetici, KullaniciRolu.Resepsiyon, KullaniciRolu.Muhasebe);

    /// <summary>Gelir ve doluluk raporları.</summary>
    public static bool RaporYetkisi => RolBiri(KullaniciRolu.Yonetici, KullaniciRolu.Muhasebe);

    /// <summary>Gösterge paneli (gelir ve doluluk özeti içerir).</summary>
    public static bool GostergeYetkisi => RolBiri(KullaniciRolu.Yonetici, KullaniciRolu.Resepsiyon, KullaniciRolu.Muhasebe);

    /// <summary>Sole otel verilerine (gelir, misafirler) eriştiği için kat hizmetlerine kapalıdır.</summary>
    public static bool SoleYetkisi => GostergeYetkisi;

    public static void Baslat(Kullanici kullanici, Kisi? kisi)
    {
        Kullanici = kullanici;
        Kisi = kisi;
    }

    public static void Kapat()
    {
        Kullanici = null;
        Kisi = null;
    }
}

public enum GirisSonucu { Basarili, HataliBilgi, PasifHesap, YanlisPanel }

public class KimlikDogrulamaServisi
{
    /// <param name="personelGirisi">Giriş ekranında "Personel" sekmesi seçiliyse true.</param>
    public async Task<GirisSonucu> GirisYapAsync(string eposta, string sifre, bool personelGirisi)
    {
        eposta = eposta.Trim().ToLowerInvariant();

        await using var db = new OtelDbContext();
        var kullanici = await db.Kullanicilar.FirstOrDefaultAsync(k => k.Eposta == eposta);

        if (kullanici is null || !BCrypt.Net.BCrypt.Verify(sifre, kullanici.SifreHash))
            return GirisSonucu.HataliBilgi;

        if (!kullanici.AktifMi)
            return GirisSonucu.PasifHesap;

        if (kullanici.PersonelMi != personelGirisi)
            return GirisSonucu.YanlisPanel;

        Kisi? kisi = kullanici.PersonelMi
            ? await db.Personel.FirstOrDefaultAsync(p => p.KullaniciId == kullanici.Id)
            : await db.Misafirler.FirstOrDefaultAsync(m => m.KullaniciId == kullanici.Id);

        Oturum.Baslat(kullanici, kisi);
        return GirisSonucu.Basarili;
    }

    /// <summary>Yeni hesap açarken şifreyi bcrypt ile hash'ler.</summary>
    public static string SifreHashle(string sifre) => BCrypt.Net.BCrypt.HashPassword(sifre, workFactor: 10);

    /// <summary>
    /// Misafir "şifremi unuttum": e-posta sunucusu olmadığı için kimlik doğrulaması, hesaba bağlı
    /// misafir kaydındaki T.C. kimlik / pasaport numarasıyla yapılır. Hangi bilginin yanlış olduğu
    /// söylenmez (hesap var mı yok mu tahmin edilemesin diye). Personel şifrelerini yalnızca yönetici sıfırlar.
    /// </summary>
    public async Task MisafirSifresiniYenileAsync(string eposta, string kimlikNo, string yeniSifre)
    {
        eposta = eposta.Trim().ToLowerInvariant();
        kimlikNo = kimlikNo.Trim().ToUpperInvariant();

        if (eposta.Length == 0 || kimlikNo.Length == 0)
            throw new IsKuraliHatasi(Dil.T("E-posta ve kimlik numarası boş bırakılamaz."));
        if (yeniSifre.Length < 6)
            throw new IsKuraliHatasi(Dil.T("Yeni şifre en az 6 karakter olmalı."));

        await using var db = new OtelDbContext();
        var kullanici = await db.Kullanicilar.FirstOrDefaultAsync(k => k.Eposta == eposta);
        var misafir = kullanici is null
            ? null
            : await db.Misafirler.FirstOrDefaultAsync(m => m.KullaniciId == kullanici.Id
                                                        && (m.TcKimlikNo == kimlikNo || m.PasaportNo == kimlikNo));

        if (kullanici is null || misafir is null || kullanici.Rol != KullaniciRolu.Misafir)
            throw new IsKuraliHatasi(Dil.T("E-posta adresi ile kimlik numarası eşleşmedi. Bilgilerinizi kontrol edin."));
        if (!kullanici.AktifMi)
            throw new IsKuraliHatasi(Dil.T("Bu hesap devre dışı bırakılmış. Resepsiyonla iletişime geçin."));
        if (BCrypt.Net.BCrypt.Verify(yeniSifre, kullanici.SifreHash))
            throw new IsKuraliHatasi(Dil.T("Yeni şifre eskisiyle aynı olamaz."));

        kullanici.SifreHash = SifreHashle(yeniSifre);
        IslemGunlugu.Ekle(db, IslemTuru.Misafir, $"{misafir.AdSoyad} şifresini kimlik doğrulamasıyla yeniledi",
            kullaniciId: kullanici.Id);
        await db.SaveChangesAsync();
    }
}
