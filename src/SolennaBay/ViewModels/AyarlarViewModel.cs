using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SolennaBay.Models;
using SolennaBay.Services;

namespace SolennaBay.ViewModels;

/// <summary>Personel listesinde bir satır.</summary>
public partial class PersonelSatiri : ObservableObject
{
    public PersonelSatiri(PersonelOzeti o, Action<PersonelSatiri> sec)
    {
        Ozet = o;
        AdSoyad = $"{o.Ad} {o.Soyad}";
        BasHarfler = $"{(o.Ad.Length > 0 ? o.Ad[0] : ' ')}{(o.Soyad.Length > 0 ? o.Soyad[0] : ' ')}".Trim().ToUpperInvariant();
        Gorev = Dil.T(o.Gorev);
        RolAdi = Dil.T(Kullanici.RolAdiGetir(o.Rol));
        Eposta = o.Eposta;
        Aktif = o.Aktif;
        SonIslem = o.SonIslem is { } z ? Dil.T("Son işlem: ") + GecmisGorunumu.Once(z) : Dil.T("Henüz işlem yok");
        Son30 = o.Son30GunIslem > 0 ? Dil.F("30 günde {0} işlem", o.Son30GunIslem) : "";
        Kendisi = o.KullaniciId == Oturum.Kullanici?.Id;
        SecCommand = new RelayCommand(() => sec(this));
    }

    public PersonelOzeti Ozet { get; }
    public string AdSoyad { get; }
    public string BasHarfler { get; }
    public string Gorev { get; }
    public string RolAdi { get; }
    public string Eposta { get; }
    public bool Aktif { get; }
    public bool Pasif => !Aktif;
    public double Opaklik => Aktif ? 1 : 0.6; // pasif hesaplar soluk görünür
    public string SonIslem { get; }
    public string Son30 { get; }
    public bool Kendisi { get; }
    public IRelayCommand SecCommand { get; }

    [ObservableProperty] private bool _secili;
}

/// <summary>Oda tipi taban fiyatı ya da sezon katsayısı: düzenlenebilir tek değer.</summary>
public partial class FiyatSatiri : ObservableObject
{
    /// <param name="sil">Verilirse satır silinebilir (sezonlar). Oda tipleri silinmez.</param>
    public FiyatSatiri(int id, string ad, string bilgi, decimal deger, Func<FiyatSatiri, Task>? sil = null)
    {
        Id = id;
        Ad = ad;
        Bilgi = bilgi;
        Orijinal = deger;
        _deger = deger;
        Silinebilir = sil is not null;
        SilIsteCommand = new RelayCommand(() => SilOnayi = true);
        SilVazgecCommand = new RelayCommand(() => SilOnayi = false);
        SilCommand = new AsyncRelayCommand(() => sil?.Invoke(this) ?? Task.CompletedTask);
    }

    public bool Silinebilir { get; }
    [ObservableProperty] private bool _silOnayi;
    public IRelayCommand SilIsteCommand { get; }
    public IRelayCommand SilVazgecCommand { get; }
    public IAsyncRelayCommand SilCommand { get; }

    public int Id { get; }
    public string Ad { get; }
    public string Bilgi { get; }
    public decimal Orijinal { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Degisti))]
    private decimal? _deger;

    public bool Degisti => Deger is not null && Deger != Orijinal;
}

public partial class EkstraFiyatSatiri : ObservableObject
{
    public EkstraFiyatSatiri(EkstraHizmet e, Func<EkstraFiyatSatiri, Task> sil)
    {
        SilIsteCommand = new RelayCommand(() => SilOnayi = true);
        SilVazgecCommand = new RelayCommand(() => SilOnayi = false);
        SilCommand = new AsyncRelayCommand(() => sil(this));
        Id = e.Id;
        Ad = Dil.T(e.Ad);
        Kategori = e.Kategori switch
        {
            EkstraKategori.GecCikis => Dil.T("Geç çıkış"),
            EkstraKategori.Diger => Dil.T("Diğer"),
            _ => Dil.T(e.Kategori.ToString())
        };
        OrijinalFiyat = e.Fiyat;
        OrijinalAktif = e.AktifMi;
        _fiyat = e.Fiyat;
        _aktif = e.AktifMi;
    }

