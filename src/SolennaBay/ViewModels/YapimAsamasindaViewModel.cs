namespace SolennaBay.ViewModels;

/// <summary>Henüz kodlanmamış sayfalar için geçici ekran.</summary>
public class YapimAsamasindaViewModel : ViewModelBase
{
    public YapimAsamasindaViewModel(string baslik, string aciklama)
    {
        Baslik = baslik;
        Aciklama = aciklama;
    }

    public string Baslik { get; }
    public string Aciklama { get; }
}
