using System.Collections.ObjectModel;
using System.Globalization;
using Avalonia;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SolennaBay.Models;
using SolennaBay.Services;

namespace SolennaBay.ViewModels;

/// <summary>Takvim başlığındaki bir gün sütunu.</summary>
public class TakvimGunu
{
    public TakvimGunu(DateOnly gun, double genislik, CultureInfo tr)
    {
        GunAdi = gun.ToString("ddd", tr);
        Numara = gun.Day.ToString();
        Genislik = genislik;
        Bugun = gun == DateOnly.FromDateTime(DateTime.Today);
        HaftaSonu = gun.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday;
        Normal = !Bugun && !HaftaSonu;
    }

    public string GunAdi { get; }
    public string Numara { get; }
    public double Genislik { get; }
    public bool Bugun { get; }
    public bool HaftaSonu { get; }
    public bool Normal { get; }
}

/// <summary>Bir rezervasyonu temsil eden renkli çubuk.</summary>
public class TakvimCubugu
{
    public TakvimCubugu(Rezervasyon r, DateOnly baslangic, int gunSayisi, double hucre, CultureInfo tr)
    {
        // Görünen aralığa kırpılmış başlangıç/bitiş (gün cinsinden)
        int bas = Math.Max(0, r.GirisTarihi.DayNumber - baslangic.DayNumber);
        int bit = Math.Min(gunSayisi, r.CikisTarihi.DayNumber - baslangic.DayNumber);

        Kenar = new Thickness(bas * hucre + 2, 8, 0, 8);
        Genislik = Math.Max(10, (bit - bas) * hucre - 4);

        var ad = r.Misafir.Ad.Length > 0 ? $"{r.Misafir.Ad[0]}. {r.Misafir.Soyad}" : r.Misafir.Soyad;
        Metin = r.GeceSayisi >= 3 ? ad + " · " + Dil.F("{0} gece", r.GeceSayisi) : ad;

        Ipucu = $"{r.RezervasyonNo} · {Dil.T(r.DurumAdi)}\n{r.Misafir.AdSoyad}\n" +
                $"{r.GirisTarihi.ToString("d MMM", tr)} – {r.CikisTarihi.ToString("d MMM yyyy", tr)} (" + Dil.Sayi(r.GeceSayisi, "{0} gece", "{0} night") + ")\n" +
                Dil.F("Toplam {0}", r.ToplamTutar.ToString("C0", tr)) + " · " + Dil.T(r.Kanal == RezervasyonKanali.Online ? "Online" : "Resepsiyon");

        Konakliyor = r.Durum == RezervasyonDurumu.Konakliyor;
        Onayli = r.Durum == RezervasyonDurumu.Onayli;
        Opsiyonlu = r.Durum == RezervasyonDurumu.Opsiyonlu;
        Tamamlandi = r.Durum == RezervasyonDurumu.Tamamlandi;
    }

    public Thickness Kenar { get; }
    public double Genislik { get; }
    public string Metin { get; }
    public string Ipucu { get; }
    public bool Konakliyor { get; }
    public bool Onayli { get; }
    public bool Opsiyonlu { get; }
    public bool Tamamlandi { get; }
}

/// <summary>Takvimdeki bir oda satırı.</summary>
public class TakvimSatiri
{
    public TakvimSatiri(Oda oda, IReadOnlyList<TakvimGunu> gunler, List<TakvimCubugu> cubuklar, double genislik)
    {
        OdaNo = oda.OdaNo;
        Tip = Dil.T(oda.OdaTipi.Ad);
        Arizali = oda.Durum == OdaDurumu.Arizali;
        Gunler = gunler;
        Cubuklar = cubuklar;
        Genislik = genislik;
    }

    public string OdaNo { get; }
    public string Tip { get; }
    public bool Arizali { get; }
    public IReadOnlyList<TakvimGunu> Gunler { get; }
    public List<TakvimCubugu> Cubuklar { get; }
    public double Genislik { get; }
}

public partial class TakvimViewModel : ViewModelBase
{
    private static CultureInfo Tr => Dil.Kultur;
    private readonly OdaServisi _servis = new();
    private List<Oda>? _odalar;

