using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SolennaBay.Services;

namespace SolennaBay.ViewModels;

public class SohbetMesaji
{
    public SohbetMesaji(string metin, bool kullanici, bool hata = false)
    {
        Metin = metin;
        Kullanici = kullanici;
        Asistan = !kullanici && !hata;
        Hata = hata;
        Saat = DateTime.Now.ToString("HH:mm");
    }

    public string Metin { get; }
    public bool Kullanici { get; }
    public bool Asistan { get; }
    public bool Hata { get; }
    public string Saat { get; }
}

/// <summary>Sole sohbet paneli.</summary>
public partial class SoleViewModel : ViewModelBase
{
    private readonly AsistanServisi _asistan;

    /// <param name="misafirId">Verilirse misafir uygulamasındaki "dijital konsiyerj" modunda açılır.</param>
    public SoleViewModel(int? misafirId = null)
    {
        _asistan = new AsistanServisi(misafirId);
        var ad = Oturum.Kisi?.Ad;

        if (misafirId is null)
        {
            Baslik = "Sole · Yapay Zeka Asistanı";
            Oneriler = new()
            {
                "Bugün otelde durum nasıl?",
                "Yarın kimler giriş yapıyor?",
                "Bu hafta sonu 2 kişilik deniz manzaralı boş oda var mı?",
                "Geçen ay gelirimiz ne kadardı?",
                "Önümüzdeki 2 hafta doluluk tahmini nedir?"
            };
            Mesajlar.Add(new SohbetMesaji(
                $"Merhaba{(ad is null ? "" : " " + ad)}! Ben Sole. Müsaitlik, doluluk, gelir, misafirler ve rezervasyonlar hakkında " +
                "sorularını otelin veritabanına bakarak yanıtlayabilirim. Ne öğrenmek istersin?", kullanici: false));
        }
        else
        {
            Baslik = "Sole · Dijital Konsiyerj";
            Oneriler = new()
            {
                "Check-in saat kaçta?",
                "Geç çıkış yapabilir miyim?",
                "Spa'da neler var?",
                "Havalimanı transferi ne kadar?",
                "Bu hafta sonu boş oda var mı?"
            };
            if (misafirId == 0)
            {
                // Giriş yapmamış ziyaretçi: kendi konaklamasıyla ilgili öneri yerine oda sorusu
                Oneriler.Remove("Geç çıkış yapabilir miyim?");
                Oneriler.Insert(1, "Deniz manzaralı odalarınız hangileri?");
            }
            Mesajlar.Add(new SohbetMesaji(
                $"Merhaba{(ad is null ? "" : " " + ad)}! Ben Sole, Solenna Bay'in dijital konsiyerjiyim. Konaklamanız, otel hizmetleri, " +
                "spa, restoran veya boş odalar hakkında ne sormak isterseniz yardımcı olurum.", kullanici: false));
        }

        if (!AsistanServisi.Hazir)
            Mesajlar.Add(new SohbetMesaji(
                "Henüz yapay zeka bağlantısı ayarlanmamış. appsettings.json içinde \"ApiAnahtari\" alanına Google AI Studio'dan " +
                "aldığın ücretsiz Gemini anahtarını yazıp uygulamayı yeniden başlat.", kullanici: false, hata: true));
    }

    public ObservableCollection<SohbetMesaji> Mesajlar { get; } = new();

    public string Baslik { get; }

    public List<string> Oneriler { get; }

    public string BaglantiBilgisi => $"{AsistanServisi.Saglayici} · {AsistanServisi.AktifModel}";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(GonderCommand))]
    private string _girdi = "";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(GonderCommand))]
    private bool _dusunuyor;

    [ObservableProperty] private string _durumMetni = "Sole düşünüyor…";

    private bool GonderilebilirMi() => !Dusunuyor && !string.IsNullOrWhiteSpace(Girdi);

    [RelayCommand(CanExecute = nameof(GonderilebilirMi))]
    private Task GonderAsync()
    {
        var soru = Girdi.Trim();
        Girdi = "";
        return SorAsync(soru);
    }

    public async Task SorAsync(string soru)
    {
        if (string.IsNullOrWhiteSpace(soru) || Dusunuyor) return;

        Mesajlar.Add(new SohbetMesaji(soru, kullanici: true));
        Dusunuyor = true;
        try
        {
            DurumMetni = "Sole soruyu düşünüyor…";
            var ilerleme = new Progress<string>(m => DurumMetni = m); // arayüz iş parçacığında çalışır
            var cevap = await _asistan.SorAsync(soru, ilerleme);
            Mesajlar.Add(new SohbetMesaji(cevap, kullanici: false));
        }
        catch (AsistanHatasi ex)
        {
            Mesajlar.Add(new SohbetMesaji(ex.Message, kullanici: false, hata: true));
        }
        catch (Exception ex)
        {
            Mesajlar.Add(new SohbetMesaji("Beklenmeyen bir hata oluştu: " + ex.Message, kullanici: false, hata: true));
        }
        finally
        {
            Dusunuyor = false;
            OnPropertyChanged(nameof(BaglantiBilgisi)); // yedek modele geçildiyse başlıkta göster
        }
    }

    [RelayCommand]
    private Task OneriSorAsync(string soru) => SorAsync(soru);

    [RelayCommand]
    private void Temizle()
    {
        _asistan.Temizle();
        while (Mesajlar.Count > 1) Mesajlar.RemoveAt(Mesajlar.Count - 1);
    }
}
