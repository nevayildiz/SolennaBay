using System.Text.RegularExpressions;

namespace SolennaBay.Services;

/// <summary>
/// İşlem geçmişi kayıtlarının gösterim çevirisi.
/// Kayıtlar veritabanına Türkçe yazılır (ör. "Sezon silindi · Yaz · 01.06.2025 – 15.09.2025").
/// İngilizce ekranda " · " ile ayrılmış her parça sözlükten ya da aşağıdaki kalıplardan çevrilir;
/// ad, numara ve tarih gibi parçalar olduğu gibi kalır.
/// </summary>
public static partial class Dil
{
    private static readonly (Regex Kalip, Func<Match, string> Cevir)[] KayitKaliplari =
    {
        (new Regex(@"^(\d+) gece$"), m => m.Groups[1].Value == "1" ? "1 night" : m.Groups[1].Value + " nights"),
        (new Regex(@"^Oda (\d+)$"), m => "Room " + m.Groups[1].Value),
        (new Regex(@"^Oda (\d+) (.+)$"), m => "Room " + m.Groups[1].Value + " " + T(m.Groups[2].Value)),
        (new Regex(@"^Fatura (.+)$"), m => "Invoice " + m.Groups[1].Value),
        (new Regex(@"^₺([\d.]+)$"), m => "₺" + m.Groups[1].Value.Replace('.', ',')),
        (new Regex(@"^×(\d+),(\d+)$"), m => "×" + m.Groups[1].Value + "." + m.Groups[2].Value),
        (new Regex(@"^(.+) × (\d+)$"), m => T(m.Groups[1].Value) + " × " + m.Groups[2].Value),
        (new Regex(@"^(.+) → (.+)$"), m => KayitParcasi(m.Groups[1].Value) + " → " + KayitParcasi(m.Groups[2].Value)),
        (new Regex(@"^(.+) taban fiyatı güncellendi$"), m => T(m.Groups[1].Value) + " base price updated"),
        (new Regex(@"^(.+) sezon katsayısı güncellendi$"), m => T(m.Groups[1].Value) + " season multiplier updated"),
        (new Regex(@"^(.+) fiyatı güncellendi$"), m => T(m.Groups[1].Value) + " price updated"),
        (new Regex(@"^(.+) satışa açıldı$"), m => T(m.Groups[1].Value) + " put on sale"),
        (new Regex(@"^(.+) satıştan kaldırıldı$"), m => T(m.Groups[1].Value) + " taken off sale"),
        (new Regex(@"^(.+) personel olarak eklendi$"), m => m.Groups[1].Value + " added as staff"),
        (new Regex(@"^(.+) bilgileri güncellendi$"), m => m.Groups[1].Value + "’s details updated"),
        (new Regex(@"^(.+) hesabı yeniden etkinleştirildi$"), m => m.Groups[1].Value + "’s account reactivated"),
        (new Regex(@"^(.+) hesabı pasifleştirildi$"), m => m.Groups[1].Value + "’s account deactivated"),
        (new Regex(@"^(.+) için şifre sıfırlandı$"), m => "Password reset for " + m.Groups[1].Value),
        (new Regex(@"^(.+) şifresini kimlik doğrulamasıyla yeniledi$"), m => m.Groups[1].Value + " reset their password with ID verification"),
        (new Regex(@"^[Gg]örev: (.+)$"), m => "job title: " + T(m.Groups[1].Value)),
        (new Regex(@"^rol: (.+)$"), m => "role: " + KayitParcasi(m.Groups[1].Value)),
    };

    /// <summary>İşlem geçmişi açıklamasını geçerli dilde gösterir (Türkçede aynen döner).</summary>
    public static string Kayit(string? aciklama)
    {
        if (string.IsNullOrEmpty(aciklama) || !Ingilizce) return aciklama ?? string.Empty;
        return string.Join(" · ", aciklama.Split(" · ").Select(KayitParcasi));
    }

    private static string KayitParcasi(string parca)
    {
        var ceviri = T(parca);
        if (!ReferenceEquals(ceviri, parca) && ceviri != parca) return ceviri;

        foreach (var (kalip, cevir) in KayitKaliplari)
        {
            var m = kalip.Match(parca);
            if (m.Success) return cevir(m);
        }

        // "telefon, e-posta" gibi virgüllü listeler
        if (parca.Contains(", "))
            return string.Join(", ", parca.Split(", ").Select(KayitParcasi));

        return parca;
    }

    /// <summary>İşlem geçmişinde geçen sabit ifadeler.</summary>
    private static readonly Dictionary<string, string> KayitSozlugu = new()
    {
        ["Misafir talep etti"] = "Requested by guest",
        ["Ödeme alındı"] = "Payment received",
        ["Ön ödeme alındı"] = "Prepayment received",
        ["Silinen sezon geri yüklendi"] = "Deleted season restored",
        ["Yeni sezon eklendi"] = "New season added",
        ["Sezon silindi"] = "Season deleted",
        ["Silinen ekstra hizmet geri yüklendi"] = "Deleted extra service restored",
        ["Yeni ekstra hizmet eklendi"] = "New extra service added",
        ["Ekstra hizmet silindi"] = "Extra service removed",
        ["Ekstra hizmet eklendi"] = "Extra service added",
        ["Misafir kaydı silindi"] = "Guest record deleted",
        ["online hesabı da kapatıldı"] = "online account closed too",
        ["Misafir bilgileri güncellendi"] = "Guest details updated",
        ["Yeni misafir kaydı"] = "New guest registered",
        ["Online rezervasyon"] = "Online reservation",
        ["Rezervasyon oluşturuldu"] = "Reservation created",
        ["Online giriş yapıldı"] = "Online check-in",
        ["Giriş yapıldı"] = "Checked in",
        ["Misafir online iptal etti"] = "Cancelled online by guest",
        ["Rezervasyon iptal edildi"] = "Reservation cancelled",
        ["Çıkış yapıldı"] = "Checked out",
        ["artık giriş yapamaz"] = "can no longer sign in",
        ["işten ayrıldı"] = "left the company",
        ["telefon"] = "phone",
        ["e-posta"] = "email",
        ["notlar"] = "notes",
        ["VIP yapıldı"] = "made VIP",
        ["VIP kaldırıldı"] = "VIP removed",
        ["ad soyad"] = "name",
        ["işe başlama tarihi"] = "start date",
        ["temizlendi"] = "cleaned",
        ["arızası giderildi"] = "repaired",
        ["arızalı olarak işaretlendi"] = "marked out of order",
        ["temizliğe gönderildi"] = "sent for cleaning",
        ["durumu değiştirildi"] = "status changed",
    };
}
