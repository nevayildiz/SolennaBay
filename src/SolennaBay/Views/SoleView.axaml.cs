using System.Collections.Specialized;
using Avalonia.Controls;
using Avalonia.Threading;
using SolennaBay.ViewModels;

namespace SolennaBay.Views;

public partial class SoleView : UserControl
{
    private SoleViewModel? _vm;

    // Kullanıcı en alttaysa yeni içerik geldikçe otomatik aşağı kayar;
    // yukarı kaydırıp eski mesajları okuyorsa rahatsız edilmez.
    private bool _sonaKaydir = true;

    public SoleView()
    {
        InitializeComponent();

        DataContextChanged += (_, _) =>
        {
            if (_vm is not null) _vm.Mesajlar.CollectionChanged -= MesajEklendi;
            _vm = DataContext as SoleViewModel;
            if (_vm is not null) _vm.Mesajlar.CollectionChanged += MesajEklendi;
        };

        Kaydirici.ScrollChanged += (_, e) =>
        {
            // İçerik ya da görünür alan büyüdü (yeni mesaj, uzun cevabın satırları, "düşünüyor" kutusu):
            // bu kullanıcının kaydırması değil; gerekiyorsa en alta in.
            if (e.ExtentDelta.Y != 0 || e.ViewportDelta.Y != 0)
            {
                if (_sonaKaydir) SonaKaydir();
                DugmeyiGuncelle();
                return;
            }

            // Kullanıcı kaydırdı: en alta yakın mı?
            _sonaKaydir = AltaUzaklik() < 40;
            DugmeyiGuncelle();
        };

        AltaInDugmesi.Click += (_, _) =>
        {
            _sonaKaydir = true;
            SonaKaydir();
        };

        // Panel kapatılıp açıldığında da son mesaj görünsün
        AttachedToVisualTree += (_, _) =>
        {
            _sonaKaydir = true;
            SonaKaydir();
        };
    }

    private double AltaUzaklik() =>
        Kaydirici.Extent.Height - Kaydirici.Viewport.Height - Kaydirici.Offset.Y;

    private void DugmeyiGuncelle() => AltaInDugmesi.IsVisible = AltaUzaklik() > 120;

    private void MesajEklendi(object? sender, NotifyCollectionChangedEventArgs e)
    {
        // Yeni soru ya da cevap eklendiğinde her zaman en alta git
        _sonaKaydir = true;
        SonaKaydir();
    }

    private void SonaKaydir()
    {
        // Yerleşim (metnin satırlara bölünmesi) bittikten sonra çalışsın; uzun cevaplarda
        // yükseklik birkaç geçişte netleştiği için bir kez daha dene.
        Dispatcher.UIThread.Post(() =>
        {
            Kaydirici.ScrollToEnd();
            Dispatcher.UIThread.Post(() => Kaydirici.ScrollToEnd(), DispatcherPriority.Background);
        }, DispatcherPriority.Background);
    }
}
