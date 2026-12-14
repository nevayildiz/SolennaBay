using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using SolennaBay.Services;

namespace SolennaBay.Views;

/// <summary>Türkçe / İngilizce seçici. Seçim bütün uygulamaya uygulanır ve bilgisayarda saklanır.</summary>
public partial class DilSecici : UserControl
{
    /// <summary>Koyu zemin (personel menüsü) üzerinde kullanılacaksa True.</summary>
    public static readonly StyledProperty<bool> KoyuProperty =
        AvaloniaProperty.Register<DilSecici, bool>(nameof(Koyu));

    public bool Koyu
    {
        get => GetValue(KoyuProperty);
        set => SetValue(KoyuProperty, value);
    }

    public DilSecici()
    {
        InitializeComponent();
        Guncelle();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == KoyuProperty)
            Zemin.Classes.Set("koyu", Koyu);
    }

    private void Guncelle()
    {
        TrDugme.Classes.Set("secili", !Dil.Ingilizce);
        EnDugme.Classes.Set("secili", Dil.Ingilizce);
    }

    private void Turkce_Click(object? sender, RoutedEventArgs e) => Dil.Ayarla(UygulamaDili.Turkce);

    private void Ingilizce_Click(object? sender, RoutedEventArgs e) => Dil.Ayarla(UygulamaDili.Ingilizce);
}