    public ObservableCollection<TakvimGunu> Gunler { get; } = new();
    public ObservableCollection<TakvimSatiri> Satirlar { get; } = new();

    public List<string> TipSecenekleri { get; } = new() { "Tüm oda tipleri", "Standart", "Deluxe", "Aile", "Suit" };

    [ObservableProperty] private string _seciliTip = "Tüm oda tipleri";
    [ObservableProperty] private DateOnly _baslangic = DateOnly.FromDateTime(DateTime.Today);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Gorunum7), nameof(Gorunum14), nameof(Gorunum30))]
    private int _gunSayisi = 14;

    public bool Gorunum7 => GunSayisi == 7;
    public bool Gorunum14 => GunSayisi == 14;
    public bool Gorunum30 => GunSayisi == 30;

    [ObservableProperty] private string _aralikMetni = "";
    [ObservableProperty] private string _ozet = "";
    [ObservableProperty] private double _takvimGenisligi;
    [ObservableProperty] private bool _yukleniyor = true;
    [ObservableProperty] private string? _hataMesaji;

    private double HucreGenisligi => GunSayisi switch { 7 => 120, 14 => 68, _ => 40 };

    public TakvimViewModel()
    {
        _ = YukleAsync();
    }

    private async Task YukleAsync()
    {
        Yukleniyor = true;
        HataMesaji = null;
        try
        {
            _odalar ??= await _servis.TumOdalarAsync();

            var bitis = Baslangic.AddDays(GunSayisi);
            var rezervasyonlar = await _servis.AraliktakiRezervasyonlarAsync(Baslangic, bitis);
            var odayaGore = rezervasyonlar.GroupBy(r => r.OdaId).ToDictionary(g => g.Key, g => g.ToList());

            double hucre = HucreGenisligi;
            TakvimGenisligi = hucre * GunSayisi;
            AralikMetni = $"{Baslangic.ToString("d MMMM", Tr)} – {bitis.AddDays(-1).ToString("d MMMM yyyy", Tr)}";

            var gunler = Enumerable.Range(0, GunSayisi)
                .Select(i => new TakvimGunu(Baslangic.AddDays(i), hucre, Tr))
                .ToList();

            Gunler.Clear();
            foreach (var g in gunler) Gunler.Add(g);

            var odalar = SeciliTip == TipSecenekleri[0]
                ? _odalar
                : _odalar.Where(o => o.OdaTipi.KategoriAdi == SeciliTip).ToList();

            Satirlar.Clear();
            foreach (var oda in odalar)
            {
                var cubuklar = odayaGore.GetValueOrDefault(oda.Id, new List<Rezervasyon>())
                    .OrderBy(r => r.GirisTarihi)
                    .Select(r => new TakvimCubugu(r, Baslangic, GunSayisi, hucre, Tr))
                    .ToList();
                Satirlar.Add(new TakvimSatiri(oda, gunler, cubuklar, TakvimGenisligi));
            }

            var gosterilenOdalar = odalar.Select(o => o.Id).ToHashSet();
            Ozet = Dil.F("{0} oda · bu aralıkta {1} rezervasyon", odalar.Count, rezervasyonlar.Count(r => gosterilenOdalar.Contains(r.OdaId)));
        }
        catch (Exception ex)
        {
            HataMesaji = Dil.T("Takvim yüklenemedi: ") + ex.Message;
        }
        finally
        {
            Yukleniyor = false;
        }
    }

    partial void OnSeciliTipChanged(string value) => _ = YukleAsync();

    [RelayCommand]
    private Task OncekiAsync()
    {
        Baslangic = Baslangic.AddDays(-Math.Min(GunSayisi, 7));
        return YukleAsync();
    }

    [RelayCommand]
    private Task SonrakiAsync()
    {
        Baslangic = Baslangic.AddDays(Math.Min(GunSayisi, 7));
        return YukleAsync();
    }

    [RelayCommand]
    private Task BugunAsync()
    {
        Baslangic = DateOnly.FromDateTime(DateTime.Today);
        return YukleAsync();
    }

    [RelayCommand]
    private Task GorunumSecAsync(string gun)
    {
        GunSayisi = int.Parse(gun);
        return YukleAsync();
    }
}
