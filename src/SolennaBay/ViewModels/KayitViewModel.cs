using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SolennaBay.Services;

namespace SolennaBay.ViewModels;

/// <summary>Misafir hesap oluşturma ekranı. Kayıttan sonra otomatik giriş yapılır.</summary>
public partial class KayitViewModel : ViewModelBase
{
    private readonly MainWindowViewModel _anaPencere;
    private readonly MisafirServisi _servis = new();

    public KayitViewModel(MainWindowViewModel anaPencere) => _anaPencere = anaPencere;

    [ObservableProperty] private string _ad = "";
    [ObservableProperty] private string _soyad = "";
    [ObservableProperty] private string _eposta = "";
    [ObservableProperty] private string _telefon = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(YabanciUyruklu))]
    private bool _turkVatandasi = true;

    public bool YabanciUyruklu => !TurkVatandasi;

    [ObservableProperty] private string _tcKimlikNo = "";
    [ObservableProperty] private string _pasaportNo = "";
    [ObservableProperty] private string _uyruk = "";
    [ObservableProperty] private string _sifre = "";
    [ObservableProperty] private string _sifreTekrar = "";
    [ObservableProperty] private bool _kvkkOnay;
    [ObservableProperty] private string? _hataMesaji;

    [RelayCommand]
    private async Task KayitOlAsync()
    {
        HataMesaji = null;

        if (Sifre != SifreTekrar) { HataMesaji = Dil.T("Şifreler birbiriyle aynı değil."); return; }
        if (!KvkkOnay) { HataMesaji = Dil.T("Devam etmek için kişisel verilerin işlenmesine onay vermelisiniz."); return; }

        try
        {
            await _servis.KayitOlAsync(new KayitIstegi(
                Ad, Soyad, Eposta, Telefon, TurkVatandasi, TcKimlikNo, PasaportNo, Uyruk, Sifre));

            // Yeni hesapla doğrudan giriş yap
            var sonuc = await new KimlikDogrulamaServisi().GirisYapAsync(Eposta, Sifre, personelGirisi: false);
            if (sonuc == GirisSonucu.Basarili)
                _anaPencere.GirisBasarili();
            else
                HataMesaji = Dil.T("Hesap oluşturuldu ancak giriş yapılamadı. Giriş ekranından tekrar deneyin.");
        }
        catch (IsKuraliHatasi ex)
        {
            HataMesaji = ex.Message;
        }
        catch (Exception ex)
        {
            HataMesaji = Dil.T("Kayıt yapılamadı: ") + ex.Message;
        }
    }

    [RelayCommand]
    private void GirisEkraninaDon() => _anaPencere.AktifSayfa = new GirisViewModel(_anaPencere, misafirSekmesi: true);
}
