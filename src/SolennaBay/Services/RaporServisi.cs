using Microsoft.EntityFrameworkCore;
using SolennaBay.Data;
using SolennaBay.Models;

namespace SolennaBay.Services;

public enum RaporDonemi { BuAy, GecenAy, Son3Ay, BuYil, Son12Ay }

/// <summary>Bir dönemin temel otelcilik göstergeleri.</summary>
public record DonemOzeti(
    decimal OdaGeliri, decimal EkstraGeliri, int SatilanGece, int GunSayisi,
    double Doluluk, decimal Adr, decimal RevPar)
{
    public decimal ToplamGelir => OdaGeliri + EkstraGeliri;
}

/// <summary>Kırılım tablosunda bir satır (oda tipi, kanal, hizmet, uyruk…).</summary>
public record KirilimSatiri(string Ad, decimal Deger, double Oran, string Ek);

public record AylikVeri(DateOnly Ay, decimal Gelir, double Doluluk, bool Suruyor);

public record DonemRaporu(
    DateOnly Baslangic, DateOnly Bitis,               // [Baslangic, Bitis)
    int OdaSayisi,
    DonemOzeti Ozet,
    DonemOzeti? GecenYil,                             // aynı dönem bir yıl önce (veri yetiyorsa)
    int RezervasyonSayisi, int IptalSayisi, double OnlineOran, double OrtalamaGece,
    List<KirilimSatiri> OdaTipleri, List<KirilimSatiri> Kanallar,
    List<KirilimSatiri> Ekstralar, List<KirilimSatiri> Uyruklar,
    List<AylikVeri> SonOnIkiAy);

/// <summary>
/// Yönetim raporları. Gelir, gerçekleşen konaklamalardan (Tamamlandı + Konaklıyor) gece gece hesaplanır:
/// bir rezervasyonun yalnızca dönem içine düşen geceleri o döneme yazılır.
///   Doluluk = satılan oda-gece / (oda sayısı × gün)
///   ADR     = oda geliri / satılan oda-gece   (ortalama gecelik oda fiyatı)
///   RevPAR  = oda geliri / (oda sayısı × gün)  (müsait oda başına gelir)
/// </summary>
public class RaporServisi
{
    public static (DateOnly Bas, DateOnly Bit) Aralik(RaporDonemi donem)
    {
        var bugun = RezervasyonServisi.Bugun;
        var ayBasi = new DateOnly(bugun.Year, bugun.Month, 1);
        var yarin = bugun.AddDays(1); // bu geceyi de say
        return donem switch
        {
            RaporDonemi.GecenAy => (ayBasi.AddMonths(-1), ayBasi),
            RaporDonemi.Son3Ay => (ayBasi.AddMonths(-2), yarin),
            RaporDonemi.BuYil => (new DateOnly(bugun.Year, 1, 1), yarin),
            RaporDonemi.Son12Ay => (ayBasi.AddMonths(-11), yarin),
            _ => (ayBasi, yarin)
        };
    }

    private record Konaklama(DateOnly Giris, DateOnly Cikis, decimal Gecelik, string OdaTipi);

