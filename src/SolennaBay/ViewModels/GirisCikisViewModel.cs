using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SolennaBay.Services;

namespace SolennaBay.ViewModels;

/// <summary>Resepsiyonun günlük işleri: bugün gelecekler, ayrılacaklar ve içerideki misafirler.</summary>
public partial class GirisCikisViewModel : ViewModelBase
{
    private readonly RezervasyonServisi _servis = new();

    public GirisCikisViewModel()
    {
        _ = YukleAsync();
    }

    public string TarihMetni => DateTime.Today.ToString("d MMMM yyyy, dddd", Bicim.Tr);

    public ObservableCollection<RezervasyonSatiri> Gelecekler { get; } = new();
    public ObservableCollection<RezervasyonSatiri> Ayrilacaklar { get; } = new();
    public ObservableCollection<RezervasyonSatiri> Konaklayanlar { get; } = new();

    [ObservableProperty] private string _gelecekBaslik = Dil.T("Gelecek misafirler");
    [ObservableProperty] private string _ayrilacakBaslik = Dil.T("Ayrılacak misafirler");
    [ObservableProperty] private string _konaklayanBaslik = Dil.T("Konaklayan misafirler");
    [ObservableProperty] private bool _gelecekYok;
    [ObservableProperty] private bool _ayrilacakYok;
    [ObservableProperty] private bool _yukleniyor;
    [ObservableProperty] private string? _hataMesaji;

    [ObservableProperty] private RezervasyonSatiri? _seciliSatir;
    [ObservableProperty] private FolyoViewModel? _folyo;

    [RelayCommand]
    private async Task YukleAsync()
    {
        Yukleniyor = true;
        HataMesaji = null;
        var seciliId = SeciliSatir?.Id;
        try
        {
            var h = await _servis.GunlukHareketlerAsync();

            Doldur(Gelecekler, h.Gelecekler);
            Doldur(Ayrilacaklar, h.Ayrilacaklar);
            Doldur(Konaklayanlar, h.Konaklayanlar);

            GelecekBaslik = Dil.F("Giriş bekleyenler ({0})", Gelecekler.Count);
            AyrilacakBaslik = Dil.F("Bugün ayrılacaklar ({0})", Ayrilacaklar.Count);
            KonaklayanBaslik = Dil.F("Konaklayan misafirler ({0})", Konaklayanlar.Count);
            GelecekYok = Gelecekler.Count == 0;
            AyrilacakYok = Ayrilacaklar.Count == 0;

            var tumu = Gelecekler.Concat(Ayrilacaklar).Concat(Konaklayanlar);
            var tekrar = tumu.FirstOrDefault(s => s.Id == seciliId);
            if (tekrar is not null)
            {
                tekrar.Secili = true;
                SeciliSatir = tekrar;
            }
        }
        catch (Exception ex)
        {
            HataMesaji = Dil.T("Günlük hareketler yüklenemedi: ") + ex.Message;
        }
        finally
        {
            Yukleniyor = false;
        }
    }

    private void Doldur(ObservableCollection<RezervasyonSatiri> hedef, IEnumerable<Models.Rezervasyon> kaynak)
    {
        hedef.Clear();
        foreach (var r in kaynak) hedef.Add(new RezervasyonSatiri(r, Sec));
    }

    private void Sec(RezervasyonSatiri satir)
    {
        if (SeciliSatir is not null) SeciliSatir.Secili = false;
        satir.Secili = true;
        SeciliSatir = satir;
        Folyo = new FolyoViewModel(satir.Id, () => _ = YukleAsync());
    }
}
