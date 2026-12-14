using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SolennaBay.Models;
using SolennaBay.Services;

namespace SolennaBay.ViewModels;

public partial class RezervasyonlarViewModel : ViewModelBase
{
    private readonly INavigasyon? _nav;
    private readonly RezervasyonServisi _servis = new();

    /// <param name="arama">Gösterge panelindeki hızlı aramadan gelindiyse aranacak metin.</param>
    public RezervasyonlarViewModel(INavigasyon? nav = null, string? arama = null)
    {
        _nav = nav;
        if (!string.IsNullOrWhiteSpace(arama)) Arama = arama.Trim();
        _ = YukleAsync();
    }

    public ObservableCollection<RezervasyonSatiri> Satirlar { get; } = new();

    public List<string> DurumSecenekleri { get; } = new()
        { "Tüm durumlar", "Onaylı", "Opsiyonlu", "Konaklıyor", "Tamamlandı", "İptal" };

    [ObservableProperty] private string _arama = "";
    [ObservableProperty] private string _seciliDurum = "Tüm durumlar";
    [ObservableProperty] private string _ozet = "";
    [ObservableProperty] private bool _yukleniyor;
    [ObservableProperty] private string? _hataMesaji;
    [ObservableProperty] private bool _sonucYok;

    [ObservableProperty] private RezervasyonSatiri? _seciliSatir;
    [ObservableProperty] private FolyoViewModel? _folyo;

    private RezervasyonDurumu? DurumFiltresi => SeciliDurum switch
    {
        "Onaylı" => RezervasyonDurumu.Onayli,
        "Opsiyonlu" => RezervasyonDurumu.Opsiyonlu,
        "Konaklıyor" => RezervasyonDurumu.Konakliyor,
        "Tamamlandı" => RezervasyonDurumu.Tamamlandi,
        "İptal" => RezervasyonDurumu.Iptal,
        _ => null
    };

    [RelayCommand]
    private async Task YukleAsync()
    {
        Yukleniyor = true;
        HataMesaji = null;
        var seciliId = SeciliSatir?.Id;
        try
        {
            var liste = await _servis.ListeleAsync(Arama, DurumFiltresi);
            Satirlar.Clear();
            foreach (var r in liste) Satirlar.Add(new RezervasyonSatiri(r, Sec));

            SonucYok = Satirlar.Count == 0;
            Ozet = string.IsNullOrWhiteSpace(Arama) && DurumFiltresi is null
                ? Dil.F("Geçen haftadan itibaren {0} rezervasyon (en fazla 200)", Satirlar.Count)
                : Dil.F("{0} sonuç", Satirlar.Count);

            var tekrar = Satirlar.FirstOrDefault(s => s.Id == seciliId);
            if (tekrar is not null)
            {
                tekrar.Secili = true;
                SeciliSatir = tekrar;
            }
        }
        catch (Exception ex)
        {
            HataMesaji = Dil.T("Rezervasyonlar yüklenemedi: ") + ex.Message;
        }
        finally
        {
            Yukleniyor = false;
        }
    }

    partial void OnSeciliDurumChanged(string value) => _ = YukleAsync();

    private void Sec(RezervasyonSatiri satir)
    {
        if (SeciliSatir is not null) SeciliSatir.Secili = false;
        satir.Secili = true;
        SeciliSatir = satir;
        // Folyoda bir işlem yapılınca liste de yenilensin (durum/tutar değişmiş olabilir)
        Folyo = new FolyoViewModel(satir.Id, () => _ = YukleAsync());
    }

    [RelayCommand]
    private void YeniRezervasyon() => _nav?.Goster(new YeniRezervasyonViewModel(_nav));
}
