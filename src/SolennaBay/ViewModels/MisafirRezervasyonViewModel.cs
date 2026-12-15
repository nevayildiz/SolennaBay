using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SolennaBay.Models;
using SolennaBay.Services;

namespace SolennaBay.ViewModels;

/// <summary>
/// Misafirin online rezervasyon akışı: 2) Bilgiler  3) Ödeme (simülasyon)  4) Onay.
/// Kart bilgileri hiçbir yere kaydedilmez; yalnızca biçim kontrolü yapılır.
/// </summary>
public partial class MisafirRezervasyonViewModel : ViewModelBase
{
    private const decimal OnOdemeOrani = 0.30m;

    private readonly IMisafirNavigasyon _nav;
    private readonly MisafirServisi _servis = new();
    private readonly OdaTipi _tip;

    public MisafirRezervasyonViewModel(IMisafirNavigasyon nav, OdaTipi tip, DateOnly giris, DateOnly cikis,
        int yetiskin, int cocuk, decimal toplam)
    {
        _nav = nav;
        _tip = tip;
        Giris = giris;
        Cikis = cikis;
        Yetiskin = yetiskin;
        Cocuk = cocuk;
        Toplam = toplam;

        int gece = cikis.DayNumber - giris.DayNumber;
        OdaTipiAdi = Dil.T(tip.Ad);
        TarihMetni = $"{giris.ToString("d MMMM yyyy, dddd", Bicim.Tr)} – {cikis.ToString("d MMMM yyyy, dddd", Bicim.Tr)}";
        GeceMetni = Dil.Sayi(gece, "{0} gece", "{0} night") + " · " +
                    (cocuk > 0 ? Dil.F("{0} yetişkin, {1} çocuk", yetiskin, cocuk) : Dil.F("{0} yetişkin", yetiskin));
        ToplamMetni = Bicim.TL0(toplam);
        GecelikMetni = Dil.F("Gecelik ortalama {0}", Bicim.TL0(Math.Round(toplam / gece)));
        OnOdemeTutari = Math.Round(toplam * OnOdemeOrani / 10m) * 10m;
        OnOdemeMetni = Dil.F("%30 ön ödeme · {0}", Bicim.TL0(OnOdemeTutari));
        TamamiMetni = Dil.F("Tamamını şimdi öde · {0}", Bicim.TL0(toplam));

        var m = Oturum.Kisi as Misafir;
        MisafirAdi = Oturum.Kisi?.AdSoyad ?? "";
        MisafirIletisim = string.Join(" · ", new[] { m?.Eposta, m?.Telefon }.Where(x => !string.IsNullOrEmpty(x)));
        KartSahibi = MisafirAdi.ToUpper(Bicim.Tr);
    }

    public DateOnly Giris { get; }
    public DateOnly Cikis { get; }
    public int Yetiskin { get; }
    public int Cocuk { get; }
    public decimal Toplam { get; }
    public decimal OnOdemeTutari { get; }

    public string OdaTipiAdi { get; }
    public string TarihMetni { get; }
    public string GeceMetni { get; }
    public string ToplamMetni { get; }
    public string GecelikMetni { get; }
    public string OnOdemeMetni { get; }
    public string TamamiMetni { get; }
    public string MisafirAdi { get; }
    public string MisafirIletisim { get; }

