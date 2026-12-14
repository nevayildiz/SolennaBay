using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Npgsql;
using SolennaBay.Services;

namespace SolennaBay.ViewModels;

/// <summary>
/// "Şifremi unuttum" ekranı. Misafir, e-postası ve kimlik numarasıyla kendisini doğrulayıp yeni şifre belirler.
/// Personel şifreleri güvenlik gereği yalnızca yönetici tarafından (Ayarlar → Personel) sıfırlanır.
/// </summary>
public partial class SifreSifirlamaViewModel : ViewModelBase
{
    private readonly MainWindowViewModel _anaPencere;
    private readonly KimlikDogrulamaServisi _kimlik = new();

    public SifreSifirlamaViewModel(MainWindowViewModel anaPencere, bool personel, string? eposta)
    {
        _anaPencere = anaPencere;
        Personel = personel;
        Eposta = eposta?.Trim() ?? "";
    }

    public bool Personel { get; }
    public bool Misafir => !Personel;

    [ObservableProperty] private string _eposta = "";
    [ObservableProperty] private string _kimlikNo = "";
    [ObservableProperty] private string _yeniSifre = "";
    [ObservableProperty] private string _yeniSifreTekrar = "";
    [ObservableProperty] private string? _hataMesaji;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FormGorunur))]
    private bool _tamamlandi;

    public bool FormGorunur => Misafir && !Tamamlandi;

    [RelayCommand]
    private async Task SifreyiYenileAsync()
    {
        HataMesaji = null;
        if (YeniSifre != YeniSifreTekrar)
        {
            HataMesaji = Dil.T("Yeni şifreler birbiriyle aynı değil.");
            return;
        }

        try
        {
            await _kimlik.MisafirSifresiniYenileAsync(Eposta, KimlikNo, YeniSifre);
            Tamamlandi = true;
            YeniSifre = YeniSifreTekrar = KimlikNo = "";
        }
        catch (IsKuraliHatasi ex)
        {
            HataMesaji = ex.Message;
        }
        catch (NpgsqlException)
        {
            HataMesaji = Dil.T("Veritabanına bağlanılamadı. PostgreSQL çalışıyor mu?");
        }
        catch (Exception ex)
        {
            HataMesaji = Dil.T("Beklenmeyen hata: ") + ex.Message;
        }
    }

    [RelayCommand]
    private void GirisEkraninaDon() =>
        _anaPencere.AktifSayfa = new GirisViewModel(_anaPencere, misafirSekmesi: Misafir,
            eposta: Tamamlandi ? Eposta.Trim().ToLowerInvariant() : null);
}
