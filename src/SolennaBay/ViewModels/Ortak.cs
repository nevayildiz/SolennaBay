using SolennaBay.Services;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SolennaBay.Models;

namespace SolennaBay.ViewModels;

/// <summary>Sayfaların birbirini açabilmesi için personel panelinin sunduğu yönlendirme.</summary>
public interface INavigasyon
{
    /// <summary>Sol menüdeki bir sayfaya geçer (ör. "Rezervasyonlar").</summary>
    void MenuyeGit(string baslik);

    /// <summary>Menüde olmayan bir sayfayı açar (ör. yeni rezervasyon sihirbazı).</summary>
    void Goster(ViewModelBase sayfa);

    /// <summary>Rezervasyonlar sayfasını verilen arama metniyle açar (misafir adı, oda no, rezervasyon no).</summary>
    void RezervasyonAra(string metin);

    /// <summary>Sole panelini açar; soru boş değilse gönderir.</summary>
    void SoleSor(string soru);
}

/// <summary>Misafir uygulamasındaki sayfaların birbirini açması için.</summary>
public interface IMisafirNavigasyon
{
    int MisafirId { get; }

    /// <summary>Giriş yapmadan geziniyor mu? (MisafirId = 0)</summary>
    bool ZiyaretciMi { get; }

    /// <summary>Seçilen odayla rezervasyon adımına geçer; ziyaretçiyse önce giriş ekranına yönlendirir.</summary>
    void RezervasyonBaslat(OdaTipi tip, DateOnly giris, DateOnly cikis, int yetiskin, int cocuk, decimal toplam);
    void AnaSayfa();
    void OdaAra(DateOnly giris, DateOnly cikis, int yetiskin, int cocuk);
    void Rezervasyonlarim();
    void Goster(ViewModelBase sayfa);
    void SoleSor(string soru);
}

/// <summary>Listelerde gösterilen tek bir rezervasyon satırı.</summary>
public partial class RezervasyonSatiri : ObservableObject
{
    private static CultureInfo Tr => Dil.Kultur;

    public RezervasyonSatiri(Rezervasyon r, Action<RezervasyonSatiri> sec)
    {
        Id = r.Id;
        RezervasyonNo = r.RezervasyonNo;
        Misafir = r.Misafir.AdSoyad;
        Vip = r.Misafir.VipMi;
        OdaNo = r.Oda.OdaNo;
        OdaTipi = Dil.T(r.Oda.OdaTipi.Ad);
        Tarihler = $"{r.GirisTarihi.ToString("d MMM", Tr)} – {r.CikisTarihi.ToString("d MMM yyyy", Tr)}";
        Gece = Dil.Sayi(r.GeceSayisi, "{0} gece", "{0} night");
        Tutar = r.ToplamTutar.ToString("C0", Tr);
        DurumAdi = Dil.T(r.DurumAdi);
        Konakliyor = r.Durum == RezervasyonDurumu.Konakliyor;
        Onayli = r.Durum == RezervasyonDurumu.Onayli;
        Opsiyonlu = r.Durum == RezervasyonDurumu.Opsiyonlu;
        Tamamlandi = r.Durum == RezervasyonDurumu.Tamamlandi;
        Iptal = r.Durum == RezervasyonDurumu.Iptal;
        Gecikmis = (Onayli || Opsiyonlu) && r.GirisTarihi < DateOnly.FromDateTime(DateTime.Today);
        SecCommand = new RelayCommand(() => sec(this));
    }

    public int Id { get; }
    public string RezervasyonNo { get; }
    public string Misafir { get; }
    public bool Vip { get; }
    public string OdaNo { get; }
    public string OdaTipi { get; }
    public string Tarihler { get; }
    public string Gece { get; }
    public string Tutar { get; }
    public string DurumAdi { get; }
    public bool Konakliyor { get; }
    public bool Onayli { get; }
    public bool Opsiyonlu { get; }
    public bool Tamamlandi { get; }
    public bool Iptal { get; }
    public bool Gecikmis { get; }

    [ObservableProperty] private bool _secili;

    public IRelayCommand SecCommand { get; }
}

public static class Bicim
{
    /// <summary>Geçerli dilin kültürü (adı eski kullanımdan kaldı: Türkçede tr-TR, İngilizcede en-GB).</summary>
    public static CultureInfo Tr => Dil.Kultur;

    public static string TL(decimal tutar) => tutar.ToString("C2", Tr);

    public static string TL0(decimal tutar) => tutar.ToString("C0", Tr);

    public static readonly List<string> OdemeYontemleri = new() { "Kart", "Nakit", "Havale" };

    public static OdemeYontemi OdemeYontemiCevir(string metin) => metin switch
    {
        "Nakit" => OdemeYontemi.Nakit,
        "Havale" => OdemeYontemi.Havale,
        "Online" => OdemeYontemi.Online,
        _ => OdemeYontemi.Kart
    };
}