    // ----- Adımlar -----
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Adim2), nameof(Adim3), nameof(Adim4), nameof(Adim2Tamam), nameof(Adim3Tamam))]
    private int _adim = 2;

    public bool Adim2 => Adim == 2;
    public bool Adim3 => Adim == 3;
    public bool Adim4 => Adim == 4;
    public bool Adim2Tamam => Adim > 2;
    public bool Adim3Tamam => Adim > 3;

    [ObservableProperty] private bool _mesgul;
    [ObservableProperty] private string? _hataMesaji;

    // ----- 2. Bilgiler -----
    [ObservableProperty] private string _ozelIstek = "";
    [ObservableProperty] private bool _kosullarOnay;

    // ----- 3. Ödeme -----
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(OdenecekMetni), nameof(TamaminiOde))]
    private bool _onOdemeSecili = true;

    public bool TamaminiOde
    {
        get => !OnOdemeSecili;
        set => OnOdemeSecili = !value;
    }

    public decimal OdenecekTutar => OnOdemeSecili ? OnOdemeTutari : Toplam;
    public string OdenecekMetni => Dil.F("{0} Öde ve Rezervasyonu Tamamla", Bicim.TL0(OdenecekTutar));

    [ObservableProperty] private string _kartSahibi = "";
    [ObservableProperty] private string _kartNo = "";
    [ObservableProperty] private string _sonKullanma = "";
    [ObservableProperty] private string _cvv = "";

    // ----- 4. Onay -----
    [ObservableProperty] private string _olusanNo = "";
    [ObservableProperty] private string _onayOda = "";
    [ObservableProperty] private string _onayOdeme = "";

    [RelayCommand]
    private void BilgilerDevam()
    {
        HataMesaji = null;
        if (!KosullarOnay) { HataMesaji = Dil.T("Devam etmek için rezervasyon ve iptal koşullarını onaylayın."); return; }
        Adim = 3;
    }

    [RelayCommand]
    private void Geri()
    {
        HataMesaji = null;
        if (Adim == 3) Adim = 2;
        else if (Adim == 2) _nav.OdaAra(Giris, Cikis, Yetiskin, Cocuk);
    }

    [RelayCommand]
    private async Task OdeAsync()
    {
        HataMesaji = null;
        var hata = KartKontrol();
        if (hata is not null) { HataMesaji = hata; return; }

        Mesgul = true;
        try
        {
            await Task.Delay(800); // ödeme sağlayıcısı simülasyonu

            var rez = await _servis.OnlineRezervasyonAsync(_nav.MisafirId, _tip.Id, Giris, Cikis, Yetiskin, Cocuk,
                OdenecekTutar, string.IsNullOrWhiteSpace(OzelIstek) ? null : OzelIstek);

            OlusanNo = rez.RezervasyonNo;
            OnayOda = Dil.F("{0} · Oda numaranız giriş günü resepsiyonda kesinleşir", OdaTipiAdi);
            OnayOdeme = Dil.F("{0} ödendi (kart **** {1})", Bicim.TL0(OdenecekTutar), KartNo.Replace(" ", "")[^4..]) +
                        (OnOdemeSecili ? Dil.F(" · kalan {0} ve KDV çıkışta ödenir", Bicim.TL0(Toplam - OdenecekTutar)) : Dil.T(" · KDV çıkışta faturaya eklenir"));
            KartNo = ""; Cvv = ""; SonKullanma = ""; // kart bilgileri bellekte tutulmaz
            Adim = 4;
        }
        catch (IsKuraliHatasi ex) { HataMesaji = ex.Message; }
        catch (Exception ex) { HataMesaji = Dil.T("Rezervasyon tamamlanamadı: ") + ex.Message; }
        finally { Mesgul = false; }
    }

    /// <summary>Kart bilgilerinin biçim kontrolü (Luhn algoritması, tarih, CVV). Gerçek ödeme yapılmaz.</summary>
    private string? KartKontrol()
    {
        if (string.IsNullOrWhiteSpace(KartSahibi)) return Dil.T("Kart üzerindeki ismi girin.");

        var no = new string(KartNo.Where(char.IsDigit).ToArray());
        if (no.Length is < 15 or > 16 || !LuhnGecerli(no)) return Dil.T("Kart numarası geçersiz. (Test için: 4242 4242 4242 4242)");

        var parca = SonKullanma.Split('/');
        if (parca.Length != 2 || !int.TryParse(parca[0], out var ay) || !int.TryParse(parca[1], out var yil) || ay is < 1 or > 12)
            return Dil.T("Son kullanma tarihini AA/YY biçiminde girin.");
        var sonGun = new DateTime(2000 + yil, ay, 1).AddMonths(1);
        if (sonGun <= DateTime.Today) return Dil.T("Kartın son kullanma tarihi geçmiş.");

        if (Cvv.Length is < 3 or > 4 || !Cvv.All(char.IsDigit)) return Dil.T("CVV 3 haneli olmalı.");
        return null;
    }

    private static bool LuhnGecerli(string no)
    {
        int toplam = 0;
        bool ikile = false;
        for (int i = no.Length - 1; i >= 0; i--)
        {
            int d = no[i] - '0';
            if (ikile) { d *= 2; if (d > 9) d -= 9; }
            toplam += d;
            ikile = !ikile;
        }
        return toplam % 10 == 0;
    }

    [RelayCommand]
    private void RezervasyonlarimGit() => _nav.Rezervasyonlarim();

    [RelayCommand]
    private void AnaSayfaGit() => _nav.AnaSayfa();
}
