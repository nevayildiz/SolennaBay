using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SolennaBay.Models;
using SolennaBay.Services;

namespace SolennaBay.ViewModels;

/// <summary>
/// Misafir uygulamasının çerçevesi: üst menü (Ana Sayfa / Odalar / Rezervasyonlarım), içerik alanı
/// ve sağdan açılan Sole dijital konsiyerj paneli.
/// </summary>
public partial class MisafirKabukViewModel : ViewModelBase, IMisafirNavigasyon
{
    private readonly MainWindowViewModel _anaPencere;

    /// <param name="bekleyen">Ziyaretçiyken seçilmiş oda: giriş yaptıktan sonra doğrudan rezervasyon adımı açılır.</param>
    public MisafirKabukViewModel(MainWindowViewModel anaPencere, BekleyenRezervasyon? bekleyen = null)
    {
        _anaPencere = anaPencere;
        MisafirId = (Oturum.Kisi as Misafir)?.Id ?? 0;
        Sole = new SoleViewModel(MisafirId);

        if (bekleyen is not null && !ZiyaretciMi)
        {
            AktifMenu = "Odalar";
            AktifSayfa = new MisafirRezervasyonViewModel(this, bekleyen.Tip, bekleyen.Giris, bekleyen.Cikis,
                bekleyen.Yetiskin, bekleyen.Cocuk, bekleyen.Toplam);
        }
        else
        {
            AnaSayfa();
        }
    }

    public int MisafirId { get; }

    /// <summary>Giriş yapılmadan geziliyor: odalar, fiyatlar ve Sole açık; rezervasyon için giriş gerekir.</summary>
    public bool ZiyaretciMi => MisafirId == 0;
    public bool UyeMi => !ZiyaretciMi;
    public string Selamlama => Dil.F("Merhaba, {0}", Oturum.Kisi?.Ad);
    public string BasHarfler => Oturum.Kisi?.BasHarfler ?? "?";

    public SoleViewModel Sole { get; }
    [ObservableProperty] private bool _soleAcik;

    [ObservableProperty] private ViewModelBase? _aktifSayfa;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AnaSayfaAktif), nameof(OdalarAktif), nameof(RezervasyonlarimAktif))]
    private string _aktifMenu = "";

    public bool AnaSayfaAktif => AktifMenu == "AnaSayfa";
    public bool OdalarAktif => AktifMenu == "Odalar";
    public bool RezervasyonlarimAktif => AktifMenu == "Rezervasyonlarim";

    // ----- IMisafirNavigasyon -----

    public void AnaSayfa()
    {
        AktifMenu = "AnaSayfa";
        AktifSayfa = new MisafirAnaSayfaViewModel(this);
    }

    public void OdaAra(DateOnly giris, DateOnly cikis, int yetiskin, int cocuk)
    {
        AktifMenu = "Odalar";
        AktifSayfa = new MisafirOdalarViewModel(this, giris, cikis, yetiskin, cocuk);
    }

    public void Rezervasyonlarim()
    {
        AktifMenu = "Rezervasyonlarim";
        AktifSayfa = new RezervasyonlarimViewModel(this);
    }

    public void Goster(ViewModelBase sayfa) => AktifSayfa = sayfa;

    public void RezervasyonBaslat(OdaTipi tip, DateOnly giris, DateOnly cikis, int yetiskin, int cocuk, decimal toplam)
    {
        if (ZiyaretciMi)
        {
            _anaPencere.GirisIste(new BekleyenRezervasyon(tip, giris, cikis, yetiskin, cocuk, toplam));
            return;
        }
        AktifSayfa = new MisafirRezervasyonViewModel(this, tip, giris, cikis, yetiskin, cocuk, toplam);
    }

    public void SoleSor(string soru)
    {
        SoleAcik = true;
        if (!string.IsNullOrWhiteSpace(soru))
            _ = Sole.SorAsync(Dil.T(soru));
    }

    // ----- Menü komutları -----

    [RelayCommand]
    private void AnaSayfaGit() => AnaSayfa();

    [RelayCommand]
    private void OdalarGit()
    {
        // Varsayılan arama: yarından itibaren 3 gece, 2 yetişkin
        var yarin = RezervasyonServisi.Bugun.AddDays(1);
        OdaAra(yarin, yarin.AddDays(3), 2, 0);
    }

    [RelayCommand]
    private void RezervasyonlarimGit()
    {
        if (ZiyaretciMi) _anaPencere.GirisIste(null);
        else Rezervasyonlarim();
    }

    [RelayCommand]
    private void GirisYap() => _anaPencere.GirisIste(null);

    [RelayCommand]
    private void HesapOlustur() => _anaPencere.AktifSayfa = new KayitViewModel(_anaPencere);

    [RelayCommand]
    private void SoleAcKapat() => SoleAcik = !SoleAcik;

    [RelayCommand]
    private void CikisYap() => _anaPencere.CikisYap();
}
