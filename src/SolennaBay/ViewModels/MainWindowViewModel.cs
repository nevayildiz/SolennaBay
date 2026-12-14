using CommunityToolkit.Mvvm.ComponentModel;
using SolennaBay.Models;
using SolennaBay.Services;

namespace SolennaBay.ViewModels;

/// <summary>Giriş yapmamış ziyaretçinin seçtiği oda: giriş/kayıttan sonra rezervasyona buradan devam edilir.</summary>
public record BekleyenRezervasyon(OdaTipi Tip, DateOnly Giris, DateOnly Cikis, int Yetiskin, int Cocuk, decimal Toplam);

/// <summary>Pencerenin içinde hangi büyük ekranın (giriş / personel paneli / misafir uygulaması) görüneceğini yönetir.</summary>
public partial class MainWindowViewModel : ViewModelBase
{
    [ObservableProperty]
    private ViewModelBase _aktifSayfa;

    public MainWindowViewModel()
    {
        _aktifSayfa = new GirisViewModel(this);
        Dil.Degisti += DilDegisti;
    }

    /// <summary>
    /// Dil değişti: açık olan büyük ekranı yeniden kurar, böylece tüm metinler yeni dilde okunur.
    /// Oturum ve (varsa) ziyaretçinin seçtiği oda korunur.
    /// </summary>
    private void DilDegisti()
    {
        AktifSayfa = AktifSayfa switch
        {
            GirisViewModel g => new GirisViewModel(this, g.MisafirSecili, string.IsNullOrWhiteSpace(g.Eposta) ? null : g.Eposta),
            MisafirKabukViewModel => new MisafirKabukViewModel(this),
            PersonelPanelViewModel => new PersonelPanelViewModel(this),
            _ => AktifSayfa
        };
    }

    /// <summary>Ziyaretçi oda seçip "rezervasyon yap" dediyse, giriş sonrası devam etmek için saklanır.</summary>
    public BekleyenRezervasyon? Bekleyen { get; private set; }

    public void GirisBasarili()
    {
        if (Oturum.Kullanici?.Rol == KullaniciRolu.Misafir)
        {
            var bekleyen = Bekleyen;
            Bekleyen = null;
            AktifSayfa = new MisafirKabukViewModel(this, bekleyen);
        }
        else
        {
            Bekleyen = null;
            AktifSayfa = new PersonelPanelViewModel(this);
        }
    }

    /// <summary>Giriş yapmadan otel sayfalarını gezme (odalar, fiyatlar, müsaitlik, Sole).</summary>
    public void ZiyaretciOlarakGez()
    {
        Oturum.Kapat();
        AktifSayfa = new MisafirKabukViewModel(this);
    }

    /// <summary>Ziyaretçi rezervasyon yapmak istedi: seçimi sakla ve giriş ekranına (misafir sekmesi) git.</summary>
    public void GirisIste(BekleyenRezervasyon? bekleyen)
    {
        Bekleyen = bekleyen;
        AktifSayfa = new GirisViewModel(this, misafirSekmesi: true);
    }

    public void CikisYap()
    {
        Oturum.Kapat();
        Bekleyen = null;
        AktifSayfa = new GirisViewModel(this);
    }
}
