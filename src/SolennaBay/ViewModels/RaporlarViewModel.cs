using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SolennaBay.Services;

namespace SolennaBay.ViewModels;

/// <summary>Üstteki büyük gösterge kartı (gelir, doluluk, ADR, RevPAR).</summary>
public class KpiKarti
{
    public KpiKarti(string baslik, string deger, string alt, string? karsilastirma = null, bool? olumlu = null)
    {
        Baslik = baslik;
        Deger = deger;
        Alt = alt;
        Karsilastirma = karsilastirma ?? "";
        Olumlu = olumlu == true;
        Olumsuz = olumlu == false;
    }

    public string Baslik { get; }
    public string Deger { get; }
    public string Alt { get; }
    public string Karsilastirma { get; }
    public bool KarsilastirmaVar => Karsilastirma.Length > 0;
    public bool Olumlu { get; }
    public bool Olumsuz { get; }
}

/// <summary>Yatay çubuklu kırılım satırı.</summary>
public class KirilimGorunumu
{
    public KirilimGorunumu(KirilimSatiri k, bool para)
    {
        Ad = k.Ad;
        Deger = para ? Bicim.TL0(k.Deger) : k.Deger.ToString("N0", Bicim.Tr);
        Yuzde = "%" + Math.Round(k.Oran * 100);
        Oran = Math.Round(k.Oran * 100, 1);
        Ek = k.Ek;
    }

    public string Ad { get; }
    public string Deger { get; }
    public string Yuzde { get; }
    public double Oran { get; }
    public string Ek { get; }
}

/// <summary>Son 12 ay gelir grafiğinde bir çubuk.</summary>
public class AylikCubuk
{
    public const double AzamiYukseklik = 150;

    public AylikCubuk(AylikVeri a, decimal enYuksek)
    {
        Etiket = a.Ay.ToString("MMM", Bicim.Tr);
        Yil = a.Ay.Month == 1 ? a.Ay.Year.ToString() : "";
        Yukseklik = enYuksek > 0 ? Math.Max(4, (double)(a.Gelir / enYuksek) * AzamiYukseklik) : 4;
        GelirEtiketi = KisaTL(a.Gelir);
        Suruyor = a.Suruyor;
        Ipucu = $"{a.Ay.ToString("MMMM yyyy", Bicim.Tr)}{(a.Suruyor ? " (devam ediyor)" : "")}\n" +
                $"Gelir: {Bicim.TL0(a.Gelir)}\nDoluluk: %{Math.Round(a.Doluluk * 100)}";
        Doluluk = "%" + Math.Round(a.Doluluk * 100);
    }

    public string Etiket { get; }
    public string Yil { get; }
    public double Yukseklik { get; }
    public string GelirEtiketi { get; }
    public string Doluluk { get; }
    public bool Suruyor { get; }
    public string Ipucu { get; }

    /// <summary>₺4.215.000 → ₺4,2 Mn · ₺850.000 → ₺850 B</summary>
    public static string KisaTL(decimal t) =>
        t >= 1_000_000m ? "₺" + (t / 1_000_000m).ToString("0.0", Bicim.Tr) + " Mn"
        : t >= 1_000m ? "₺" + Math.Round(t / 1_000m).ToString("0", Bicim.Tr) + " B"
        : Bicim.TL0(t);
}

/// <summary>ML.NET 30 günlük tahmin grafiğinde bir gün.</summary>
public class TahminCubugu
{
    public const double AzamiYukseklik = 120;

    public TahminCubugu(DolulukTahmini t)
    {
        Yukseklik = Math.Max(3, t.TahminOran * AzamiYukseklik);
        RezerveYukseklik = Math.Max(0, t.RezerveOran * AzamiYukseklik);
        Etiket = t.Tarih.Day == 1 || t.Tarih.DayOfWeek == DayOfWeek.Monday ? t.Tarih.ToString("d MMM", Bicim.Tr) : "";
        HaftaSonu = t.Tarih.DayOfWeek is DayOfWeek.Friday or DayOfWeek.Saturday;
        Ipucu = $"{t.Tarih.ToString("d MMMM dddd", Bicim.Tr)}\nKesin rezervasyon: %{Math.Round(t.RezerveOran * 100)}\n" +
                $"ML.NET tahmini: %{Math.Round(t.TahminOran * 100)}";
    }

    public double Yukseklik { get; }
    public double RezerveYukseklik { get; }
    public string Etiket { get; }
    public bool HaftaSonu { get; }
    public string Ipucu { get; }
}

