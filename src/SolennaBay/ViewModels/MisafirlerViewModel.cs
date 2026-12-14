using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SolennaBay.Models;
using SolennaBay.Services;

namespace SolennaBay.ViewModels;

/// <summary>Soldaki misafir listesinde bir satır.</summary>
public partial class MisafirSatiri : ObservableObject
{
    public MisafirSatiri(MisafirOzeti o, Action<MisafirSatiri> sec)
    {
        Id = o.Id;
        AdSoyad = $"{o.Ad} {o.Soyad}";
        BasHarfler = $"{(o.Ad.Length > 0 ? o.Ad[0] : ' ')}{(o.Soyad.Length > 0 ? o.Soyad[0] : ' ')}".Trim().ToUpperInvariant();
        Vip = o.Vip;
        Konakliyor = o.SuAnKonakliyor;
        Bilgi = o.KonaklamaSayisi == 0
            ? Dil.F("{0} · henüz konaklama yok", Dil.T(o.Uyruk))
            : Dil.F("{0} · {1} konaklama", Dil.T(o.Uyruk), o.KonaklamaSayisi);
        SonZiyaret = o.SonKonaklama is { } son ? Dil.T("Son: ") + son.ToString("d MMM yyyy", Bicim.Tr) : "";
        Harcama = o.ToplamHarcama > 0 ? Bicim.TL0(o.ToplamHarcama) : "";
        SecCommand = new RelayCommand(() => sec(this));
    }

    public int Id { get; }
    public string AdSoyad { get; }
    public string BasHarfler { get; }
    public bool Vip { get; }
    public bool Konakliyor { get; }
    public string Bilgi { get; }
    public string SonZiyaret { get; }
    public string Harcama { get; }
    public IRelayCommand SecCommand { get; }

    [ObservableProperty] private bool _secili;
}

/// <summary>Misafir kartındaki konaklama geçmişi satırı.</summary>
public class KonaklamaSatiri
{
    public KonaklamaSatiri(Rezervasyon r, Action<int> ac)
    {
        Id = r.Id;
        RezervasyonNo = r.RezervasyonNo;
        Tarihler = $"{r.GirisTarihi.ToString("d MMM", Bicim.Tr)} – {r.CikisTarihi.ToString("d MMM yyyy", Bicim.Tr)}";
        Oda = Dil.F("Oda {0} · {1} · {2} gece", r.Oda.OdaNo, Dil.T(r.Oda.OdaTipi.Ad), r.GeceSayisi);
        Kanal = r.Kanal == RezervasyonKanali.Online ? Dil.T("Online") : Dil.T("Resepsiyon");
        Tutar = Bicim.TL0(r.Fatura?.Toplam ?? r.ToplamTutar + r.EkstraToplami);
        DurumAdi = r.DurumAdi;
        Konakliyor = r.Durum == RezervasyonDurumu.Konakliyor;
        Onayli = r.Durum == RezervasyonDurumu.Onayli;
        Opsiyonlu = r.Durum == RezervasyonDurumu.Opsiyonlu;
        Tamamlandi = r.Durum == RezervasyonDurumu.Tamamlandi;
        Iptal = r.Durum == RezervasyonDurumu.Iptal;
        AcCommand = new RelayCommand(() => ac(Id));
    }

    public int Id { get; }
    public string RezervasyonNo { get; }
    public string Tarihler { get; }
    public string Oda { get; }
    public string Kanal { get; }
    public string Tutar { get; }
    public string DurumAdi { get; }
    public bool Konakliyor { get; }
    public bool Onayli { get; }
    public bool Opsiyonlu { get; }
    public bool Tamamlandi { get; }
    public bool Iptal { get; }
    public IRelayCommand AcCommand { get; }
}

