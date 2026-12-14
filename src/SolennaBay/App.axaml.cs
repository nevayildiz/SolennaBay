using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using SolennaBay.Services;
using SolennaBay.ViewModels;
using SolennaBay.Views;

namespace SolennaBay;

public partial class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        // Kayıtlı dili (Türkçe / İngilizce) yükle
        Dil.Baslat();

        // Touchpad'le takvim/sayı kutusu kaydırılırken kontrolsüz ilerlemeyi engelle
        KaydirmaYavaslatici.Etkinlestir();

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.MainWindow = new MainWindow
            {
                DataContext = new MainWindowViewModel()
            };
        }

        base.OnFrameworkInitializationCompleted();
    }
}
