using Avalonia;
using Avalonia.Controls;

namespace SolennaBay.Views;

public partial class Logo : UserControl
{
    /// <summary>Güneş ikonunun kenar uzunluğu. Yazılar kendi boyutunda kalır.</summary>
    public static readonly StyledProperty<double> BoyutProperty =
        AvaloniaProperty.Register<Logo, double>(nameof(Boyut), 44);

    public double Boyut
    {
        get => GetValue(BoyutProperty);
        set => SetValue(BoyutProperty, value);
    }

    public Logo()
    {
        InitializeComponent();
        IkonBoyutunuUygula();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == BoyutProperty) IkonBoyutunuUygula();
    }

    private void IkonBoyutunuUygula()
    {
        // InitializeComponent'ten önce de çağrılabilir; o an Ikon henüz yoktur
        if (Ikon is null) return;
        Ikon.Width = Boyut;
        Ikon.Height = Boyut;
    }
}
