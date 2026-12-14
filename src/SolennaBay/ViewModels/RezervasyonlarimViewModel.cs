using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SolennaBay.Models;
using SolennaBay.Services;

namespace SolennaBay.ViewModels;

/// <summary>Misafirin tek bir rezervasyon kartı ve yapılabilecek işlemler.</summary>
public partial class RezervasyonKarti : ObservableObject
{
    public RezervasyonKarti(Rezervasyon r, RezervasyonlarimViewModel ust)
    {
        var bugun = RezervasyonServisi.Bugun;
        int kalanGun = r.GirisTarihi.DayNumber - bugun.DayNumber;
        bool aktif = r.Durum is RezervasyonDurumu.Onayli or RezervasyonDurumu.Opsiyonlu;

        Id = r.Id;
        FaturaId = r.Fatura?.Id;
        RezervasyonNo = r.RezervasyonNo;
        DurumAdi = r.DurumAdi;
        Konakliyor = r.Durum == RezervasyonDurumu.Konakliyor;
        Onayli = r.Durum == RezervasyonDurumu.Onayli;
        Opsiyonlu = r.Durum == RezervasyonDurumu.Opsiyonlu;
        Tamamlandi = r.Durum == RezervasyonDurumu.Tamamlandi;
        Iptal = r.Durum == RezervasyonDurumu.Iptal;

        Oda = Dil.F("{0} · Oda {1}", Dil.T(r.Oda.OdaTipi.Ad), r.Oda.OdaNo);
        Tarihler = $"{r.GirisTarihi.ToString("d MMM yyyy", Bicim.Tr)} – {r.CikisTarihi.ToString("d MMM yyyy", Bicim.Tr)}";
        Gece = Dil.Sayi(r.GeceSayisi, "{0} gece", "{0} night") + " · " + Dil.F("{0} yetişkin", r.Yetiskin) +
               (r.Cocuk > 0 ? ", " + Dil.F("{0} çocuk", r.Cocuk) : "");
        Toplam = Bicim.TL0(r.ToplamTutar + r.EkstraToplami);
        Odenen = Bicim.TL0(r.OdenenTutar);
        var kalan = Math.Max(0, r.ToplamTutar + r.EkstraToplami - r.OdenenTutar);
        KalanTutar = kalan;
        Kalan = Bicim.TL0(kalan);
        Ekstralar = r.Ekstralar.Count == 0 ? "" : Dil.T("Eklenen hizmetler: ") + string.Join(", ", r.Ekstralar.Select(e => Dil.T(e.EkstraHizmet.Ad)));

        GeriSayim = Konakliyor ? Dil.T("Konaklamanız sürüyor, iyi tatiller!")
                  : aktif && kalanGun > 0 ? Dil.F("Girişinize {0} gün", kalanGun)
                  : aktif && kalanGun <= 0 ? Dil.T("Giriş günü geldi")
                  : "";

        IptalEdilebilir = aktif && kalanGun >= MisafirServisi.UcretsizIptalGun;
        CheckInYapilabilir = aktif && kalanGun <= 0;
        OdemeYapilabilir = (aktif || Konakliyor) && kalan > 0;
        FaturaVar = FaturaId is not null;

        _ust = ust;
    }

    private readonly RezervasyonlarimViewModel _ust;

    public int Id { get; }
    public int? FaturaId { get; }
    public string RezervasyonNo { get; }
    public string DurumAdi { get; }
    public bool Konakliyor { get; }
    public bool Onayli { get; }
    public bool Opsiyonlu { get; }
    public bool Tamamlandi { get; }
    public bool Iptal { get; }
    public string Oda { get; }
    public string Tarihler { get; }
    public string Gece { get; }
    public string Toplam { get; }
    public string Odenen { get; }
    public decimal KalanTutar { get; }
    public string Kalan { get; }
    public string Ekstralar { get; }
    public string GeriSayim { get; }
    public bool IptalEdilebilir { get; }
    public bool CheckInYapilabilir { get; }
    public bool OdemeYapilabilir { get; }
    public bool FaturaVar { get; }

