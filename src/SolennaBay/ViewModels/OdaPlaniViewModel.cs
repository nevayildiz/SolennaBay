using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SolennaBay.Models;
using SolennaBay.Services;

namespace SolennaBay.ViewModels;

/// <summary>Plandaki tek bir oda kutusu.</summary>
public partial class OdaKutusu : ObservableObject
{
    public OdaKutusu(Oda oda, Rezervasyon? konaklama, Rezervasyon? siradaki, Action<OdaKutusu> sec)
    {
        Oda = oda;
        Konaklama = konaklama;
        Siradaki = siradaki;

        // Etkin durum: içeride misafir varsa "Dolu"; yoksa temizlik/arıza bilgisi; değilse "Boş"
        Durum = konaklama is not null ? OdaDurumu.Dolu
              : oda.Durum is OdaDurumu.Temizlikte or OdaDurumu.Arizali ? oda.Durum
              : OdaDurumu.Bos;

        SecCommand = new RelayCommand(() => sec(this));
    }

    public Oda Oda { get; }
    public Rezervasyon? Konaklama { get; }
    public Rezervasyon? Siradaki { get; }
    public OdaDurumu Durum { get; }

    public string OdaNo => Oda.OdaNo;
    public string TipKisa => Dil.T(Oda.OdaTipi.KategoriAdi);

    public string Not => Durum switch
    {
        OdaDurumu.Dolu => KisaAd(Konaklama!.Misafir),
        OdaDurumu.Temizlikte => Dil.T("Temizlikte"),
        OdaDurumu.Arizali => Dil.T("Arızalı"),
        _ => Dil.T("Boş")
    };

    public bool Bos => Durum == OdaDurumu.Bos;
    public bool Dolu => Durum == OdaDurumu.Dolu;
    public bool Temizlikte => Durum == OdaDurumu.Temizlikte;
    public bool Arizali => Durum == OdaDurumu.Arizali;

    [ObservableProperty] private bool _secili;

    public IRelayCommand SecCommand { get; }

    public static string KisaAd(Misafir m) => m.Ad.Length > 0 ? $"{m.Ad[0]}. {m.Soyad}" : m.Soyad;
}

/// <summary>Bir kattaki odalar.</summary>
public class KatGrubu
{
    public KatGrubu(string baslik, string bilgi, List<OdaKutusu> odalar)
    {
        Baslik = baslik;
        Bilgi = bilgi;
        Odalar = odalar;
    }

    public string Baslik { get; }
    public string Bilgi { get; }
    public List<OdaKutusu> Odalar { get; }
}

/// <summary>Sağdaki detay panelinde gösterilen, seçili odaya ait bilgiler.</summary>
public class OdaDetayi
{
    private static CultureInfo Tr => Dil.Kultur;

    public OdaDetayi(OdaKutusu k)
    {
        var o = k.Oda;
        Baslik = Dil.F("Oda {0}", o.OdaNo);
        AltBaslik = Dil.F("{0} · {1} m² · {2}. kat", Dil.T(o.OdaTipi.Ad), o.OdaTipi.Metrekare, o.Kat);
        DurumMetni = k.Durum switch
        {
            OdaDurumu.Dolu => Dil.T("Dolu"),
            OdaDurumu.Temizlikte => Dil.T("Temizlikte"),
            OdaDurumu.Arizali => Dil.T("Arızalı"),
            _ => Dil.T("Boş")
        };
        Bos = k.Bos; Dolu = k.Dolu; Temizlikte = k.Temizlikte; Arizali = k.Arizali;

        Ozellikler = string.Join(" · ", o.OdaTipi.Ozellikler.Select(Dil.T));
        Kapasite = Dil.F("{0} kişi", o.OdaTipi.Kapasite);
        TabanFiyat = o.OdaTipi.TabanFiyat.ToString("C0", Tr) + Dil.T(" / gece (taban)");

        if (k.Konaklama is { } r)
        {
            KonaklamaVar = true;
            Misafir = r.Misafir.AdSoyad + (r.Misafir.VipMi ? "  ★ VIP" : "");
            RezervasyonNo = r.RezervasyonNo;
            Kisi = r.Cocuk > 0 ? Dil.F("{0} yetişkin, {1} çocuk", r.Yetiskin, r.Cocuk) : Dil.F("{0} yetişkin", r.Yetiskin);
            Giris = r.GirisTarihi.ToString("d MMM yyyy", Tr);
            Cikis = r.CikisTarihi.ToString("d MMM yyyy", Tr);
            Gecelik = r.GecelikFiyat.ToString("C0", Tr);
            Ekstralar = r.EkstraToplami.ToString("C0", Tr);
            KalanGece = Dil.F("{0} gece kaldı", r.CikisTarihi.DayNumber - DateOnly.FromDateTime(DateTime.Today).DayNumber);
        }

        if (k.Siradaki is { } s)
        {
            Siradaki = $"{s.GirisTarihi.ToString("d MMM", Tr)} · {s.Misafir.AdSoyad} · " + Dil.Sayi(s.GeceSayisi, "{0} gece", "{0} night");
        }
    }

    public string Baslik { get; }
    public string AltBaslik { get; }
    public string DurumMetni { get; }
    public bool Bos { get; }
    public bool Dolu { get; }
    public bool Temizlikte { get; }
    public bool Arizali { get; }

