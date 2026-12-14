using System.Globalization;
using Avalonia.Data.Converters;
using Avalonia.Markup.Xaml;
using SolennaBay.Services;

namespace SolennaBay.Ceviri;

/// <summary>
/// AXAML'de sabit metinler için: Text="{c:T 'Giriş Yap'}".
/// Dil değişince ekranlar yeniden kurulduğu için metin her açılışta geçerli dilde okunur.
/// </summary>
public class T : MarkupExtension
{
    public T() { }
    public T(string metin) => Metin = metin;

    public string Metin { get; set; } = string.Empty;

    public override object ProvideValue(IServiceProvider serviceProvider) => Dil.T(Metin);
}

/// <summary>
/// Bağlanan (binding) metinleri çevirmek için dönüştürücüler.
/// Ör. menü başlığı, rezervasyon durumu, oda tipi adı gibi veritabanından ya da koddan gelen Türkçe metinler:
/// Text="{Binding DurumAdi, Converter={x:Static c:Cevir.Metin}}"
/// </summary>
public static class Cevir
{
    /// <summary>Türkçe metni geçerli dile çevirir; listelerde (ör. oda özellikleri) her öğeyi çevirir.</summary>
    public static readonly IValueConverter Metin = new FuncValueConverter<object?, object?>(deger => deger switch
    {
        string s => Dil.T(s),
        IEnumerable<string> liste => liste.Select(Dil.T).ToList(),
        _ => deger
    });

    /// <summary>ConverterParameter'daki Türkçe biçimi çevirip değeri yerleştirir: ConverterParameter='{}{0} gece'.</summary>
    public static readonly IValueConverter Bicim = new BicimDonusturucu();

    private sealed class BicimDonusturucu : IValueConverter
    {
        public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
            parameter is string bicim ? Dil.F(bicim, value) : value;

        public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
            throw new NotSupportedException();
    }
}