    [ObservableProperty] private bool _iptalOnayi;

    [RelayCommand] private void IptalIste() => IptalOnayi = true;
    [RelayCommand] private void IptalVazgec() => IptalOnayi = false;
    [RelayCommand] private Task IptalOnaylaAsync() => _ust.IptalEtAsync(this);
    [RelayCommand] private Task CheckInAsync() => _ust.CheckInAsync(this);
    [RelayCommand] private Task OdemeAsync() => _ust.KalaniOdeAsync(this);
    [RelayCommand] private Task FaturaAsync() => _ust.FaturaAcAsync(this);
}

/// <summary>Konaklamaya eklenebilecek hizmet kartı.</summary>
public class HizmetKarti
{
    public HizmetKarti(EkstraHizmet h, Func<HizmetKarti, Task> ekle)
    {
        Hizmet = h;
        Ad = Dil.T(h.Ad);
        Fiyat = Bicim.TL0(h.Fiyat);
        Aciklama = h.Kategori switch
        {
            EkstraKategori.Transfer => Dil.T("Milas-Bodrum Havalimanı'ndan özel araçla karşılama"),
            EkstraKategori.Spa => Dil.T("Ege masajı, hamam ve sauna keyfi"),
            EkstraKategori.Restoran => Dil.T("İskelede gün batımı eşliğinde"),
            EkstraKategori.GecCikis => Dil.T("Odanızı 16:00'ya kadar kullanın"),
            EkstraKategori.Minibar => Dil.T("Odanıza içecek ve atıştırmalık"),
            _ => Dil.T("Bodrum koylarında keyifli bir gün")
        };
        EkleCommand = new AsyncRelayCommand(() => ekle(this));
    }

    public EkstraHizmet Hizmet { get; }
    public string Ad { get; }
    public string Fiyat { get; }
    public string Aciklama { get; }
    public IAsyncRelayCommand EkleCommand { get; }
}

public partial class RezervasyonlarimViewModel : ViewModelBase
{
    private readonly IMisafirNavigasyon _nav;
    private readonly MisafirServisi _servis = new();
    private readonly RezervasyonServisi _rezervasyon = new();
    private List<Rezervasyon> _tumu = new();

    public RezervasyonlarimViewModel(IMisafirNavigasyon nav)
    {
        _nav = nav;
        _ = YukleAsync();
    }

