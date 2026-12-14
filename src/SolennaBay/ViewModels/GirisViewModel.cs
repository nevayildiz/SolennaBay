using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Npgsql;
using SolennaBay.Services;

namespace SolennaBay.ViewModels;

public partial class GirisViewModel : ViewModelBase
{
    private readonly MainWindowViewModel _anaPencere;
    private readonly KimlikDogrulamaServisi _kimlik = new();

    [ObservableProperty] private string _eposta = string.Empty;
    [ObservableProperty] private string _sifre = string.Empty;
    [ObservableProperty] private string? _hataMesaji;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(MisafirSecili))]
    private bool _personelSecili = true;

    public bool MisafirSecili => !PersonelSecili;

    /// <param name="eposta">Şifre yenileme sonrası gibi durumlarda e-posta alanını doldurmak için.</param>
    public GirisViewModel(MainWindowViewModel anaPencere, bool misafirSekmesi = false, string? eposta = null)
    {
        _anaPencere = anaPencere;
        if (misafirSekmesi) MisafirSec();
        if (eposta is not null) Eposta = eposta;
    }

    /// <summary>Ziyaretçi bir oda seçip rezervasyon yapmak isterken buraya yönlendirildiyse gösterilir.</summary>
    public string? BekleyenNotu => _anaPencere.Bekleyen is { } b
        ? Dil.F("{0} · {1} – {2} için rezervasyonu tamamlamak üzere giriş yapın ya da hesap oluşturun. Seçiminiz saklandı.", Dil.T(b.Tip.Ad), b.Giris.ToString("d MMM", Bicim.Tr), b.Cikis.ToString("d MMM yyyy", Bicim.Tr))
        : null;

    [RelayCommand]
    private void ZiyaretciOlarakGez() => _anaPencere.ZiyaretciOlarakGez();

    [RelayCommand]
    private void SifremiUnuttum() =>
        _anaPencere.AktifSayfa = new SifreSifirlamaViewModel(_anaPencere, PersonelSecili, Eposta);

    [RelayCommand]
    private void KayitOl() => _anaPencere.AktifSayfa = new KayitViewModel(_anaPencere);

    [RelayCommand]
    private void PersonelSec()
    {
        PersonelSecili = true;
        HataMesaji = null;
    }

    [RelayCommand]
    private void MisafirSec()
    {
        PersonelSecili = false;
        HataMesaji = null;
    }

    [RelayCommand]
    private async Task GirisYapAsync()
    {
        HataMesaji = null;

        if (string.IsNullOrWhiteSpace(Eposta) || string.IsNullOrWhiteSpace(Sifre))
        {
            HataMesaji = Dil.T("E-posta ve şifre boş bırakılamaz.");
            return;
        }

        try
        {
            var sonuc = await _kimlik.GirisYapAsync(Eposta, Sifre, PersonelSecili);
            switch (sonuc)
            {
                case GirisSonucu.Basarili:
                    _anaPencere.GirisBasarili();
                    break;
                case GirisSonucu.HataliBilgi:
                    HataMesaji = Dil.T("E-posta veya şifre hatalı.");
                    break;
                case GirisSonucu.PasifHesap:
                    HataMesaji = Dil.T("Bu hesap devre dışı bırakılmış. Yönetici ile iletişime geçin.");
                    break;
                case GirisSonucu.YanlisPanel:
                    HataMesaji = PersonelSecili
                        ? Dil.T("Bu bir misafir hesabı. Lütfen \"Misafir\" sekmesinden giriş yapın.")
                        : Dil.T("Bu bir personel hesabı. Lütfen \"Personel\" sekmesinden giriş yapın.");
                    break;
            }
        }
        catch (NpgsqlException)
        {
            HataMesaji = Dil.T("Veritabanına bağlanılamadı. PostgreSQL çalışıyor mu? appsettings.json'daki bağlantı bilgilerini kontrol edin.");
        }
        catch (Exception ex)
        {
            HataMesaji = Dil.T("Beklenmeyen hata: ") + ex.Message;
        }
    }
}
