using System.Collections.ObjectModel;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SolennaBay.Services;

namespace SolennaBay.ViewModels;

/// <summary>Sol menüdeki bir satır: başlık, ikon ve tıklanınca açılacak sayfayı üreten fonksiyon.</summary>
public class MenuOgesi
{
    public MenuOgesi(string baslik, string ikonYolu, Func<ViewModelBase> sayfaOlustur, bool yetkili = true)
    {
        Baslik = baslik;
        Ikon = Geometry.Parse(ikonYolu);
        SayfaOlustur = sayfaOlustur;
        Yetkili = yetkili;
    }

    public string Baslik { get; }
    public Geometry Ikon { get; }
    public Func<ViewModelBase> SayfaOlustur { get; }
    /// <summary>Giriş yapan kullanıcının rolü bu sayfayı görmeye yetkili mi?</summary>
    public bool Yetkili { get; }
}

public partial class PersonelPanelViewModel : ViewModelBase, INavigasyon
{
    private readonly MainWindowViewModel _anaPencere;

    public ObservableCollection<MenuOgesi> Menu { get; }

    [ObservableProperty] private MenuOgesi? _seciliMenu;
    [ObservableProperty] private ViewModelBase? _aktifIcerik;

    /// <summary>Sağdan açılan yapay zeka asistanı paneli (oturum boyunca aynı sohbet).</summary>
    public SoleViewModel Sole { get; } = new();
    [ObservableProperty] private bool _soleAcik;

    public string KullaniciAdi => Oturum.Kisi?.AdSoyad ?? Oturum.Kullanici?.Eposta ?? "";
    public string KullaniciUnvani => Dil.T(Oturum.Kisi?.Unvan ?? "");
    public string BasHarfler => Oturum.Kisi?.BasHarfler ?? "?";
    public bool SoleYetkisi => Oturum.SoleYetkisi;

    public PersonelPanelViewModel(MainWindowViewModel anaPencere)
    {
        _anaPencere = anaPencere;

        // Rol tabanlı yetki: her rol yalnızca işiyle ilgili sayfaları görür.
        //   Yönetici: hepsi · Resepsiyon: ön büro + faturalar · Muhasebe: gösterge, faturalar, raporlar
        //   Kat hizmetleri: yalnızca oda planı (temizlik / arıza durumu)
        var tumMenu = new List<MenuOgesi>
        {
            new("Gösterge Paneli", Ikonlar.Gosterge, () => new GostergePaneliViewModel(this), Oturum.GostergeYetkisi),
            new("Oda Planı", Ikonlar.OdaPlani, () => new OdaPlaniViewModel()),
            new("Rezervasyon Takvimi", Ikonlar.Takvim, () => new TakvimViewModel(), Oturum.OnBuroYetkisi),
            new("Rezervasyonlar", Ikonlar.Liste, () => new RezervasyonlarViewModel(this), Oturum.OnBuroYetkisi),
            new("Giriş / Çıkış", Ikonlar.Kapi, () => new GirisCikisViewModel(), Oturum.OnBuroYetkisi),
            new("Misafirler", Ikonlar.Kisi, () => new MisafirlerViewModel(), Oturum.OnBuroYetkisi),
            new("Faturalar", Ikonlar.Fatura, () => new FaturalarViewModel(), Oturum.FaturaYetkisi),
            new("Raporlar", Ikonlar.Rapor, () => new RaporlarViewModel(), Oturum.RaporYetkisi),
            new("Ayarlar", Ikonlar.Ayar, () => new AyarlarViewModel(), Oturum.YoneticiMi),
        };

        Menu = new ObservableCollection<MenuOgesi>(tumMenu.Where(m => m.Yetkili));
        SeciliMenu = Menu[0];
    }

    // Menü seçimini sayfayı yeniden oluşturmadan değiştirmek için (ör. aramayla açılan Rezervasyonlar)
    private bool _sessizSecim;

    partial void OnSeciliMenuChanged(MenuOgesi? value)
    {
        if (value is not null && !_sessizSecim)
            AktifIcerik = value.SayfaOlustur();
    }

    [RelayCommand]
    private void CikisYap() => _anaPencere.CikisYap();

    // ----- INavigasyon: sayfaların birbirini açması -----

    public void MenuyeGit(string baslik)
    {
        var oge = Menu.FirstOrDefault(m => m.Baslik == baslik);
        if (oge is null) return;
        if (ReferenceEquals(oge, SeciliMenu))
            AktifIcerik = oge.SayfaOlustur(); // aynı sayfa: yeniden yükle
        else
            SeciliMenu = oge;
    }

    public void Goster(ViewModelBase sayfa)
    {
        SeciliMenu = null; // menüde olmayan sayfa: seçimi kaldır
        AktifIcerik = sayfa;
    }

    public void RezervasyonAra(string metin)
    {
        var oge = Menu.FirstOrDefault(m => m.Baslik == "Rezervasyonlar");
        if (oge is null) return;

        _sessizSecim = true;
        SeciliMenu = oge; // menüde "Rezervasyonlar" seçili görünsün
        _sessizSecim = false;
        AktifIcerik = new RezervasyonlarViewModel(this, metin);
    }

    public void SoleSor(string soru)
    {
        if (!SoleYetkisi) return;
        SoleAcik = true;
        if (!string.IsNullOrWhiteSpace(soru))
            _ = Sole.SorAsync(Dil.T(soru));
    }

    [RelayCommand]
    private void SoleAcKapat() => SoleAcik = !SoleAcik;
}

/// <summary>Menü ikonlarının vektör çizimleri (24×24).</summary>
public static class Ikonlar
{
    public const string Gosterge = "F1 M3,13H11V3H3V13M3,21H11V15H3V21M13,21H21V11H13V21M13,3V9H21V3H13Z";
    public const string OdaPlani = "F1 M3,3H10V10H3Z M14,3H21V10H14Z M3,14H10V21H3Z M14,14H21V21H14Z";
    public const string Takvim = "M4,5H20V21H4Z M6,10H18V19H6Z M7,2H9V5H7Z M15,2H17V5H15Z";
    public const string Liste = "F1 M4,5H6V7H4Z M8,5H20V7H8Z M4,11H6V13H4Z M8,11H20V13H8Z M4,17H6V19H4Z M8,17H20V19H8Z";
    public const string Kapi = "M5,3H17V21H5Z M7,5H15V19H7Z M12,11H14V13H12Z";
    public const string Kisi = "F1 M12,3A4,4 0 1 1 12,11A4,4 0 1 1 12,3Z M4,21C4,16.5 7.5,13 12,13C16.5,13 20,16.5 20,21Z";
    public const string Fatura = "M6,2H18V22L15,20L12,22L9,20L6,22Z M8,6H16V8H8Z M8,10H16V12H8Z M8,14H13V16H8Z";
    public const string Rapor = "F1 M4,20H20V22H4Z M5,12H8V19H5Z M10,7H13V19H10Z M15,10H18V19H15Z";
    public const string Ayar = "F1 M4,6H20V8H4Z M4,16H20V18H4Z M8,4H11V10H8Z M14,14H17V20H14Z";
    public const string Yildiz = "F1 M12,2L14.5,9.5L22,12L14.5,14.5L12,22L9.5,14.5L2,12L9.5,9.5Z";
}