/// <summary>
/// Misafirler: arama/filtreli liste + seçili misafirin kartı (bilgiler, istatistikler,
/// konaklama geçmişi). Geçmişten bir konaklamaya tıklanınca folyosu aynı ekranda açılır.
/// </summary>
public partial class MisafirlerViewModel : ViewModelBase
{
    private readonly MisafirKartServisi _servis = new();

    public MisafirlerViewModel()
    {
        _ = BaslatAsync();
    }

    // ----- Liste -----
    public ObservableCollection<MisafirSatiri> Satirlar { get; } = new();

    [ObservableProperty] private string _arama = "";
    [ObservableProperty] private string _ozet = "";
    [ObservableProperty] private bool _yukleniyor;
    [ObservableProperty] private string? _hataMesaji;
    [ObservableProperty] private bool _sonucYok;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FiltreTumu), nameof(FiltreVip), nameof(FiltreKonaklayan), nameof(FiltreYabanci))]
    private string _filtre = MisafirKartServisi.FiltreTumu;

    public bool FiltreTumu => Filtre == MisafirKartServisi.FiltreTumu;
    public bool FiltreVip => Filtre == MisafirKartServisi.FiltreVip;
    public bool FiltreKonaklayan => Filtre == MisafirKartServisi.FiltreKonaklayan;
    public bool FiltreYabanci => Filtre == MisafirKartServisi.FiltreYabanci;

    [ObservableProperty] private string _tumuBaslik = "Tümü";
    [ObservableProperty] private string _vipBaslik = "VIP";
    [ObservableProperty] private string _konaklayanBaslik = "Oteldekiler";
    [ObservableProperty] private string _yabanciBaslik = "Yabancı";

    [ObservableProperty] private MisafirSatiri? _seciliSatir;

    // ----- Misafir kartı -----
    [ObservableProperty] private bool _kartVar;
    private int _misafirId;
    [ObservableProperty] private string _adSoyad = "";
    [ObservableProperty] private string _basHarfler = "";
    [ObservableProperty] private string _kimlikTuru = "";
    [ObservableProperty] private string _kimlik = "";
    [ObservableProperty] private string _uyruk = "";
    [ObservableProperty] private string _dogumTarihi = "";
    [ObservableProperty] private string _hesapDurumu = "";
    [ObservableProperty] private bool _suAnOtelde;
    [ObservableProperty] private string _otelDurumu = "";

    [ObservableProperty] private string _konaklamaSayisi = "";
    [ObservableProperty] private string _toplamGece = "";
    [ObservableProperty] private string _toplamHarcama = "";
    [ObservableProperty] private string _ilkZiyaret = "";
    [ObservableProperty] private string _favoriOda = "";

    [ObservableProperty] private string _telefon = "";
    [ObservableProperty] private string _eposta = "";
    [ObservableProperty] private string _notlar = "";
    [ObservableProperty] private bool _vip;
    [ObservableProperty] private string? _kartMesaji;
    [ObservableProperty] private bool _kartHatasi;

    public ObservableCollection<KonaklamaSatiri> Konaklamalar { get; } = new();

    /// <summary>Hiç rezervasyonu yoksa kayıt silinebilir (yanlış/mükerrer kayıt, KVKK silme talebi).</summary>
    [ObservableProperty] private bool _konaklamaYok;
    [ObservableProperty] private bool _silOnayiBekleniyor;

    /// <summary>Geçmişten seçilen konaklamanın folyosu; doluyken kart yerine o görünür.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FolyoAcik), nameof(KartGorunur))]
    private FolyoViewModel? _folyo;

    public bool FolyoAcik => Folyo is not null;
    public bool KartGorunur => KartVar && Folyo is null;
    partial void OnKartVarChanged(bool value) => OnPropertyChanged(nameof(KartGorunur));

    // ================================================================== Yükleme

    private async Task BaslatAsync()
    {
        await SayilariYukleAsync();
        await YukleAsync();
    }

    private async Task SayilariYukleAsync()
    {
        try
        {
            var s = await _servis.SayilarAsync();
            TumuBaslik = Dil.F("Tümü ({0})", s.Toplam);
            VipBaslik = Dil.F("VIP ({0})", s.Vip);
            KonaklayanBaslik = Dil.F("Oteldekiler ({0})", s.Konaklayan);
            YabanciBaslik = Dil.F("Yabancı ({0})", s.Yabanci);
        }
        catch
        {
            // Sayılar yalnızca bilgi amaçlı; liste yine de yüklenir
        }
    }

    [RelayCommand]
    private async Task YukleAsync()
    {
        Yukleniyor = true;
        HataMesaji = null;
        try
        {
            var liste = await _servis.ListeleAsync(Arama, Filtre);
            Satirlar.Clear();
            foreach (var o in liste) Satirlar.Add(new MisafirSatiri(o, Sec));
            SonucYok = Satirlar.Count == 0;
            Ozet = Satirlar.Count == 200 ? Dil.T("İlk 200 misafir gösteriliyor · aramayla daraltın") : Dil.F("{0} misafir", Satirlar.Count);

            var tekrar = Satirlar.FirstOrDefault(s => s.Id == _misafirId);
            if (tekrar is not null)
            {
                tekrar.Secili = true;
                SeciliSatir = tekrar;
            }
            else if (!KartVar && Satirlar.Count > 0)
            {
                Sec(Satirlar[0]);
            }
        }
        catch (Exception ex)
        {
            HataMesaji = Dil.T("Misafirler yüklenemedi: ") + ex.Message;
        }
        finally
        {
            Yukleniyor = false;
        }
    }

    [RelayCommand]
    private void FiltreSec(string filtre) => Filtre = filtre;

    partial void OnFiltreChanged(string value) => _ = YukleAsync();

    private void Sec(MisafirSatiri satir)
    {
        if (SeciliSatir is not null) SeciliSatir.Secili = false;
        satir.Secili = true;
        SeciliSatir = satir;
        Folyo = null;
        _ = KartYukleAsync(satir.Id);
    }

    private async Task KartYukleAsync(int misafirId)
    {
        try
        {
            var m = await _servis.DetayAsync(misafirId);
            _misafirId = m.Id;

            AdSoyad = m.AdSoyad;
            BasHarfler = m.BasHarfler;
            KimlikTuru = m.TcKimlikNo is not null ? Dil.T("T.C. Kimlik No") : Dil.T("Pasaport No");
            Kimlik = Maskele(m.TcKimlikNo ?? m.PasaportNo ?? "");
            Uyruk = Dil.T(m.Uyruk);
            DogumTarihi = m.DogumTarihi?.ToString("d MMMM yyyy", Bicim.Tr) ?? "—";
            HesapDurumu = m.Kullanici is not null
                ? Dil.F("Online hesabı var · {0}", m.Kullanici.Eposta)
                : Dil.T("Online hesabı yok · resepsiyondan kaydedildi");

            var konaklayan = m.Rezervasyonlar.FirstOrDefault(r => r.Durum == RezervasyonDurumu.Konakliyor);
            var yaklasan = m.Rezervasyonlar
                .Where(r => r.Durum is RezervasyonDurumu.Onayli or RezervasyonDurumu.Opsiyonlu && r.GirisTarihi >= RezervasyonServisi.Bugun)
                .OrderBy(r => r.GirisTarihi).FirstOrDefault();
            SuAnOtelde = konaklayan is not null;
            OtelDurumu = konaklayan is not null
                ? Dil.F("Şu an otelde · Oda {0} · çıkış {1}", konaklayan.Oda.OdaNo, konaklayan.CikisTarihi.ToString("d MMM", Bicim.Tr))
                : yaklasan is not null
                    ? Dil.F("Yaklaşan rezervasyon · {0} · Oda {1}", yaklasan.GirisTarihi.ToString("d MMM yyyy", Bicim.Tr), yaklasan.Oda.OdaNo)
                    : "";

            var gerceklesen = m.Rezervasyonlar
                .Where(r => r.Durum is RezervasyonDurumu.Tamamlandi or RezervasyonDurumu.Konakliyor).ToList();
            KonaklamaSayisi = gerceklesen.Count.ToString();
            ToplamGece = gerceklesen.Sum(r => r.GeceSayisi).ToString();
            ToplamHarcama = Bicim.TL0(m.Rezervasyonlar.Where(r => r.Fatura is not null).Sum(r => r.Fatura!.Toplam));
            IlkZiyaret = gerceklesen.Count > 0
                ? gerceklesen.Min(r => r.GirisTarihi).ToString("MMMM yyyy", Bicim.Tr)
                : "—";
            FavoriOda = gerceklesen.Count > 0
                ? Dil.T(gerceklesen.GroupBy(r => r.Oda.OdaTipi.Ad).OrderByDescending(g => g.Count()).First().Key)
                : "—";

            Telefon = m.Telefon ?? "";
            Eposta = m.Eposta ?? "";
            Notlar = m.Notlar ?? "";
            Vip = m.VipMi;
            KartMesaji = null;

            Konaklamalar.Clear();
            foreach (var r in m.Rezervasyonlar) Konaklamalar.Add(new KonaklamaSatiri(r, FolyoAc));
            KonaklamaYok = Konaklamalar.Count == 0;
            SilOnayiBekleniyor = false;

            KartVar = true;
        }
        catch (Exception ex)
        {
            HataMesaji = Dil.T("Misafir kartı yüklenemedi: ") + ex.Message;
        }
    }

    /// <summary>KVKK: kimlik numarasının tamamı ekranda gösterilmez (12345678901 → 123******01).</summary>
    private static string Maskele(string no) =>
        no.Length <= 4 ? new string('*', no.Length) : no[..3] + new string('*', no.Length - 5) + no[^2..];

    // ================================================================== Kart işlemleri

    [RelayCommand]
    private async Task KaydetAsync()
    {
        KartMesaji = null;
        try
        {
            await _servis.GuncelleAsync(_misafirId, Telefon, Eposta, Notlar, Vip);
            KartHatasi = false;
            KartMesaji = Dil.T("Misafir bilgileri kaydedildi.");
            await SayilariYukleAsync();
            await YukleAsync();
        }
        catch (IsKuraliHatasi ex)
        {
            KartHatasi = true;
            KartMesaji = ex.Message;
        }
        catch (Exception ex)
        {
            KartHatasi = true;
            KartMesaji = Dil.T("Kaydedilemedi: ") + ex.Message;
        }
    }

    [RelayCommand]
    private void SilIste() => SilOnayiBekleniyor = true;

    [RelayCommand]
    private void SilVazgec() => SilOnayiBekleniyor = false;

    [RelayCommand]
    private async Task SilAsync()
    {
        SilOnayiBekleniyor = false;
        KartMesaji = null;
        try
        {
            await _servis.SilAsync(_misafirId);
            _misafirId = 0;
            KartVar = false;
            SeciliSatir = null;
            await SayilariYukleAsync();
            await YukleAsync(); // listedeki ilk misafir seçilir
        }
        catch (IsKuraliHatasi ex)
        {
            KartHatasi = true;
            KartMesaji = ex.Message;
        }
        catch (Exception ex)
        {
            KartHatasi = true;
            KartMesaji = Dil.T("Silinemedi: ") + ex.Message;
        }
    }

    private void FolyoAc(int rezervasyonId) =>
        // Folyoda işlem yapılırsa (ödeme, çıkış…) kart istatistikleri de güncellensin
        Folyo = new FolyoViewModel(rezervasyonId, () => _ = KartYukleAsync(_misafirId));

    [RelayCommand]
    private void FolyoKapat() => Folyo = null;
}
