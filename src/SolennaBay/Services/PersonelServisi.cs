using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using SolennaBay.Data;
using SolennaBay.Models;

namespace SolennaBay.Services;

public record PersonelOzeti(
    int PersonelId, int KullaniciId, string Ad, string Soyad, string? Telefon, string Eposta, string Gorev,
    KullaniciRolu Rol, bool Aktif, DateOnly IseBaslama, DateTime? SonIslem, int Son30GunIslem);

/// <summary>Ayarlar ekranındaki personel formu. PersonelId boşsa yeni personel.</summary>
public record PersonelFormu(
    int? PersonelId, string Ad, string Soyad, string? Telefon, string Eposta, string Gorev,
    KullaniciRolu Rol, bool Aktif, DateOnly IseBaslama);

/// <summary>
/// Personel yönetimi (yalnızca yönetici). Personel kaydı silinmez; işten ayrılan kişinin hesabı
/// pasifleştirilir: giriş yapamaz ama adı geçmiş işlemlerde görünmeye devam eder.
/// </summary>
public class PersonelServisi
{
    public static IReadOnlyList<KullaniciRolu> PersonelRolleri { get; } = new[]
        { KullaniciRolu.Yonetici, KullaniciRolu.Resepsiyon, KullaniciRolu.KatHizmetleri, KullaniciRolu.Muhasebe };

    public static string YetkiAciklamasi(KullaniciRolu rol) => rol switch
    {
        KullaniciRolu.Yonetici => Dil.T("Tüm ekranlar: ön büro işlemleri, faturalar, raporlar ve ayarlar (personel, fiyatlar, işlem geçmişi)."),
        KullaniciRolu.Resepsiyon => Dil.T("Gösterge paneli, oda planı, takvim, rezervasyonlar, giriş/çıkış, misafirler ve faturalar. Raporları ve ayarları göremez."),
        KullaniciRolu.KatHizmetleri => Dil.T("Yalnızca oda planı: odaları temizliğe gönderme, temizlik bitti, arıza bildirme. Misafir ve gelir bilgilerini göremez."),
        KullaniciRolu.Muhasebe => Dil.T("Gösterge paneli, faturalar ve raporlar. Rezervasyon oluşturamaz, giriş/çıkış yapamaz."),
        _ => ""
    };

    public async Task<List<PersonelOzeti>> ListeleAsync()
    {
        var otuzGunOnce = DateTime.UtcNow.AddDays(-30);
        await using var db = new OtelDbContext();
        var liste = await db.Personel.AsNoTracking()
            .Select(p => new
            {
                p.Id, p.KullaniciId, p.Ad, p.Soyad, p.Telefon, p.Kullanici.Eposta, p.Gorev,
                p.Kullanici.Rol, p.Kullanici.AktifMi, p.IseBaslamaTarihi,
                SonIslem = db.IslemGecmisi.Where(i => i.KullaniciId == p.KullaniciId).Max(i => (DateTime?)i.Zaman),
                Son30 = db.IslemGecmisi.Count(i => i.KullaniciId == p.KullaniciId && i.Zaman >= otuzGunOnce)
            })
            .ToListAsync();

        return liste
            .Select(x => new PersonelOzeti(x.Id, x.KullaniciId, x.Ad, x.Soyad, x.Telefon, x.Eposta, x.Gorev,
                x.Rol, x.AktifMi, x.IseBaslamaTarihi, x.SonIslem, x.Son30))
            // Aktifler önce; rol sırası: yönetici, resepsiyon, kat hizmetleri, muhasebe
            .OrderByDescending(x => x.Aktif)
            .ThenBy(x => Array.IndexOf(PersonelRolleri.ToArray(), x.Rol))
            .ThenBy(x => x.Ad)
            .ToList();
    }