/// <summary>
/// Raporlar (yönetici ve muhasebe): dönem göstergeleri, geçen yılla karşılaştırma, son 12 ay trendi,
/// kırılımlar ve ML.NET ile 30 günlük doluluk tahmini. PDF olarak dışa aktarılabilir.
/// </summary>
public partial class RaporlarViewModel : ViewModelBase
{
    private readonly RaporServisi _servis = new();
    private DonemRaporu? _rapor;
    private TahminSonucu? _tahmin;

    public RaporlarViewModel()
    {
        _ = YukleAsync();
        _ = TahminYukleAsync();
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(BuAySecili), nameof(GecenAySecili), nameof(Son3AySecili),
        nameof(BuYilSecili), nameof(Son12AySecili))]
    private RaporDonemi _donem = RaporDonemi.BuAy;

    public bool BuAySecili => Donem == RaporDonemi.BuAy;
    public bool GecenAySecili => Donem == RaporDonemi.GecenAy;
    public bool Son3AySecili => Donem == RaporDonemi.Son3Ay;
    public bool BuYilSecili => Donem == RaporDonemi.BuYil;
    public bool Son12AySecili => Donem == RaporDonemi.Son12Ay;

    [ObservableProperty] private bool _yukleniyor;
    [ObservableProperty] private string? _hataMesaji;
    [ObservableProperty] private string? _bilgiMesaji;
    [ObservableProperty] private string _donemMetni = "";

    public ObservableCollection<KpiKarti> Kpiler { get; } = new();

    [ObservableProperty] private string _rezervasyonSayisi = "";
    [ObservableProperty] private string _iptalOrani = "";
    [ObservableProperty] private string _onlineOrani = "";
    [ObservableProperty] private string _ortalamaGece = "";

    public ObservableCollection<AylikCubuk> Aylar { get; } = new();
    public ObservableCollection<KirilimGorunumu> OdaTipleri { get; } = new();
    public ObservableCollection<KirilimGorunumu> Kanallar { get; } = new();
    public ObservableCollection<KirilimGorunumu> Ekstralar { get; } = new();
    public ObservableCollection<KirilimGorunumu> Uyruklar { get; } = new();
    [ObservableProperty] private bool _ekstraYok;

    // ----- ML.NET -----
    public ObservableCollection<TahminCubugu> Tahminler { get; } = new();
    [ObservableProperty] private bool _tahminYukleniyor = true;
    [ObservableProperty] private string _tahminOrtalama = "";
    [ObservableProperty] private string _tahminZirve = "";
    [ObservableProperty] private string _tahminGelir = "";
    [ObservableProperty] private string _tahminNotu = "";

    [RelayCommand]
    private void DonemSec(string donem)
    {
        if (Enum.TryParse<RaporDonemi>(donem, out var d)) Donem = d;
    }

    partial void OnDonemChanged(RaporDonemi value) => _ = YukleAsync();

    [RelayCommand]
    private async Task YukleAsync()
    {
        Yukleniyor = true;
        HataMesaji = null;
        BilgiMesaji = null;
        try
        {
            var r = await _servis.RaporAsync(Donem);
            _rapor = r;
            var o = r.Ozet;
            var g = r.GecenYil;

            DonemMetni = $"{r.Baslangic.ToString("d MMMM yyyy", Bicim.Tr)} – {r.Bitis.AddDays(-1).ToString("d MMMM yyyy", Bicim.Tr)} · {o.GunSayisi} gün";

            Kpiler.Clear();
            Kpiler.Add(new KpiKarti("Toplam gelir", Bicim.TL0(o.ToplamGelir),
                $"Oda {AylikCubuk.KisaTL(o.OdaGeliri)} · Ekstra {AylikCubuk.KisaTL(o.EkstraGeliri)}",
                g is null ? null : Degisim(o.ToplamGelir, g.ToplamGelir), g is null ? null : o.ToplamGelir >= g.ToplamGelir));
            Kpiler.Add(new KpiKarti("Doluluk", "%" + Math.Round(o.Doluluk * 100),
                $"{o.SatilanGece:N0} oda-gece satıldı",
                g is null ? null : PuanFarki(o.Doluluk, g.Doluluk), g is null ? null : o.Doluluk >= g.Doluluk));
            Kpiler.Add(new KpiKarti("ADR", Bicim.TL0(o.Adr), "Ortalama gecelik oda fiyatı",
                g is null ? null : Degisim(o.Adr, g.Adr), g is null ? null : o.Adr >= g.Adr));
            Kpiler.Add(new KpiKarti("RevPAR", Bicim.TL0(o.RevPar), "Müsait oda başına gelir",
                g is null ? null : Degisim(o.RevPar, g.RevPar), g is null ? null : o.RevPar >= g.RevPar));

            RezervasyonSayisi = r.RezervasyonSayisi.ToString("N0", Bicim.Tr);
            IptalOrani = r.RezervasyonSayisi > 0 ? "%" + Math.Round(100.0 * r.IptalSayisi / r.RezervasyonSayisi, 1) : "—";
            OnlineOrani = "%" + Math.Round(r.OnlineOran * 100);
            OrtalamaGece = r.OrtalamaGece.ToString("0.0", Bicim.Tr) + " gece";

            var enYuksek = r.SonOnIkiAy.Count > 0 ? r.SonOnIkiAy.Max(a => a.Gelir) : 0;
            Aylar.Clear();
            foreach (var a in r.SonOnIkiAy) Aylar.Add(new AylikCubuk(a, enYuksek));

            Doldur(OdaTipleri, r.OdaTipleri, para: true);
            Doldur(Kanallar, r.Kanallar, para: true);
            Doldur(Ekstralar, r.Ekstralar, para: true);
            Doldur(Uyruklar, r.Uyruklar, para: false);
            EkstraYok = Ekstralar.Count == 0;

            TahminGeliriniGuncelle();
        }
        catch (Exception ex)
        {
            HataMesaji = "Rapor hazırlanamadı: " + ex.Message;
        }
        finally
        {
            Yukleniyor = false;
        }
    }

    private static void Doldur(ObservableCollection<KirilimGorunumu> hedef, List<KirilimSatiri> kaynak, bool para)
    {
        hedef.Clear();
        foreach (var k in kaynak) hedef.Add(new KirilimGorunumu(k, para));
    }

    private static string Degisim(decimal simdi, decimal once)
    {
        if (once == 0) return "Geçen yıl veri yok";
        var yuzde = Math.Round((simdi - once) / once * 100, 1);
        return $"{(yuzde >= 0 ? "▲" : "▼")} %{Math.Abs(yuzde).ToString("0.#", Bicim.Tr)} geçen yıla göre";
    }

    private static string PuanFarki(double simdi, double once)
    {
        var puan = Math.Round((simdi - once) * 100);
        return $"{(puan >= 0 ? "▲" : "▼")} {Math.Abs(puan)} puan geçen yıla göre (%{Math.Round(once * 100)})";
    }

    // ================================================================== ML.NET tahmini

    private async Task TahminYukleAsync()
    {
        try
        {
            var t = await TahminServisi.TahminEtAsync(30);
            _tahmin = t;
            Tahminler.Clear();
            foreach (var g in t.Gunler) Tahminler.Add(new TahminCubugu(g));

            var ort = t.Gunler.Average(g => g.TahminOran);
            var zirve = t.Gunler.MaxBy(g => g.TahminOran)!;
            TahminOrtalama = "%" + Math.Round(ort * 100);
            TahminZirve = $"{zirve.Tarih.ToString("d MMMM dddd", Bicim.Tr)} · %{Math.Round(zirve.TahminOran * 100)}";
            TahminNotu = $"ML.NET SDCA regresyon modeli · {t.EgitimOrnekSayisi:N0} örnekle eğitildi · " +
                         $"geçmişte ortalama hata ±%{t.OrtalamaHataYuzde.ToString("0.0", Bicim.Tr)}";
            TahminGeliriniGuncelle();
        }
        catch (Exception ex)
        {
            TahminNotu = "Tahmin hesaplanamadı: " + ex.Message;
        }
        finally
        {
            TahminYukleniyor = false;
        }
    }

    /// <summary>Beklenen oda-gece × seçili dönemin ADR'ı ≈ önümüzdeki 30 günün oda geliri.</summary>
    private void TahminGeliriniGuncelle()
    {
        if (_tahmin is null || _rapor is null) return;
        var beklenenGece = _tahmin.Gunler.Sum(g => g.TahminOran) * _rapor.OdaSayisi;
        var gelir = (decimal)beklenenGece * _rapor.Ozet.Adr;
        TahminGelir = $"≈ {Bicim.TL0(Math.Round(gelir / 1000) * 1000)}";
    }

    // ================================================================== PDF

    [RelayCommand]
    private async Task PdfKaydetAsync()
    {
        if (_rapor is null) return;
        BilgiMesaji = null;
        try
        {
            var yol = await RaporPdfServisi.KaydetVeAcAsync(_rapor, Donem, _tahmin);
            BilgiMesaji = $"Rapor kaydedildi: {yol}";
        }
        catch (Exception ex)
        {
            HataMesaji = "PDF oluşturulamadı: " + ex.Message;
        }
    }
}
