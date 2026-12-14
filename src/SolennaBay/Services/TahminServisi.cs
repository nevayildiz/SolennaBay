using Microsoft.EntityFrameworkCore;
using Microsoft.ML;
using SolennaBay.Data;
using SolennaBay.Models;

namespace SolennaBay.Services;

/// <summary>ML.NET modeline verilen bir satır: "şu tarih için, şu kadar gün önceden, şu kadar oda rezerve".</summary>
public class DolulukGirdisi
{
    public string Ay { get; set; } = "";        // 1..12  (sezon etkisi)
    public string Gun { get; set; } = "";       // Monday..Sunday (haftanın günü etkisi)
    public float HaftaSonu { get; set; }        // Cuma / Cumartesi gecesi
    public float Oncelik { get; set; }          // kaç gün önceden bakılıyor (0–60) / 60
    public float Yakinlik { get; set; }         // 1 / (1 + gün/7): tarihe yaklaştıkça 1'e gider
    public float Rezerve { get; set; }          // o an kesinleşmiş rezervasyonların doluluk oranı
    public float RezerveYakinlik { get; set; }  // Rezerve × Yakinlik (etkileşim)
    public float Label { get; set; }            // gerçekleşen doluluk oranı (öğrenilecek değer)
}

public class DolulukCiktisi
{
    public float Score { get; set; }
}

public record DolulukTahmini(DateOnly Tarih, double RezerveOran, double TahminOran);

public record TahminSonucu(List<DolulukTahmini> Gunler, double OrtalamaHataYuzde, int EgitimOrnekSayisi);

/// <summary>
/// Doluluk tahmini (ML.NET, SDCA regresyon).
///
/// Yöntem — otelcilikte "pickup" yaklaşımı:
/// Geçmişteki her gün için "o günden 0, 1, 3, 7, 14 … 60 gün önce kaç oda rezerve edilmişti?" bilgisi,
/// rezervasyonların oluşturulma tarihinden hesaplanır. Model; ay, haftanın günü ve "şu ana kadarki
/// rezervasyonlar" bilgisinden o günün sonunda doluluğun ne olacağını öğrenir.
/// Gelecekteki bir gün için de bugünkü rezervasyon durumu verilerek nihai doluluk tahmin edilir.
/// </summary>
public static class TahminServisi
{
    private static readonly int[] Oncelikler = { 0, 1, 2, 3, 5, 7, 10, 14, 21, 30, 45, 60 };
    private static readonly SemaphoreSlim Kilit = new(1, 1);
    private static readonly MLContext Ml = new(seed: 42);

    private static PredictionEngine<DolulukGirdisi, DolulukCiktisi>? _motor;
    private static DateOnly _egitimGunu;
    private static double _hata;
    private static int _ornekSayisi;

    public static async Task<TahminSonucu> TahminEtAsync(int gunSayisi)
    {
        gunSayisi = Math.Clamp(gunSayisi, 1, 60);
        var bugun = RezervasyonServisi.Bugun;
        var veri = await VeriYukleAsync();

        await Kilit.WaitAsync();
        try
        {
            // Model günde bir kez eğitilir (birkaç saniye sürmez), sonra bellekte tutulur
            if (_motor is null || _egitimGunu != bugun)
                await Task.Run(() => Egit(veri, bugun));

            var sonuc = new List<DolulukTahmini>();
            for (int i = 1; i <= gunSayisi; i++)
            {
                var gun = bugun.AddDays(i);
                double rezerve = veri.Geceler.TryGetValue(gun.DayNumber, out var liste)
                    ? (double)liste.Count / veri.ToplamOda : 0;

                var tahmin = _motor!.Predict(Satir(gun, i, rezerve, 0)).Score;
                // Tahmin, kesinleşmiş rezervasyonların altında ve %100'ün üstünde olamaz
                var oran = Math.Clamp(tahmin, rezerve, 1.0);
                sonuc.Add(new DolulukTahmini(gun, rezerve, oran));
            }

            return new TahminSonucu(sonuc, _hata, _ornekSayisi);
        }
        finally
        {
            Kilit.Release();
        }
    }

    // ------------------------------------------------------------------ Veri

    private record TahminVerisi(int ToplamOda, Dictionary<int, List<int>> Geceler);

    /// <summary>Her gece için, o geceyi kapsayan rezervasyonların oluşturulma günleri (sıralı).</summary>
    private static async Task<TahminVerisi> VeriYukleAsync()
    {
        await using var db = new OtelDbContext();
        int toplamOda = await db.Odalar.CountAsync();

        var rezervasyonlar = await db.Rezervasyonlar.AsNoTracking()
            .Where(r => r.Durum != RezervasyonDurumu.Iptal)
            .Select(r => new { r.GirisTarihi, r.CikisTarihi, r.OlusturmaTarihi })
            .ToListAsync();

        var geceler = new Dictionary<int, List<int>>();
        foreach (var r in rezervasyonlar)
        {
            int olusturma = DateOnly.FromDateTime(r.OlusturmaTarihi.ToLocalTime()).DayNumber;
            for (int g = r.GirisTarihi.DayNumber; g < r.CikisTarihi.DayNumber; g++)
            {
                if (!geceler.TryGetValue(g, out var liste))
                    geceler[g] = liste = new List<int>();
                liste.Add(olusturma);
            }
        }
        foreach (var liste in geceler.Values) liste.Sort();

        return new TahminVerisi(Math.Max(1, toplamOda), geceler);
    }

