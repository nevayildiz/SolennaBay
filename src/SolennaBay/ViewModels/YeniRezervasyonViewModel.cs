using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SolennaBay.Models;
using SolennaBay.Services;

namespace SolennaBay.ViewModels;

/// <summary>Aynı tipteki boş odalardan biri (oda numarası düğmesi).</summary>
public partial class OdaSecenegi : ObservableObject
{
    public OdaSecenegi(Oda oda, UygunTipKarti kart, Action<OdaSecenegi> sec)
    {
        Oda = oda;
        Kart = kart;
        SecCommand = new RelayCommand(() => sec(this));
    }

    public Oda Oda { get; }
    public UygunTipKarti Kart { get; }
    public string OdaNo => Oda.OdaNo;
    public string KatBilgisi => Dil.F("{0}. kat", Oda.Kat);

    [ObservableProperty] private bool _secili;

    public IRelayCommand SecCommand { get; }
}

/// <summary>2. adımda bir oda tipini ve o tipteki boş odaları gösteren kart.</summary>
public class UygunTipKarti
{
    public UygunTipKarti(OdaTipi tip, decimal toplam, int gece, IEnumerable<Oda> odalar, Action<OdaSecenegi> sec)
    {
        TipAdi = Dil.T(tip.Ad);
        Kategori = tip.KategoriAdi;
        Ozellikler = string.Join(" · ", tip.Ozellikler.Take(5).Select(Dil.T));
        Bilgi = Dil.F("{0} m² · en fazla {1} kişi", tip.Metrekare, tip.Kapasite);
        Toplam = toplam;
        ToplamMetni = Bicim.TL0(toplam);
        GecelikMetni = Dil.F("Gecelik ortalama {0} · {1} gece", Bicim.TL0(Math.Round(toplam / gece)), gece);
        Odalar = odalar.Select(o => new OdaSecenegi(o, this, sec)).ToList();
        OdaSayisi = Dil.F("{0} oda müsait", Odalar.Count);
    }

    public string TipAdi { get; }
    public string Kategori { get; }
    public string Ozellikler { get; }
    public string Bilgi { get; }
    public decimal Toplam { get; }
    public string ToplamMetni { get; }
    public string GecelikMetni { get; }
    public string OdaSayisi { get; }
    public List<OdaSecenegi> Odalar { get; }
}

/// <summary>3. adımda arama sonucundaki bir misafir.</summary>
public class MisafirSecenegi
{
    public MisafirSecenegi(Misafir m, Action<MisafirSecenegi> sec)
    {
        Misafir = m;
        AdSoyad = m.AdSoyad;
        Vip = m.VipMi;
        Bilgi = string.Join(" · ", new[] { m.KimlikBilgisi, m.Telefon, m.Eposta }.Where(x => !string.IsNullOrEmpty(x)));
        SecCommand = new RelayCommand(() => sec(this));
    }

    public Misafir Misafir { get; }
    public string AdSoyad { get; }
    public bool Vip { get; }
    public string Bilgi { get; }
    public IRelayCommand SecCommand { get; }
}

/// <summary>
/// 4 adımlı yeni rezervasyon sihirbazı:
/// 1) Tarih ve kişi  2) Oda seçimi  3) Misafir  4) Özet ve onay  →  5) Başarılı
/// </summary>
public partial class YeniRezervasyonViewModel : ViewModelBase
{
    private readonly INavigasyon? _nav;
    private readonly RezervasyonServisi _servis = new();

    public YeniRezervasyonViewModel(INavigasyon? nav = null) => _nav = nav;