    public int Id { get; }
    public string Ad { get; }
    public string Kategori { get; }
    public decimal OrijinalFiyat { get; }
    public bool OrijinalAktif { get; }

    [ObservableProperty] private bool _silOnayi;
    public IRelayCommand SilIsteCommand { get; }
    public IRelayCommand SilVazgecCommand { get; }
    public IAsyncRelayCommand SilCommand { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Degisti))]
    private decimal? _fiyat;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Degisti))]
    private bool _aktif;

    public bool Degisti => (Fiyat is not null && Fiyat != OrijinalFiyat) || Aktif != OrijinalAktif;
}

/// <summary>İşlem geçmişinde bir satır (renkli işlem rozetiyle).</summary>
public class GecmisGorunumu
{
    public GecmisGorunumu(GecmisSatiri g)
    {
        var yerel = g.Zaman.ToLocalTime();
        Saat = yerel.ToString("HH:mm");
        Tarih = yerel.Date == DateTime.Today ? Dil.T("Bugün")
              : yerel.Date == DateTime.Today.AddDays(-1) ? Dil.T("Dün")
              : yerel.ToString("d MMM", Bicim.Tr);
        Kisi = Dil.T(g.Kisi);
        KisiAlt = g.KisiAlt.EndsWith(" · ayrıldı")
            ? Dil.T(g.KisiAlt[..^" · ayrıldı".Length]) + Dil.T(" · ayrıldı")
            : Dil.T(g.KisiAlt);
        IslemAdi = Dil.T(IslemKaydi.IslemAdiGetir(g.Islem));
        Aciklama = Dil.Kayit(g.Aciklama);
        Rezervasyon = g.Islem is IslemTuru.Rezervasyon;
        Giris = g.Islem is IslemTuru.CheckIn;
        Cikis = g.Islem is IslemTuru.CheckOut;
        IptalMi = g.Islem is IslemTuru.Iptal;
        Para = g.Islem is IslemTuru.Odeme or IslemTuru.Ekstra or IslemTuru.Fiyat;
        Diger = !(Rezervasyon || Giris || Cikis || IptalMi || Para);
    }

    public string Tarih { get; }
    public string Saat { get; }
    public string Kisi { get; }
    public string KisiAlt { get; }
    public string IslemAdi { get; }
    public string Aciklama { get; }
    public bool Rezervasyon { get; }
    public bool Giris { get; }
    public bool Cikis { get; }
    public bool IptalMi { get; }
    public bool Para { get; }
    public bool Diger { get; }

    /// <summary>"5 dk önce", "3 saat önce", "2 gün önce", "12 Eki"</summary>
    public static string Once(DateTime utc)
    {
        var fark = DateTime.UtcNow - utc;
        if (fark.TotalMinutes < 1) return Dil.T("az önce");
        if (fark.TotalMinutes < 60) return Dil.F("{0} dk önce", (int)fark.TotalMinutes);
        if (fark.TotalHours < 24) return Dil.F("{0} saat önce", (int)fark.TotalHours);
        if (fark.TotalDays < 7) return Dil.F("{0} gün önce", (int)fark.TotalDays);
        return utc.ToLocalTime().ToString("d MMM yyyy", Bicim.Tr);
    }
}

public record KisiSecenegi(int? KullaniciId, string Ad)
{
    public override string ToString() => Ad;
}

/// <summary>
/// Ayarlar (yalnızca yönetici): personel yönetimi, fiyatlar ve işlem geçmişi (denetim kaydı).
/// </summary>
public partial class AyarlarViewModel : ViewModelBase
{
    private readonly PersonelServisi _personel = new();
    private readonly AyarServisi _ayar = new();
    private bool _fiyatlarYuklendi;
    private bool _gecmisYuklendi;