    private static DolulukGirdisi Satir(DateOnly gun, int oncelik, double rezerve, double gerceklesen)
    {
        float yakinlik = 1f / (1f + oncelik / 7f);
        return new DolulukGirdisi
        {
            Ay = gun.Month.ToString(),
            Gun = gun.DayOfWeek.ToString(),
            HaftaSonu = gun.DayOfWeek is DayOfWeek.Friday or DayOfWeek.Saturday ? 1 : 0,
            Oncelik = oncelik / 60f,
            Yakinlik = yakinlik,
            Rezerve = (float)rezerve,
            RezerveYakinlik = (float)rezerve * yakinlik,
            Label = (float)gerceklesen
        };
    }

    /// <summary>Geçmiş günlerden eğitim satırları üretir.</summary>
    private static List<(DateOnly Gun, DolulukGirdisi Satir)> EgitimVerisi(TahminVerisi veri, DateOnly bugun)
    {
        var satirlar = new List<(DateOnly, DolulukGirdisi)>();
        if (veri.Geceler.Count == 0) return satirlar;

        int ilk = veri.Geceler.Keys.Min() + 62; // ilk günlerin "önceden rezervasyon" geçmişi eksik
        for (int g = ilk; g < bugun.DayNumber; g++)
        {
            var gun = DateOnly.FromDayNumber(g);
            veri.Geceler.TryGetValue(g, out var liste);
            liste ??= new List<int>();
            double gerceklesen = (double)liste.Count / veri.ToplamOda;

            foreach (var oncelik in Oncelikler)
            {
                // "oncelik" gün önce kaç rezervasyon vardı? (ikili arama)
                int sinir = g - oncelik;
                int adet = UstSinir(liste, sinir);
                satirlar.Add((gun, Satir(gun, oncelik, (double)adet / veri.ToplamOda, gerceklesen)));
            }
        }
        return satirlar;
    }

    /// <summary>Sıralı listede değeri "sinir"den küçük veya eşit olan eleman sayısı.</summary>
    private static int UstSinir(List<int> liste, int sinir)
    {
        int alt = 0, ust = liste.Count;
        while (alt < ust)
        {
            int orta = (alt + ust) / 2;
            if (liste[orta] <= sinir) alt = orta + 1; else ust = orta;
        }
        return alt;
    }

    // ------------------------------------------------------------------ Model

    private static IEstimator<ITransformer> Hat() =>
        Ml.Transforms.Categorical.OneHotEncoding(new[]
            {
                new InputOutputColumnPair("AyKod", nameof(DolulukGirdisi.Ay)),
                new InputOutputColumnPair("GunKod", nameof(DolulukGirdisi.Gun))
            })
          .Append(Ml.Transforms.Concatenate("Features", "AyKod", "GunKod",
              nameof(DolulukGirdisi.HaftaSonu), nameof(DolulukGirdisi.Oncelik), nameof(DolulukGirdisi.Yakinlik),
              nameof(DolulukGirdisi.Rezerve), nameof(DolulukGirdisi.RezerveYakinlik)))
          .Append(Ml.Transforms.NormalizeMinMax("Features"))
          .Append(Ml.Regression.Trainers.Sdca(labelColumnName: "Label", featureColumnName: "Features",
              maximumNumberOfIterations: 200));

    private static void Egit(TahminVerisi veri, DateOnly bugun)
    {
        var tumu = EgitimVerisi(veri, bugun);
        if (tumu.Count < 100)
            throw new InvalidOperationException(Dil.T("Tahmin için yeterli geçmiş rezervasyon verisi yok."));

        // 1) Doğruluk ölçümü: son 45 günü ayırıp önceki günlerle eğit, ayrılan günlerde test et
        var testBaslangici = bugun.AddDays(-45);
        var egitim = tumu.Where(x => x.Gun < testBaslangici).Select(x => x.Satir).ToList();
        var test = tumu.Where(x => x.Gun >= testBaslangici).Select(x => x.Satir).ToList();

        if (egitim.Count > 100 && test.Count > 0)
        {
            var deneme = Hat().Fit(Ml.Data.LoadFromEnumerable(egitim));
            var olcum = Ml.Regression.Evaluate(deneme.Transform(Ml.Data.LoadFromEnumerable(test)));
            _hata = olcum.MeanAbsoluteError * 100; // yüzde puan
        }

        // 2) Asıl model: tüm geçmişle eğit
        var model = Hat().Fit(Ml.Data.LoadFromEnumerable(tumu.Select(x => x.Satir)));
        _motor = Ml.Model.CreatePredictionEngine<DolulukGirdisi, DolulukCiktisi>(model);
        _ornekSayisi = tumu.Count;
        _egitimGunu = bugun;
    }
}
