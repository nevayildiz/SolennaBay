using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SolennaBay.Models;
using SolennaBay.Services;

namespace SolennaBay.ViewModels;

/// <summary>Folyodaki bir satır. SilCommand doluysa (hesap açık ekstra hizmet) satır silinebilir.</summary>
public record FolyoKalemi(string Aciklama, string Adet, string Birim, string Tutar, IRelayCommand? SilCommand = null)
{
    public bool Silinebilir => SilCommand is not null;
}

public record OdemeKalemi(string Tarih, string Yontem, string Tutar);

/// <summary>Folyonun "İşlem geçmişi" bölümünde bir satır: kim, ne zaman, ne yaptı.</summary>
public record GecmisKalemi(string Zaman, string Kisi, string Aciklama);

/// <summary>
/// Misafir hesabı (folyo): bir rezervasyonun tüm bilgileri, kalemleri, ödemeleri ve yapılabilecek işlemler.
/// Rezervasyonlar ve Giriş / Çıkış ekranlarının sağ panelinde ortak kullanılır.
/// </summary>
public partial class FolyoViewModel : ViewModelBase
{
    private readonly int _rezervasyonId;
    private readonly Action? _degisti;
    private readonly RezervasyonServisi _servis = new();
    private int? _faturaId;

    public FolyoViewModel(int rezervasyonId, Action? degisti = null)
    {
        _rezervasyonId = rezervasyonId;
        _degisti = degisti;
        _ = YukleAsync();
    }

    [ObservableProperty] private bool _yuklendi;
    [ObservableProperty] private bool _mesgul;
    [ObservableProperty] private string? _mesaj;
    [ObservableProperty] private string? _hataMesaji;

    // Başlık
    [ObservableProperty] private string _rezervasyonNo = "";
    [ObservableProperty] private string _durumAdi = "";
    [ObservableProperty] private bool _konakliyor;
    [ObservableProperty] private bool _onayli;
    [ObservableProperty] private bool _opsiyonlu;
    [ObservableProperty] private bool _tamamlandi;
    [ObservableProperty] private bool _iptal;

    // Bilgiler
    [ObservableProperty] private string _misafir = "";
    [ObservableProperty] private string _misafirIletisim = "";
    [ObservableProperty] private string _oda = "";
    [ObservableProperty] private string _tarihler = "";
    [ObservableProperty] private string _kisi = "";
    [ObservableProperty] private string _kanal = "";
    [ObservableProperty] private string? _notlar;
    [ObservableProperty] private string? _bilgiNotu;

    public ObservableCollection<FolyoKalemi> Kalemler { get; } = new();
    public ObservableCollection<OdemeKalemi> Odemeler { get; } = new();
    public ObservableCollection<GecmisKalemi> Gecmis { get; } = new();
    [ObservableProperty] private bool _gecmisVar;

    [ObservableProperty] private string _araToplam = "";
    [ObservableProperty] private string _kdv = "";
    [ObservableProperty] private string _genelToplam = "";
    [ObservableProperty] private string _odenen = "";
    [ObservableProperty] private string _kalan = "";
    [ObservableProperty] private bool _kalanVar;
    [ObservableProperty] private bool _odemeYok;

    // Yapılabilecek işlemler
    [ObservableProperty] private bool _checkInYapilabilir;
    [ObservableProperty] private bool _checkOutYapilabilir;
    [ObservableProperty] private bool _ekstraEklenebilir;
    [ObservableProperty] private bool _odemeAlinabilir;
    [ObservableProperty] private bool _iptalEdilebilir;
    [ObservableProperty] private bool _faturaVar;
    [ObservableProperty] private bool _iptalOnayiBekleniyor;

    // Ekstra ve ödeme girişleri
    public ObservableCollection<EkstraHizmet> Hizmetler { get; } = new();
    [ObservableProperty] private EkstraHizmet? _seciliHizmet;
    [ObservableProperty] private decimal? _ekstraAdet = 1;
    [ObservableProperty] private decimal? _odemeTutari;
    [ObservableProperty] private string _odemeYontemi = "Kart";
    public List<string> OdemeYontemleri => Bicim.OdemeYontemleri;

    /// <summary>Bu rezervasyonda kimin ne zaman hangi işlemi yaptığı (işlem geçmişinden).</summary>
    private async Task GecmisYukleAsync()
    {
        try
        {
            var kayitlar = await new AyarServisi().RezervasyonGecmisiAsync(_rezervasyonId);
            Gecmis.Clear();
            foreach (var k in kayitlar)
            {
                // Açıklamadaki tekrar eden rezervasyon numarasını çıkar: "Giriş yapıldı · SB-2026-01234 · Oda 104" → "Giriş yapıldı · Oda 104"
                var aciklama = k.Aciklama.Replace($" · {RezervasyonNo}", "");
                Gecmis.Add(new GecmisKalemi(k.Zaman.ToLocalTime().ToString("dd.MM.yyyy HH:mm"), Dil.T(k.Kisi), Dil.Kayit(aciklama)));
            }
            GecmisVar = Gecmis.Count > 0;
        }
        catch
        {
            GecmisVar = false; // geçmiş yalnızca bilgi amaçlı; folyonun geri kalanı çalışmaya devam eder
        }
    }

