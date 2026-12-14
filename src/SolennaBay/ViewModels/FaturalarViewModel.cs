using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SolennaBay.Models;
using SolennaBay.Services;

namespace SolennaBay.ViewModels;

public class FaturaSatiri
{
    public FaturaSatiri(Fatura f, Func<FaturaSatiri, Task> pdf)
    {
        Id = f.Id;
        FaturaNo = f.FaturaNo;
        Tarih = f.KesimTarihi.ToLocalTime().ToString("dd.MM.yyyy");
        Misafir = f.Rezervasyon.Misafir.AdSoyad;
        RezervasyonNo = f.Rezervasyon.RezervasyonNo;
        Oda = f.Rezervasyon.Oda.OdaNo;
        AraToplam = Bicim.TL0(f.AraToplam);
        Toplam = Bicim.TL(f.Toplam);
        PdfCommand = new AsyncRelayCommand(() => pdf(this));
    }

    public int Id { get; }
    public string FaturaNo { get; }
    public string Tarih { get; }
    public string Misafir { get; }
    public string RezervasyonNo { get; }
    public string Oda { get; }
    public string AraToplam { get; }
    public string Toplam { get; }
    public IAsyncRelayCommand PdfCommand { get; }
}

public partial class FaturalarViewModel : ViewModelBase
{
    private readonly RezervasyonServisi _servis = new();

    public FaturalarViewModel()
    {
        _ = YukleAsync();
    }

    public ObservableCollection<FaturaSatiri> Faturalar { get; } = new();

    [ObservableProperty] private string _arama = "";
    [ObservableProperty] private string _ozet = "";
    [ObservableProperty] private bool _yukleniyor;
    [ObservableProperty] private string? _hataMesaji;
    [ObservableProperty] private string? _mesaj;

    public string Klasor => FaturaPdfServisi.Klasor;

    [RelayCommand]
    private async Task YukleAsync()
    {
        Yukleniyor = true;
        HataMesaji = null;
        try
        {
            var liste = await _servis.FaturalariListeleAsync(Arama);
            Faturalar.Clear();
            foreach (var f in liste) Faturalar.Add(new FaturaSatiri(f, PdfAcAsync));
            Ozet = string.IsNullOrWhiteSpace(Arama)
                ? $"Son {Faturalar.Count} fatura"
                : Dil.F("{0} sonuç", Faturalar.Count);
        }
        catch (Exception ex)
        {
            HataMesaji = Dil.T("Faturalar yüklenemedi: ") + ex.Message;
        }
        finally
        {
            Yukleniyor = false;
        }
    }

    private async Task PdfAcAsync(FaturaSatiri satir)
    {
        HataMesaji = null;
        try
        {
            var yol = await FaturaPdfServisi.KaydetVeAcAsync(satir.Id);
            Mesaj = $"{satir.FaturaNo} kaydedildi: {yol}";
        }
        catch (Exception ex)
        {
            HataMesaji = Dil.T("PDF oluşturulamadı: ") + ex.Message;
        }
    }
}