    public async Task<DonemRaporu> RaporAsync(RaporDonemi donem)
    {
        var (bas, bit) = Aralik(donem);
        var bugun = RezervasyonServisi.Bugun;
        var sinir = bugun.AddDays(1);
        var onIkiAyBasi = new DateOnly(bugun.Year, bugun.Month, 1).AddMonths(-11);
        var gecenYilBas = bas.AddYears(-1);
        var enEski = new[] { bas, onIkiAyBasi, gecenYilBas }.Min();

        await using var db = new OtelDbContext();
        int odaSayisi = await db.Odalar.CountAsync();
        var veriBaslangici = await db.Rezervasyonlar.MinAsync(r => (DateOnly?)r.GirisTarihi) ?? bugun;

        // Gerçekleşen konaklamalar (iptal ve henüz gelmemişler hariç)
        var konaklamalar = await db.Rezervasyonlar.AsNoTracking()
            .Where(r => (r.Durum == RezervasyonDurumu.Tamamlandi || r.Durum == RezervasyonDurumu.Konakliyor)
                        && r.CikisTarihi > enEski && r.GirisTarihi < sinir)
            .Select(r => new Konaklama(r.GirisTarihi, r.CikisTarihi, r.GecelikFiyat, r.Oda.OdaTipi.Ad))
            .ToListAsync();

        // Ekstra hizmetler (eklendiği güne yazılır)
        var enEskiZaman = enEski.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var ekstralar = await db.RezervasyonEkstralari.AsNoTracking()
            .Where(x => x.Tarih >= enEskiZaman && x.Rezervasyon.Durum != RezervasyonDurumu.Iptal)
            .Select(x => new { x.Tarih, x.EkstraHizmet.Ad, Tutar = x.Adet * x.BirimFiyat })
            .ToListAsync();
        var ekstraGunluk = ekstralar
            .Select(x => new { Gun = DateOnly.FromDateTime(x.Tarih.ToLocalTime()), x.Ad, x.Tutar })
            .Where(x => x.Gun < sinir)
            .ToList();

        // Gece gece dağıt: gün → (satılan oda, oda geliri)
        var gunluk = new Dictionary<DateOnly, (int Gece, decimal Gelir)>();
        var tipKirilim = new Dictionary<string, (int Gece, decimal Gelir)>();
        foreach (var k in konaklamalar)
        {
            var d = k.Giris < enEski ? enEski : k.Giris;
            var son = k.Cikis < sinir ? k.Cikis : sinir;
            for (; d < son; d = d.AddDays(1))
            {
                gunluk.TryGetValue(d, out var g);
                gunluk[d] = (g.Gece + 1, g.Gelir + k.Gecelik);
                if (d >= bas && d < bit)
                {
                    tipKirilim.TryGetValue(k.OdaTipi, out var t);
                    tipKirilim[k.OdaTipi] = (t.Gece + 1, t.Gelir + k.Gecelik);
                }
            }
        }

        DonemOzeti OzetHesapla(DateOnly b, DateOnly s)
        {
            int gun = Math.Max(1, s.DayNumber - b.DayNumber);
            int gece = 0;
            decimal gelir = 0;
            for (var d = b; d < s; d = d.AddDays(1))
                if (gunluk.TryGetValue(d, out var g)) { gece += g.Gece; gelir += g.Gelir; }
            decimal ekstra = ekstraGunluk.Where(x => x.Gun >= b && x.Gun < s).Sum(x => x.Tutar);
            double doluluk = (double)gece / (odaSayisi * gun);
            return new DonemOzeti(gelir, ekstra, gece, gun, doluluk,
                gece > 0 ? Math.Round(gelir / gece) : 0,
                Math.Round(gelir / (odaSayisi * gun)));
        }

        var ozet = OzetHesapla(bas, bit);
        var gecenYil = gecenYilBas >= veriBaslangici ? OzetHesapla(gecenYilBas, bit.AddYears(-1)) : null;

        // Dönemde girişi olan rezervasyonlar: adet, iptal, kanal, uyruk, ortalama konaklama
        var girisler = await db.Rezervasyonlar.AsNoTracking()
            .Where(r => r.GirisTarihi >= bas && r.GirisTarihi < bit)
            .Select(r => new { r.Durum, r.Kanal, r.Misafir.Uyruk, r.GirisTarihi, r.CikisTarihi, r.ToplamTutar })
            .ToListAsync();
        var gecerli = girisler.Where(r => r.Durum != RezervasyonDurumu.Iptal)
            .Select(r => new { r.Kanal, r.Uyruk, r.ToplamTutar, Gece = r.CikisTarihi.DayNumber - r.GirisTarihi.DayNumber })
            .ToList();
        int iptal = girisler.Count - gecerli.Count;

        var kanallar = gecerli
            .GroupBy(r => r.Kanal == RezervasyonKanali.Online ? "Online (web sitesi)" : "Resepsiyon / telefon")
            .Select(g => new KirilimSatiri(g.Key, g.Sum(r => r.ToplamTutar), (double)g.Count() / Math.Max(1, gecerli.Count),
                Dil.F("{0} rezervasyon", g.Count())))
            .OrderByDescending(k => k.Deger).ToList();

        var uyrukGruplari = gecerli.GroupBy(r => r.Uyruk).OrderByDescending(g => g.Count()).ToList();
        var uyruklar = uyrukGruplari.Take(5)
            .Select(g => new KirilimSatiri(g.Key, g.Count(), (double)g.Count() / Math.Max(1, gecerli.Count), Dil.F("{0} rezervasyon", g.Count())))
            .ToList();
        int digerUyruk = uyrukGruplari.Skip(5).Sum(g => g.Count());
        if (digerUyruk > 0)
            uyruklar.Add(new KirilimSatiri(Dil.T("Diğer"), digerUyruk, (double)digerUyruk / gecerli.Count, Dil.F("{0} rezervasyon", digerUyruk)));

        var odaTipleri = tipKirilim
            .Select(t => new KirilimSatiri(t.Key, t.Value.Gelir, ozet.OdaGeliri > 0 ? (double)(t.Value.Gelir / ozet.OdaGeliri) : 0,
                Dil.F("{0} gece · ADR {1}", t.Value.Gece, (t.Value.Gece > 0 ? t.Value.Gelir / t.Value.Gece : 0).ToString("C0", Dil.Kultur))))
            .OrderByDescending(k => k.Deger).ToList();

        var ekstraDonem = ekstraGunluk.Where(x => x.Gun >= bas && x.Gun < bit).ToList();
        var ekstraKirilim = ekstraDonem
            .GroupBy(x => x.Ad)
            .Select(g => new KirilimSatiri(g.Key, g.Sum(x => x.Tutar),
                ozet.EkstraGeliri > 0 ? (double)(g.Sum(x => x.Tutar) / ozet.EkstraGeliri) : 0, Dil.F("{0} satış", g.Count())))
            .OrderByDescending(k => k.Deger).ToList();

        // Son 12 ay (seçilen dönemden bağımsız trend)
        var aylar = new List<AylikVeri>();
        for (int i = 0; i < 12; i++)
        {
            var ay = onIkiAyBasi.AddMonths(i);
            var aySonu = ay.AddMonths(1);
            bool suruyor = aySonu > sinir;
            var o = OzetHesapla(ay, suruyor ? sinir : aySonu);
            aylar.Add(new AylikVeri(ay, o.ToplamGelir, o.Doluluk, suruyor));
        }

        return new DonemRaporu(bas, bit, odaSayisi, ozet, gecenYil,
            girisler.Count, iptal,
            gecerli.Count > 0 ? (double)gecerli.Count(r => r.Kanal == RezervasyonKanali.Online) / gecerli.Count : 0,
            gecerli.Count > 0 ? gecerli.Average(r => r.Gece) : 0,
            odaTipleri, kanallar, ekstraKirilim, uyruklar, aylar);
    }
}
