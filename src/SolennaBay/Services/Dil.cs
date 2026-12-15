using System.Globalization;
using System.Text.RegularExpressions;

namespace SolennaBay.Services;

public enum UygulamaDili { Turkce, Ingilizce }

/// <summary>
/// Uygulamanın dili (Türkçe / İngilizce).
/// Ekrandaki her metnin anahtarı Türkçe halidir: Dil.T("Giriş Yap") Türkçede aynen, İngilizcede "Sign In" döner.
/// Sözlükte karşılığı olmayan metin (ör. misafirin yazdığı not) olduğu gibi gösterilir.
/// Seçilen dil bilgisayarda saklanır, uygulama bir sonraki açılışta aynı dille başlar.
/// </summary>
public static partial class Dil
{
    private static readonly CultureInfo TrKultur = new("tr-TR");
    private static readonly CultureInfo EnKultur = IngilizKulturu();

    /// <summary>Tarihler İngilizce (8 December 2026), para birimi yine Türk lirası (₺11,700).</summary>
    private static CultureInfo IngilizKulturu()
    {
        var k = (CultureInfo)new CultureInfo("en-GB").Clone();
        k.NumberFormat.CurrencySymbol = "₺";
        k.NumberFormat.CurrencyPositivePattern = 0;   // ₺11,700
        k.NumberFormat.CurrencyNegativePattern = 1;   // -₺11,700
        return k;
    }

    private static readonly string AyarDosyasi = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SolennaBay", "dil.txt");

    public static UygulamaDili Gecerli { get; private set; } = UygulamaDili.Turkce;
    public static bool Ingilizce => Gecerli == UygulamaDili.Ingilizce;

    /// <summary>Tarih ve sayı biçimleri için geçerli kültür.</summary>
    public static CultureInfo Kultur => Ingilizce ? EnKultur : TrKultur;

    /// <summary>Dil değişince ekranlar yeniden kurulur (MainWindowViewModel dinler).</summary>
    public static event Action? Degisti;

    /// <summary>Uygulama açılırken kayıtlı dili yükler.</summary>
    public static void Baslat()
    {
        try
        {
            if (File.Exists(AyarDosyasi) && File.ReadAllText(AyarDosyasi).Trim() == "en")
                Gecerli = UygulamaDili.Ingilizce;
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        KulturuUygula();
    }

    public static void Ayarla(UygulamaDili dil)
    {
        if (dil == Gecerli) return;
        Gecerli = dil;
        KulturuUygula();
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(AyarDosyasi)!);
            File.WriteAllText(AyarDosyasi, Ingilizce ? "en" : "tr");
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        Degisti?.Invoke();
    }

    private static void KulturuUygula()
    {
        CultureInfo.CurrentCulture = Kultur;
        CultureInfo.CurrentUICulture = Kultur;
        CultureInfo.DefaultThreadCurrentCulture = Kultur;
        CultureInfo.DefaultThreadCurrentUICulture = Kultur;
    }

    /// <summary>Türkçe metnin geçerli dildeki karşılığı.</summary>
    public static string T(string? turkce)
    {
        if (string.IsNullOrEmpty(turkce)) return turkce ?? string.Empty;
        if (!Ingilizce) return turkce;
        if (Sozluk.TryGetValue(turkce, out var en)) return en;
        if (KayitSozlugu.TryGetValue(turkce, out en)) return en;
        // Kesme işareti farkı (' ile ’) yüzünden kaçmasın
        var alternatif = turkce.Contains('\'') ? turkce.Replace('\'', '’') : turkce.Replace('’', '\'');
        return Sozluk.TryGetValue(alternatif, out en) ? en : turkce;
    }

    /// <summary>Biçimli metin: Dil.F("{0} gece", 3) → "3 gece" / "3 nights".</summary>
    public static string F(string turkceBicim, params object?[] degerler)
    {
        var metin = string.Format(Kultur, T(turkceBicim), degerler);
        return Ingilizce ? Tekillestir(metin) : metin;
    }

    // İngilizcede "1 nights" → "1 night", "1 children" → "1 child" (Türkçede sayıdan sonra hep tekil kullanıldığı için gerekli)
    private static readonly Regex TekilKalip = new(
        @"(?<![\d.,])1 (nights|adults|rooms|days|reservations|guests|stays|hours|changes|records|results|actions|samples|room nights|children|people)\b",
        RegexOptions.Compiled);

    private static string Tekillestir(string metin) => TekilKalip.Replace(metin, m => "1 " + m.Groups[1].Value switch
    {
        "children" => "child",
        "people" => "person",
        var c => c[..^1]
    });

    /// <summary>Sayıya göre tekil/çoğul: İngilizcede "1 night" / "3 nights". Türkçede ikisi aynıdır.</summary>
    public static string Sayi(int sayi, string turkceBicim, string? ingilizceTekil = null) =>
        Ingilizce && sayi == 1 && ingilizceTekil is not null
            ? string.Format(Kultur, ingilizceTekil, sayi)
            : F(turkceBicim, sayi);

    /// <summary>Yüzde: Türkçede "%53", İngilizcede "53%".</summary>
    public static string Yuzde(object deger) =>
        Ingilizce ? string.Format(Kultur, "{0}%", deger) : string.Format(Kultur, "%{0}", deger);

    /// <summary>İngilizce metnin Türkçesi (kayıt sırasında İngilizce girilen bilinen adları Türkçe saklamak için).</summary>
    public static string Turkcesi(string metin)
    {
        if (!Ingilizce || string.IsNullOrEmpty(metin)) return metin;
        foreach (var (tr, en) in Sozluk)
            if (string.Equals(en, metin, StringComparison.Ordinal)) return tr;
        return metin;
    }
}