    private async Task YukleAsync()
    {
        try
        {
            var r = await _servis.DetayGetirAsync(_rezervasyonId);
            var bugun = RezervasyonServisi.Bugun;

            RezervasyonNo = r.RezervasyonNo;
            DurumAdi = r.DurumAdi;
            Konakliyor = r.Durum == RezervasyonDurumu.Konakliyor;
            Onayli = r.Durum == RezervasyonDurumu.Onayli;
            Opsiyonlu = r.Durum == RezervasyonDurumu.Opsiyonlu;
            Tamamlandi = r.Durum == RezervasyonDurumu.Tamamlandi;
            Iptal = r.Durum == RezervasyonDurumu.Iptal;

            Misafir = r.Misafir.AdSoyad + (r.Misafir.VipMi ? "  ★ VIP" : "");
            MisafirIletisim = string.Join(" · ", new[] { r.Misafir.Telefon, r.Misafir.Eposta }.Where(x => !string.IsNullOrEmpty(x)));
            Oda = Dil.F("Oda {0}", r.Oda.OdaNo) + " · " + Dil.T(r.Oda.OdaTipi.Ad);
            Tarihler = $"{r.GirisTarihi.ToString("d MMM yyyy", Bicim.Tr)} – {r.CikisTarihi.ToString("d MMM yyyy", Bicim.Tr)}";
            Kisi = r.Cocuk > 0 ? Dil.F("{0} yetişkin, {1} çocuk", r.Yetiskin, r.Cocuk) : Dil.F("{0} yetişkin", r.Yetiskin);
            Kanal = r.Kanal == RezervasyonKanali.Online ? Dil.T("Online") : Dil.T("Resepsiyon");
            Notlar = r.Notlar;

            // Konaklama tutarı: konaklayan misafir bugün çıkarsa sadece kalınan geceler ücretlendirilir
            int gece = r.GeceSayisi;
            decimal konaklama = r.ToplamTutar;
            BilgiNotu = null;
            if (Konakliyor && bugun > r.GirisTarihi && bugun < r.CikisTarihi)
            {
                gece = bugun.DayNumber - r.GirisTarihi.DayNumber;
                konaklama = r.GecelikFiyat * gece;
                BilgiNotu = Dil.F("Planlanan çıkış {0}. Bugün çıkış yapılırsa {1} gece ücretlendirilir.", r.CikisTarihi.ToString("d MMM", Bicim.Tr), gece);
            }
            else if (Konakliyor && r.CikisTarihi < bugun)
            {
                BilgiNotu = Dil.T("Çıkış tarihi geçti; misafirin çıkışı henüz yapılmadı.");
            }
            else if ((Onayli || Opsiyonlu) && r.GirisTarihi < bugun)
            {
                BilgiNotu = Dil.T("Giriş tarihi geçti; misafir henüz gelmedi (no-show olabilir).");
            }

            Kalemler.Clear();
            Kalemler.Add(new FolyoKalemi(Dil.F("Konaklama · {0}", Dil.T(r.Oda.OdaTipi.KategoriAdi)), Dil.Sayi(gece, "{0} gece", "{0} night"),
                Bicim.TL0(r.GecelikFiyat), Bicim.TL0(konaklama)));
            // Hesap açıkken (fatura kesilmeden) yanlış eklenen hizmet silinebilir
            bool hesapAcik = r.Durum is RezervasyonDurumu.Konakliyor or RezervasyonDurumu.Onayli or RezervasyonDurumu.Opsiyonlu;
            foreach (var e in r.Ekstralar.OrderBy(x => x.Tarih))
            {
                var ekstraId = e.Id;
                var ad = Dil.T(e.EkstraHizmet.Ad);
                IRelayCommand? sil = hesapAcik
                    ? new AsyncRelayCommand(() => IslemYapAsync(() => _servis.EkstraSilAsync(_rezervasyonId, ekstraId),
                        Dil.F("{0} hesaptan çıkarıldı.", ad)))
                    : null;
                Kalemler.Add(new FolyoKalemi(ad, e.Adet.ToString(), Bicim.TL0(e.BirimFiyat), Bicim.TL0(e.Tutar), sil));
            }

            decimal ara, kdv, toplam;
            if (r.Fatura is { } f)
            {
                ara = f.AraToplam; kdv = f.Kdv; toplam = f.Toplam;
                _faturaId = f.Id;
            }
            else
            {
                ara = konaklama + r.EkstraToplami;
                kdv = Math.Round(ara * Fatura.VarsayilanKdvOrani, 2);
                toplam = ara + kdv;
                _faturaId = null;
            }

            var odenen = r.OdenenTutar;
            var kalan = Iptal ? 0 : Math.Max(0, toplam - odenen);

            AraToplam = Bicim.TL(ara);
            Kdv = Bicim.TL(kdv);
            GenelToplam = Bicim.TL(toplam);
            Odenen = Bicim.TL(odenen);
            Kalan = Bicim.TL(kalan);
            KalanVar = kalan > 0;

            Odemeler.Clear();
            foreach (var o in r.Odemeler.OrderBy(x => x.Tarih))
                Odemeler.Add(new OdemeKalemi(o.Tarih.ToLocalTime().ToString("dd.MM.yyyy"), Dil.T(o.Yontem.ToString()), Bicim.TL(o.Tutar)));
            OdemeYok = Odemeler.Count == 0;

            CheckInYapilabilir = (Onayli || Opsiyonlu) && r.GirisTarihi <= bugun;
            CheckOutYapilabilir = Konakliyor;
            EkstraEklenebilir = Konakliyor;
            OdemeAlinabilir = (Onayli || Opsiyonlu || Konakliyor) && kalan > 0;
            IptalEdilebilir = Onayli || Opsiyonlu;
            FaturaVar = _faturaId is not null;
            IptalOnayiBekleniyor = false;
            OdemeTutari = kalan > 0 ? Math.Round(kalan, 2) : null;

            if (EkstraEklenebilir && Hizmetler.Count == 0)
            {
                foreach (var h in await _servis.EkstraHizmetlerAsync()) Hizmetler.Add(h);
                SeciliHizmet = Hizmetler.FirstOrDefault();
            }

            Yuklendi = true;
            await GecmisYukleAsync();
        }
        catch (Exception ex)
        {
            HataMesaji = Dil.T("Rezervasyon yüklenemedi: ") + ex.Message;
        }
    }

