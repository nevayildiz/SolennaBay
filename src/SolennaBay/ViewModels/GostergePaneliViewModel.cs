using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SolennaBay.Models;
using SolennaBay.Services;

namespace SolennaBay.ViewModels;

/// <summary>Grafikteki tek bir çubuk. Gelecek günlerde dış çubuk tahmini, içteki koyu kısım kesin rezervasyonu gösterir.</summary>
public class GrafikCubugu
{
    public const double AzamiYukseklik = 160;

    public GrafikCubugu(GunlukDolulukVerisi veri, CultureInfo tr)
    {
        var gosterilen = veri.TahminOran ?? veri.Oran;
        GunEtiketi = veri.Gun.Day.ToString();
        AyEtiketi = veri.Gun.ToString("MMM", tr);
        YuzdeEtiketi = "%" + Math.Round(gosterilen * 100);
        Yukseklik = Math.Max(4, gosterilen * AzamiYukseklik);
        RezerveYukseklik = Math.Max(0, veri.Oran * AzamiYukseklik);
        Gelecek = veri.Gelecek;
        Bugun = veri.Gun == DateOnly.FromDateTime(DateTime.Today);
        Ipucu = veri.Gelecek
            ? $"{veri.Gun.ToString("d MMMM dddd", tr)}\nKesin rezervasyon: %{Math.Round(veri.Oran * 100)}" +
              (veri.TahminOran is { } t ? $"\nML.NET tahmini: %{Math.Round(t * 100)}" : "")
            : $"{veri.Gun.ToString("d MMMM dddd", tr)}\nGerçekleşen doluluk: %{Math.Round(veri.Oran * 100)}";
    }

    public string GunEtiketi { get; }
    public string AyEtiketi { get; }
    public string YuzdeEtiketi { get; }
    public double Yukseklik { get; }
    public double RezerveYukseklik { get; }
    public bool Gelecek { get; }
    public bool Bugun { get; }
    public string Ipucu { get; }
}

/// <summary>"Bugünkü Girişler" tablosundaki bir satır.</summary>
public class GirisSatiri
{
    public GirisSatiri(Rezervasyon r)
    {
        MisafirAdi = r.Misafir.AdSoyad;
        Vip = r.Misafir.VipMi;
        OdaNo = r.Oda.OdaNo;
        OdaTipi = r.Oda.OdaTipi.Ad;
        Gece = r.GeceSayisi + " gece";
        GirisYapti = r.Durum is RezervasyonDurumu.Konakliyor or RezervasyonDurumu.Tamamlandi;
        DurumMetni = GirisYapti ? "Giriş yaptı" : r.Oda.Durum == OdaDurumu.Temizlikte ? "Oda temizleniyor" : "Bekleniyor";
    }

    public string MisafirAdi { get; }
    public bool Vip { get; }
    public string OdaNo { get; }
    public string OdaTipi { get; }
    public string Gece { get; }
    public bool GirisYapti { get; }
    public bool Bekliyor => !GirisYapti;
    public string DurumMetni { get; }
}

public partial class GostergePaneliViewModel : ViewModelBase
{
    private static readonly CultureInfo Tr = new("tr-TR");
    private readonly GostergePaneliServisi _servis = new();

    public string Selamlama
    {
        get
        {
            var saat = DateTime.Now.Hour;
            var ad = Oturum.Kisi?.Ad ?? "";
            var selam = saat < 12 ? "Günaydın" : saat < 18 ? "İyi günler" : "İyi akşamlar";
            return $"{selam}, {ad}";
        }
    }

    public string TarihMetni => DateTime.Today.ToString("d MMMM yyyy, dddd", Tr);

    [ObservableProperty] private bool _yukleniyor = true;
    [ObservableProperty] private string? _hataMesaji;

    [ObservableProperty] private string _dolulukOrani = "–";
    [ObservableProperty] private string _dolulukAciklama = "";
    [ObservableProperty] private string _bugunGiris = "–";
    [ObservableProperty] private string _bugunGirisAciklama = "";
    [ObservableProperty] private string _bugunCikis = "–";
    [ObservableProperty] private string _bugunCikisAciklama = "";
    [ObservableProperty] private string _geceGeliri = "–";
    [ObservableProperty] private string _tahminNotu = "";

    public ObservableCollection<GrafikCubugu> Grafik { get; } = new();
    public ObservableCollection<GirisSatiri> BugunkuGirisler { get; } = new();

    private readonly INavigasyon? _nav;

    /// <summary>Muhasebe paneli görür ama rezervasyon / giriş-çıkış düğmelerini görmez.</summary>
    public bool OnBuroYetkisi => Oturum.OnBuroYetkisi;

    /// <summary>Üstteki arama kutusu: Enter'a basınca Rezervasyonlar sayfasında aranır.</summary>
    [ObservableProperty] private string _hizliArama = "";

    [RelayCommand]
    private void HizliAra()
    {
        if (string.IsNullOrWhiteSpace(HizliArama)) return;
        _nav?.RezervasyonAra(HizliArama);
    }

    public GostergePaneliViewModel(INavigasyon? nav = null)
    {
        _nav = nav;
        _ = YukleAsync();
    }

    [RelayCommand]
    private void YeniRezervasyon() => _nav?.Goster(new YeniRezervasyonViewModel(_nav));

    [RelayCommand]
    private void GirisCikisaGit() => _nav?.MenuyeGit("Giriş / Çıkış");

    /// <summary>Kartlardaki hazır sorular: Sole panelini açıp soruyu gönderir.</summary>
    [RelayCommand]
    private void SoleSor(string soru) => _nav?.SoleSor(soru);

    [RelayCommand]
    private async Task YukleAsync()
    {
        Yukleniyor = true;
        HataMesaji = null;
        try
        {
            var ozet = await _servis.OzetGetirAsync();

            DolulukOrani = ozet.ToplamOda == 0 ? "%0" : "%" + Math.Round(100.0 * ozet.DoluOda / ozet.ToplamOda);
            DolulukAciklama = $"{ozet.DoluOda} / {ozet.ToplamOda} oda dolu";
            BugunGiris = ozet.BugunGiris.ToString();
            BugunGirisAciklama = $"{ozet.BugunGirisTamamlanan} tanesi tamamlandı";
            BugunCikis = ozet.BugunCikis.ToString();
            BugunCikisAciklama = $"{ozet.BugunCikisTamamlanan} tanesi tamamlandı";
            GeceGeliri = ozet.BuGeceOdaGeliri.ToString("C0", Tr);

            TahminNotu = ozet.TahminNotu;

            Grafik.Clear();
            foreach (var gun in ozet.Doluluk14Gun)
                Grafik.Add(new GrafikCubugu(gun, Tr));

            BugunkuGirisler.Clear();
            foreach (var r in ozet.BugunkuGirisler)
                BugunkuGirisler.Add(new GirisSatiri(r));
        }
        catch (Exception ex)
        {
            HataMesaji = "Veriler yüklenemedi: " + ex.Message;
        }
        finally
        {
            Yukleniyor = false;
        }
    }
}
