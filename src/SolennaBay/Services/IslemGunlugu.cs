using SolennaBay.Data;
using SolennaBay.Models;

namespace SolennaBay.Services;

/// <summary>
/// İşlem geçmişine kayıt ekler. Kayıt, işlemin kendisiyle aynı context'e eklenir ve aynı
/// SaveChanges ile yazılır: işlem başarısız olursa geçmişe de yanlış kayıt düşmez.
/// İşlemi yapan, oturumu açık olan kullanıcıdır (personel ya da online misafir).
/// </summary>
public static class IslemGunlugu
{
    /// <param name="kullaniciId">Oturum açılmadan yapılan işlemlerde (ör. şifre yenileme) işlemi yapan hesap.</param>
    public static void Ekle(OtelDbContext db, IslemTuru tur, string aciklama, int? rezervasyonId = null, int? kullaniciId = null) =>
        db.IslemGecmisi.Add(new IslemKaydi
        {
            Zaman = DateTime.UtcNow,
            KullaniciId = kullaniciId ?? Oturum.Kullanici?.Id,
            Islem = tur,
            RezervasyonId = rezervasyonId,
            Aciklama = aciklama
        });

    /// <summary>Açıklamalardaki tutarlar için: ₺20.400</summary>
    public static string TL(decimal tutar) => tutar.ToString("C0", Bicimler.Tr);
}