    /// <summary>İşlemleri tek noktadan çalıştırır: hata yakalama, mesaj, yenileme.</summary>
    private async Task IslemYapAsync(Func<Task> islem, string basariMesaji)
    {
        Mesgul = true;
        HataMesaji = null;
        Mesaj = null;
        try
        {
            await islem();
            await YukleAsync();
            Mesaj = basariMesaji;
            _degisti?.Invoke();
        }
        catch (IsKuraliHatasi ex)
        {
            HataMesaji = ex.Message;
        }
        catch (Exception ex)
        {
            HataMesaji = Dil.T("İşlem yapılamadı: ") + ex.Message;
        }
        finally
        {
            Mesgul = false;
        }
    }

    [RelayCommand]
    private Task CheckInAsync() =>
        IslemYapAsync(() => _servis.CheckInAsync(_rezervasyonId), Dil.T("Giriş yapıldı. Oda artık dolu görünüyor."));

    [RelayCommand]
    private Task EkstraEkleAsync()
    {
        if (SeciliHizmet is null) return Task.CompletedTask;
        var hizmet = SeciliHizmet;
        var adet = (int)(EkstraAdet ?? 1);
        return IslemYapAsync(() => _servis.EkstraEkleAsync(_rezervasyonId, hizmet.Id, adet),
            Dil.F("{0} hesaba eklendi.", Dil.T(hizmet.Ad)));
    }

    [RelayCommand]
    private Task OdemeAlAsync()
    {
        var tutar = OdemeTutari ?? 0;
        var yontem = Bicim.OdemeYontemiCevir(OdemeYontemi);
        return IslemYapAsync(() => _servis.OdemeAlAsync(_rezervasyonId, tutar, yontem),
            Dil.F("{0} ödeme alındı.", Bicim.TL(tutar)));
    }

    [RelayCommand]
    private Task CheckOutAsync()
    {
        var yontem = Bicim.OdemeYontemiCevir(OdemeYontemi);
        return IslemYapAsync(async () =>
        {
            _faturaId = await _servis.CheckOutAsync(_rezervasyonId, yontem);
        }, Dil.T("Çıkış yapıldı, fatura kesildi ve oda temizliğe gönderildi."));
    }

    [RelayCommand]
    private void IptalIste() => IptalOnayiBekleniyor = true;

    [RelayCommand]
    private void IptalVazgec() => IptalOnayiBekleniyor = false;

    [RelayCommand]
    private Task IptalOnaylaAsync() =>
        IslemYapAsync(() => _servis.IptalEtAsync(_rezervasyonId), Dil.T("Rezervasyon iptal edildi."));

    [RelayCommand]
    private async Task FaturaPdfAsync()
    {
        if (_faturaId is null) return;
        HataMesaji = null;
        try
        {
            var yol = await FaturaPdfServisi.KaydetVeAcAsync(_faturaId.Value);
            Mesaj = Dil.F("Fatura kaydedildi: {0}", yol);
        }
        catch (Exception ex)
        {
            HataMesaji = Dil.T("PDF oluşturulamadı: ") + ex.Message;
        }
    }
}
