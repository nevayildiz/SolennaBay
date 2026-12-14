using System.Collections.ObjectModel;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SolennaBay.Models;
using SolennaBay.Services;

namespace SolennaBay.ViewModels;

/// <summary>Arama sonucundaki bir oda tipi (misafir oda numarası seçmez; sistem boş odayı atar).</summary>
public class MisafirOdaKarti
{
    public MisafirOdaKarti(OdaTipi tip, Manzara manzara, int bosOda, decimal toplam, int gece, Action<MisafirOdaKarti> sec)
    {
        Tip = tip;
        Manzara = manzara;
        Toplam = toplam;
        Ad = Dil.T(tip.Ad);
        Bilgi = Dil.F("{0} m² · en fazla {1} kişi", tip.Metrekare, tip.Kapasite);
        Ozellikler = tip.Ozellikler.Take(5).ToList();
        ToplamMetni = Bicim.TL0(toplam);
        GecelikMetni = Dil.F("{0} / gece · {1} gece", Bicim.TL0(Math.Round(toplam / gece)), gece);
        AzKaldi = bosOda <= 3;
        KalanMetni = bosOda <= 3 ? Dil.F("Son {0} oda", bosOda) : Dil.F("{0} oda müsait", bosOda);
        KahvaltiDahil = tip.Ozellikler.Any(o => o.Contains("Kahvaltı", StringComparison.OrdinalIgnoreCase));
        GorselRengi = Brush.Parse(tip.KategoriAdi switch
        {
            "Standart" => "#C9CFA8",
            "Deluxe" => "#E8B98F",
            "Aile" => "#D9A45E",
            _ => "#C77B4E"
        });
        SecCommand = new RelayCommand(() => sec(this));
    }

    public OdaTipi Tip { get; }
    public Manzara Manzara { get; }
    public decimal Toplam { get; }
    public string Ad { get; }
    public string Bilgi { get; }
    public List<string> Ozellikler { get; }
    public string ToplamMetni { get; }
    public string GecelikMetni { get; }
    public bool AzKaldi { get; }
    public string KalanMetni { get; }
    public bool KahvaltiDahil { get; }
    public IBrush GorselRengi { get; }
    public IRelayCommand SecCommand { get; }
}

public partial class MisafirOdalarViewModel : ViewModelBase
{
    private readonly IMisafirNavigasyon _nav;
    private readonly RezervasyonServisi _rezervasyon = new();
    private readonly MisafirServisi _misafir = new();
    private List<MisafirOdaKarti> _tumu = new();

    public MisafirOdalarViewModel(IMisafirNavigasyon nav, DateOnly giris, DateOnly cikis, int yetiskin, int cocuk)
    {
        _nav = nav;
        Giris = giris;
        Cikis = cikis;
        Yetiskin = yetiskin;
        Cocuk = cocuk;
        int gece = cikis.DayNumber - giris.DayNumber;
        AramaOzeti = Dil.F("{0} – {1} · {2} gece · ", giris.ToString("d MMMM", Bicim.Tr), cikis.ToString("d MMMM yyyy", Bicim.Tr), gece) +
                     (cocuk > 0 ? Dil.F("{0} yetişkin, {1} çocuk", yetiskin, cocuk) : Dil.F("{0} yetişkin", yetiskin));
        _ = YukleAsync();
    }

    public DateOnly Giris { get; }
    public DateOnly Cikis { get; }
    public int Yetiskin { get; }
    public int Cocuk { get; }
    public string AramaOzeti { get; }

    public ObservableCollection<MisafirOdaKarti> Odalar { get; } = new();

    [ObservableProperty] private bool _yukleniyor = true;
    [ObservableProperty] private string? _hataMesaji;
    [ObservableProperty] private bool _sonucYok;
    [ObservableProperty] private string? _oneri;

    [ObservableProperty] private bool _sadeceDeniz;
    [ObservableProperty] private bool _sadeceBalkonlu;
    [ObservableProperty] private bool _sadeceKahvaltili;

    partial void OnSadeceDenizChanged(bool value) => Filtrele();
    partial void OnSadeceBalkonluChanged(bool value) => Filtrele();
    partial void OnSadeceKahvaltiliChanged(bool value) => Filtrele();

    private async Task YukleAsync()
    {
        try
        {
            var uygun = await _rezervasyon.UygunOdalarAsync(Giris, Cikis, Yetiskin, Cocuk);
            _tumu = uygun
                .GroupBy(u => u.Oda.OdaTipiId)
                .Select(g => new MisafirOdaKarti(g.First().Oda.OdaTipi, g.First().Oda.Manzara, g.Count(),
                    g.First().Toplam, g.First().Gece, Sec))
                .OrderBy(k => k.Toplam)
                .ToList();

            Filtrele();

            // Sole'nin önerisi: tarih kaydırınca daha uygun fiyat var mı?
            if (_tumu.Count > 0)
            {
                var oneri = await _misafir.DahaUygunTarihAsync(_tumu[0].Tip, Giris, Cikis, Yetiskin, Cocuk);
                if (oneri is not null)
                    Oneri = Dil.F("{0} – {1} tarihlerinde ", oneri.Giris.ToString("d MMMM", Bicim.Tr), oneri.Cikis.ToString("d MMMM", Bicim.Tr)) +
                            Dil.F("gelirseniz {0} için gecelik fiyat yaklaşık %{1} daha uygun ", Dil.T(_tumu[0].Ad), oneri.IndirimYuzde) +
                            Dil.F("({0} / gece).", Bicim.TL0(oneri.GecelikOrtalama));
            }
        }
        catch (Exception ex)
        {
            HataMesaji = Dil.T("Odalar aranamadı: ") + ex.Message;
        }
        finally
        {
            Yukleniyor = false;
        }
    }

    private void Filtrele()
    {
        IEnumerable<MisafirOdaKarti> liste = _tumu;
        if (SadeceDeniz) liste = liste.Where(k => k.Manzara == Manzara.Deniz);
        if (SadeceBalkonlu) liste = liste.Where(k => k.Ozellikler.Any(o => o.Contains("alkon")));
        if (SadeceKahvaltili) liste = liste.Where(k => k.KahvaltiDahil);

        Odalar.Clear();
        foreach (var k in liste) Odalar.Add(k);
        SonucYok = Odalar.Count == 0;
    }

    private void Sec(MisafirOdaKarti kart) =>
        _nav.RezervasyonBaslat(kart.Tip, Giris, Cikis, Yetiskin, Cocuk, kart.Toplam);

    [RelayCommand]
    private void AramayiDegistir() => _nav.AnaSayfa();
}