    /// <summary>Yeni personelde geçici şifreyi döner (bir kez gösterilir), düzenlemede null.</summary>
    public async Task<string?> KaydetAsync(PersonelFormu f)
    {
        var ad = f.Ad.Trim();
        var soyad = f.Soyad.Trim();
        var gorev = f.Gorev.Trim();
        var eposta = f.Eposta.Trim().ToLowerInvariant();
        var telefon = string.IsNullOrWhiteSpace(f.Telefon) ? null : f.Telefon.Trim();

        if (ad.Length < 2 || soyad.Length < 2) throw new IsKuraliHatasi(Dil.T("Ad ve soyad en az 2 harf olmalı."));
        if (gorev.Length < 2) throw new IsKuraliHatasi(Dil.T("Görev (unvan) girin. Ör: Resepsiyon Görevlisi"));
        if (!eposta.Contains('@') || !eposta.Contains('.') || eposta.Length < 6)
            throw new IsKuraliHatasi(Dil.T("Geçerli bir e-posta adresi girin. Bu adres giriş için kullanılır."));
        if (f.Rol == KullaniciRolu.Misafir) throw new IsKuraliHatasi(Dil.T("Personel için bir personel rolü seçin."));
        if (f.IseBaslama > RezervasyonServisi.Bugun.AddDays(60))
            throw new IsKuraliHatasi(Dil.T("İşe başlama tarihi en fazla 60 gün sonrası olabilir."));

        await using var db = new OtelDbContext();
        await using var islem = await db.Database.BeginTransactionAsync();

        bool epostaKullanimda = await db.Kullanicilar.AnyAsync(k => k.Eposta == eposta
            && (f.PersonelId == null || !db.Personel.Any(p => p.Id == f.PersonelId && p.KullaniciId == k.Id)));
        if (epostaKullanimda) throw new IsKuraliHatasi(Dil.T("Bu e-posta adresiyle kayıtlı başka bir hesap var."));

        string? geciciSifre = null;

        if (f.PersonelId is null)
        {
            geciciSifre = GeciciSifreUret();
            var kullanici = new Kullanici
            {
                Eposta = eposta,
                SifreHash = KimlikDogrulamaServisi.SifreHashle(geciciSifre),
                Rol = f.Rol,
                AktifMi = f.Aktif
            };
            db.Kullanicilar.Add(kullanici);
            await db.SaveChangesAsync();

            db.Personel.Add(new Personel
            {
                KullaniciId = kullanici.Id, Ad = ad, Soyad = soyad, Telefon = telefon, Eposta = eposta,
                Gorev = gorev, IseBaslamaTarihi = f.IseBaslama
            });
            IslemGunlugu.Ekle(db, IslemTuru.Personel,
                $"{ad} {soyad} personel olarak eklendi · {Kullanici.RolAdiGetir(f.Rol)} · {gorev}");
        }
        else
        {
            var p = await db.Personel.Include(x => x.Kullanici).FirstAsync(x => x.Id == f.PersonelId);
            bool kendisi = p.KullaniciId == Oturum.Kullanici?.Id;

            if (kendisi && (f.Rol != p.Kullanici.Rol || !f.Aktif))
                throw new IsKuraliHatasi(Dil.T("Kendi hesabınızın rolünü değiştiremez veya kendinizi pasifleştiremezsiniz."));

            // Otelde her zaman en az bir aktif yönetici kalmalı
            bool yoneticiligiBitiyor = p.Kullanici.Rol == KullaniciRolu.Yonetici && p.Kullanici.AktifMi
                                       && (f.Rol != KullaniciRolu.Yonetici || !f.Aktif);
            if (yoneticiligiBitiyor)
            {
                int digerYoneticiler = await db.Kullanicilar.CountAsync(k =>
                    k.Rol == KullaniciRolu.Yonetici && k.AktifMi && k.Id != p.KullaniciId);
                if (digerYoneticiler == 0)
                    throw new IsKuraliHatasi(Dil.T("Sistemde en az bir aktif yönetici kalmalı."));
            }

            var degisenler = new List<string>();
            if (p.Ad != ad || p.Soyad != soyad) degisenler.Add("ad soyad");
            if (p.Telefon != telefon) degisenler.Add("telefon");
            if (p.Kullanici.Eposta != eposta) degisenler.Add("e-posta");
            if (p.Gorev != gorev) degisenler.Add($"görev: {gorev}");
            if (p.IseBaslamaTarihi != f.IseBaslama) degisenler.Add("işe başlama tarihi");
            if (p.Kullanici.Rol != f.Rol) degisenler.Add($"rol: {Kullanici.RolAdiGetir(p.Kullanici.Rol)} → {Kullanici.RolAdiGetir(f.Rol)}");
            bool durumDegisti = p.Kullanici.AktifMi != f.Aktif;

            p.Ad = ad;
            p.Soyad = soyad;
            p.Telefon = telefon;
            p.Eposta = eposta;
            p.Gorev = gorev;
            p.IseBaslamaTarihi = f.IseBaslama;
            p.Kullanici.Eposta = eposta;
            p.Kullanici.Rol = f.Rol;
            p.Kullanici.AktifMi = f.Aktif;

            if (degisenler.Count > 0)
                IslemGunlugu.Ekle(db, IslemTuru.Personel, $"{ad} {soyad} bilgileri güncellendi · {string.Join(", ", degisenler)}");
            if (durumDegisti)
                IslemGunlugu.Ekle(db, IslemTuru.Personel, f.Aktif
                    ? $"{ad} {soyad} hesabı yeniden etkinleştirildi"
                    : $"{ad} {soyad} hesabı pasifleştirildi · artık giriş yapamaz");
        }

        await db.SaveChangesAsync();
        await islem.CommitAsync();
        return geciciSifre;
    }

    /// <summary>Unutulan şifre için: yeni geçici şifre üretir ve döner (yönetici personele iletir).</summary>
    public async Task<string> SifreSifirlaAsync(int personelId)
    {
        await using var db = new OtelDbContext();
        var p = await db.Personel.Include(x => x.Kullanici).FirstAsync(x => x.Id == personelId);
        var sifre = GeciciSifreUret();
        p.Kullanici.SifreHash = KimlikDogrulamaServisi.SifreHashle(sifre);
        IslemGunlugu.Ekle(db, IslemTuru.Personel, $"{p.AdSoyad} için şifre sıfırlandı");
        await db.SaveChangesAsync();
        return sifre;
    }

    /// <summary>Karıştırılabilecek karakterler (0/O, 1/l/I) olmadan 10 haneli rastgele şifre.</summary>
    private static string GeciciSifreUret()
    {
        const string harfler = "abcdefghjkmnpqrstuvwxyzABCDEFGHJKLMNPQRSTUVWXYZ23456789";
        return string.Create(10, harfler, (bolum, kaynak) =>
        {
            for (int i = 0; i < bolum.Length; i++)
                bolum[i] = kaynak[RandomNumberGenerator.GetInt32(kaynak.Length)];
        });
    }
}