    public ObservableCollection<RezervasyonKarti> Kartlar { get; } = new();
    public ObservableCollection<HizmetKarti> Hizmetler { get; } = new();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(GecmisSecili))]
    private bool _yaklasanSecili = true;

    public bool GecmisSecili => !YaklasanSecili;

    [ObservableProperty] private string _yaklasanBaslik = Dil.T("Yaklaşan");
    [ObservableProperty] private string _gecmisBaslik = Dil.T("Geçmiş");
    [ObservableProperty] private bool _bos;
    [ObservableProperty] private string? _mesaj;
    [ObservableProperty] private string? _hataMesaji;

    /// <summary>Ekstra hizmetlerin ekleneceği rezervasyon (en yakın aktif konaklama).</summary>
    [ObservableProperty] private string? _hizmetHedefi;
    private int? _hizmetRezervasyonId;

    private async Task YukleAsync()
    {
        try
        {
            _tumu = await _servis.RezervasyonlarimAsync(_nav.MisafirId);
            var bugun = RezervasyonServisi.Bugun;

            bool YaklasanMi(Rezervasyon r) => r.CikisTarihi >= bugun &&
                r.Durum is RezervasyonDurumu.Onayli or RezervasyonDurumu.Opsiyonlu or RezervasyonDurumu.Konakliyor;

            YaklasanBaslik = Dil.F("Yaklaşan ({0})", _tumu.Count(YaklasanMi));
            GecmisBaslik = Dil.F("Geçmiş ({0})", _tumu.Count(r => !YaklasanMi(r)));

            var liste = YaklasanSecili
                ? _tumu.Where(YaklasanMi).OrderBy(r => r.GirisTarihi)
                : _tumu.Where(r => !YaklasanMi(r)).OrderByDescending(r => r.GirisTarihi);

            Kartlar.Clear();
            foreach (var r in liste) Kartlar.Add(new RezervasyonKarti(r, this));
            Bos = Kartlar.Count == 0;

            // Hizmet eklenecek rezervasyon: konaklayan ya da en yakın onaylı rezervasyon
            var hedef = _tumu.Where(YaklasanMi).OrderBy(r => r.GirisTarihi).FirstOrDefault();
            _hizmetRezervasyonId = hedef?.Id;
            HizmetHedefi = hedef is null ? null
                : $"{hedef.RezervasyonNo} · {hedef.GirisTarihi.ToString("d MMM", Bicim.Tr)} – {hedef.CikisTarihi.ToString("d MMM", Bicim.Tr)}";

            if (Hizmetler.Count == 0)
                foreach (var h in await _rezervasyon.EkstraHizmetlerAsync())
                    if (h.Kategori != EkstraKategori.Minibar)
                        Hizmetler.Add(new HizmetKarti(h, HizmetEkleAsync));
        }
        catch (Exception ex)
        {
            HataMesaji = Dil.T("Rezervasyonlar yüklenemedi: ") + ex.Message;
        }
    }

    partial void OnYaklasanSeciliChanged(bool value) => _ = YukleAsync();

    [RelayCommand] private void YaklasanGoster() => YaklasanSecili = true;
    [RelayCommand] private void GecmisGoster() => YaklasanSecili = false;
    [RelayCommand] private void OdaAra() => _nav.AnaSayfa();

    private async Task IslemAsync(Func<Task> islem, string basari)
    {
        Mesaj = null;
        HataMesaji = null;
        try
        {
            await islem();
            Mesaj = basari;
            await YukleAsync();
        }
        catch (IsKuraliHatasi ex) { HataMesaji = ex.Message; }
        catch (Exception ex) { HataMesaji = Dil.T("İşlem yapılamadı: ") + ex.Message; }
    }

    public Task IptalEtAsync(RezervasyonKarti k) =>
        IslemAsync(() => _servis.IptalEtAsync(_nav.MisafirId, k.Id), Dil.F("{0} iptal edildi. Ön ödemeniz 3-5 iş günü içinde iade edilir.", k.RezervasyonNo));

    public Task CheckInAsync(RezervasyonKarti k) =>
        IslemAsync(() => _servis.OnlineCheckInAsync(_nav.MisafirId, k.Id), Dil.T("Online check-in tamamlandı! Resepsiyondan oda kartınızı alabilirsiniz."));

    public Task KalaniOdeAsync(RezervasyonKarti k) =>
        IslemAsync(() => _servis.OnlineOdemeAsync(_nav.MisafirId, k.Id, k.KalanTutar), Dil.F("{0} online ödeme alındı. Teşekkür ederiz!", k.Kalan));

    public async Task FaturaAcAsync(RezervasyonKarti k)
    {
        if (k.FaturaId is null) return;
        HataMesaji = null;
        try
        {
            var yol = await FaturaPdfServisi.KaydetVeAcAsync(k.FaturaId.Value);
            Mesaj = Dil.F("Fatura kaydedildi: {0}", yol);
        }
        catch (Exception ex) { HataMesaji = Dil.T("PDF oluşturulamadı: ") + ex.Message; }
    }

    private Task HizmetEkleAsync(HizmetKarti h)
    {
        if (_hizmetRezervasyonId is not int id)
        {
            HataMesaji = Dil.T("Hizmet eklemek için önce bir rezervasyon yapmalısınız.");
            return Task.CompletedTask;
        }
        return IslemAsync(() => _servis.EkstraTalepEtAsync(_nav.MisafirId, id, h.Hizmet.Id, 1),
            Dil.F("{0} konaklamanıza eklendi ({1}). Ücreti çıkışta hesabınıza yansır.", h.Ad, h.Fiyat));
    }
}