    public AyarlarViewModel()
    {
        _ = PersonelYukleAsync();
    }

    // ================================================================== Sekmeler

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PersonelSekmesi), nameof(FiyatSekmesi), nameof(GecmisSekmesi))]
    private string _sekme = "Personel";

    public bool PersonelSekmesi => Sekme == "Personel";
    public bool FiyatSekmesi => Sekme == "Fiyatlar";
    public bool GecmisSekmesi => Sekme == "Gecmis";

    [RelayCommand]
    private void SekmeSec(string sekme) => Sekme = sekme;

    partial void OnSekmeChanged(string value)
    {
        if (value == "Fiyatlar" && !_fiyatlarYuklendi) _ = FiyatlariYukleAsync();
        if (value == "Gecmis" && !_gecmisYuklendi) _ = GecmisHazirlaAsync();
    }

    [ObservableProperty] private string? _hataMesaji;

    // ================================================================== Personel

    public ObservableCollection<PersonelSatiri> PersonelListesi { get; } = new();
    [ObservableProperty] private string _personelOzeti = "";
    [ObservableProperty] private PersonelSatiri? _seciliPersonel;

    public List<string> RolSecenekleri { get; } = PersonelServisi.PersonelRolleri.Select(Kullanici.RolAdiGetir).ToList();

    [ObservableProperty] private bool _formAcik;
    [ObservableProperty] private bool _formYeni;
    [ObservableProperty] private string _formBaslik = "";
    [ObservableProperty] private string _formAd = "";
    [ObservableProperty] private string _formSoyad = "";
    [ObservableProperty] private string _formTelefon = "";
    [ObservableProperty] private string _formEposta = "";
    [ObservableProperty] private string _formGorev = "";
    [ObservableProperty] private string _formRol = "Resepsiyon";
    [ObservableProperty] private bool _formAktif = true;
    [ObservableProperty] private DateTime? _formIseBaslama = DateTime.Today;
    [ObservableProperty] private string _rolAciklamasi = "";
    [ObservableProperty] private bool _kendiHesabi;
    [ObservableProperty] private string? _formMesaj;
    [ObservableProperty] private bool _formHatasi;
    [ObservableProperty] private string? _geciciSifre;
    [ObservableProperty] private string _geciciSifreAciklama = "";
    [ObservableProperty] private bool _sifreOnayiBekleniyor;

    public bool RolDegistirilebilir => !KendiHesabi;
    partial void OnKendiHesabiChanged(bool value) => OnPropertyChanged(nameof(RolDegistirilebilir));

    public ObservableCollection<GecmisGorunumu> PersonelSonIslemler { get; } = new();
    [ObservableProperty] private bool _sonIslemVar;

    private KullaniciRolu SeciliRol =>
        PersonelServisi.PersonelRolleri[Math.Max(0, RolSecenekleri.IndexOf(FormRol))];

    partial void OnFormRolChanged(string value) => RolAciklamasi = PersonelServisi.YetkiAciklamasi(SeciliRol);

    private async Task PersonelYukleAsync(int? secilecekPersonelId = null)
    {
        HataMesaji = null;
        try
        {
            var liste = await _personel.ListeleAsync();
            PersonelListesi.Clear();
            foreach (var p in liste) PersonelListesi.Add(new PersonelSatiri(p, PersonelSec));
            int aktif = liste.Count(p => p.Aktif);
            PersonelOzeti = Dil.F("{0} aktif personel · {1} pasif hesap", aktif, liste.Count - aktif);

            var secilecek = PersonelListesi.FirstOrDefault(p => p.Ozet.PersonelId == secilecekPersonelId)
                            ?? (FormYeni ? null : PersonelListesi.FirstOrDefault());
            if (secilecek is not null) PersonelSec(secilecek);
        }
        catch (Exception ex)
        {
            HataMesaji = Dil.T("Personel listesi yüklenemedi: ") + ex.Message;
        }
    }

    private void PersonelSec(PersonelSatiri satir)
    {
        if (SeciliPersonel is not null) SeciliPersonel.Secili = false;
        satir.Secili = true;
        SeciliPersonel = satir;

        var o = satir.Ozet;
        FormYeni = false;
        FormBaslik = Dil.T("Personel bilgileri");
        FormAd = o.Ad;
        FormSoyad = o.Soyad;
        FormTelefon = o.Telefon ?? "";
        FormEposta = o.Eposta;
        FormGorev = o.Gorev;
        FormRol = Kullanici.RolAdiGetir(o.Rol);
        RolAciklamasi = PersonelServisi.YetkiAciklamasi(o.Rol);
        FormAktif = o.Aktif;
        FormIseBaslama = o.IseBaslama.ToDateTime(TimeOnly.MinValue);
        KendiHesabi = satir.Kendisi;
        FormMesaj = null;
        GeciciSifre = null;
        SifreOnayiBekleniyor = false;
        FormAcik = true;

        _ = SonIslemleriYukleAsync(o.KullaniciId);
    }

    private async Task SonIslemleriYukleAsync(int kullaniciId)
    {
        try
        {
            var kayitlar = await _ayar.GecmisAsync(new GecmisFiltresi(kullaniciId, null, null, 0), enFazla: 6);
            PersonelSonIslemler.Clear();
            foreach (var k in kayitlar) PersonelSonIslemler.Add(new GecmisGorunumu(k));
            SonIslemVar = PersonelSonIslemler.Count > 0;
        }
        catch
        {
            SonIslemVar = false;
        }
    }

    [RelayCommand]
    private void YeniPersonel()
    {
        if (SeciliPersonel is not null) SeciliPersonel.Secili = false;
        SeciliPersonel = null;
        FormYeni = true;
        FormBaslik = Dil.T("Yeni personel");
        FormAd = FormSoyad = FormTelefon = FormEposta = FormGorev = "";
        FormRol = "Resepsiyon";
        RolAciklamasi = PersonelServisi.YetkiAciklamasi(KullaniciRolu.Resepsiyon);
        FormAktif = true;
        FormIseBaslama = DateTime.Today;
        KendiHesabi = false;
        FormMesaj = null;
        GeciciSifre = null;
        SifreOnayiBekleniyor = false;
        PersonelSonIslemler.Clear();
        SonIslemVar = false;
        FormAcik = true;
    }

    [RelayCommand]
    private async Task PersonelKaydetAsync()
    {
        FormMesaj = null;
        GeciciSifre = null;
        try
        {
            var form = new PersonelFormu(
                FormYeni ? null : SeciliPersonel?.Ozet.PersonelId,
                FormAd, FormSoyad, FormTelefon, FormEposta, FormGorev, SeciliRol, FormAktif,
                DateOnly.FromDateTime(FormIseBaslama ?? DateTime.Today));

            var yeniSifre = await _personel.KaydetAsync(form);
            var ad = $"{FormAd.Trim()} {FormSoyad.Trim()}";
            var eposta = FormEposta.Trim().ToLowerInvariant();

            FormHatasi = false;
            FormMesaj = FormYeni ? Dil.F("{0} personel olarak eklendi.", ad) : Dil.T("Değişiklikler kaydedildi.");
            var mesaj = FormMesaj;
            FormYeni = false;

            // Listeyi yenile ve kaydedilen kişiyi seç (yeni eklenen de dahil)
            await PersonelYukleAsync();
            var satir = PersonelListesi.FirstOrDefault(p => p.Eposta == eposta);
            if (satir is not null) PersonelSec(satir);
            FormMesaj = mesaj;

            if (yeniSifre is not null)
            {
                GeciciSifre = yeniSifre;
                GeciciSifreAciklama = Dil.F("{0} hesabının geçici şifresi. Personele iletin; bu şifre bir daha gösterilmez.", eposta);
            }
        }
        catch (IsKuraliHatasi ex)
        {
            FormHatasi = true;
            FormMesaj = ex.Message;
        }
        catch (Exception ex)
        {
            FormHatasi = true;
            FormMesaj = Dil.T("Kaydedilemedi: ") + ex.Message;
        }
    }

    [RelayCommand]
    private void SifreSifirlaIste() => SifreOnayiBekleniyor = true;

    [RelayCommand]
    private void SifreSifirlaVazgec() => SifreOnayiBekleniyor = false;

    [RelayCommand]
    private async Task SifreSifirlaAsync()
    {
        SifreOnayiBekleniyor = false;
        if (SeciliPersonel is null) return;
        try
        {
            var sifre = await _personel.SifreSifirlaAsync(SeciliPersonel.Ozet.PersonelId);
            GeciciSifre = sifre;
            GeciciSifreAciklama = Dil.F("{0} için yeni geçici şifre. Personele iletin; bu şifre bir daha gösterilmez.", SeciliPersonel.AdSoyad);
            FormHatasi = false;
            FormMesaj = Dil.T("Şifre sıfırlandı. Eski şifre artık çalışmaz.");
            _ = SonIslemleriYukleAsync(SeciliPersonel.Ozet.KullaniciId);
        }
        catch (Exception ex)
        {
            FormHatasi = true;
            FormMesaj = Dil.T("Şifre sıfırlanamadı: ") + ex.Message;
        }
    }

    [RelayCommand]
    private void FormVazgec()
    {
        if (FormYeni)
        {
            FormYeni = false;
            if (PersonelListesi.Count > 0) PersonelSec(PersonelListesi[0]);
            else FormAcik = false;
        }
        else if (SeciliPersonel is not null)
        {
            PersonelSec(SeciliPersonel);
        }
    }

    // ================================================================== Fiyatlar

    public ObservableCollection<FiyatSatiri> OdaTipiFiyatlari { get; } = new();
    public ObservableCollection<FiyatSatiri> SezonKatsayilari { get; } = new();
    public ObservableCollection<EkstraFiyatSatiri> EkstraFiyatlari { get; } = new();
    [ObservableProperty] private string? _fiyatMesaj;
    [ObservableProperty] private bool _fiyatHatasi;

    private async Task FiyatlariYukleAsync()
    {
        try
        {
            var (tipler, sezonlar, ekstralar) = await _ayar.FiyatlarAsync();
            OdaTipiFiyatlari.Clear();
            foreach (var t in tipler)
                OdaTipiFiyatlari.Add(new FiyatSatiri(t.Id, Dil.T(t.Ad), Dil.F("{0} · {1} kişi · {2} oda", Dil.T(t.KategoriAdi), t.Kapasite, t.Odalar.Count), t.TabanFiyat));

            SezonKatsayilari.Clear();
            foreach (var s in sezonlar)
                SezonKatsayilari.Add(new FiyatSatiri(s.Id, Dil.T(s.Ad),
                    $"{s.Baslangic.ToString("d MMM yyyy", Bicim.Tr)} – {s.Bitis.ToString("d MMM yyyy", Bicim.Tr)}", s.Carpan,
                    SezonSilAsync));

            EkstraFiyatlari.Clear();
            foreach (var e in ekstralar) EkstraFiyatlari.Add(new EkstraFiyatSatiri(e, HizmetSilAsync));

            _fiyatlarYuklendi = true;
        }
        catch (Exception ex)
        {
            FiyatHatasi = true;
            FiyatMesaj = Dil.T("Fiyatlar yüklenemedi: ") + ex.Message;
        }
    }

    [RelayCommand]
    private async Task FiyatlariKaydetAsync()
    {
        FiyatMesaj = null;
        try
        {
            int sayi = await _ayar.FiyatlariKaydetAsync(
                OdaTipiFiyatlari.Where(f => f.Degisti).Select(f => new FiyatDegisikligi(f.Id, f.Deger!.Value)).ToList(),
                SezonKatsayilari.Where(f => f.Degisti).Select(f => new FiyatDegisikligi(f.Id, f.Deger!.Value)).ToList(),
                EkstraFiyatlari.Where(f => f.Degisti).Select(f => new EkstraDegisikligi(f.Id, f.Fiyat ?? f.OrijinalFiyat, f.Aktif)).ToList());

            FiyatHatasi = false;
            FiyatMesaj = sayi == 0
                ? Dil.T("Değişiklik yok.")
                : Dil.F("{0} değişiklik kaydedildi. Yeni fiyatlar bundan sonraki rezervasyonlara uygulanır; mevcut rezervasyonların fiyatı değişmez.", sayi);
            await FiyatlariYukleAsync();
            if (_gecmisYuklendi) await GecmisYukleAsync();
        }
        catch (IsKuraliHatasi ex)
        {
            FiyatHatasi = true;
            FiyatMesaj = ex.Message;
        }
        catch (Exception ex)
        {
            FiyatHatasi = true;
            FiyatMesaj = Dil.T("Kaydedilemedi: ") + ex.Message;
        }
    }

    [RelayCommand]
    private Task FiyatlariGeriAl() => FiyatlariYukleAsync();

    // ----- Sezon ve hizmet ekleme / silme -----

    public List<string> KategoriSecenekleri { get; } = new() { "Transfer", "Spa", "Restoran", "Minibar", "Geç çıkış", "Diğer" };
    private static readonly EkstraKategori[] Kategoriler =
        { EkstraKategori.Transfer, EkstraKategori.Spa, EkstraKategori.Restoran, EkstraKategori.Minibar,
          EkstraKategori.GecCikis, EkstraKategori.Diger };

    [ObservableProperty] private string _yeniSezonAd = "";
    [ObservableProperty] private DateTime? _yeniSezonBaslangic;
    [ObservableProperty] private DateTime? _yeniSezonBitis;
    [ObservableProperty] private decimal? _yeniSezonCarpan = 1.2m;

    [ObservableProperty] private string _yeniHizmetAd = "";
    [ObservableProperty] private string _yeniHizmetKategori = "Diğer";
    [ObservableProperty] private decimal? _yeniHizmetFiyat = 500;

    /// <summary>Listeler ekleme/silmeden sonra yenilendiği için kaydedilmemiş fiyat değişiklikleri kaybolmasın.</summary>
    private bool KaydedilmemisVar()
    {
        if (!OdaTipiFiyatlari.Any(f => f.Degisti) && !SezonKatsayilari.Any(f => f.Degisti) && !EkstraFiyatlari.Any(f => f.Degisti))
            return false;
        FiyatHatasi = true;
        FiyatMesaj = Dil.T("Önce yaptığınız fiyat değişikliklerini kaydedin ya da geri alın.");
        return true;
    }

    /// <summary>Son silme işlemini geri alan işlem; doluyken mesaj alanında "Silmeyi geri al" düğmesi görünür.</summary>
    private Func<Task>? _silmeyiGeriAl;
    [ObservableProperty] private bool _silmeGeriAlinabilir;

    private async Task FiyatIslemiAsync(Func<Task> islem, string basari)
    {
        FiyatMesaj = null;
        _silmeyiGeriAl = null;
        SilmeGeriAlinabilir = false;
        if (KaydedilmemisVar()) return;
        try
        {
            await islem();
            await FiyatlariYukleAsync();
            FiyatHatasi = false;
            FiyatMesaj = basari;
            if (_gecmisYuklendi) await GecmisYukleAsync();
        }
        catch (IsKuraliHatasi ex)
        {
            FiyatHatasi = true;
            FiyatMesaj = ex.Message;
        }
        catch (Exception ex)
        {
            FiyatHatasi = true;
            FiyatMesaj = Dil.T("İşlem yapılamadı: ") + ex.Message;
        }
    }

    [RelayCommand]
    private Task SezonEkleAsync()
    {
        if (YeniSezonBaslangic is null || YeniSezonBitis is null)
        {
            FiyatHatasi = true;
            FiyatMesaj = Dil.T("Yeni sezon için başlangıç ve bitiş tarihlerini seçin.");
            return Task.CompletedTask;
        }
        var ad = YeniSezonAd;
        return FiyatIslemiAsync(async () =>
        {
            await _ayar.SezonEkleAsync(ad, DateOnly.FromDateTime(YeniSezonBaslangic.Value),
                DateOnly.FromDateTime(YeniSezonBitis.Value), YeniSezonCarpan ?? 1m);
            YeniSezonAd = "";
            YeniSezonBaslangic = YeniSezonBitis = null;
            YeniSezonCarpan = 1.2m;
        }, Dil.F("\"{0}\" sezonu eklendi.", ad.Trim()));
    }

    private async Task SezonSilAsync(FiyatSatiri satir)
    {
        SezonFiyati? silinen = null;
        await FiyatIslemiAsync(async () => silinen = await _ayar.SezonSilAsync(satir.Id), Dil.F("\"{0}\" sezonu silindi.", satir.Ad));
        if (silinen is { } s)
            SilmeyiGeriAlinabilirYap(() => _ayar.SezonEkleAsync(s.Ad, s.Baslangic, s.Bitis, s.Carpan, s.OdaTipiId, geriYukleme: true),
                Dil.F("\"{0}\" sezonu geri yüklendi.", Dil.T(s.Ad)));
    }

    [RelayCommand]
    private Task HizmetEkleAsync()
    {
        var ad = YeniHizmetAd;
        var kategori = Kategoriler[Math.Max(0, KategoriSecenekleri.IndexOf(YeniHizmetKategori))];
        return FiyatIslemiAsync(async () =>
        {
            await _ayar.EkstraHizmetEkleAsync(ad, kategori, YeniHizmetFiyat ?? 0);
            YeniHizmetAd = "";
            YeniHizmetFiyat = 500;
        }, Dil.F("\"{0}\" hizmeti eklendi ve satışa açıldı.", ad.Trim()));
    }

    private async Task HizmetSilAsync(EkstraFiyatSatiri satir)
    {
        EkstraHizmet? silinen = null;
        await FiyatIslemiAsync(async () => silinen = await _ayar.EkstraHizmetSilAsync(satir.Id), Dil.F("\"{0}\" hizmeti silindi.", satir.Ad));
        if (silinen is { } e)
            SilmeyiGeriAlinabilirYap(() => _ayar.EkstraHizmetEkleAsync(e.Ad, e.Kategori, e.Fiyat, e.AktifMi, geriYukleme: true),
                Dil.F("\"{0}\" hizmeti geri yüklendi.", Dil.T(e.Ad)));
    }

    private void SilmeyiGeriAlinabilirYap(Func<Task> geriAl, string basari)
    {
        _silmeyiGeriAl = () => FiyatIslemiAsync(geriAl, basari);
        SilmeGeriAlinabilir = true;
    }

    [RelayCommand]
    private Task SilmeyiGeriAl() => _silmeyiGeriAl?.Invoke() ?? Task.CompletedTask;

    // ================================================================== İşlem geçmişi

    public ObservableCollection<KisiSecenegi> KisiSecenekleri { get; } = new();
    [ObservableProperty] private KisiSecenegi? _seciliKisi;

    public List<string> TurSecenekleri { get; } =
        new[] { Dil.T("Tüm işlemler") }.Concat(Enum.GetValues<IslemTuru>().Select(t => Dil.T(IslemKaydi.IslemAdiGetir(t)))).ToList();
    [ObservableProperty] private string _seciliTur = Dil.T("Tüm işlemler");

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Gun1), nameof(Gun7), nameof(Gun30), nameof(Gun90))]
    private int _gecmisGun = 7;

    public bool Gun1 => GecmisGun == 1;
    public bool Gun7 => GecmisGun == 7;
    public bool Gun30 => GecmisGun == 30;
    public bool Gun90 => GecmisGun == 90;

    [ObservableProperty] private string _gecmisArama = "";
    [ObservableProperty] private string _gecmisOzet = "";
    [ObservableProperty] private bool _gecmisYukleniyor;
    [ObservableProperty] private bool _gecmisBos;
    public ObservableCollection<GecmisGorunumu> GecmisSatirlari { get; } = new();

    private async Task GecmisHazirlaAsync()
    {
        KisiSecenekleri.Clear();
        KisiSecenekleri.Add(new KisiSecenegi(null, Dil.T("Tüm personel")));
        foreach (var p in PersonelListesi)
            KisiSecenekleri.Add(new KisiSecenegi(p.Ozet.KullaniciId, p.Aktif ? p.AdSoyad : Dil.F("{0} (ayrıldı)", p.AdSoyad)));
        SeciliKisi = KisiSecenekleri[0]; // _gecmisYuklendi henüz false: yeniden yükleme tetiklenmez
        _gecmisYuklendi = true;
        await GecmisYukleAsync();
    }

    partial void OnSeciliKisiChanged(KisiSecenegi? value) { if (_gecmisYuklendi) _ = GecmisYukleAsync(); }
    partial void OnSeciliTurChanged(string value) { if (_gecmisYuklendi) _ = GecmisYukleAsync(); }
    partial void OnGecmisGunChanged(int value) { if (_gecmisYuklendi) _ = GecmisYukleAsync(); }

    [RelayCommand]
    private void GunSec(string gun)
    {
        if (int.TryParse(gun, out var g)) GecmisGun = g;
    }

    [RelayCommand]
    private async Task GecmisYukleAsync()
    {
        GecmisYukleniyor = true;
        try
        {
            IslemTuru? tur = null;
            int i = TurSecenekleri.IndexOf(SeciliTur);
            if (i > 0) tur = Enum.GetValues<IslemTuru>()[i - 1];

            var kayitlar = await _ayar.GecmisAsync(new GecmisFiltresi(SeciliKisi?.KullaniciId, tur, GecmisArama, GecmisGun));
            GecmisSatirlari.Clear();
            foreach (var k in kayitlar) GecmisSatirlari.Add(new GecmisGorunumu(k));
            GecmisBos = GecmisSatirlari.Count == 0;

            var donem = GecmisGun == 1 ? Dil.T("bugün") : Dil.F("son {0} gün", GecmisGun);
            GecmisOzet = kayitlar.Count >= 400
                ? Dil.F("{0} · en yeni 400 kayıt gösteriliyor (filtreyle daraltın)", donem)
                : Dil.F("{0} · {1} kayıt", donem, kayitlar.Count);
            if (SeciliKisi?.KullaniciId is null && kayitlar.Count > 0)
            {
                var enAktif = kayitlar.Where(k => k.KisiAlt != "" && !k.KisiAlt.StartsWith("Misafir") && k.KisiAlt != "Web sitesi")
                    .GroupBy(k => k.Kisi).OrderByDescending(g => g.Count()).FirstOrDefault();
                if (enAktif is not null) GecmisOzet += Dil.F(" · en çok işlem: {0} ({1})", enAktif.Key, enAktif.Count());
            }
        }
        catch (Exception ex)
        {
            HataMesaji = Dil.T("İşlem geçmişi yüklenemedi: ") + ex.Message;
        }
        finally
        {
            GecmisYukleniyor = false;
        }
    }
}