    public string Ozellikler { get; }
    public string Kapasite { get; }
    public string TabanFiyat { get; }

    public bool KonaklamaVar { get; }
    public string Misafir { get; } = "";
    public string RezervasyonNo { get; } = "";
    public string Kisi { get; } = "";
    public string Giris { get; } = "";
    public string Cikis { get; } = "";
    public string Gecelik { get; } = "";
    public string Ekstralar { get; } = "";
    public string KalanGece { get; } = "";

    public string Siradaki { get; } = Dil.T("Önümüzdeki 90 günde rezervasyon yok");
}

public partial class OdaPlaniViewModel : ViewModelBase
{
    private readonly OdaServisi _servis = new();
    private List<OdaKutusu> _tumOdalar = new();

    public ObservableCollection<KatGrubu> Katlar { get; } = new();

    [ObservableProperty] private bool _yukleniyor = true;
    [ObservableProperty] private string? _hataMesaji;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FiltreTumu), nameof(FiltreDeniz), nameof(FiltreBos))]
    private string _filtre = "Tumu";

    public bool FiltreTumu => Filtre == "Tumu";
    public bool FiltreDeniz => Filtre == "Deniz";
    public bool FiltreBos => Filtre == "Bos";

    [ObservableProperty] private int _bosSayisi;
    [ObservableProperty] private int _doluSayisi;
    [ObservableProperty] private int _temizlikSayisi;
    [ObservableProperty] private int _arizaSayisi;
    [ObservableProperty] private string _ozet = "";

    [ObservableProperty] private OdaKutusu? _seciliOda;
    [ObservableProperty] private OdaDetayi? _detay;

    public OdaPlaniViewModel()
    {
        _ = YukleAsync();
    }

    private async Task YukleAsync(int? secilecekOdaId = null)
    {
        Yukleniyor = true;
        HataMesaji = null;
        try
        {
            var veri = await _servis.OdaPlaniGetirAsync();

            _tumOdalar = veri.Odalar
                .Select(o => new OdaKutusu(
                    o,
                    veri.SuAnkiKonaklamalar.GetValueOrDefault(o.Id),
                    veri.SiradakiRezervasyonlar.GetValueOrDefault(o.Id),
                    OdaSec))
                .ToList();

            BosSayisi = _tumOdalar.Count(k => k.Bos);
            DoluSayisi = _tumOdalar.Count(k => k.Dolu);
            TemizlikSayisi = _tumOdalar.Count(k => k.Temizlikte);
            ArizaSayisi = _tumOdalar.Count(k => k.Arizali);
            Ozet = Dil.F("{0} oda · {1} kat", _tumOdalar.Count, _tumOdalar.Select(k => k.Oda.Kat).Distinct().Count());

            KatlariOlustur();

            var secilecek = _tumOdalar.FirstOrDefault(k => k.Oda.Id == secilecekOdaId)
                            ?? _tumOdalar.FirstOrDefault(k => k.Dolu)
                            ?? _tumOdalar.FirstOrDefault();
            if (secilecek is not null)
                OdaSec(secilecek);
        }
        catch (Exception ex)
        {
            HataMesaji = Dil.T("Oda planı yüklenemedi: ") + ex.Message;
        }
        finally
        {
            Yukleniyor = false;
        }
    }

    private void KatlariOlustur()
    {
        IEnumerable<OdaKutusu> gorunen = Filtre switch
        {
            "Deniz" => _tumOdalar.Where(k => k.Oda.Manzara == Manzara.Deniz),
            "Bos" => _tumOdalar.Where(k => k.Bos),
            _ => _tumOdalar
        };

        Katlar.Clear();
        foreach (var kat in gorunen.GroupBy(k => k.Oda.Kat).OrderByDescending(g => g.Key))
        {
            var odalar = kat.ToList();
            var tipler = string.Join(" · ", odalar.Select(k => k.TipKisa).Distinct());
            var bilgi = Dil.F("{0} oda · {1} dolu · {2} boş", odalar.Count, odalar.Count(k => k.Dolu), odalar.Count(k => k.Bos));
            Katlar.Add(new KatGrubu(Dil.F("{0}. Kat · {1}", kat.Key, tipler), bilgi, odalar));
        }
    }

    partial void OnFiltreChanged(string value) => KatlariOlustur();

    private void OdaSec(OdaKutusu kutu)
    {
        if (SeciliOda is not null) SeciliOda.Secili = false;
        kutu.Secili = true;
        SeciliOda = kutu;
        Detay = new OdaDetayi(kutu);
    }

    [RelayCommand]
    private void FiltreSec(string filtre) => Filtre = filtre;

    [RelayCommand]
    private Task YenileAsync() => YukleAsync(SeciliOda?.Oda.Id);

    /// <summary>Temizliğe gönder / temizlik bitti / arızalı işaretle / arıza giderildi.</summary>
    [RelayCommand]
    private async Task DurumDegistirAsync(string yeniDurum)
    {
        if (SeciliOda is null || !Enum.TryParse<OdaDurumu>(yeniDurum, out var durum))
            return;

        try
        {
            await _servis.DurumGuncelleAsync(SeciliOda.Oda.Id, durum);
            await YukleAsync(SeciliOda.Oda.Id);
        }
        catch (Exception ex)
        {
            HataMesaji = Dil.T("Oda durumu güncellenemedi: ") + ex.Message;
        }
    }
}