    // ------------------------------------------------------------------ Adım yönetimi

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Adim1), nameof(Adim2), nameof(Adim3), nameof(Adim4), nameof(Basarili),
        nameof(Adim1Tamam), nameof(Adim2Tamam), nameof(Adim3Tamam), nameof(Adim2Aktif), nameof(Adim3Aktif),
        nameof(Adim4Aktif), nameof(GeriGorunur))]
    private int _adim = 1;

    public bool Adim1 => Adim == 1;
    public bool Adim2 => Adim == 2;
    public bool Adim3 => Adim == 3;
    public bool Adim4 => Adim == 4;
    public bool Basarili => Adim == 5;
    public bool Adim1Tamam => Adim > 1;
    public bool Adim2Tamam => Adim > 2;
    public bool Adim3Tamam => Adim > 3;
    public bool Adim2Aktif => Adim == 2;
    public bool Adim3Aktif => Adim == 3;
    public bool Adim4Aktif => Adim == 4;
    public bool GeriGorunur => Adim is > 1 and < 5;

    [ObservableProperty] private bool _mesgul;
    [ObservableProperty] private string? _hataMesaji;

    // ------------------------------------------------------------------ 1. Tarih ve kişi

    [ObservableProperty] private DateTime? _girisTarihi = DateTime.Today;
    [ObservableProperty] private DateTime? _cikisTarihi = DateTime.Today.AddDays(3);
    [ObservableProperty] private decimal? _yetiskin = 2;
    [ObservableProperty] private decimal? _cocuk = 0;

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

    private DateOnly Giris => DateOnly.FromDateTime(GirisTarihi ?? DateTime.Today);
    private DateOnly Cikis => DateOnly.FromDateTime(CikisTarihi ?? DateTime.Today.AddDays(1));
    private int YetiskinSayisi => (int)(Yetiskin ?? 1);
    private int CocukSayisi => (int)(Cocuk ?? 0);

    // ------------------------------------------------------------------ 2. Oda

    public ObservableCollection<UygunTipKarti> UygunTipler { get; } = new();
    [ObservableProperty] private OdaSecenegi? _seciliOda;
    [ObservableProperty] private string _aramaOzeti = "";

    // ------------------------------------------------------------------ 3. Misafir

    [ObservableProperty] private string _misafirArama = "";
    public ObservableCollection<MisafirSecenegi> MisafirSonuclari { get; } = new();
    [ObservableProperty] private Misafir? _seciliMisafir;
    [ObservableProperty] private bool _yeniMisafirFormu;
    [ObservableProperty] private bool _aramaSonucuYok;

    [ObservableProperty] private string _yeniAd = "";
    [ObservableProperty] private string _yeniSoyad = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(YabanciUyruklu))]
    private bool _turkVatandasi = true;

    public bool YabanciUyruklu => !TurkVatandasi;

    [ObservableProperty] private string _yeniTc = "";
    [ObservableProperty] private string _yeniPasaport = "";
    [ObservableProperty] private string _yeniUyruk = "";
    [ObservableProperty] private string _yeniTelefon = "";
    [ObservableProperty] private string _yeniEposta = "";

    // ------------------------------------------------------------------ 4. Özet

    [ObservableProperty] private string _ozetMisafir = "";
    [ObservableProperty] private string _ozetOda = "";
    [ObservableProperty] private string _ozetTarih = "";
    [ObservableProperty] private string _ozetKisi = "";
    [ObservableProperty] private string _ozetTutar = "";
    [ObservableProperty] private string _ozetGecelik = "";
    [ObservableProperty] private bool _opsiyonlu;
    [ObservableProperty] private decimal? _onOdeme;
    [ObservableProperty] private string _odemeYontemi = "Kart";
    [ObservableProperty] private string _notlar = "";
    public List<string> OdemeYontemleri => Bicim.OdemeYontemleri;

    // ------------------------------------------------------------------ 5. Sonuç

    [ObservableProperty] private string _olusanNo = "";
    [ObservableProperty] private string _sonucMetni = "";

    // ================================================================== Komutlar

    [RelayCommand]
    private async Task UygunOdalariAraAsync()
    {
        HataMesaji = null;
        if (GirisTarihi is null || CikisTarihi is null) { HataMesaji = Dil.T("Giriş ve çıkış tarihlerini seçin."); return; }
        if (Giris < RezervasyonServisi.Bugun) { HataMesaji = Dil.T("Giriş tarihi geçmişte olamaz."); return; }
        if (Cikis <= Giris) { HataMesaji = Dil.T("Çıkış tarihi giriş tarihinden sonra olmalı."); return; }
        if (YetiskinSayisi < 1) { HataMesaji = Dil.T("En az 1 yetişkin olmalı."); return; }

        Mesgul = true;
        try
        {
            var odalar = await _servis.UygunOdalarAsync(Giris, Cikis, YetiskinSayisi, CocukSayisi);

            UygunTipler.Clear();
            SeciliOda = null;
            foreach (var grup in odalar.GroupBy(u => u.Oda.OdaTipiId).OrderBy(g => g.First().Toplam))
            {
                var ilk = grup.First();
                UygunTipler.Add(new UygunTipKarti(ilk.Oda.OdaTipi, ilk.Toplam, ilk.Gece, grup.Select(u => u.Oda), OdaSec));
            }

            int gece = Cikis.DayNumber - Giris.DayNumber;
            AramaOzeti = Dil.F("{0} – {1} · {2} gece · ", Giris.ToString("d MMM", Bicim.Tr), Cikis.ToString("d MMM yyyy", Bicim.Tr), gece) +
                         Dil.F("{0} · {1} oda müsait", KisiMetni(), odalar.Count);

            if (odalar.Count == 0)
            {
                HataMesaji = Dil.T("Bu tarihlerde kişi sayısına uygun boş oda yok. Farklı tarihler deneyin.");
                return;
            }
            Adim = 2;
        }
        catch (IsKuraliHatasi ex) { HataMesaji = ex.Message; }
        catch (Exception ex) { HataMesaji = Dil.T("Odalar aranamadı: ") + ex.Message; }
        finally { Mesgul = false; }
    }

    private void OdaSec(OdaSecenegi secenek)
    {
        if (SeciliOda is not null) SeciliOda.Secili = false;
        secenek.Secili = true;
        SeciliOda = secenek;
        HataMesaji = null;
    }

    [RelayCommand]
    private void OdaDevam()
    {
        if (SeciliOda is null) { HataMesaji = Dil.T("Lütfen bir oda numarası seçin."); return; }
        HataMesaji = null;
        Adim = 3;
    }

    [RelayCommand]
    private async Task MisafirAraAsync()
    {
        HataMesaji = null;
        try
        {
            var sonuc = await _servis.MisafirAraAsync(MisafirArama);
            MisafirSonuclari.Clear();
            foreach (var m in sonuc) MisafirSonuclari.Add(new MisafirSecenegi(m, MisafirSec));
            AramaSonucuYok = MisafirArama.Trim().Length >= 2 && sonuc.Count == 0;
        }
        catch (Exception ex) { HataMesaji = Dil.T("Misafir aranamadı: ") + ex.Message; }
    }

    private void MisafirSec(MisafirSecenegi s)
    {
        SeciliMisafir = s.Misafir;
        YeniMisafirFormu = false;
        HataMesaji = null;
    }

    [RelayCommand]
    private void YeniMisafirFormuAc()
    {
        YeniMisafirFormu = true;
        SeciliMisafir = null;
        // Arama kutusuna yazılan ad soyadı forma taşı
        var parcalar = MisafirArama.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parcalar.Length >= 2 && parcalar.All(p => p.All(char.IsLetter)))
        {
            YeniAd = string.Join(' ', parcalar[..^1]);
            YeniSoyad = parcalar[^1];
        }
    }

    [RelayCommand]
    private async Task YeniMisafirKaydetAsync()
    {
        HataMesaji = null;
        if (string.IsNullOrWhiteSpace(YeniAd) || string.IsNullOrWhiteSpace(YeniSoyad))
        { HataMesaji = Dil.T("Ad ve soyad zorunludur."); return; }

        if (TurkVatandasi && !Misafir.TcKimlikGecerliMi(YeniTc.Trim()))
        { HataMesaji = Dil.T("T.C. kimlik numarası geçersiz. 11 hane olmalı ve resmi kontrol algoritmasına uymalı."); return; }

        if (!TurkVatandasi && (string.IsNullOrWhiteSpace(YeniPasaport) || string.IsNullOrWhiteSpace(YeniUyruk)))
        { HataMesaji = Dil.T("Yabancı misafirler için pasaport numarası ve uyruk zorunludur."); return; }

        Mesgul = true;
        try
        {
            var misafir = await _servis.MisafirEkleAsync(new Misafir
            {
                Ad = YeniAd.Trim(),
                Soyad = YeniSoyad.Trim(),
                TcKimlikNo = TurkVatandasi ? YeniTc.Trim() : null,
                PasaportNo = TurkVatandasi ? null : YeniPasaport.Trim(),
                Uyruk = TurkVatandasi ? "Türkiye" : YeniUyruk.Trim(),
                Telefon = string.IsNullOrWhiteSpace(YeniTelefon) ? null : YeniTelefon.Trim(),
                Eposta = string.IsNullOrWhiteSpace(YeniEposta) ? null : YeniEposta.Trim()
            });
            SeciliMisafir = misafir;
            YeniMisafirFormu = false;
        }
        catch (IsKuraliHatasi ex) { HataMesaji = ex.Message; }
        catch (Exception ex) { HataMesaji = Dil.T("Misafir kaydedilemedi: ") + ex.Message; }
        finally { Mesgul = false; }
    }

    [RelayCommand]
    private void MisafirDevam()
    {
        if (SeciliMisafir is null || SeciliOda is null) { HataMesaji = Dil.T("Lütfen bir misafir seçin veya yeni misafir kaydedin."); return; }
        HataMesaji = null;

        var kart = SeciliOda.Kart;
        int gece = Cikis.DayNumber - Giris.DayNumber;
        OzetMisafir = SeciliMisafir.AdSoyad + (SeciliMisafir.VipMi ? "  ★ VIP" : "");
        OzetOda = Dil.F("Oda {0}", SeciliOda.OdaNo) + " · " + kart.TipAdi;
        OzetTarih = $"{Giris.ToString("d MMMM yyyy", Bicim.Tr)} – {Cikis.ToString("d MMMM yyyy", Bicim.Tr)} (" + Dil.Sayi(gece, "{0} gece", "{0} night") + ")";
        OzetKisi = KisiMetni();
        OzetTutar = kart.ToplamMetni;
        OzetGecelik = kart.GecelikMetni;
        OnOdeme = Math.Round(kart.Toplam * 0.30m / 50m) * 50m; // varsayılan %30 ön ödeme
        Adim = 4;
    }

    [RelayCommand]
    private async Task OlusturAsync()
    {
        if (SeciliMisafir is null || SeciliOda is null) return;
        HataMesaji = null;
        Mesgul = true;
        try
        {
            var rez = await _servis.RezervasyonOlusturAsync(new YeniRezervasyonIstegi(
                SeciliMisafir.Id, SeciliOda.Oda.Id, Giris, Cikis, YetiskinSayisi, CocukSayisi,
                Opsiyonlu, OnOdeme ?? 0, Bicim.OdemeYontemiCevir(OdemeYontemi), Notlar));

            OlusanNo = rez.RezervasyonNo;
            SonucMetni = Dil.F("{0} · {1}\n{2}\nToplam {3}", OzetMisafir, OzetOda, OzetTarih, Bicim.TL0(rez.ToplamTutar)) +
                         ((OnOdeme ?? 0) > 0 ? Dil.F(" · {0} ön ödeme alındı", Bicim.TL0(OnOdeme ?? 0)) : "");
            Adim = 5;
        }
        catch (IsKuraliHatasi ex) { HataMesaji = ex.Message; }
        catch (Exception ex) { HataMesaji = Dil.T("Rezervasyon oluşturulamadı: ") + ex.Message; }
        finally { Mesgul = false; }
    }

    [RelayCommand]
    private void Geri()
    {
        HataMesaji = null;
        if (Adim > 1 && Adim < 5) Adim--;
    }

    [RelayCommand]
    private void YeniBaslat() => _nav?.Goster(new YeniRezervasyonViewModel(_nav));

    [RelayCommand]
    private void RezervasyonlaraGit() => _nav?.MenuyeGit("Rezervasyonlar");

    [RelayCommand]
    private void TakvimeGit() => _nav?.MenuyeGit("Rezervasyon Takvimi");

    private string KisiMetni() =>
        CocukSayisi > 0 ? Dil.F("{0} yetişkin, {1} çocuk", YetiskinSayisi, CocukSayisi) : Dil.F("{0} yetişkin", YetiskinSayisi);
}
