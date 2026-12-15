using System.Collections.ObjectModel;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SolennaBay.Data;
using SolennaBay.Models;
using SolennaBay.Repositories;
using SolennaBay.Services;

namespace SolennaBay.ViewModels;

/// <summary>Ana sayfadaki oda tipi kartı.</summary>
public class OdaTipiKarti
{
    public OdaTipiKarti(OdaTipi t, Action ara)
    {
        Ad = Dil.T(t.Ad);
        Bilgi = Dil.F("{0} m² · {1} kişiye kadar", t.Metrekare, t.Kapasite);
        Ozellikler = string.Join(" · ", t.Ozellikler.Take(3).Select(Dil.T));
        Fiyat = Bicim.TL0(t.TabanFiyat);
        Aciklama = Dil.T(t.Aciklama ?? "");
        GorselRengi = Brush.Parse(t.KategoriAdi switch
        {
            "Standart" => "#C9CFA8",
            "Deluxe" => "#E8B98F",
            "Aile" => "#D9A45E",
            _ => "#C77B4E"
        });
        EnCokTercih = t.KategoriAdi == "Deluxe";
        AraCommand = new RelayCommand(ara);
    }

    public string Ad { get; }
    public string Bilgi { get; }
    public string Ozellikler { get; }
    public string Fiyat { get; }
    public string Aciklama { get; }
    public IBrush GorselRengi { get; }
    public bool EnCokTercih { get; }
    public IRelayCommand AraCommand { get; }
}

public partial class MisafirAnaSayfaViewModel : ViewModelBase
{
    private readonly IMisafirNavigasyon _nav;

    public MisafirAnaSayfaViewModel(IMisafirNavigasyon nav)
    {
        _nav = nav;
        _ = YukleAsync();
    }

    // ----- Arama formu -----
    [ObservableProperty] private DateTime? _girisTarihi = DateTime.Today.AddDays(1);
    [ObservableProperty] private DateTime? _cikisTarihi = DateTime.Today.AddDays(4);
    [ObservableProperty] private decimal? _yetiskin = 2;
    [ObservableProperty] private decimal? _cocuk = 0;
    [ObservableProperty] private string? _hataMesaji;

    // Gerçek rezervasyon sitelerindeki gibi: giriş tarihi çıkışı geçerse çıkış, gece sayısı korunarak kayar.
    partial void OnGirisTarihiChanged(DateTime? oldValue, DateTime? newValue)
    {
        HataMesaji = null;
        if (newValue is not null && (CikisTarihi is null || CikisTarihi.Value.Date <= newValue.Value.Date))
        {
            int gece = oldValue is not null && CikisTarihi is not null
                ? Math.Max(1, (CikisTarihi.Value.Date - oldValue.Value.Date).Days)
                : 1;
            CikisTarihi = newValue.Value.Date.AddDays(gece);
        }
        // Çıkış tarihi güncellendikten sonra takvimin ilk seçilebilir gününü değiştir
        OnPropertyChanged(nameof(EnErkenCikis));
    }

    partial void OnCikisTarihiChanged(DateTime? value) => HataMesaji = null;

    /// <summary>Takvimlerde seçilebilecek ilk günler.</summary>
    public DateTime? EnErkenGiris => DateTime.Today;
    public DateTime? EnErkenCikis => (GirisTarihi ?? DateTime.Today).Date.AddDays(1);

    public ObservableCollection<OdaTipiKarti> OdaTipleri { get; } = new();

    // ----- Yaklaşan rezervasyon kartı -----
    [ObservableProperty] private bool _rezervasyonVar;
    [ObservableProperty] private string _rezervasyonNo = "";
    [ObservableProperty] private string _kalanGun = "";
    [ObservableProperty] private string _tarihler = "";
    [ObservableProperty] private string _odaBilgisi = "";
    [ObservableProperty] private string _toplam = "";
    [ObservableProperty] private string _odemeDurumu = "";

    private async Task YukleAsync()
    {
        try
        {
            foreach (var t in await new MisafirServisi().OdaTipleriAsync())
                OdaTipleri.Add(new OdaTipiKarti(t, Ara));

            await using var db = new OtelDbContext();
            var r = await new RezervasyonRepository(db).YaklasanRezervasyonAsync(_nav.MisafirId);
            if (r is null) return;

            int kalan = r.GirisTarihi.DayNumber - RezervasyonServisi.Bugun.DayNumber;
            RezervasyonNo = r.RezervasyonNo;
            KalanGun = kalan > 0 ? Dil.F("{0} gün", kalan) : Dil.T("Konaklamanız sürüyor");
            Tarihler = $"{r.GirisTarihi.ToString("d MMM yyyy", Bicim.Tr)} – {r.CikisTarihi.ToString("d MMM yyyy", Bicim.Tr)} · " + Dil.Sayi(r.GeceSayisi, "{0} gece", "{0} night");
            OdaBilgisi = Dil.F("{0} · Oda {1}", Dil.T(r.Oda.OdaTipi.Ad), r.Oda.OdaNo);
            Toplam = Bicim.TL0(r.ToplamTutar);
            OdemeDurumu = r.OdenenTutar >= r.ToplamTutar ? Dil.T("Ödendi") : Dil.F("{0} ön ödeme alındı", Bicim.TL0(r.OdenenTutar));
            RezervasyonVar = true;
        }
        catch (Exception ex)
        {
            HataMesaji = Dil.T("Bilgiler yüklenemedi: ") + ex.Message;
        }
    }

    [RelayCommand]
    private void Ara()
    {
        HataMesaji = null;
        if (GirisTarihi is null || CikisTarihi is null) { HataMesaji = Dil.T("Giriş ve çıkış tarihlerini seçin."); return; }
        var giris = DateOnly.FromDateTime(GirisTarihi.Value);
        var cikis = DateOnly.FromDateTime(CikisTarihi.Value);
        if (giris < RezervasyonServisi.Bugun) { HataMesaji = Dil.T("Giriş tarihi geçmişte olamaz."); return; }
        if (cikis <= giris) { HataMesaji = Dil.T("Çıkış tarihi giriş tarihinden sonra olmalı."); return; }
        if (cikis.DayNumber - giris.DayNumber > 30) { HataMesaji = Dil.T("Online rezervasyon en fazla 30 gece olabilir."); return; }

        _nav.OdaAra(giris, cikis, (int)(Yetiskin ?? 2), (int)(Cocuk ?? 0));
    }

    [RelayCommand]
    private void RezervasyonlarimGit() => _nav.Rezervasyonlarim();

    [RelayCommand]
    private void SoleSor(string soru) => _nav.SoleSor(soru);
}
